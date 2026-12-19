// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using Asdamir.Core.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Asdamir.Data.Oracle;

/// <summary>Registers Oracle as the database behind <see cref="IDbConnectionFactory"/>.</summary>
public static class OracleDataAccessServiceCollectionExtensions
{
    /// <summary>Registers <see cref="OracleConnectionFactory"/> for the given connection string.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">The Oracle connection string.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddOracleDataAccess(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton<IDbConnectionFactory>(_ => new OracleConnectionFactory(connectionString));
        return services;
    }

    /// <summary>Registers <see cref="OracleConnectionFactory"/> from <c>ConnectionStrings:&lt;name&gt;</c>.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration that holds the connection string.</param>
    /// <param name="connectionName">The connection string's name; <c>Default</c> when omitted.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddOracleDataAccess(
        this IServiceCollection services, IConfiguration configuration, string connectionName = "Default")
    {
        var cs = configuration.GetConnectionString(connectionName)
            ?? throw new InvalidOperationException(
                $"ConnectionStrings:{connectionName} is required for AddOracleDataAccess (set it via user-secrets / env).");
        return services.AddOracleDataAccess(cs);
    }
}
