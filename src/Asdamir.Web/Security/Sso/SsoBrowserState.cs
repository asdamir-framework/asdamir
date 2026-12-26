// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Asdamir.Core.Authentication.Sso;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Asdamir.Web.Security.Sso;

/// <summary>
/// The browser-facing half of a single sign-on (<see cref="OidcSignIn"/>): keeps the sign-in's
/// <see cref="SsoChallenge"/> between sending the browser to the provider and its return, in a cookie the browser
/// can neither read nor change (Data Protection), for <see cref="Lifetime"/>, and gives it back ONCE — only when
/// the <c>state</c> the provider returned is this sign-in's.
/// <para>The cookie is <c>HttpOnly</c>, <c>Secure</c> and <c>SameSite=Lax</c>: the provider returns the browser with
/// a top-level GET from another site, which <c>Strict</c> would strip the cookie from. Its name carries the
/// application's name, like the session cookie, so two applications on one host never read each other's.</para>
/// </summary>
public sealed class SsoBrowserState
{
    /// <summary>How long a started sign-in may take at the provider.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly IDataProtector _protector;
    private readonly string _cookieName;
    private readonly Func<DateTimeOffset> _utcNow;

    /// <summary>Creates the state keeper for one application.</summary>
    /// <param name="protection">The host's Data Protection.</param>
    /// <param name="appName">The application's name, used in the cookie's name (letters and digits are kept).</param>
    /// <param name="utcNow">A clock, for tests.</param>
    public SsoBrowserState(IDataProtectionProvider protection, string appName, Func<DateTimeOffset>? utcNow = null)
    {
        ArgumentNullException.ThrowIfNull(protection);
        _protector = protection.CreateProtector("Asdamir.Web.Sso.BrowserState.v1");
        var slug = new string((appName ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        _cookieName = "asd_sso_" + (slug.Length == 0 ? "app" : slug);
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>The cookie's name.</summary>
    public string CookieName => _cookieName;

    /// <summary>Starts a sign-in: a new challenge, kept in the response's cookie (a second start replaces the first).</summary>
    public SsoChallenge Begin(HttpContext context, string? returnUrl = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var challenge = SsoChallenge.Create();
        var payload = JsonSerializer.Serialize(new Kept(challenge.State, challenge.Nonce, challenge.CodeVerifier,
            _utcNow().Add(Lifetime).ToUnixTimeSeconds(), LocalOnly(returnUrl)));
        context.Response.Cookies.Append(_cookieName, _protector.Protect(payload), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            MaxAge = Lifetime,
            IsEssential = true,
        });
        return challenge;
    }

    /// <summary>
    /// Ends a sign-in: the kept challenge when <paramref name="returnedState"/> is its state and it has not expired,
    /// otherwise null (no cookie, a cookie that was changed, another sign-in's state, too late). The cookie is removed
    /// in every case — a challenge is used once.
    /// </summary>
    public SsoReturn? End(HttpContext context, string? returnedState)
    {
        ArgumentNullException.ThrowIfNull(context);
        var raw = context.Request.Cookies[_cookieName];
        context.Response.Cookies.Delete(_cookieName, new CookieOptions { Path = "/", Secure = true, SameSite = SameSiteMode.Lax });
        if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(returnedState)) return null;

        Kept? kept;
        try { kept = JsonSerializer.Deserialize<Kept>(_protector.Unprotect(raw)); }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException) { return null; }
        if (kept is null || _utcNow().ToUnixTimeSeconds() > kept.ExpiresUnix) return null;
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(kept.State), Encoding.UTF8.GetBytes(returnedState))) return null;
        return new SsoReturn(new SsoChallenge(kept.State, kept.Nonce, kept.Verifier), kept.ReturnUrl);
    }

    // Only a path on this site may be returned to after sign-in: never another host (an open redirect). A browser
    // drops tabs and line breaks from an address and reads "\" as "/", so "/<tab>/other.site" and "/\other.site"
    // are both "//other.site" to it: neither character is accepted anywhere in the path.
    private static string? LocalOnly(string? url)
    {
        if (url is not { Length: > 0 } || url[0] != '/' || url.StartsWith("//", StringComparison.Ordinal)) return null;
        foreach (var c in url)
            if (c == '\\' || char.IsControl(c)) return null;
        return url;
    }

    private sealed record Kept(string State, string Nonce, string Verifier, long ExpiresUnix, string? ReturnUrl);
}

/// <summary>A sign-in that came back with its own state.</summary>
/// <param name="Challenge">The challenge kept at its start (send its verifier and nonce to complete it).</param>
/// <param name="ReturnUrl">The local page to open afterwards, when one was given at the start.</param>
public sealed record SsoReturn(SsoChallenge Challenge, string? ReturnUrl);
