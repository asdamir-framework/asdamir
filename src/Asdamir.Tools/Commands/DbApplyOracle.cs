// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Text.RegularExpressions;
using Oracle.ManagedDataAccess.Client;

namespace Asdamir.Tools.Commands;

/// <summary>One statement of an Oracle script, as <see cref="DbApplyOracle.SplitStatements"/> cut it.</summary>
/// <param name="Text">What is sent to the database (a plain statement without its <c>;</c>, a PL/SQL unit with its own).</param>
/// <param name="Line">The 1-based line of the script the statement starts on.</param>
/// <param name="Kind">What to do with it.</param>
internal sealed record OracleStatement(string Text, int Line, OracleStatementKind Kind);

/// <summary>The three things a script line group can be.</summary>
internal enum OracleStatementKind
{
    /// <summary>A plain SQL statement, ended by <c>;</c>.</summary>
    Sql,
    /// <summary>A PL/SQL unit (a procedure, function, trigger, package, type or anonymous block), ended by a line holding only <c>/</c>.</summary>
    PlSql,
    /// <summary>A <c>PROMPT</c> line: its text is printed, nothing is sent.</summary>
    Prompt,
}

/// <summary>
/// <c>asdamir db apply --provider oracle</c>: the same journaled, once-each runner as the SQL Server one, for an
/// Oracle schema (23ai and later).
/// <list type="bullet">
/// <item><description>A script is written the way SQL*Plus reads it, so a DBA can also run it by hand: a plain
/// statement ends with <c>;</c>; a PL/SQL unit ends with a line that holds only <c>/</c>. <c>SET …</c> lines
/// (<c>SET DEFINE OFF</c>) are skipped and <c>PROMPT</c> lines are printed.</description></item>
/// <item><description>Applied scripts are recorded in <c>SchemaMigrations</c> with a SHA-256 of the file; a
/// script's own changes to rows and its journal row are committed together.</description></item>
/// <item><description>Oracle answers "created" for a procedure that does not compile. After each script the
/// schema's compile errors are read (<c>USER_ERRORS</c>, after one recompile of what is invalid): any error fails
/// the script, and it is not journaled.</description></item>
/// <item><description>One apply at a time per schema: a second connection holds an exclusive lock on
/// <c>SchemaMigrationLock</c> for the whole run (it needs no grant, and a crashed run releases it).</description></item>
/// <item><description>What a script writes with <c>DBMS_OUTPUT.PUT_LINE</c> is printed.</description></item>
/// </list>
/// </summary>
internal static class DbApplyOracle
{
    internal const string JournalTable = "SchemaMigrations";
    internal const string LockTable = "SchemaMigrationLock";
    private const int LockWaitSeconds = 60;

