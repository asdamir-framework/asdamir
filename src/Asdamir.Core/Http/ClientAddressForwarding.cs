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
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Asdamir.Core.Http;

/// <summary>
/// The address of the client on whose behalf the current work runs, in a UI host that calls its API
/// server-side.
///
/// <para>A web UI built on the framework does not let the browser call the API: the UI host calls it. The API
/// therefore sees every web user arrive from ONE address — the UI host's — and anything it does per address
/// (the sign-in attempt limit, the address in the audit trail) is done once for everybody. The UI host knows
/// the browser's address; this carries it to the outgoing call, where
/// <see cref="ForwardClientAddressHandler"/> sends it as <c>X-Forwarded-For</c>. The API believes it only when
/// the UI host is one of its listed proxies (<see cref="TrustedProxyExtensions.UseTrustedProxies"/>).</para>
/// </summary>
public static class ClientAddress
{
    private static readonly AsyncLocal<string?> Value = new();

    /// <summary>
    /// The client's address for the current request or circuit activity, or <see langword="null"/> outside
    /// one (a background job, startup). Flows with the asynchronous call, like the current culture.
    /// </summary>
    public static string? Current
    {
        get => Value.Value;
        internal set => Value.Value = value;
    }
}

/// <summary>
/// Sends the current client's address to the API as <c>X-Forwarded-For</c>. Any value the calling code put in
/// that header is replaced — what is forwarded is the address this host saw, never one passed through from a
/// request. With no client known (a background call) the header is not sent.
/// </summary>
public sealed class ForwardClientAddressHandler : DelegatingHandler
{
    /// <summary>The header the address is sent in.</summary>
    public const string HeaderName = "X-Forwarded-For";

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.Headers.Remove(HeaderName);
        if (ClientAddress.Current is { Length: > 0 } address) request.Headers.TryAddWithoutValidation(HeaderName, address);
        return base.SendAsync(request, cancellationToken);
    }
}

/// <summary>
/// Keeps <see cref="ClientAddress.Current"/> set inside an interactive circuit. A circuit's work does not run
/// on the request that opened it, so the address is captured once, when the circuit is created (that happens
/// inside the opening request), and re-applied before every inbound activity.
/// </summary>
internal sealed class ClientAddressCircuitHandler : CircuitHandler
{
    private readonly string? _address;

    public ClientAddressCircuitHandler(IHttpContextAccessor httpContextAccessor)
        => _address = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next)
        => async context =>
        {
            ClientAddress.Current = _address;
            await next(context);
        };
}

/// <summary>Registration of client-address forwarding for a UI host that calls its API server-side.</summary>
public static class ClientAddressForwardingExtensions
{
    /// <summary>
    /// Registers what a UI host needs to pass its clients' addresses on. Then mark each HTTP client that calls
    /// the app's OWN API with <see cref="ForwardClientAddress"/>, and call
    /// <see cref="UseClientAddressForwarding"/> in the pipeline after <see cref="TrustedProxyExtensions.UseTrustedProxies"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns><paramref name="services"/>.</returns>
    public static IServiceCollection AddClientAddressForwarding(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHttpContextAccessor();
        services.TryAddTransient<ForwardClientAddressHandler>();
        services.TryAddSingleton<ClientAddressForwardingMarker>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CircuitHandler, ClientAddressCircuitHandler>());
        return services;
    }

    /// <summary>
    /// Makes this HTTP client send the current client's address. Use it on clients that call the application's
    /// own API — never on one that calls a third party, which has no business knowing your users' addresses.
    /// </summary>
    /// <param name="builder">The client's builder.</param>
    /// <returns><paramref name="builder"/>.</returns>
    public static IHttpClientBuilder ForwardClientAddress(this IHttpClientBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddClientAddressForwarding();
        return builder.AddHttpMessageHandler<ForwardClientAddressHandler>();
    }

    /// <summary>
    /// Sets <see cref="ClientAddress.Current"/> for each request from the connection's address. Place it after
    /// <see cref="TrustedProxyExtensions.UseTrustedProxies"/>, so that behind a reverse proxy the address is
    /// the client's and not the proxy's.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>.</returns>
    /// <exception cref="InvalidOperationException"><see cref="AddClientAddressForwarding"/> was not called.</exception>
    public static IApplicationBuilder UseClientAddressForwarding(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.ApplicationServices.GetService<ClientAddressForwardingMarker>() is null)
            throw new InvalidOperationException(
                "UseClientAddressForwarding() needs AddClientAddressForwarding() (or ForwardClientAddress() on an HTTP client) in the service registration.");

        return app.Use(async (context, next) =>
        {
            ClientAddress.Current = context.Connection.RemoteIpAddress?.ToString();
            await next(context);
        });
    }

    private sealed class ClientAddressForwardingMarker;
}
