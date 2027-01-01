// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.CommandLine;
using Microsoft.Data.SqlClient;

namespace Asdamir.Tools.Commands;

/// <summary>
/// <c>asdamir rollback &lt;Name&gt; [--connection|-S -d -U -P] [--vault-connection &lt;vault&gt;] [--yes]</c>
///
/// The inverse of <c>new feature</c>: removes a generated entity + page + its menu/permission seed.
/// DESTRUCTIVE — it deletes code files, DROPs the app table, deletes the migration journal rows, and
/// removes the AsdamirVault menu/permission/grants. Every step is conditional ("only what exists"),
/// scoped by exact name (no broad globbing) and AppId, and shown for confirmation before anything is
/// touched. Code files are always removed (after confirmation); DB cleanup happens only when the matching
/// connection is supplied (otherwise it is reported as skipped, never silently dropped).
/// </summary>
public static class RollbackCommand
{
    public static Command Build()
    {
        var nameArg = new Argument<string>("name", "PascalCase entity name to roll back (e.g. Invoice).");
        var outputOpt = new Option<DirectoryInfo>(new[] { "--output", "-o" },
            description: "App root (nearest ancestor with a .sln). Defaults to the current directory.",
            getDefaultValue: () => new DirectoryInfo(Directory.GetCurrentDirectory()));
        var gatewayDirOpt = new Option<string>("--gateway-dir", description: "Override: the Gateway/API project directory.", getDefaultValue: () => "");
        var serverDirOpt = new Option<string>("--server-dir", description: "Override: the Server/UI project directory.", getDefaultValue: () => "");
        var connOpt = new Option<string>(new[] { "--connection", "-c" }, description: "App-DB connection string (to DROP the table + clean the migration journal).", getDefaultValue: () => "");
        var serverOpt = new Option<string>(new[] { "--server", "-S" }, description: "App-DB server (when --connection is omitted).", getDefaultValue: () => "localhost");
        var databaseOpt = new Option<string>(new[] { "--database", "-d" }, description: "App-DB name.", getDefaultValue: () => "");
        var userOpt = new Option<string>(new[] { "--user", "-U" }, description: "App-DB SQL login.", getDefaultValue: () => "");
        var passwordOpt = new Option<string>(new[] { "--password", "-P" }, description: "Password for --user.", getDefaultValue: () => "");
        var vaultConnOpt = new Option<string>("--vault-connection", description: "AsdamirVault connection (to remove the menu/permission/grants).", getDefaultValue: () => "");
        var vaultProviderOpt = new Option<string>(OracleVault.OptionName, description: OracleVault.OptionHelp, getDefaultValue: () => "");
        var yesOpt = new Option<bool>(new[] { "--yes", "-y" }, description: "Skip the interactive confirmation (for scripts). Default is to ask.", getDefaultValue: () => false);

        var cmd = new Command("rollback", "Remove a generated feature (entity + page + menu/permission). DESTRUCTIVE — asks before deleting.")
        {
            nameArg, outputOpt, gatewayDirOpt, serverDirOpt, connOpt, serverOpt, databaseOpt, userOpt, passwordOpt, vaultConnOpt, yesOpt, vaultProviderOpt,
        };

        // `asdamir rollback app <Name>` — the symmetric inverse of `new app` (whole-app teardown). A subcommand,
        // so the bare `rollback <Feature>` form is unaffected (only a feature literally named "app" is shadowed).
        cmd.AddCommand(RollbackAppCommand.Build());

        cmd.SetHandler(async ctx =>
        {
            ctx.ExitCode = await RunAsync(
                ctx.ParseResult.GetValueForArgument(nameArg),
                ctx.ParseResult.GetValueForOption(outputOpt)!,
                ctx.ParseResult.GetValueForOption(gatewayDirOpt) ?? "",
                ctx.ParseResult.GetValueForOption(serverDirOpt) ?? "",
                ctx.ParseResult.GetValueForOption(connOpt) ?? "",
                ctx.ParseResult.GetValueForOption(serverOpt) ?? "localhost",
                ctx.ParseResult.GetValueForOption(databaseOpt) ?? "",
                ctx.ParseResult.GetValueForOption(userOpt) ?? "",
                ctx.ParseResult.GetValueForOption(passwordOpt) ?? "",
                ctx.ParseResult.GetValueForOption(vaultConnOpt) ?? "",
                ctx.ParseResult.GetValueForOption(yesOpt),
                ctx.ParseResult.GetValueForOption(vaultProviderOpt) ?? "");
        });
        return cmd;
    }