    internal static async Task<int> RunAsync(string connection, string connectionSource, DirectoryInfo migrations, IReadOnlyList<FileInfo> files)
    {
        OracleConnectionStringBuilder builder;
        try
        {
            builder = new OracleConnectionStringBuilder(connection);
            if (string.IsNullOrWhiteSpace(builder.DataSource) || string.IsNullOrWhiteSpace(builder.UserID))
                throw new ArgumentException("it needs both 'User Id' and 'Data Source' (//host:1521/service).");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Invalid Oracle connection settings: {ex.Message}");
            return ExitCodes.Usage;
        }

        var target = $"schema '{builder.UserID}' on '{builder.DataSource}'";
        try
        {
            await using var conn = new OracleConnection(builder.ConnectionString); // audit-lint:ignore AUD002 one-shot CLI setup, no factory here
            await conn.OpenAsync();
            Console.WriteLine($"Connected to {target}.");
            Console.WriteLine($"Target: {target} — connection from {connectionSource}.");
            Console.WriteLine($"Migrations: {migrations.FullName}");

            await ExecuteAsync(conn, $"CREATE TABLE IF NOT EXISTS {JournalTable} (" +
                "Id NVARCHAR2(260) NOT NULL CONSTRAINT PK_SchemaMigrations PRIMARY KEY, " +
                "Checksum VARCHAR2(64), " +
                "AppliedAtUtc TIMESTAMP(3) DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL)");
            await ExecuteAsync(conn, $"CREATE TABLE IF NOT EXISTS {LockTable} (Held NUMBER(1))");

            // The lock lives on its OWN connection: a script's DDL commits the working connection again and again,
            // which would release a lock held there.
            await using var lockConn = new OracleConnection(builder.ConnectionString); // audit-lint:ignore AUD002 the lock's own session
            await lockConn.OpenAsync();
            await using var lockTx = lockConn.BeginTransaction();
            try
            {
                await ExecuteAsync(lockConn, $"LOCK TABLE {LockTable} IN EXCLUSIVE MODE WAIT {LockWaitSeconds}", lockTx);
            }
            catch (OracleException ex) when (ex.Number is 30006 or 54)
            {
                Console.Error.WriteLine(
                    $"Another `asdamir db apply` is already running against {target} (waited {LockWaitSeconds}s for it). "
                    + "Nothing was applied — re-run once it finishes.");
                return 1;
            }

            await ExecuteAsync(conn, "BEGIN DBMS_OUTPUT.ENABLE(NULL); END;");

            var applied = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            await using (var read = conn.CreateCommand())
            {
                read.CommandText = $"SELECT Id, Checksum FROM {JournalTable}";
                await using var reader = await read.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    applied[reader.GetString(0)] = reader.IsDBNull(1) ? null : reader.GetString(1);
            }
            Console.WriteLine($"{applied.Count} migration(s) already applied; {files.Count} on disk.");

            var ran = 0;
            var skipped = 0;
            foreach (var file in files)
            {
                var text = await File.ReadAllTextAsync(file.FullName);
                var checksum = DbApplyCommand.Sha256(text);
                if (applied.TryGetValue(file.Name, out var prior))
                {
                    if (prior is not null && !string.Equals(prior, checksum, StringComparison.OrdinalIgnoreCase))
                        Console.WriteLine($"  ~ {file.Name} (already applied, but its content CHANGED since — not re-run; add a NEW migration instead)");
                    skipped++;
                    continue;
                }

                Console.WriteLine($"  + {file.Name}");
                List<OracleStatement> statements;
                try
                {
                    statements = SplitStatements(text);
                }
                catch (FormatException ex)
                {
                    Console.Error.WriteLine($"\nFailed in {file.Name}: {ex.Message}");
                    Console.Error.WriteLine("(nothing of it was run, and it is not journaled.)");
                    return 1;
                }

                await using var tx = conn.BeginTransaction();
                var n = 0;
                foreach (var statement in statements)
                {
                    if (statement.Kind == OracleStatementKind.Prompt)
                    {
                        Console.WriteLine($"      {statement.Text}");
                        continue;
                    }

                    n++;
                    try
                    {
                        await ExecuteAsync(conn, statement.Text, tx);
                        await PrintOutputAsync(conn);
                    }
                    catch (OracleException ex)
                    {
                        await PrintOutputAsync(conn);
                        Console.Error.WriteLine($"\nFailed in {file.Name}, statement #{n} (line {statement.Line}): {ex.Message}");
                        await tx.RollbackAsync();
                        Console.Error.WriteLine(
                            "(not journaled — its uncommitted row changes were rolled back; a statement that changed the SCHEMA before the failure " +
                            "stays, as Oracle commits those at once. Fix the migration and re-run; applied migrations are skipped.)");
                        return 1;
                    }
                }

                var errors = await CompileErrorsAsync(conn, tx);
                if (errors.Count > 0)
                {
                    await tx.RollbackAsync();
                    Console.Error.WriteLine($"\nFailed in {file.Name}: the schema has objects that do not compile (Oracle creates them anyway):");
                    foreach (var e in errors) Console.Error.WriteLine($"  {e}");
                    Console.Error.WriteLine("(not journaled — fix the migration and re-run. An error listed for an object this script did not touch was there before it.)");
                    return 1;
                }

                await using (var record = conn.CreateCommand())
                {
                    record.BindByName = true;
                    record.Transaction = tx;
                    record.CommandText = $"INSERT INTO {JournalTable} (Id, Checksum) VALUES (:id, :checksum)";
                    record.Parameters.Add("id", OracleDbType.NVarchar2).Value = file.Name;
                    record.Parameters.Add("checksum", OracleDbType.Varchar2).Value = checksum;
                    await record.ExecuteNonQueryAsync();
                }
                await tx.CommitAsync();
                ran++;
            }

            Console.WriteLine($"\nDone. {ran} new migration(s) applied, {skipped} skipped (already applied), in {target}.");
            return 0;
        }
        catch (OracleException ex)
        {
            Console.Error.WriteLine($"Oracle error: {ex.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Runs scripts that guard themselves (a generated app's vault seeds) without the journal: each file in
    /// one transaction, its DBMS_OUTPUT lines printed. A file that does not exist is skipped.
    /// </summary>
    /// <param name="connection">The Oracle connection string.</param>
    /// <param name="files">The scripts, in the order to run them.</param>
    /// <param name="targetName">What the scripts are applied to, for the messages.</param>
    /// <returns>0 when every script ran; 1 on the first failure (that script's changes are rolled back).</returns>
    internal static async Task<int> RunUnjournaledAsync(string connection, IEnumerable<string> files, string targetName)
    {
        try
        {
            await using var conn = new OracleConnection(connection);
            await conn.OpenAsync();
            await ExecuteAsync(conn, "BEGIN DBMS_OUTPUT.ENABLE(NULL); END;");
            foreach (var file in files)
            {
                if (!File.Exists(file)) continue;
                var statements = SplitStatements(await File.ReadAllTextAsync(file));
                await using var tx = conn.BeginTransaction();
                try
                {
                    foreach (var statement in statements.Where(s => s.Kind != OracleStatementKind.Prompt))
                    {
                        await ExecuteAsync(conn, statement.Text, tx);
                        await PrintOutputAsync(conn);
                    }
                    await tx.CommitAsync();
                }
                catch (OracleException)
                {
                    await PrintOutputAsync(conn);
                    await tx.RollbackAsync();
                    throw;
                }
                Console.WriteLine($"  applied {Path.GetFileName(file)} → {targetName}");
            }
            return 0;
        }
        catch (Exception ex) when (ex is OracleException or FormatException or ArgumentException)
        {
            Console.Error.WriteLine($"✗ {targetName} seed apply failed: {ex.Message}");
            return 1;
        }
    }

    private static async Task ExecuteAsync(OracleConnection conn, string sql, OracleTransaction? tx = null)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 180;
        if (tx is not null) cmd.Transaction = tx;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task PrintOutputAsync(OracleConnection conn)
    {
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.BindByName = true;
            cmd.CommandText = "BEGIN DBMS_OUTPUT.GET_LINE(:line, :status); END;";
            var line = cmd.Parameters.Add("line", OracleDbType.Varchar2, 32767, null, System.Data.ParameterDirection.Output);
            var status = cmd.Parameters.Add("status", OracleDbType.Int32, System.Data.ParameterDirection.Output);
            while (true)
            {
                await cmd.ExecuteNonQueryAsync();
                if (Convert.ToInt32(status.Value.ToString(), System.Globalization.CultureInfo.InvariantCulture) != 0) return;
                var text = line.Value is Oracle.ManagedDataAccess.Types.OracleString { IsNull: false } s ? s.Value : string.Empty;
                Console.WriteLine($"      {text}");
            }
        }
        catch (OracleException)
        {
            // Reading the script's messages must never be what fails an apply.
        }
    }

    private static async Task<List<string>> CompileErrorsAsync(OracleConnection conn, OracleTransaction tx)
    {
        var errors = await ReadErrorsAsync(conn, tx);
        if (errors.Count == 0) return errors;

        // An object created before something it refers to is listed as broken until it is compiled again.
        await ExecuteAsync(conn, "BEGIN DBMS_UTILITY.COMPILE_SCHEMA(SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA'), FALSE); END;", tx);
        return await ReadErrorsAsync(conn, tx);
    }

    private static async Task<List<string>> ReadErrorsAsync(OracleConnection conn, OracleTransaction tx)
    {
        var errors = new List<string>();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        // A dropped table waits in the recycle bin with its triggers, and Oracle lists those here as well.
        cmd.CommandText = "SELECT type, name, line, position, text FROM user_errors WHERE attribute = 'ERROR' AND name NOT LIKE 'BIN$%' ORDER BY name, type, sequence";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            errors.Add($"{reader.GetString(0)} {reader.GetString(1)}, line {reader.GetValue(2)}:{reader.GetValue(3)} — {reader.GetString(4).Trim()}");
        return errors;
    }

    // ---- splitting -------------------------------------------------------------------------------------------

    private static readonly Regex PlSqlStart = new(
        @"\G(?:CREATE(?:\s+OR\s+REPLACE)?(?:\s+(?:NON)?EDITIONABLE)?\s+(?:PROCEDURE|FUNCTION|TRIGGER|PACKAGE|TYPE|LIBRARY)\b|DECLARE\b|BEGIN\b|<<)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // SET DEFINE OFF and friends belong to SQL*Plus; SET TRANSACTION / ROLE / CONSTRAINT(S) are SQL.
    private static readonly Regex SqlPlusSet = new(
        @"\GSET[ \t]+(?!TRANSACTION\b|ROLE\b|CONSTRAINTS?\b)[^\n]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PromptLine = new(@"\GPROMPT\b[ \t]*([^\n]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Cuts a script into statements the way SQL*Plus does. Comments, string literals (also <c>q'[…]'</c>) and
    /// quoted names are read as such, so a <c>;</c> or a <c>/</c> inside one ends nothing.
    /// </summary>
    /// <exception cref="FormatException">A PL/SQL unit is not ended by a line holding only <c>/</c>, or a literal or comment is never closed.</exception>
    internal static List<OracleStatement> SplitStatements(string script)
    {
        var s = script.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var result = new List<OracleStatement>();
        var i = 0;

        int LineOf(int index)
        {
            var line = 1;
            for (var k = 0; k < index && k < s.Length; k++) if (s[k] == '\n') line++;
            return line;
        }

        // Moves past a comment, literal or quoted name that starts at i; false when none starts there.
        bool SkipOpaque(ref int at)
        {
            if (at + 1 < s.Length && s[at] == '-' && s[at + 1] == '-')
            {
                var end = s.IndexOf('\n', at);
                at = end < 0 ? s.Length : end;
                return true;
            }
            if (at + 1 < s.Length && s[at] == '/' && s[at + 1] == '*')
            {
                var end = s.IndexOf("*/", at + 2, StringComparison.Ordinal);
                if (end < 0) throw new FormatException($"the comment opened on line {LineOf(at)} is never closed.");
                at = end + 2;
                return true;
            }
            if (s[at] == '"')
            {
                var end = s.IndexOf('"', at + 1);
                if (end < 0) throw new FormatException($"the quoted name opened on line {LineOf(at)} is never closed.");
                at = end + 1;
                return true;
            }
            if (s[at] == '\'')
            {
                var start = at;
                var isQ = at > 0 && (s[at - 1] is 'q' or 'Q') && (at < 2 || !(char.IsLetterOrDigit(s[at - 2]) || s[at - 2] == '_') || ((s[at - 2] is 'n' or 'N') && (at < 3 || !(char.IsLetterOrDigit(s[at - 3]) || s[at - 3] == '_'))));
                if (isQ && at + 1 < s.Length)
                {
                    var open = s[at + 1];
                    var close = open switch { '[' => ']', '{' => '}', '(' => ')', '<' => '>', _ => open };
                    var end = s.IndexOf($"{close}'", at + 2, StringComparison.Ordinal);
                    if (end < 0) throw new FormatException($"the literal opened on line {LineOf(start)} is never closed.");
                    at = end + 2;
                    return true;
                }
                at++;
                while (true)
                {
                    var end = s.IndexOf('\'', at);
                    if (end < 0) throw new FormatException($"the literal opened on line {LineOf(start)} is never closed.");
                    at = end + 1;
                    if (at < s.Length && s[at] == '\'') { at++; continue; }   // '' is a quote inside the literal
                    return true;
                }
            }
            return false;
        }

        bool SlashLineAt(int at, out int afterLine)
        {
            afterLine = at;
            if (at > 0 && s[at - 1] != '\n') return false;
            var end = s.IndexOf('\n', at);
            if (end < 0) end = s.Length;
            if (s.AsSpan(at, end - at).Trim() is not "/") return false;
            afterLine = Math.Min(end + 1, s.Length);
            return true;
        }

        while (true)
        {
            // Between statements: white space, comments, SQL*Plus lines and stray "/" lines.
            while (i < s.Length)
            {
                if (char.IsWhiteSpace(s[i])) { i++; continue; }
                if ((s[i] == '-' && i + 1 < s.Length && s[i + 1] == '-') || (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*')) { SkipOpaque(ref i); continue; }
                if (SlashLineAt(i, out var next)) { i = next; continue; }
                var set = SqlPlusSet.Match(s, i);
                if (set.Success) { i += set.Length; continue; }
                break;
            }
            if (i >= s.Length) return result;

            var startAt = i;
            var prompt = PromptLine.Match(s, i);
            if (prompt.Success)
            {
                result.Add(new OracleStatement(prompt.Groups[1].Value.Trim(), LineOf(startAt), OracleStatementKind.Prompt));
                i += prompt.Length;
                continue;
            }

            var plsql = PlSqlStart.IsMatch(s, i);
            var ended = false;
            while (i < s.Length)
            {
                if (SkipOpaque(ref i)) continue;
                if (s[i] == '\n' && SlashLineAt(i + 1, out var afterSlash))
                {
                    result.Add(new OracleStatement(Finish(s[startAt..i], plsql), LineOf(startAt), plsql ? OracleStatementKind.PlSql : OracleStatementKind.Sql));
                    i = afterSlash;
                    ended = true;
                    break;
                }
                if (!plsql && s[i] == ';')
                {
                    result.Add(new OracleStatement(Finish(s[startAt..i], false), LineOf(startAt), OracleStatementKind.Sql));
                    i++;
                    ended = true;
                    break;
                }
                i++;
            }

            if (ended) continue;
            if (plsql)
                throw new FormatException(
                    $"the PL/SQL unit that starts on line {LineOf(startAt)} is not ended by a line holding only '/'. " +
                    "(A procedure, function, trigger, package, type or BEGIN/DECLARE block ends that way; a plain statement ends with ';'.)");
            var rest = Finish(s[startAt..], false);
            if (rest.Length > 0) result.Add(new OracleStatement(rest, LineOf(startAt), OracleStatementKind.Sql));
            return result;
        }
    }

    private static string Finish(string text, bool plsql)
    {
        var t = text.Trim();
        return plsql ? t : t.TrimEnd(';').TrimEnd();
    }
}
