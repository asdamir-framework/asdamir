// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Collections.Concurrent;
using System.Data.Common;
using System.Reflection;

namespace Asdamir.Core.ErrorHandling.Http;

/// <summary>
/// Names a database failure for the error key: <see cref="ConnectionKey"/> only when the driver's own error
/// number says the database could not be REACHED or signed in to, <see cref="GeneralKey"/> for everything else
/// (a missing procedure, a constraint, a conversion, a deadlock).
/// <para>Until Core 2.14.0 every <see cref="DbException"/> was named <c>database.connection.error</c>. An
/// operator reading the error list was told "connection" for a procedure that did not exist — the one word
/// that sends the search to the network instead of the schema.</para>
/// <para>The package references no database driver, so the number is read from the exception's public
/// <c>Number</c> property by name (SQL Server's and Oracle's exceptions both have one). An exception without
/// it, or with a number not listed here, is a general failure: being vague is harmless, saying "connection"
/// wrongly is not.</para>
/// </summary>
internal static class DatabaseFailure
{
    /// <summary>The key for a failure to reach or sign in to the database.</summary>
    public const string ConnectionKey = "database.connection.error";

    /// <summary>The key for every other database failure.</summary>
    public const string GeneralKey = "database.error";

    // SQL Server: the server or instance cannot be found or reached, the connection was cut, the database
    // cannot be opened, the sign-in was refused. -2 (timeout) is NOT here: the same number is a slow query.
    private static readonly HashSet<int> SqlServerConnection =
    [
        -1, 2, 26, 40, 53, 64, 121, 233, 1225, 4060, 10053, 10054, 10060, 10061, 11001, 17142, 18452, 18456, 40613,
    ];

    // Oracle: sign-in refused or account locked (1017, 28000, 28001), instance not available (1033, 1034, 1089,
    // 1090), the session was cut (3113, 3114, 3135), the listener / name resolution family (12xxx), and the
    // managed driver's own two: 50000 (the connection request timed out) and 50201 (could not connect to the
    // server) — measured: an address nothing listens on is 50201 there, not a 12xxx number.
    private static readonly HashSet<int> OracleConnection =
    [
        1017, 1033, 1034, 1089, 1090, 3113, 3114, 3135, 28000, 28001,
        12154, 12170, 12505, 12514, 12528, 12535, 12537, 12541, 12543, 12545, 12547, 12571,
        50000, 50201,
    ];

    private static readonly ConcurrentDictionary<Type, PropertyInfo?> NumberProperties = new();

    /// <summary>The error key for <paramref name="exception"/>.</summary>
    public static string KeyOf(DbException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var type = exception.GetType();
        var property = NumberProperties.GetOrAdd(type, static t =>
        {
            var p = t.GetProperty("Number", BindingFlags.Public | BindingFlags.Instance);
            return p is not null && p.PropertyType == typeof(int) ? p : null;
        });
        if (property?.GetValue(exception) is not int number) return GeneralKey;

        var numbers = string.Equals(type.Name, "OracleException", StringComparison.Ordinal)
            ? OracleConnection
            : string.Equals(type.Name, "SqlException", StringComparison.Ordinal) ? SqlServerConnection : null;
        return numbers is not null && numbers.Contains(number) ? ConnectionKey : GeneralKey;
    }
}