    private static async Task<int> RunAsync(string name, DirectoryInfo output, string gatewayOverride, string serverOverride,
        string connection, string server, string database, string user, string password, string vaultConnection, bool yes, string vaultProvider = "")
    {
        if (!NameArgument.IsValid(name))
        {
            Console.Error.WriteLine(NameArgument.Explain(name, "entity name", "asdamir rollback <Name>"));
            return ExitCodes.Usage;
        }

        var appRoot = FeatureCommand.FindAppRoot(output);
        if (appRoot is null) { Console.Error.WriteLine("Could not find an app root (no .sln above the output dir). Pass --output."); return ExitCodes.Usage; }

        // The vault's product decides which form of the vault steps runs (the option, else the app's own record).
        if (!OracleVault.TryResolve(vaultProvider, appRoot, out var vaultIsOracle)) return ExitCodes.Usage;

        var gatewayDir = !string.IsNullOrWhiteSpace(gatewayOverride) ? gatewayOverride : FeatureCommand.FindProject(appRoot, isGateway: true);
        var serverDir = !string.IsNullOrWhiteSpace(serverOverride) ? serverOverride : FeatureCommand.FindProject(appRoot, isGateway: false);

        // A free-mode app keeps its management data (menu/permission/localization) in its OWN database and
        // seeds it via V*__freemode_{menu,localize}_<plural>.sql migrations (not AsdamirVault). Detected the
        // same way `new feature` does — so rollback tears those down symmetrically, over the app connection.
        var isFree = PageCommand.IsFreeModeApp(appRoot);

        var plural = NameHelper.Pluralize(name);
        var pluralLower = plural.ToLowerInvariant();
        var (viewPerm, managePerm) = FeaturePermissions(pluralLower, isFree);

        // 1) Inventory: code files that actually exist (exact paths, no broad globbing).
        var codeFiles = new List<string>();
        void AddIfExists(string? baseDir, params string[] rel)
        {
            if (baseDir is null) return;
            foreach (var r in rel) { var p = Path.Combine(baseDir, r); if (File.Exists(p)) codeFiles.Add(p); }
        }
        AddIfExists(gatewayDir,
            $"Domain/{name}.cs", $"Dtos/{name}Dto.cs",
            $"Repositories/I{name}Repository.cs", $"Repositories/{name}Repository.cs",
            $"Services/I{name}Service.cs", $"Services/{name}Service.cs",
            $"Controllers/{plural}Controller.cs", $"Validators/{name}DtoValidator.cs");
        AddIfExists(serverDir,
            $"Dtos/{name}Dto.cs",
            $"Components/Pages/{plural}List.razor", $"Components/Pages/{name}EditorDialog.razor");
        AddIfExists(appRoot,
            Path.Combine("db", "admin-onboarding", $"localize_{pluralLower}.sql"),
            Path.Combine("db", "admin-onboarding", $"seed_menu_{pluralLower}.sql"));
        // Migration files + the entity's test file (globbed by EXACT suffix).
        codeFiles.AddRange(GlobMigrations(gatewayDir, $"__create_{pluralLower}.sql"));
        codeFiles.AddRange(GlobMigrations(gatewayDir, $"__seed_{pluralLower}.sql"));
        codeFiles.AddRange(Glob(Path.Combine(appRoot, "tests"), $"{name}Tests.cs"));
        // Free mode: the menu/permission + localization seeds are migrations in the app-root db/migrations.
        var appMigrations = Path.Combine(appRoot, "db", "migrations");
        if (isFree)
        {
            codeFiles.AddRange(Glob(appMigrations, $"*__freemode_menu_{pluralLower}.sql"));
            codeFiles.AddRange(Glob(appMigrations, $"*__freemode_localize_{pluralLower}.sql"));
        }

        var addFieldMigs = GlobMigrations(gatewayDir, $"_to_{pluralLower}.sql").ToList(); // *__add_<field>_to_<plural>.sql

        // 2) DB inventory (only when the matching connection is given).
        // An app whose own database is Oracle takes the Oracle form of the table step (OracleAppDb), over a
        // full --connection: -S/-d/-U/-P name things Oracle does not have.
        var appDbIsOracle = AppCommand.DatabaseIsOracle(appRoot);
        if (appDbIsOracle && string.IsNullOrWhiteSpace(connection)
            && (!string.IsNullOrWhiteSpace(database) || !string.IsNullOrWhiteSpace(user) || !string.IsNullOrWhiteSpace(password)))
        {
            Console.Error.WriteLine("This app's own database is Oracle: pass a full --connection (User Id=…;Password=…;Data Source=//host:1521/service). --database, --user and --password are for SQL Server. Nothing was removed.");
            return ExitCodes.Usage;
        }
        var appConn = appDbIsOracle
            ? (string.IsNullOrWhiteSpace(connection) ? null : connection)
            : BuildAppConnection(connection, server, database, user, password);
        // How the table is named in what this command prints.
        var tableLabel = appDbIsOracle ? OracleNames.Identifier(plural) : $"dbo.{plural}";
        var appCode = Path.GetFileNameWithoutExtension(Directory.GetFiles(appRoot, "*.sln").FirstOrDefault() ?? "");
        bool tableExists, appRegistered;
        int permCount;
        int journalRows, menuCount, grantCount;
        try
        {
            (tableExists, journalRows) = appConn is null ? (false, 0)
                : appDbIsOracle ? await OracleAppDb.ProbeAsync(appConn, plural, pluralLower)
                : await ProbeAppDbAsync(appConn, plural, pluralLower);
            (appRegistered, permCount, menuCount, grantCount) = string.IsNullOrWhiteSpace(vaultConnection)
                ? (false, 0, 0, 0)
                : vaultIsOracle
                    ? await OracleVault.ProbeFeatureAsync(vaultConnection, appCode, viewPerm, managePerm)
                    : await ProbeVaultAsync(vaultConnection, appCode, viewPerm, managePerm);
        }
        catch (ArgumentException ex) when (appDbIsOracle)
        {
            // The driver refuses a connection string it cannot read (a SQL Server one, for instance) before it connects.
            Console.Error.WriteLine($"--connection is not an Oracle connection string ({ex.Message}). This app's own database is Oracle: User Id=…;Password=…;Data Source=//host:1521/service. Nothing was removed.");
            return ExitCodes.Usage;
        }
        catch (Exception ex) when (ex is SqlException or Oracle.ManagedDataAccess.Client.OracleException)
        {
            // A connection was GIVEN and cannot be used. Going on would delete the code files while leaving
            // the table/menu behind — exactly the half-rollback the ordering below exists to prevent.
            Console.Error.WriteLine($"Could not inspect the database: {ex.Message}");
            Console.Error.WriteLine("Nothing was removed — fix the connection (or omit it to remove the code files only) and re-run.");
            return 1;
        }

        // Is dbo.<Plural> THIS entity's table? Decided from evidence gathered BEFORE anything is deleted (the
        // create-migration file is one of the code files removed below).
        var hasCreateMigration = GlobMigrations(gatewayDir, $"__create_{pluralLower}.sql").Any();
        var tableDrop = DecideTableDrop(plural, hasCreateMigration, journalRows);
        // Free mode: the management rows live in the app's OWN db, so they come off the app connection.
        var free = (isFree && appConn is not null)
            ? appDbIsOracle ? await OracleAppDb.ProbeFreeSeedsAsync(appConn, name, plural, pluralLower, viewPerm, managePerm) : await ProbeFreeSeedsAsync(appConn, name, plural, pluralLower, viewPerm, managePerm)
            : (perm: 0, menu: 0, loc: 0, journal: 0);

        // 3) Confirmation — show EVERYTHING first.
        // A feature generated before the write permission existed has the first of the two only: the count says it.
        var permNames = viewPerm == managePerm ? $"'{viewPerm}'" : $"'{viewPerm}' / '{managePerm}'";
        Console.WriteLine($"Will remove feature '{name}':");
        Console.WriteLine($"  Code ({codeFiles.Count} files):");
        foreach (var f in codeFiles) Console.WriteLine($"    {Path.GetRelativePath(appRoot, f)}");
        if (codeFiles.Count == 0) Console.WriteLine("    (none found)");
        Console.WriteLine(appConn is null
            ? "  App DB: SKIP — no --connection (table/journal not removed)"
            : tableExists || journalRows > 0
                ? tableDrop.Drop
                    ? $"  App DB: DROP TABLE {tableLabel}{(tableExists ? "" : " (absent — skip)")} + its 5 CRUD procedures + {journalRows} journal row(s)"
                    : $"  App DB: {tableLabel} is KEPT — {tableDrop.Reason}{(journalRows > 0 ? $" ({journalRows} journal row(s) are removed)" : "")}"
                : $"  App DB: nothing to remove (table absent, no journal rows)");
        if (isFree)
        {
            Console.WriteLine(appConn is null
                ? "  Free-mode mgmt (app DB): SKIP — no --connection (menu/permission/localization not removed)"
                : free.perm > 0 || free.menu > 0 || free.loc > 0 || free.journal > 0
                    ? $"  Free-mode mgmt (app DB): {free.perm} permission(s) ({permNames}), {free.menu} menu(s), {free.loc} localization key(s), {free.journal} seed-journal row(s)"
                    : "  Free-mode mgmt (app DB): nothing to remove");
        }
        else
        {
            Console.WriteLine(string.IsNullOrWhiteSpace(vaultConnection)
                ? "  AsdamirVault: SKIP — no --vault-connection (menu/permission not removed)"
                : !appRegistered
                    ? $"  AsdamirVault: nothing to remove — app '{appCode}' is not registered in this vault"
                    : permCount > 0
                        ? $"  AsdamirVault (app '{appCode}' only): {permCount} permission(s) ({permNames}), {menuCount} menu(s), {grantCount} grant(s)"
                        : $"  AsdamirVault: nothing to remove (permission {permNames} absent for app '{appCode}')");
        }
        if (addFieldMigs.Count > 0)
        {
            Console.WriteLine($"  ⚠️  add-field migrations found (NOT removed — handle manually):");
            foreach (var f in addFieldMigs) Console.WriteLine($"      {Path.GetRelativePath(appRoot, f)}");
        }
        Console.WriteLine($"  ⚠️  if other code references '{name}', it may stop compiling.");
        Console.WriteLine();

        if (!yes)
        {
            Console.Write("Continue? [y/N] ");
            var answer = Console.ReadLine();
            if (!string.Equals(answer?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Aborted — nothing was removed.");
                return 0;
            }
        }

        // 4) Delete — DATABASES FIRST, code files LAST.
        //
        // The order is the retry story. Each database step is one transaction that either completes or rolls
        // back; if one fails we stop with every code file — including the create-migration that proves the
        // table is this entity's — still on disk, so the command can simply be run again. Files-first (the
        // previous order) left a failed run with the table still there and the evidence for dropping it gone.
        if (appConn is not null)
        {
            try
            {
                if (appDbIsOracle) await OracleAppDb.RemoveAsync(appConn, plural, pluralLower, tableDrop.Drop);
                else await RemoveFromAppDbAsync(appConn, plural, pluralLower, tableDrop.Drop);
                Console.WriteLine(tableDrop.Drop
                    ? $"App DB: dropped {tableLabel} + its CRUD procedures (if they existed) + cleaned journal."
                    : $"App DB: {tableLabel} KEPT ({tableDrop.Reason}); journal cleaned.");
                // Free mode: also remove the management rows the free-mode seeds wrote into THIS db.
                if (isFree)
                {
                    if (appDbIsOracle) await OracleAppDb.RemoveFreeSeedsAsync(appConn, name, plural, pluralLower, viewPerm, managePerm);
                    else await RemoveFreeSeedsFromAppDbAsync(appConn, name, plural, pluralLower, viewPerm, managePerm);
                    Console.WriteLine("App DB (free-mode mgmt): removed menu/permission/grants + localization + seed-journal rows.");
                }
            }
            catch (SqlException ex)
            {
                Console.Error.WriteLine($"App DB cleanup failed (rolled back): {ex.Message}");
                Console.Error.WriteLine("Nothing was deleted from disk — fix the cause and re-run.");
                return 1;
            }
            catch (Oracle.ManagedDataAccess.Client.OracleException ex)
            {
                // Oracle commits at each DROP, so there is nothing to roll back: what was dropped stays dropped,
                // and every step is safe to repeat.
                Console.Error.WriteLine($"App DB cleanup stopped: {ex.Message}");
                Console.Error.WriteLine("Nothing was deleted from disk — fix the cause and re-run (each database step is safe to repeat).");
                return 1;
            }
        }
        else
        {
            Console.WriteLine(isFree
                ? appDbIsOracle
                    ? "App DB: NOT cleaned (no --connection). Re-run with --connection to DROP the table + remove the free-mode menu/permission/localization + clean the journal."
                    : "App DB: NOT cleaned (no --connection). Re-run with --connection/-S -d -U -P to DROP the table + remove the free-mode menu/permission/localization + clean the journal."
                : appDbIsOracle
                    ? "App DB: NOT cleaned (no --connection). Re-run with --connection to DROP the table + clean the journal."
                    : "App DB: NOT cleaned (no --connection). Re-run with --connection/-S -d -U -P to DROP the table + clean the journal.");
        }

        // AsdamirVault is a commercial-only concept — a free app has no control plane, so skip it entirely.
        if (!isFree)
        {
            if (!string.IsNullOrWhiteSpace(vaultConnection))
            {
                try
                {
                    var n = vaultIsOracle
                        ? await OracleVault.RemoveFeatureAsync(vaultConnection, appCode, viewPerm, managePerm)
                        : await RemoveFromVaultAsync(vaultConnection, appCode, viewPerm, managePerm);
                    Console.WriteLine(n < 0
                        ? $"AsdamirVault: app '{appCode}' is not registered in this vault — nothing removed."
                        : $"AsdamirVault: removed menu/permission/grants of app '{appCode}' ({n} row(s)).");
                }
                catch (Exception ex) when (ex is SqlException or Oracle.ManagedDataAccess.Client.OracleException)
                {
                    Console.Error.WriteLine($"AsdamirVault cleanup failed (rolled back): {ex.Message}");
                    Console.Error.WriteLine("The code files were NOT deleted — fix the cause and re-run.");
                    return 1;
                }
            }
            else
            {
                Console.WriteLine("AsdamirVault: NOT cleaned (no --vault-connection). Re-run with --vault-connection to remove the menu/permission.");
            }
        }

        var deleted = 0;
        foreach (var f in codeFiles) { try { File.Delete(f); deleted++; } catch (IOException ex) { Console.Error.WriteLine($"  ! could not delete {f}: {ex.Message}"); } }
        Console.WriteLine($"Removed {deleted} code file(s).");

        Console.WriteLine($"\n✓ Rolled back '{name}'.");
        return 0;
    }

    /// <summary>
    /// The two permissions of a feature: <c>&lt;plural&gt;.view</c> and, since Tools 2.59.0,
    /// <c>&lt;plural&gt;.manage</c>. In a free-mode app a code the framework keeps for a management page (an app
    /// generated before Tools 2.62.0 has those pages) is never the feature's: a <c>Setting</c> feature of an older
    /// app is removed with <c>settings.view</c> while <c>settings.manage</c> stays. Then both answers are the view code.
    /// </summary>
    /// <param name="pluralLower">The entity's plural in lower case.</param>
    /// <param name="isFree">The app is a free-mode app (its own pages' permissions are in the same table).</param>
    internal static (string View, string Manage) FeaturePermissions(string pluralLower, bool isFree)
    {
        var view = $"{pluralLower}.view";
        var manage = PermissionPolicies.ManageCodeFor(view);
        return (view, isFree && ReservedEntityNames.IsFrameworkPermission(manage) ? view : manage);
    }

    /// <summary>
    /// Decides whether <c>rollback</c> may drop <c>dbo.&lt;table&gt;</c> — only when there is evidence that THIS
    /// entity's own migration created it.
    /// </summary>
    /// <remarks>
    /// <para>The table name is just the plural of the entity name, so it can coincide with a table the
    /// framework owns: in a <c>--billing</c> app, <c>rollback Invoice</c> used to drop the billing
    /// <c>dbo.Invoices</c> (likewise <c>Plan</c>, <c>Subscription</c>, <c>User</c>, <c>Role</c>, <c>Menu</c>).
    /// Two independent conditions must hold:</para>
    /// <list type="number">
    /// <item><description>the table is NOT framework-owned (<see cref="ReservedEntityNames"/>). For such a
    /// name even a create-migration file proves nothing — its <c>CREATE TABLE</c> is guarded by
    /// <c>IF OBJECT_ID … IS NULL</c>, so it was skipped and the table that exists is the framework's;</description></item>
    /// <item><description>the entity's <c>*__create_&lt;plural&gt;.sql</c> migration exists on disk, or the
    /// migration journal records it as applied.</description></item>
    /// </list>
    /// </remarks>
    /// <param name="table">The table name (the plural of the entity name).</param>
    /// <param name="hasCreateMigrationFile">The entity's create migration is on disk.</param>
    /// <param name="createJournalRows">Journal rows recording the entity's create/seed migrations.</param>
    /// <returns>Whether to drop, and — when not — why.</returns>
    internal static (bool Drop, string Reason) DecideTableDrop(string table, bool hasCreateMigrationFile, int createJournalRows)
    {
        if (ReservedEntityNames.IsFrameworkTable(table))
        {
            return (false, $"it is a framework-owned table, not this entity's (drop it by hand only if you are certain: DROP TABLE dbo.[{table}])");
        }

        if (!hasCreateMigrationFile && createJournalRows == 0)
        {
            return (false, $"no evidence this entity created it — no *__create_{table.ToLowerInvariant()}.sql migration on disk and no journal row (drop it by hand if it is yours: DROP TABLE dbo.[{table}])");
        }

        return (true, "");
    }

    private static IEnumerable<string> GlobMigrations(string? gatewayDir, string suffix)
        => gatewayDir is null ? Array.Empty<string>() : Glob(Path.Combine(gatewayDir, "db", "migrations"), "*" + suffix);

    private static List<string> Glob(string dir, string pattern)
    {
        if (!Directory.Exists(dir)) return new List<string>();
        return Directory.GetFiles(dir, pattern, SearchOption.AllDirectories).ToList();
    }

    private static string? BuildAppConnection(string connection, string server, string database, string user, string password)
    {
        if (!string.IsNullOrWhiteSpace(connection))
        {
            var b = new SqlConnectionStringBuilder(connection);
            if (!string.IsNullOrWhiteSpace(database)) b.InitialCatalog = database;
            return b.ConnectionString;
        }
        if (string.IsNullOrWhiteSpace(database)) return null;  // no target → app-DB step skipped
        var sb = new SqlConnectionStringBuilder { DataSource = server, InitialCatalog = database, TrustServerCertificate = true };
        if (!string.IsNullOrWhiteSpace(user)) { sb.UserID = user; sb.Password = password; } else sb.IntegratedSecurity = true;
        return sb.ConnectionString;
    }

    private static async Task<(bool tableExists, int journalRows)> ProbeAppDbAsync(string conn, string plural, string pluralLower)
    {
        await using var c = new SqlConnection(conn); // audit-lint:ignore AUD002
        await c.OpenAsync();
        await using var cmd = c.CreateCommand();
        cmd.CommandText =
            "SELECT (SELECT COUNT(*) FROM sys.tables WHERE name=@t), " +
            "(SELECT COUNT(*) FROM dbo.__SchemaMigrations WHERE Id LIKE '%[_][_]create[_]'+@p+'.sql' OR Id LIKE '%[_][_]seed[_]'+@p+'.sql')";
        cmd.Parameters.AddWithValue("@t", plural);
        cmd.Parameters.AddWithValue("@p", pluralLower);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        return (r.GetInt32(0) > 0, r.GetInt32(1));
    }

    /// <summary>
    /// The app-DB teardown batch: optionally the entity's table and its five generated CRUD procedures, always
    /// its create/seed journal rows — one transaction (<c>XACT_ABORT ON</c>, so any error rolls all of it back).
    /// </summary>
    /// <param name="dropTable">False keeps the table and procedures (see <see cref="DecideTableDrop"/>).</param>
    /// <returns>The parameterised T-SQL (<c>@t</c> = table, <c>@p</c> = lower-case plural).</returns>
    internal static string BuildAppDbCleanupSql(bool dropTable)
    {
        var drop = dropTable
            ? "DECLARE @sql nvarchar(max) = N'DROP TABLE IF EXISTS dbo.' + QUOTENAME(@t) + N';'"
              + " + N' DROP PROCEDURE IF EXISTS dbo.' + QUOTENAME(@t + N'_GetById') + N';'"
              + " + N' DROP PROCEDURE IF EXISTS dbo.' + QUOTENAME(@t + N'_List') + N';'"
              + " + N' DROP PROCEDURE IF EXISTS dbo.' + QUOTENAME(@t + N'_Insert') + N';'"
              + " + N' DROP PROCEDURE IF EXISTS dbo.' + QUOTENAME(@t + N'_Update') + N';'"
              + " + N' DROP PROCEDURE IF EXISTS dbo.' + QUOTENAME(@t + N'_Delete') + N';'; EXEC sp_executesql @sql; "
            : "";
        return "SET QUOTED_IDENTIFIER ON; SET XACT_ABORT ON; BEGIN TRAN; " + drop
               + "DELETE FROM dbo.__SchemaMigrations WHERE Id LIKE '%[_][_]create[_]'+@p+'.sql' OR Id LIKE '%[_][_]seed[_]'+@p+'.sql'; "
               + "COMMIT;";
    }

    private static async Task RemoveFromAppDbAsync(string conn, string plural, string pluralLower, bool dropTable)
    {
        await using var c = new SqlConnection(conn); // audit-lint:ignore AUD002
        await c.OpenAsync();
        await using var cmd = c.CreateCommand();
        cmd.CommandText = BuildAppDbCleanupSql(dropTable);
        cmd.Parameters.AddWithValue("@t", plural);
        cmd.Parameters.AddWithValue("@p", pluralLower);
        await cmd.ExecuteNonQueryAsync();
    }

    // ── Free mode: the management rows live in the app's OWN db (single-tenant — no AppId) ──────────────
    // Localization keys the free-mode page-localization seed writes: Page.<Name>.Title, Page.<Name>.Item, Field.<Name>.*, and
    // the nav-label key Menu.<Plural> (derived from the default route /<plural>). Matched by exact name.
    private static async Task<(int perm, int menu, int loc, int journal)> ProbeFreeSeedsAsync(string conn, string name, string plural, string pluralLower, string viewPerm, string managePerm)
    {
        try
        {
            await using var c = new SqlConnection(conn); // audit-lint:ignore AUD002
            await c.OpenAsync();
            await using var cmd = c.CreateCommand();
            cmd.CommandText =
                "IF OBJECT_ID('dbo.Permissions') IS NULL BEGIN SELECT 0,0,0,0; END ELSE BEGIN " +
                "DECLARE @perms TABLE (Id INT PRIMARY KEY); INSERT INTO @perms SELECT Id FROM dbo.Permissions WHERE Name IN (@view, @manage); " +
                "SELECT (SELECT COUNT(*) FROM @perms), " +
                "(SELECT COUNT(*) FROM dbo.Menus WHERE PermissionId IN (SELECT Id FROM @perms)), " +
                "(SELECT COUNT(*) FROM dbo.LocalizationResource WHERE [Key]=@pageKey OR [Key]=@itemKey OR [Key] LIKE @fieldPrefix OR [Key]=@menuKey), " +
                "(SELECT COUNT(*) FROM dbo.__SchemaMigrations WHERE Id LIKE '%__freemode_menu_'+@p+'.sql' OR Id LIKE '%__freemode_localize_'+@p+'.sql') END";
            AddFreeParams(cmd, name, plural, pluralLower, viewPerm, managePerm);
            await using var r = await cmd.ExecuteReaderAsync();
            await r.ReadAsync();
            return (r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3));
        }
        catch (SqlException ex) when (ex.Number == 208) { return (0, 0, 0, 0); } // no such table: the free-mode schema is not applied on this DB. Any other error is not "nothing to remove".
    }

