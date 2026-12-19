// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Oracle.ManagedDataAccess.Client;

namespace Asdamir.Data.Oracle.Internal;

/// <summary>The connection handed to stores: an <see cref="OracleConnection"/> whose commands are <see cref="AdapterCommand"/>s.</summary>
internal sealed class AdapterConnection(OracleConnection inner) : DbConnection
{
    internal OracleConnection Inner { get; } = inner;

    [AllowNull]
    public override string ConnectionString { get => Inner.ConnectionString; set => Inner.ConnectionString = value; }
    public override string Database => Inner.Database;
    public override string DataSource => Inner.DataSource;
    public override string ServerVersion => Inner.ServerVersion;
    public override ConnectionState State => Inner.State;
    public override int ConnectionTimeout => Inner.ConnectionTimeout;

    public override void ChangeDatabase(string databaseName) => Inner.ChangeDatabase(databaseName);
    /// <summary>
    /// The framework's schemas were built on SQL Server's case-insensitive, accent-sensitive text comparison
    /// ('Admin@x' and 'admin@x' are one e-mail). Oracle compares bytes unless the session says otherwise, so
    /// every connection says so as it opens. An exact comparison is asked for explicitly:
    /// <c>NLSSORT(a, 'NLS_SORT=BINARY') = NLSSORT(b, 'NLS_SORT=BINARY')</c>.
    /// </summary>
    internal const string TextRules = "ALTER SESSION SET NLS_COMP = LINGUISTIC NLS_SORT = BINARY_CI";

    public override void Open()
    {
        Inner.Open();
        using var cmd = Inner.CreateCommand();
        cmd.CommandText = TextRules;
        cmd.ExecuteNonQuery();
    }

    public override async Task OpenAsync(CancellationToken cancellationToken)
    {
        await Inner.OpenAsync(cancellationToken);
        await using var cmd = Inner.CreateCommand();
        cmd.CommandText = TextRules;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
    public override void Close() => Inner.Close();
    public override Task CloseAsync() => Inner.CloseAsync();

    // The driver's own transaction: a command on this connection takes part in it whether or not it is told to.
    // "Unspecified" is what a plain BeginTransaction() asks for; Oracle accepts only ReadCommitted (its default) or
    // Serializable and refuses the rest by name, which is left to reach the caller.
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
        => Inner.BeginTransaction(isolationLevel == IsolationLevel.Unspecified ? IsolationLevel.ReadCommitted : isolationLevel);

    protected override DbCommand CreateDbCommand() => new AdapterCommand(this);

    protected override void Dispose(bool disposing)
    {
        if (disposing) Inner.Dispose();
        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await Inner.DisposeAsync();
        await base.DisposeAsync();
    }
}
