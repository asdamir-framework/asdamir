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
using Microsoft.AspNetCore.Http;

namespace Asdamir.Core.Http;

/// <summary>
/// The security headers an API tier sends (Core 2.6.0). An API answers JSON and files, never pages, so it needs
/// neither a Content-Security-Policy nor <c>X-Frame-Options</c> — those are the UI host's
/// (<c>UseSecurityHeaders</c> in Asdamir.Web). What it does need is below.
/// </summary>
public static class ApiSecurityHeadersExtensions
{
    /// <summary>
    /// Adds, to every response:
    /// <list type="bullet">
    /// <item><c>X-Content-Type-Options: nosniff</c> — a browser or a client library does not guess a body's type
    /// from its content (an export served as one type is not run as another).</item>
    /// <item><c>Cache-Control: no-store</c> on a response to a SIGNED-IN request, unless the endpoint set its own
    /// <c>Cache-Control</c> — a shared cache between the caller and the API must not keep a user's data (a list,
    /// an exported file). Anonymous answers (health, the public key set) are left to their own headers.</item>
    /// </list>
    /// The headers are written when the response starts, so they reach refusals and error answers too. Register
    /// it early — right after <c>UseTrustedProxies()</c>. HSTS is separate: call <c>app.UseHsts()</c> outside
    /// Development (as for any ASP.NET Core host).
    /// </summary>
    /// <param name="app">The API's application builder.</param>
    /// <returns>The same builder.</returns>
    public static IApplicationBuilder UseApiSecurityHeaders(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Use(async (context, next) =>
        {
            context.Response.OnStarting(static state =>
            {
                var ctx = (HttpContext)state;
                var headers = ctx.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                if (ctx.User.Identity?.IsAuthenticated == true && string.IsNullOrEmpty(headers.CacheControl))
                {
                    headers.CacheControl = "no-store";
                }
                return Task.CompletedTask;
            }, context);
            await next(context);
        });
    }
}