    /// <summary>Removes the free-mode menu + permission + grants + localization + seed-journal rows from the
    /// app's OWN db (single-tenant), in FK order (UserMenuPermissions → RolePermissions → Menus →
    /// Permissions), in one transaction. Mirror of the AsdamirVault teardown, minus the AppId scoping.</summary>
    private static async Task RemoveFreeSeedsFromAppDbAsync(string conn, string name, string plural, string pluralLower, string viewPerm, string managePerm)
    {
        await using var c = new SqlConnection(conn); // audit-lint:ignore AUD002
        await c.OpenAsync();
        await using var cmd = c.CreateCommand();
        cmd.CommandText =
            "SET QUOTED_IDENTIFIER ON; SET XACT_ABORT ON; BEGIN TRAN; " +
            "DECLARE @perms TABLE (Id INT PRIMARY KEY); INSERT INTO @perms SELECT Id FROM dbo.Permissions WHERE Name IN (@view, @manage); " +
            "DELETE FROM dbo.UserMenuPermissions WHERE MenuId IN (SELECT Id FROM dbo.Menus WHERE PermissionId IN (SELECT Id FROM @perms)); " +
            "DELETE FROM dbo.RolePermissions WHERE PermissionId IN (SELECT Id FROM @perms); " +
            "DELETE FROM dbo.Menus WHERE PermissionId IN (SELECT Id FROM @perms); " +
            "DELETE FROM dbo.Permissions WHERE Id IN (SELECT Id FROM @perms); " +
            "DELETE FROM dbo.LocalizationResource WHERE [Key]=@pageKey OR [Key]=@itemKey OR [Key] LIKE @fieldPrefix OR [Key]=@menuKey; " +
            "DELETE FROM dbo.__SchemaMigrations WHERE Id LIKE '%__freemode_menu_'+@p+'.sql' OR Id LIKE '%__freemode_localize_'+@p+'.sql'; " +
            "COMMIT;";
        AddFreeParams(cmd, name, plural, pluralLower, viewPerm, managePerm);
        await cmd.ExecuteNonQueryAsync();
    }

