// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Oracle.ManagedDataAccess.Client;

namespace Asdamir.Tools.Commands;

/// <summary>
/// One open connection to an AsdamirVault with one transaction, for the maintenance commands that read and
/// rewrite rows of the vault directly (<c>secrets rotate-key</c>, <c>encrypt-plaintext</c>,
/// <c>upgrade-legacy</c>) — on SQL Server or on Oracle.
/// </summary>
/// <remarks>
/// The commands write their SQL once, through <see cref="T"/>, <see cref="C"/> and <see cref="P"/>: a table
/// is <c>dbo.X</c> on SQL Server and <c>X</c> on Oracle, the columns <c>Key</c> and <c>Value</c> are
/// bracketed on SQL Server only, and a parameter is <c>@name</c> or <c>:name</c>. What a value IS does not
/// change with the product: an id read from a row is handed back as it was read.
/// </remarks>
internal sealed class VaultDb : IAsyncDisposable
{
    private VaultDb(bool isOracle, DbConnection connection, DbTransaction tx)
    {
        IsOracle = isOracle;
        Connection = connection;
        Tx = tx;
    }

    /// <summary>The vault runs on Oracle.</summary>
    public bool IsOracle { get; }

    /// <summary>The open connection.</summary>
    public DbConnection Connection { get; }

    /// <summary>The one transaction everything here runs in.</summary>
    public DbTransaction Tx { get; }

    /// <summary>Opens the vault and begins the transaction.</summary>
    /// <param name="isOracle">The vault's product.</param>
    /// <param name="connectionString">Its connection string.</param>
    public static async Task<VaultDb> OpenAsync(bool isOracle, string connectionString)
    {
        // One-shot maintenance tool; IDbConnectionFactory is a runtime multi-tenant abstraction.
        DbConnection conn = isOracle
            ? new OracleConnection(connectionString) // audit-lint:ignore AUD002
            : new SqlConnection(connectionString); // audit-lint:ignore AUD002
        try
        {
            await conn.OpenAsync();
            return new VaultDb(isOracle, conn, await conn.BeginTransactionAsync());
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    }

    /// <summary>A vault table as this product names it.</summary>
    public string T(string table) => IsOracle ? table : "dbo." + table;

    /// <summary>A column as this product writes it (<c>Key</c> and <c>Value</c> are bracketed on SQL Server).</summary>
    public string C(string column) => !IsOracle && column is "Key" or "Value" ? $"[{column}]" : column;

    /// <summary>A parameter marker.</summary>
    public string P(string name) => (IsOracle ? ":" : "@") + name;

    /// <summary>How a row's table is named in a message to the operator.</summary>
    public string Label(string table, string column) => $"{T(table)}.{column}";

    /// <summary>A command in the transaction, with its parameters bound by name.</summary>
    /// <param name="sql">The statement (no trailing semicolon needed; one is removed for Oracle).</param>
    /// <param name="parameters">Name (without marker) and value of each parameter.</param>
    public DbCommand Command(string sql, params (string Name, object? Value)[] parameters)
    {
        var cmd = Connection.CreateCommand();
        cmd.Transaction = Tx;
        cmd.CommandText = IsOracle ? sql.TrimEnd().TrimEnd(';') : sql;
        if (cmd is OracleCommand oracle)
        {
            oracle.BindByName = true;
            foreach (var (name, value) in parameters)
            {
                // A text is national text there. The driver carries a long one (a ciphertext of thousands of
                // characters) into a large-text column as it is — measured with a 6000-character secret.
                var p = value switch
                {
                    string s => new OracleParameter(name, OracleDbType.NVarchar2) { Value = s },
                    byte[] b => new OracleParameter(name, OracleDbType.Raw) { Value = b },
                    null => new OracleParameter(name, OracleDbType.NVarchar2) { Value = DBNull.Value },
                    _ => new OracleParameter(name, value),
                };
                oracle.Parameters.Add(p);
            }
        }
        else
        {
            foreach (var (name, value) in parameters)
            {
                var p = cmd.CreateParameter();
                p.ParameterName = "@" + name;
                p.Value = value ?? DBNull.Value;
                cmd.Parameters.Add(p);
            }
        }
        return cmd;
    }

    /// <summary>Whether the vault has a table — one created by a migration newer than the vault may not be there yet.</summary>
    public async Task<bool> HasTableAsync(string table)
    {
        await using var cmd = Command(IsOracle
            ? "SELECT COUNT(*) FROM USER_TABLES WHERE TABLE_NAME = UPPER(:name)"
            : "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo') AND name = @name", ("name", table));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>
    /// A row's key as an operator reads it: a Guid for an Oracle <c>RAW(16)</c> (the framework stores a Guid
    /// there big-endian), the value itself otherwise.
    /// </summary>
    public static string KeyText(object key) => key is byte[] { Length: 16 } raw
        ? new Guid(raw, bigEndian: true).ToString()
        : Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture) ?? "";

    /// <summary>A text column's value, or null — a large text and an ordinary one alike.</summary>
    public static string? Text(DbDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await Tx.DisposeAsync();
        await Connection.DisposeAsync();
    }
}
