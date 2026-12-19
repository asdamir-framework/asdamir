// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Data;
using Asdamir.Core.Contracts;
using Asdamir.Data.Oracle.Internal;
using Oracle.ManagedDataAccess.Client;

namespace Asdamir.Data.Oracle;

/// <summary>
/// The <see cref="IDbConnectionFactory"/> for Oracle Database (23ai and later). Its connections accept the calls
/// the framework's stores already make for SQL Server and carry them out the Oracle way:
/// <list type="bullet">
/// <item><description>a stored procedure named <c>dbo.User_List</c> is called as <c>User_List</c>; a parameter
/// <c>appId</c> (or <c>@appId</c>) is bound to the procedure's <c>p_appId</c>;</description></item>
/// <item><description>every result set the SQL Server procedure returns is one <c>OUT SYS_REFCURSOR</c> parameter
/// of the Oracle procedure, in the same order — the connection reads the procedure's signature from the data
/// dictionary and binds them, so the caller reads result sets as it always did;</description></item>
/// <item><description>a <see cref="Guid"/> travels as <c>RAW(16)</c> (see <see cref="OracleGuid"/>), a
/// <see cref="bool"/> as <c>NUMBER(1)</c>; a <c>RAW(16)</c> column is read back as a <see cref="Guid"/>.</description></item>
/// <item><description>text is compared without regard to case, as on SQL Server: every connection sets
/// <c>NLS_COMP = LINGUISTIC</c>, <c>NLS_SORT = BINARY_CI</c> when it opens. Index text columns as
/// <c>NLSSORT(col, 'NLS_SORT=BINARY_CI')</c> so such a comparison can use the index.</description></item>
/// </list>
/// A parameter the procedure does not declare is refused with an <see cref="ArgumentException"/> naming it — it is
/// never dropped silently. Statements sent as text are passed through as written (Oracle SQL, <c>:name</c> binds).
/// </summary>
public sealed class OracleConnectionFactory : IDbConnectionFactory
{
    private readonly string _connectionString;

    /// <summary>Creates the factory for one connection string (<c>User Id=…;Password=…;Data Source=//host:1521/service</c>).</summary>
    /// <param name="connectionString">The Oracle connection string.</param>
    public OracleConnectionFactory(string connectionString)
        => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

    /// <inheritdoc />
    public IDbConnection Create()
        => new AdapterConnection(new OracleConnection(_connectionString)); // audit-lint:ignore AUD002 the factory is the one legitimate place to allocate a connection

    /// <inheritdoc />
    public IDbConnection Create(DbProviderType provider) => provider switch
    {
        DbProviderType.Oracle => Create(),
        _ => throw new NotSupportedException($"{provider} is not served by OracleConnectionFactory; it supports Oracle only."),
    };

    /// <inheritdoc />
    public IDbConnection Create(string providerName)
        => string.IsNullOrEmpty(providerName) || string.Equals(providerName, "Oracle", StringComparison.OrdinalIgnoreCase)
            ? Create()
            : throw new NotSupportedException($"Provider '{providerName}' is not served by OracleConnectionFactory; it supports Oracle only.");

    /// <inheritdoc />
    public async Task<IDbConnection> CreateAsync(CancellationToken ct = default)
    {
        var conn = new AdapterConnection(new OracleConnection(_connectionString)); // audit-lint:ignore AUD002 the factory allocates and returns an OPEN connection
        try
        {
            await conn.OpenAsync(ct);
            return conn;
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    }
}