    private static void AddFreeParams(SqlCommand cmd, string name, string plural, string pluralLower, string viewPerm, string managePerm)
    {
        cmd.Parameters.AddWithValue("@view", viewPerm);
        cmd.Parameters.AddWithValue("@manage", managePerm);   // since Tools 2.59.0
        cmd.Parameters.AddWithValue("@pageKey", $"Page.{name}.Title");
        cmd.Parameters.AddWithValue("@itemKey", $"Page.{name}.Item");   // since Tools 2.49.0
        cmd.Parameters.AddWithValue("@fieldPrefix", $"Field.{name}.%");
        cmd.Parameters.AddWithValue("@menuKey", $"Menu.{plural}");
        cmd.Parameters.AddWithValue("@p", pluralLower);
    }

    /// <summary>The AsdamirVault probe — every count is scoped to the app's AppId.</summary>
    /// <remarks>
    /// It used to look the permission up by NAME alone (<c>SELECT TOP 1 … WHERE Name=@n</c>). Permission
    /// codes such as <c>orders.view</c> are per-app, so in a vault holding two apps with an <c>Order</c>
    /// feature the confirmation screen counted — and described as about to be removed — ANOTHER app's menu
    /// and grants.
    /// </remarks>
    internal const string VaultProbeSql =
        "DECLARE @aid UNIQUEIDENTIFIER = (SELECT AppId FROM dbo.Apps WHERE Code=@code); " +
        "DECLARE @perms TABLE (Id INT PRIMARY KEY); INSERT INTO @perms SELECT Id FROM dbo.Permissions WHERE Name IN (@view, @manage) AND AppId=@aid; " +
        "SELECT CASE WHEN @aid IS NULL THEN 0 ELSE 1 END, (SELECT COUNT(*) FROM @perms), " +
        "(SELECT COUNT(*) FROM dbo.Menus WHERE PermissionId IN (SELECT Id FROM @perms) AND AppId=@aid), " +
        "(SELECT COUNT(*) FROM dbo.RolePermissions WHERE PermissionId IN (SELECT Id FROM @perms))";

