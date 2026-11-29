// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asdamir.Core.Http;

/// <summary>
/// Which reverse proxies an application believes when they say who the client is.
/// Bound from the <c>ReverseProxy</c> configuration section by <see cref="TrustedProxyExtensions.AddTrustedProxies"/>.
/// </summary>
public sealed class TrustedProxyOptions
{
    /// <summary>The configuration section: <c>ReverseProxy</c>.</summary>
    public const string SectionName = "ReverseProxy";

    /// <summary>Addresses of the proxies that are trusted (the address the application sees the proxy connect from).</summary>
    public IReadOnlyList<IPAddress> Proxies { get; init; } = [];

    /// <summary>Networks whose every address is a trusted proxy, in CIDR form.</summary>
    public IReadOnlyList<System.Net.IPNetwork> Networks { get; init; } = [];

    /// <summary>How many proxies stand between the client and the application. Default 1.</summary>
    public int ForwardLimit { get; init; } = 1;

    /// <summary>Whether any proxy is trusted at all. When not, forwarded headers are ignored.</summary>
    public bool Enabled => Proxies.Count > 0 || Networks.Count > 0;
}

/// <summary>
/// The client's real address behind a reverse proxy — and only behind one the application was TOLD to trust.
///
/// <para>Behind a proxy every request arrives from the proxy's address, so a per-address rate limit becomes
/// one bucket for everybody and the audit trail records the proxy. The proxy passes the real address in
/// <c>X-Forwarded-For</c>, but so can anyone: an application that believes that header from any sender lets a
/// client choose its own address, which defeats the rate limit and lets it write any address into the audit
/// trail. So the header is honoured only when the request comes from an address listed in
/// <c>ReverseProxy:KnownProxies</c> / <c>ReverseProxy:KnownNetworks</c>. With neither configured — the
/// default — nothing changes: the header is ignored and the address is the connection's.</para>
///
/// <para>Nothing is trusted implicitly. ASP.NET Core's own defaults trust loopback; these do not, so a proxy
/// on the same machine is listed like any other (<c>127.0.0.1</c>).</para>
/// </summary>
public static class TrustedProxyExtensions
{
    /// <summary>
    /// Reads <c>ReverseProxy:KnownProxies</c>, <c>ReverseProxy:KnownNetworks</c> (each a comma-separated string
    /// or a list) and <c>ReverseProxy:ForwardLimit</c>. An entry that is not an address or a CIDR network
    /// stops the application at startup (in <see cref="UseTrustedProxies"/>) — a mistyped proxy would
    /// otherwise silently trust nothing, or the wrong thing. The settings are read when the application
    /// starts, from the configuration as it is then.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application's configuration (must be the one registered in the container).</param>
    /// <returns><paramref name="services"/>.</returns>
    public static IServiceCollection AddTrustedProxies(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Read when first asked for (UseTrustedProxies asks at startup), not here: configuration can still be
        // added after this call — a host's own later sources, a test's overrides — and a value read too early
        // is a proxy that was configured and silently not trusted.
        services.AddSingleton(sp => Read(sp.GetRequiredService<IConfiguration>()));
        services.AddOptions<ForwardedHeadersOptions>().Configure<TrustedProxyOptions>((o, options) =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = options.ForwardLimit;
            // Start from NOTHING: the framework's defaults list loopback as a trusted proxy.
            o.KnownProxies.Clear();
            o.KnownIPNetworks.Clear();
            foreach (var proxy in options.Proxies) o.KnownProxies.Add(proxy);
            foreach (var network in options.Networks) o.KnownIPNetworks.Add(network);
        });
        return services;
    }

    /// <summary>
    /// Applies the forwarded address when a trusted proxy is configured; does nothing otherwise. Call it first
    /// in the pipeline — before HTTPS redirection, rate limiting, authentication and anything that records an
    /// address — and after <see cref="AddTrustedProxies"/>.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>.</returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="AddTrustedProxies"/> was not called, an entry cannot be read, or the forward limit is not 1–10.
    /// </exception>
    public static IApplicationBuilder UseTrustedProxies(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = app.ApplicationServices.GetService<TrustedProxyOptions>()
            ?? throw new InvalidOperationException(
                "UseTrustedProxies() needs AddTrustedProxies(configuration) in the service registration.");
        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("Asdamir.Core.Http.TrustedProxies");

        if (!options.Enabled)
        {
            logger.LogInformation(
                "No trusted reverse proxy is configured (ReverseProxy:KnownProxies / KnownNetworks): forwarded headers are ignored and the client address is the connection's.");
        }
        else
        {
            logger.LogInformation(
                "Forwarded headers are honoured from {Proxies} proxy address(es) and {Networks} network(s), forward limit {Limit}.",
                options.Proxies.Count, options.Networks.Count, options.ForwardLimit);
            app.UseForwardedHeaders();
        }

        // A forwarded address that was NOT believed is worth one line: it is either a caller trying its luck or
        // — far more often — a proxy or UI host nobody listed, in which case every client behind it is being
        // counted as one. Said once per sender every ten minutes, so it cannot be used to flood the log.
        // On a developer's machine the UI host and the API are both loopback and nothing is listed: the line
        // is true there too, but not worth a warning (which a generated app also forwards to the central log).
        var level = app.ApplicationServices.GetService<Microsoft.Extensions.Hosting.IHostEnvironment>()?.EnvironmentName == "Development"
            ? LogLevel.Information : LogLevel.Warning;
        var ignored = new IgnoredForwarders();
        return app.Use(async (context, next) =>
        {
            // The framework marks a request whose forwarded address it applied with X-Original-For.
            if (context.Request.Headers.ContainsKey("X-Forwarded-For") && !context.Request.Headers.ContainsKey("X-Original-For"))
            {
                var sender = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                if (ignored.FirstInWindow(sender, DateTime.UtcNow))
                    logger.Log(level,
                        "A forwarded client address from {Sender} was ignored: that address is not a listed reverse proxy. If {Sender} is your proxy or your UI host, add it to ReverseProxy:KnownProxies — until then every client behind it is counted as one address.",
                        sender, sender);
            }
            await next(context);
        });
    }

    // Remembers when each sender was last reported. Bounded: cleared rather than grown without limit.
    private sealed class IgnoredForwarders
    {
        private static readonly long Window = TimeSpan.FromMinutes(10).Ticks;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _lastReported = new();

        public bool FirstInWindow(string sender, DateTime nowUtc)
        {
            if (_lastReported.Count > 5_000) _lastReported.Clear();
            var now = nowUtc.Ticks;
            var reported = false;
            _lastReported.AddOrUpdate(sender, _ => { reported = true; return now; },
                (_, last) => { if (now - last < Window) return last; reported = true; return now; });
            return reported;
        }
    }

    internal static TrustedProxyOptions Read(IConfiguration configuration)
    {
        var section = configuration.GetSection(TrustedProxyOptions.SectionName);

        var proxies = Entries(section, "KnownProxies").Select(text =>
            IPAddress.TryParse(text, out var address)
                ? address
                : throw new InvalidOperationException(
                    $"ReverseProxy:KnownProxies contains '{text}', which is not an IP address.")).ToList();

        var networks = Entries(section, "KnownNetworks").Select(text =>
            System.Net.IPNetwork.TryParse(text, out var network)
                ? network
                : throw new InvalidOperationException(
                    $"ReverseProxy:KnownNetworks contains '{text}', which is not a network in CIDR form (for example 10.0.0.0/24).")).ToList();

        var limitText = section["ForwardLimit"];
        var limit = 1;
        if (!string.IsNullOrWhiteSpace(limitText) && (!int.TryParse(limitText, out limit) || limit is < 1 or > 10))
            throw new InvalidOperationException($"ReverseProxy:ForwardLimit is '{limitText}'; it must be a number from 1 to 10.");

        return new TrustedProxyOptions { Proxies = proxies, Networks = networks, ForwardLimit = limit };
    }

    // A value may be one comma-separated string (how a database-backed setting or an environment variable
    // carries it) or a list (KnownProxies:0, KnownProxies:1 — how a JSON file does).
    private static IEnumerable<string> Entries(IConfigurationSection section, string key)
    {
        var child = section.GetSection(key);
        var values = child.GetChildren().Select(c => c.Value).Append(child.Value);
        return values
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .SelectMany(v => v!.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
