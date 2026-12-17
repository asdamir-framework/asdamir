// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Microsoft.Extensions.Configuration;

namespace Asdamir.Core.Authentication.Sso;

/// <summary>
/// How an application lets people sign in — read per application from its settings (<c>AppConfigurations</c>,
/// key <see cref="SignInModes.Key"/>), so it can change without a restart.
/// </summary>
public enum SignInMode
{
    /// <summary>E-mail and password only (the default, and what an unknown value means).</summary>
    Forms,

    /// <summary>Single sign-on only: the password paths refuse (<c>auth.forms_disabled</c>).</summary>
    Sso,

    /// <summary>Both: the sign-in page offers the provider's button beside the password form.</summary>
    Both,
}

/// <summary>Reading <see cref="SignInMode"/> from settings.</summary>
public static class SignInModes
{
    /// <summary>The setting that holds the mode: <c>Forms</c>, <c>Sso</c> or <c>Both</c> (case-insensitive).</summary>
    public const string Key = "Authentication:Mode";

    /// <summary>
    /// The mode in <paramref name="configuration"/>. Missing, empty or unknown → <see cref="SignInMode.Forms"/>
    /// (what every application did before the setting existed). A mode that asks for single sign-on while the
    /// provider is not configured (<see cref="SsoSettings.FromConfiguration"/> is null) is answered as Forms too —
    /// a half-filled setting must not lock everyone out.
    /// </summary>
    public static SignInMode Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var mode = Enum.TryParse<SignInMode>(configuration[Key]?.Trim(), ignoreCase: true, out var m) && Enum.IsDefined(m) ? m : SignInMode.Forms;
        return mode != SignInMode.Forms && SsoSettings.FromConfiguration(configuration) is null ? SignInMode.Forms : mode;
    }

    /// <summary>True when the password form is offered and accepted.</summary>
    public static bool AllowsForms(this SignInMode mode) => mode != SignInMode.Sso;

    /// <summary>True when single sign-on is offered.</summary>
    public static bool AllowsSso(this SignInMode mode) => mode != SignInMode.Forms;
}

/// <summary>
/// One application's OpenID Connect provider (<c>Authentication:Sso:*</c> in its settings).
/// </summary>
/// <param name="Authority">The provider's issuer address, e.g. <c>https://login.microsoftonline.com/&lt;tenant-id&gt;/v2.0</c>
/// (a single tenant — the multi-tenant <c>common</c> address has no fixed issuer to validate against) or an ADFS
/// <c>https://adfs.example.com/adfs</c>. Its <c>/.well-known/openid-configuration</c> is read.</param>
/// <param name="ClientId">The application's id at the provider; also the id_token's required audience.</param>
/// <param name="ClientSecret">The application's secret at the provider; null for a public client (PKCE alone).</param>
/// <param name="RedirectUri">The address the provider sends the browser back to; registered at the provider as is.</param>
/// <param name="Scopes">Space-separated; must include <c>openid</c>.</param>
/// <param name="UserClaim">The claim matched against an account's e-mail / user name on first sign-in
/// (<c>preferred_username</c>, <c>upn</c>, <c>email</c>).</param>
public sealed record SsoSettings(string Authority, string ClientId, string? ClientSecret, string RedirectUri,
    string Scopes = SsoSettings.DefaultScopes, string UserClaim = SsoSettings.DefaultUserClaim)
{
    /// <summary>The settings' common prefix.</summary>
    public const string Section = "Authentication:Sso";

    /// <summary>Scopes when none are set.</summary>
    public const string DefaultScopes = "openid profile email";

    /// <summary>The user claim when none is set.</summary>
    public const string DefaultUserClaim = "preferred_username";

    /// <summary>
    /// False only in tests and local development against a provider on plain http (a Keycloak container); a
    /// production provider is always https.
    /// </summary>
    public bool RequireHttps { get; init; } = true;

    /// <summary>
    /// Reads <c>Authentication:Sso:Authority</c>, <c>ClientId</c>, <c>ClientSecret</c>, <c>RedirectUri</c>,
    /// <c>Scopes</c>, <c>UserClaim</c>. Null when Authority, ClientId or RedirectUri is missing — the provider is
    /// not configured.
    /// </summary>
    public static SsoSettings? FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var s = configuration.GetSection(Section);
        string? Get(string key) => string.IsNullOrWhiteSpace(s[key]) ? null : s[key]!.Trim();
        if (Get("Authority") is not { } authority || Get("ClientId") is not { } clientId || Get("RedirectUri") is not { } redirect)
            return null;
        return new SsoSettings(authority, clientId, Get("ClientSecret"), redirect,
            Get("Scopes") ?? DefaultScopes, Get("UserClaim") ?? DefaultUserClaim);
    }
}