    /// <summary>The AsdamirVault teardown — AppId-scoped, FK order, one transaction. Returns -1 when the app is not registered.</summary>
    internal const string VaultRemoveSql =
        "SET QUOTED_IDENTIFIER ON; SET XACT_ABORT ON; " +
        "DECLARE @aid UNIQUEIDENTIFIER = (SELECT AppId FROM dbo.Apps WHERE Code=@code); " +
        "IF @aid IS NULL BEGIN SELECT -1; RETURN; END " +
        "DECLARE @perms TABLE (Id INT PRIMARY KEY); INSERT INTO @perms SELECT Id FROM dbo.Permissions WHERE Name IN (@view, @manage) AND AppId=@aid; " +
        "DECLARE @cnt INT = 0; BEGIN TRAN; " +
        "DELETE FROM dbo.UserMenuPermissions WHERE MenuId IN (SELECT Id FROM dbo.Menus WHERE PermissionId IN (SELECT Id FROM @perms) AND AppId=@aid); SET @cnt += @@ROWCOUNT; " +
        "DELETE FROM dbo.RolePermissions WHERE PermissionId IN (SELECT Id FROM @perms); SET @cnt += @@ROWCOUNT; " +
        "DELETE FROM dbo.Menus WHERE PermissionId IN (SELECT Id FROM @perms) AND AppId=@aid; SET @cnt += @@ROWCOUNT; " +
        "DELETE FROM dbo.Permissions WHERE Id IN (SELECT Id FROM @perms) AND AppId=@aid; SET @cnt += @@ROWCOUNT; " +
        "COMMIT; SELECT @cnt;";

