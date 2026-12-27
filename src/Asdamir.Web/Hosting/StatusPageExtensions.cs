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
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace Asdamir.Web.Hosting;

/// <summary>
/// Makes the page a bare status is answered with (<c>UseStatusCodePagesWithReExecute("/not-found")</c>) a
/// complete page.
/// </summary>
public static class StatusPageExtensions
{
    /// <summary>
    /// Renders a re-executed Razor page like any other page: the document is sent after its components have
    /// loaded. Place it directly AFTER <c>app.UseStatusCodePagesWithReExecute(…)</c>.
    /// <para><b>Why.</b> While <see cref="IStatusCodeReExecuteFeature"/> is present, ASP.NET Core 10 does not
    /// track a component's asynchronous work at all (<c>EndpointHtmlRenderer.AddPendingTask</c> returns at
    /// once), so the document leaves with whatever was ready at the first <c>await</c>. In a generated app that
    /// was the navigation: the "page not found" page offered the Dashboard entry alone, for good — the menu is
    /// drawn on the server, so nothing completes it later.</para>
    /// <para><b>How.</b> For the second run only, the feature is taken away and the status is set to 200 while
    /// the page renders; the original status is put back when the response starts, unless the page chose another
    /// one. (Leaving the 404 in place does not work: without the feature the renderer discards a page that
    /// renders under a 404.) A response the caller receives has the same status as before.</para>
    /// <para>A request that was not a GET is drawn as one, so a POST to an address that does not exist answers 404 too.</para>
    /// </summary>
    /// <param name="app">The application pipeline.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IApplicationBuilder UseCompleteStatusPages(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Use(async (context, next) =>
        {
            if (context.Features.Get<IStatusCodeReExecuteFeature>() is null) { await next(context); return; }

            var response = context.Response;
            var status = response.StatusCode;
            context.Features.Set<IStatusCodeReExecuteFeature>(null);
            // The first run may have been a page that answered "not found" itself: the renderer ADDS these two
            // headers, and adding one twice throws.
            response.Headers.Remove("blazor-enhanced-nav");
            response.Headers.Remove("ssr-framing");
            response.StatusCode = StatusCodes.Status200OK;
            response.OnStarting(() =>
            {
                if (response.StatusCode == StatusCodes.Status200OK) response.StatusCode = status;
                return Task.CompletedTask;
            });
            // The page is drawn, not posted to. Run again as the POST it was, the request met the antiforgery check
            // of the page and an unknown address answered 400 instead of 404.
            var method = context.Request.Method;
            if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method)) context.Request.Method = HttpMethods.Get;
            try { await next(context); }
            finally { context.Request.Method = method; }
        });
    }
}
