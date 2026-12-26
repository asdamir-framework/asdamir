// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Asdamir.Core.Authorization;

/// <summary>
/// Names of the policies <see cref="PermissionPolicyProvider"/> answers: <c>perm:&lt;code&gt;</c> lets in a
/// signed-in user whose token carries the <c>perm</c> claim <c>&lt;code&gt;</c>, and nobody else.
/// </summary>
public static class PermissionPolicy
{
    /// <summary>The claim a token carries once per permission (and, from the control plane, per role code).</summary>
    public const string ClaimType = "perm";

    /// <summary>What a permission policy's name starts with; the permission code follows.</summary>
    public const string Prefix = "perm:";

    /// <summary>The policy name for <paramref name="permissionCode"/>, e.g. <c>perm:orders.view</c>.</summary>
    public static string For(string permissionCode) => Prefix + permissionCode;
}

/// <summary>
/// Answers a policy named <c>perm:&lt;code&gt;</c> without a registration per permission, so a controller or
/// a page says <c>[Authorize(Policy = "perm:orders.view")]</c> and nothing has to be added to
/// <c>Program.cs</c> for each new feature. Any other name is answered by the policies the application
/// registered, exactly as before; a registered policy that happens to be called <c>perm:…</c> wins.
/// </summary>
public sealed class PermissionPolicyProvider : DefaultAuthorizationPolicyProvider
{
    /// <summary>Creates the provider over the application's registered policies.</summary>
    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : base(options) { }

    /// <inheritdoc />
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        var registered = await base.GetPolicyAsync(policyName).ConfigureAwait(false);
        if (registered is not null) return registered;
        if (policyName is null || !policyName.StartsWith(PermissionPolicy.Prefix, StringComparison.Ordinal)) return null;

        var code = policyName[PermissionPolicy.Prefix.Length..];
        // "perm:" with nothing after it names no permission: unknown policy (the framework then fails the
        // request loudly) rather than a policy any signed-in user passes.
        if (string.IsNullOrWhiteSpace(code)) return null;

        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(PermissionPolicy.ClaimType, code)
            .Build();
    }
}

/// <summary>Registration of the permission policies.</summary>
public static class PermissionPolicyServiceCollectionExtensions
{
    /// <summary>
    /// Makes <c>[Authorize(Policy = "perm:&lt;code&gt;")]</c> work in this host: the policy requires a signed-in
    /// user with that permission. Call it once, next to <c>AddAuthorization</c>; policies registered by name
    /// keep working.
    /// </summary>
    public static IServiceCollection AddPermissionPolicies(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        return services;
    }
}
