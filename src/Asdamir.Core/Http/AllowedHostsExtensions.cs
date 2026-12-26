// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Asdamir.Core.Http;

/// <summary>
/// Says at startup that an application answers under every host name.
/// <para><c>AllowedHosts</c> is ASP.NET Core's own setting: the names a request's <c>Host</c> header may carry.
/// The templates ship <c>*</c> because the generator cannot know the real name; a deployment that leaves it there
/// serves requests sent under any name — an address built from the request then names a host the caller chose, and a
/// shared cache can be filled with it. The default is not changed for anyone: this only says so, once, outside
/// Development.</para>
/// </summary>
public static class AllowedHostsExtensions
{
    /// <summary>The setting: host names separated by semicolons.</summary>
    public const string ConfigurationKey = "AllowedHosts";

    /// <summary>Writes one warning when <c>AllowedHosts</c> is absent, empty or contains <c>*</c> outside Development.</summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>.</returns>
    public static IApplicationBuilder WarnWhenEveryHostIsAllowed(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var services = app.ApplicationServices;
        if (services.GetRequiredService<IHostEnvironment>().IsDevelopment()) return app;
        var hosts = (services.GetRequiredService<IConfiguration>()[ConfigurationKey] ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (hosts.Length == 0 || hosts.Contains("*"))
        {
            services.GetRequiredService<ILoggerFactory>().CreateLogger("Asdamir.Core.Http.AllowedHosts").LogWarning(
                "AllowedHosts is '*': this application answers requests sent under any host name. Set it to the name(s) it is reached at (environment variable AllowedHosts, separated by ';').");
        }
        return app;
    }
}
