// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Collections.Concurrent;
using Oracle.ManagedDataAccess.Client;

namespace Asdamir.Data.Oracle.Internal;

/// <summary>One declared argument of a stored procedure, as the data dictionary lists it.</summary>
/// <param name="Name">The argument's name, upper case (<c>P_APPID</c>).</param>
/// <param name="DataType">The dictionary's type name (<c>RAW</c>, <c>NVARCHAR2</c>, <c>REF CURSOR</c>, …).</param>
/// <param name="In">Whether the caller passes a value in.</param>
/// <param name="Out">Whether the procedure passes a value out.</param>
internal sealed record ProcedureArgument(string Name, string DataType, bool In, bool Out)
{
    internal bool IsCursor => DataType == "REF CURSOR";

    /// <summary>The name a caller uses: the argument's name without the <c>P_</c> the house style puts in front.</summary>
    internal string CallerName => Name.StartsWith("P_", StringComparison.Ordinal) ? Name[2..] : Name;
}

/// <summary>
/// What each stored procedure declares, read from <c>USER_ARGUMENTS</c> once per schema and procedure. A procedure
/// replaced while the process runs is noticed by <see cref="AdapterCommand"/> (the call fails on its argument list),
/// which forgets the entry and reads it again.
/// </summary>
internal static class ProcedureSignatures
{
    private static readonly ConcurrentDictionary<string, IReadOnlyList<ProcedureArgument>> Cache = new(StringComparer.Ordinal);

    private static string Key(OracleConnection conn, string procedure)
    {
        var b = new OracleConnectionStringBuilder(conn.ConnectionString);
        return $"{b.DataSource}|{b.UserID}|{procedure}".ToUpperInvariant();
    }

    internal static void Forget(OracleConnection conn, string procedure) => Cache.TryRemove(Key(conn, procedure), out _);

    internal static async Task<IReadOnlyList<ProcedureArgument>> GetAsync(OracleConnection conn, string procedure, bool async, CancellationToken ct)
    {
        var key = Key(conn, procedure);
        if (Cache.TryGetValue(key, out var known)) return known;

        var name = procedure.ToUpperInvariant();
        await using var exists = conn.CreateCommand();
        exists.BindByName = true;
        exists.CommandText = "SELECT COUNT(*) FROM user_procedures WHERE object_name = :n AND object_type = 'PROCEDURE'";
        exists.Parameters.Add("n", OracleDbType.Varchar2).Value = name;
        var found = Convert.ToInt32(async ? await exists.ExecuteScalarAsync(ct) : exists.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        if (found == 0)
            throw new InvalidOperationException(
                $"The stored procedure '{procedure}' does not exist in this Oracle schema. " +
                "Were the Oracle migrations applied? (A procedure inside a package is not supported: the framework's procedures are standalone.)");

        var args = new List<ProcedureArgument>();
        await using var cmd = conn.CreateCommand();
        cmd.BindByName = true;
        cmd.CommandText =
            "SELECT argument_name, data_type, in_out FROM user_arguments " +
            "WHERE object_name = :n AND package_name IS NULL AND data_level = 0 AND argument_name IS NOT NULL ORDER BY position";
        cmd.Parameters.Add("n", OracleDbType.Varchar2).Value = name;
        await using var reader = async ? await cmd.ExecuteReaderAsync(ct) : cmd.ExecuteReader();
        while (async ? await reader.ReadAsync(ct) : reader.Read())
        {
            var inOut = reader.GetString(2);
            args.Add(new ProcedureArgument(reader.GetString(0), reader.GetString(1),
                In: inOut.Contains("IN", StringComparison.Ordinal), Out: inOut.Contains("OUT", StringComparison.Ordinal)));
        }

        Cache[key] = args;
        return args;
    }
}
