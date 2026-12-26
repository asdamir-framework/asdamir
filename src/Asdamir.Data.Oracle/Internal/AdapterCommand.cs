// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace Asdamir.Data.Oracle.Internal;

/// <summary>
/// Carries out a command the way Oracle needs it. The caller fills it exactly as it would for SQL Server
/// (<c>dbo.Proc</c>, <c>@name</c> or bare names, a Guid, a bool); the translation happens when it runs.
/// See <see cref="OracleConnectionFactory"/> for the rules.
/// </summary>
internal sealed class AdapterCommand(AdapterConnection connection) : DbCommand
{
    private AdapterConnection? _connection = connection;
    private readonly AdapterParameterCollection _parameters = new();
    private OracleCommand? _running;

    // What is sent with the row of a CLOB / NCLOB / BLOB cell; the rest of a longer one is asked for when it is read.
    private const int InlineLobSize = 32 * 1024;

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;
    public override int CommandTimeout { get; set; } = 30;
    public override CommandType CommandType { get; set; } = CommandType.Text;
    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource { get; set; }
    protected override DbConnection? DbConnection { get => _connection; set => _connection = (AdapterConnection?)value; }
    protected override DbParameterCollection DbParameterCollection => _parameters;
    protected override DbTransaction? DbTransaction { get; set; }

    public override void Cancel() => _running?.Cancel();
    public override void Prepare() { }
    protected override DbParameter CreateDbParameter() => new AdapterParameter();