    private static async Task<(bool appRegistered, int permCount, int menuCount, int grantCount)> ProbeVaultAsync(string vaultConn, string appCode, string viewPerm, string managePerm)
    {
        await using var c = new SqlConnection(vaultConn); // audit-lint:ignore AUD002
        await c.OpenAsync();
        await using var cmd = c.CreateCommand();
        cmd.CommandText = VaultProbeSql;
        cmd.Parameters.AddWithValue("@code", appCode);
        cmd.Parameters.AddWithValue("@view", viewPerm);
        cmd.Parameters.AddWithValue("@manage", managePerm);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        return (r.GetInt32(0) > 0, r.GetInt32(1), r.GetInt32(2), r.GetInt32(3));
    }

    /// <summary>Removes the page's menu + its two permissions + their grants from AsdamirVault, AppId-scoped, in FK order
    /// (UserMenuPermissions → RolePermissions → Menus → Permissions), in one transaction.</summary>
    private static async Task<int> RemoveFromVaultAsync(string vaultConn, string appCode, string viewPerm, string managePerm)
    {
        await using var c = new SqlConnection(vaultConn); // audit-lint:ignore AUD002
        await c.OpenAsync();
        await using var cmd = c.CreateCommand();
        cmd.CommandText = VaultRemoveSql;
        cmd.Parameters.AddWithValue("@code", appCode);
        cmd.Parameters.AddWithValue("@view", viewPerm);
        cmd.Parameters.AddWithValue("@manage", managePerm);
        var result = await cmd.ExecuteScalarAsync();
        return result is int i ? i : 0;
    }
}