    // The synchronous entry points share the asynchronous code with async: false, where every step takes its
    // synchronous branch and the task is already complete when it is read — nothing is blocked on.
    public override int ExecuteNonQuery() => Run(false, NonQueryAsync, default).GetAwaiter().GetResult(); // audit-lint:ignore AUD008 completed task: the async: false path awaits nothing pending
    public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken) => Run(true, NonQueryAsync, cancellationToken);
    public override object? ExecuteScalar() => Run(false, ScalarAsync, default).GetAwaiter().GetResult(); // audit-lint:ignore AUD008 completed task: the async: false path awaits nothing pending
    public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken) => Run(true, ScalarAsync, cancellationToken);
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        => Run(false, (p, a, ct) => ReaderAsync(p, a, behavior, ct), default).GetAwaiter().GetResult(); // audit-lint:ignore AUD008 completed task: the async: false path awaits nothing pending
    protected override Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
        => Run(true, (p, a, ct) => ReaderAsync(p, a, behavior, ct), cancellationToken);

    // ---- the three ways a command ends --------------------------------------------------------------------

    private static async Task<int> NonQueryAsync(Prepared p, bool async, CancellationToken ct)
    {
        try
        {
            var n = async ? await p.Command.ExecuteNonQueryAsync(ct) : p.Command.ExecuteNonQuery();
            p.CopyOutputsBack();
            return n;
        }
        finally { p.Dispose(); }
    }

    // The first cell of the first result — always read through the reader, so a scalar gets the same treatment as
    // a row (a RAW(16) cell is a Guid) and a procedure's answer is the first cell of its first cursor
    // (SQL Server: SELECT @@ROWCOUNT).
    private static async Task<object?> ScalarAsync(Prepared p, bool async, CancellationToken ct)
    {
        await using var reader = await ReaderAsync(p, async, CommandBehavior.Default, ct);
        if (reader.FieldCount == 0 || !(async ? await reader.ReadAsync(ct) : reader.Read())) return null;
        var value = reader.GetValue(0);
        return value is DBNull ? null : value;
    }

    private static async Task<DbDataReader> ReaderAsync(Prepared p, bool async, CommandBehavior behavior, CancellationToken ct)
    {
        try
        {
            var reader = async ? (OracleDataReader)await p.Command.ExecuteReaderAsync(behavior, ct) : p.Command.ExecuteReader(behavior);
            p.CopyOutputsBack();
            return new AdapterReader(reader, p);
        }
        catch
        {
            p.Dispose();
            throw;
        }
    }

    // ---- preparation ----------------------------------------------------------------------------------------

    private async Task<T> Run<T>(bool async, Func<Prepared, bool, CancellationToken, Task<T>> body, CancellationToken ct)
    {
        var conn = _connection?.Inner ?? throw new InvalidOperationException("The command has no connection.");
        if (CommandType != CommandType.StoredProcedure)
            return await body(PrepareText(conn), async, ct);

        var procedure = ProcedureName(CommandText);
        try
        {
            return await body(await PrepareProcedureAsync(conn, procedure, async, ct), async, ct);
        }
        catch (OracleException ex) when (ex.Number == 6550 && ex.Message.Contains("PLS-00306", StringComparison.Ordinal))
        {
            // "wrong number or types of arguments": the procedure was replaced since its signature was read.
            ProcedureSignatures.Forget(conn, procedure);
            return await body(await PrepareProcedureAsync(conn, procedure, async, ct), async, ct);
        }
    }

    /// <summary><c>dbo.User_List</c> / <c>[dbo].[User_List]</c> → <c>User_List</c>.</summary>
    internal static string ProcedureName(string commandText)
    {
        var name = commandText.Trim().Replace("[", string.Empty, StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal);
        return name.StartsWith("dbo.", StringComparison.OrdinalIgnoreCase) ? name[4..] : name;
    }

    private OracleCommand NewCommand(OracleConnection conn, string text, CommandType type)
    {
        var cmd = conn.CreateCommand();
        cmd.BindByName = true;
        // Large texts come with their rows. By default the driver fetches a locator per cell and then asks the server
        // for each text on its own: a list of N rows was N more calls. A longer text is still read whole.
        cmd.InitialLOBFetchSize = InlineLobSize;
        cmd.CommandText = text;
        cmd.CommandType = type;
        cmd.CommandTimeout = CommandTimeout;
        if (DbTransaction is OracleTransaction tx) cmd.Transaction = tx;
        _running = cmd;
        return cmd;
    }

    private Prepared PrepareText(OracleConnection conn)
    {
        var prepared = new Prepared(NewCommand(conn, CommandText, CommandType));
        foreach (var caller in _parameters.Items)
        {
            var value = ToOracle(caller.Value);
            var ora = new OracleParameter { ParameterName = caller.BareName, Direction = caller.Direction, Value = value };
            if (value is byte[]) ora.OracleDbType = OracleDbType.Raw;
            else if (value is string s) ora.OracleDbType = s.Length > 2000 ? OracleDbType.NClob : OracleDbType.NVarchar2;
            if (caller.Size > 0) ora.Size = caller.Size;
            prepared.Command.Parameters.Add(ora);
            if (caller.Direction != ParameterDirection.Input) prepared.Outputs.Add((caller, ora));
        }
        return prepared;
    }

    private async Task<Prepared> PrepareProcedureAsync(OracleConnection conn, string procedure, bool async, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var (prepared, unused, declared) = await BindAsync(conn, procedure, async, ct);
            if (unused.Count == 0) return prepared;
            prepared.Dispose();
            if (attempt == 0)
            {
                // The signature may be an old one (the procedure gained an argument since it was read): read it again once.
                ProcedureSignatures.Forget(conn, procedure);
                continue;
            }
            throw new ArgumentException(
                $"The Oracle procedure '{procedure}' declares no argument for: {string.Join(", ", unused.Select(p => p.BareName))}. " +
                $"It declares: {(declared.Count == 0 ? "(none)" : string.Join(", ", declared.Select(a => a.Name)))}. " +
                "A caller's parameter 'x' is bound to the argument 'p_x'.");
        }
    }

    private async Task<(Prepared Prepared, List<AdapterParameter> Unused, IReadOnlyList<ProcedureArgument> Declared)> BindAsync(
        OracleConnection conn, string procedure, bool async, CancellationToken ct)
    {
        var declared = await ProcedureSignatures.GetAsync(conn, procedure, async, ct);
        var prepared = new Prepared(NewCommand(conn, procedure, CommandType.StoredProcedure));
        var unused = _parameters.Items.ToList();

        foreach (var arg in declared)
        {
            if (arg.IsCursor && arg.Out)
            {
                prepared.Command.Parameters.Add(new OracleParameter { ParameterName = arg.Name, OracleDbType = OracleDbType.RefCursor, Direction = ParameterDirection.Output });
                prepared.HasCursor = true;
                continue;
            }

            var caller = unused.Find(p =>
                string.Equals(p.BareName, arg.CallerName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.BareName, arg.Name, StringComparison.OrdinalIgnoreCase));

            if (caller is null)
            {
                if (!arg.Out) continue;                                     // IN, not passed: the procedure's default applies
                var sink = new OracleParameter { ParameterName = arg.Name, Direction = ParameterDirection.Output };
                ApplyType(sink, arg.DataType);                              // an OUT must be bound even when nobody reads it
                if (IsText(arg.DataType)) sink.Size = 4000;
                prepared.Command.Parameters.Add(sink);
                continue;
            }

            unused.Remove(caller);
            var ora = new OracleParameter
            {
                ParameterName = arg.Name,
                Direction = arg is { In: true, Out: true } ? ParameterDirection.InputOutput : arg.Out ? ParameterDirection.Output : ParameterDirection.Input,
                Value = ToOracle(caller.Value, arg.DataType),
            };
            ApplyType(ora, arg.DataType);
            if (arg.Out && IsText(arg.DataType)) ora.Size = caller.Size > 0 ? caller.Size : 4000;
            prepared.Command.Parameters.Add(ora);
            if (arg.Out) prepared.Outputs.Add((caller, ora));
        }

        return (prepared, unused, declared);
    }

    private static bool IsText(string dataType) => dataType is "VARCHAR2" or "NVARCHAR2" or "CHAR" or "NCHAR";

    private static void ApplyType(OracleParameter p, string dataType)
    {
        OracleDbType? t = dataType switch
        {
            "RAW" => OracleDbType.Raw,
            "NVARCHAR2" => OracleDbType.NVarchar2,
            "VARCHAR2" => OracleDbType.Varchar2,
            "NCHAR" => OracleDbType.NChar,
            "CHAR" => OracleDbType.Char,
            "NCLOB" => OracleDbType.NClob,
            "CLOB" => OracleDbType.Clob,
            "BLOB" => OracleDbType.Blob,
            "NUMBER" or "INTEGER" or "FLOAT" => OracleDbType.Decimal,
            "BINARY_DOUBLE" => OracleDbType.BinaryDouble,
            "BINARY_FLOAT" => OracleDbType.BinaryFloat,
            "DATE" => OracleDbType.Date,
            "TIMESTAMP" => OracleDbType.TimeStamp,
            "TIMESTAMP WITH TIME ZONE" => OracleDbType.TimeStampTZ,
            "BOOLEAN" or "PL/SQL BOOLEAN" => OracleDbType.Boolean,
            _ => null,
        };
        if (t is { } type) p.OracleDbType = type;
    }

    /// <summary>A caller's value in the form Oracle stores it.</summary>
    internal static object ToOracle(object? value, string? dataType = null) => value switch
    {
        null or DBNull => DBNull.Value,
        Guid g => OracleGuid.ToRaw(g),
        bool b when dataType is "BOOLEAN" or "PL/SQL BOOLEAN" => b,
        bool b => b ? 1m : 0m,
        DateTimeOffset o => o.UtcDateTime,
        Enum e => Convert.ChangeType(e, Enum.GetUnderlyingType(e.GetType()), CultureInfo.InvariantCulture),
        char c => c.ToString(),
        _ => value,
    };

    protected override void Dispose(bool disposing)
    {
        // A reader that is still open owns its Oracle command; nothing else is held here.
        _running = null;
        base.Dispose(disposing);
    }

    /// <summary>An Oracle command ready to run, and the caller's parameters that expect a value back.</summary>
    internal sealed class Prepared(OracleCommand command) : IDisposable
    {
        internal OracleCommand Command { get; } = command;
        internal List<(AdapterParameter Caller, OracleParameter Oracle)> Outputs { get; } = [];
        internal bool HasCursor { get; set; }

        internal void CopyOutputsBack()
        {
            foreach (var (caller, ora) in Outputs) caller.Value = FromOracle(ora.Value, caller.DbType);
        }

        public void Dispose()
        {
            foreach (OracleParameter p in Command.Parameters)
                if (p.Value is IDisposable d) d.Dispose();           // an unread REF CURSOR holds a server cursor
            Command.Dispose();
        }

        // Dapper unboxes an output value with a direct cast, so it must be exactly the type the caller named.
        private static object FromOracle(object? value, DbType wanted)
        {
            if (value is null or DBNull || value is INullable { IsNull: true }) return DBNull.Value;
            object clr = value switch
            {
                OracleDecimal d => d.Value,
                OracleString s => s.Value,
                OracleBinary b => b.Value,
                OracleTimeStamp t => t.Value,
                OracleDate t => t.Value,
                OracleBoolean b => b.Value,
                OracleClob c => c.Value,
                _ => value,
            };
            var inv = CultureInfo.InvariantCulture;
            return wanted switch
            {
                DbType.Int32 => Convert.ToInt32(clr, inv),
                DbType.Int64 => Convert.ToInt64(clr, inv),
                DbType.Int16 => Convert.ToInt16(clr, inv),
                DbType.Byte => Convert.ToByte(clr, inv),
                DbType.Boolean => Convert.ToBoolean(clr, inv),
                DbType.Decimal or DbType.Currency => Convert.ToDecimal(clr, inv),
                DbType.Double => Convert.ToDouble(clr, inv),
                DbType.Guid when clr is byte[] { Length: 16 } raw => OracleGuid.FromRaw(raw),
                _ => clr,
            };
        }
    }
}
