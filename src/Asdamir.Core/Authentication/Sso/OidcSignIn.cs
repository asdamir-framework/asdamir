// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Asdamir.Core.Authentication.Sso;

/// <summary>
/// Single sign-on against an OpenID Connect provider — Microsoft Entra ID (Azure AD), ADFS for an on-premises
/// Active Directory, Keycloak, Okta — with the authorization code flow and PKCE. Two calls, on two tiers:
/// <list type="number">
/// <item><see cref="AuthorizeUrlAsync(SsoSettings, SsoChallenge, CancellationToken)"/> — where the browser is sent; it needs only non-secret settings, so the
/// browser-facing tier can build it.</item>
/// <item><see cref="CompleteAsync"/> — the code the provider sent back is exchanged for tokens and the id_token is
/// validated (signature from the provider's published keys, issuer, audience = the client id, lifetime, nonce).
/// It runs where the client secret is kept — never in the browser-facing tier of a layered app.</item>
/// </list>
/// What the caller keeps between the two is a <see cref="SsoChallenge"/> (state, nonce, PKCE verifier), held where
/// the browser cannot change it (a protected cookie), and the caller compares the returned <c>state</c> with it
/// before calling <see cref="CompleteAsync"/>. This class decides nothing about users: it answers WHO the provider
/// says signed in (<see cref="SsoIdentity"/>); matching that to an account is the application's.
/// <para>One instance per process: the provider's discovery document and keys are cached per authority for
/// <see cref="MetadataLifetime"/>, and read again AT ONCE — awaited, before the token is judged — when a token names
/// a key we do not have (the provider rotated its keys), at most every <see cref="MinimumForcedRead"/>. IdentityModel's
/// <c>ConfigurationManager.RequestRefresh</c> was not used for that: it refreshes in the background, so the sign-in
/// that met the new key still failed.</para>
/// </summary>
public sealed class OidcSignIn
{
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<(string Authority, bool Https), Metadata> _metadata = new();
    private readonly Func<DateTime> _utcNow;

    private sealed class Metadata
    {
        public readonly SemaphoreSlim Gate = new(1, 1);
        public OpenIdConnectConfiguration? Config;
        public DateTime ReadUtc;
    }

    /// <summary>How long a provider's discovery document and keys are used before they are read again.</summary>
    public static readonly TimeSpan MetadataLifetime = TimeSpan.FromHours(12);

    /// <summary>The least time between two reads forced by a token naming an unknown key (a stream of forged
    /// tokens must not make us call the provider for each).</summary>
    public static readonly TimeSpan MinimumForcedRead = TimeSpan.FromSeconds(30);
    private readonly JsonWebTokenHandler _tokens = new() { MapInboundClaims = false };

    /// <summary>How far the provider's clock may differ from ours when the id_token's lifetime is checked.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(2);

    /// <summary>Creates the client over <paramref name="http"/> (used for discovery, keys and the token request).</summary>
    public OidcSignIn(HttpClient http) : this(http, null) { }

    /// <summary>Creates the client with a clock (for tests).</summary>
    public OidcSignIn(HttpClient http, Func<DateTime>? utcNow)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <summary>
    /// The provider's authorization address for this sign-in: <c>response_type=code</c>, the client id, the redirect
    /// address, the scopes, the state, the nonce and the PKCE challenge (S256).
    /// </summary>
    /// <exception cref="SsoException"><c>sso.provider_unreachable</c> when the discovery document cannot be read.</exception>
    public Task<Uri> AuthorizeUrlAsync(SsoSettings settings, SsoChallenge challenge, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        return AuthorizeUrlAsync(settings, new SsoAuthorizeRequest(challenge.State, challenge.Nonce, challenge.CodeChallenge), ct);
    }

    /// <summary>
    /// The same address from the three values the browser-facing tier sends — state, nonce and the PKCE CHALLENGE.
    /// The tier that holds the provider's settings builds it without ever seeing the verifier.
    /// </summary>
    public async Task<Uri> AuthorizeUrlAsync(SsoSettings settings, SsoAuthorizeRequest challenge, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(challenge);
        if (string.IsNullOrWhiteSpace(challenge.State) || string.IsNullOrWhiteSpace(challenge.Nonce) || string.IsNullOrWhiteSpace(challenge.CodeChallenge))
            throw new SsoException("sso.request_invalid", "A sign-in needs a state, a nonce and a PKCE challenge.");
        var config = await MetadataAsync(settings, refresh: false, ct);
        var query = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = settings.ClientId,
            ["redirect_uri"] = settings.RedirectUri,
            ["scope"] = settings.Scopes,
            ["state"] = challenge.State,
            ["nonce"] = challenge.Nonce,
            ["code_challenge"] = challenge.CodeChallenge,
            ["code_challenge_method"] = "S256",
        };
        var separator = config.AuthorizationEndpoint.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return new Uri(config.AuthorizationEndpoint + separator + string.Join("&",
            query.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value))));
    }

    /// <summary>
    /// Exchanges the authorization <paramref name="code"/> for tokens and validates the id_token. The caller has
    /// already checked that the returned state equals <see cref="SsoChallenge.State"/>.
    /// </summary>
    /// <exception cref="SsoException">With a stable <see cref="SsoException.Code"/>: <c>sso.provider_unreachable</c>,
    /// <c>sso.token_exchange_failed</c> (the provider refused the code; its error code, never its description, is in
    /// the message), <c>sso.id_token_invalid</c> (signature, issuer, audience or lifetime), <c>sso.nonce_mismatch</c>.</exception>
    public async Task<SsoIdentity> CompleteAsync(SsoSettings settings, string code, SsoChallenge challenge, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(challenge);
        if (string.IsNullOrWhiteSpace(code)) throw new SsoException("sso.token_exchange_failed", "The provider sent no authorization code.");

        var config = await MetadataAsync(settings, refresh: false, ct);
        var idToken = await ExchangeAsync(settings, config, code, challenge, ct);

        var result = await ValidateAsync(settings, config, idToken);
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            // The provider rotated its keys since we last read them: read once more, now, and try again.
            config = await MetadataAsync(settings, refresh: true, ct);
            result = await ValidateAsync(settings, config, idToken);
        }
        if (!result.IsValid)
            throw new SsoException("sso.id_token_invalid", "The provider's id_token was refused: " + result.Exception?.GetType().Name);

        var claims = result.ClaimsIdentity;
        var nonce = claims.FindFirst("nonce")?.Value;
        if (nonce is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(nonce), Encoding.UTF8.GetBytes(challenge.Nonce)))
            throw new SsoException("sso.nonce_mismatch", "The id_token does not carry the nonce this sign-in sent.");

        var subject = claims.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(subject)) throw new SsoException("sso.id_token_invalid", "The id_token names no subject.");
        var issuer = ((JsonWebToken)result.SecurityToken).Issuer;
        // An address the provider itself says it has NOT verified names nobody: whoever typed it into their
        // profile would be linked to the account of the person who owns it. A provider that does not send the
        // claim (Entra ID, ADFS) makes no such statement and is read as before.
        var unverified = string.Equals(claims.FindFirst("email_verified")?.Value, "false", StringComparison.OrdinalIgnoreCase);
        var userName = unverified && string.Equals(settings.UserClaim, "email", StringComparison.OrdinalIgnoreCase)
            ? null : claims.FindFirst(settings.UserClaim)?.Value;
        return new SsoIdentity(issuer, subject,
            UserName: userName,
            Email: unverified ? null : claims.FindFirst("email")?.Value,
            Name: claims.FindFirst("name")?.Value);
    }

    private async Task<string> ExchangeAsync(SsoSettings settings, OpenIdConnectConfiguration config, string code, SsoChallenge challenge, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = settings.RedirectUri,
            ["client_id"] = settings.ClientId,
            ["code_verifier"] = challenge.CodeVerifier,
        };
        if (!string.IsNullOrEmpty(settings.ClientSecret)) form["client_secret"] = settings.ClientSecret;

        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(config.TokenEndpoint, new FormUrlEncodedContent(form), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new SsoException("sso.provider_unreachable", "The provider's token endpoint could not be reached.", ex);
        }
        using (response)
        {
            JsonElement body;
            try { body = await response.Content.ReadFromJsonAsync<JsonElement>(ct); }
            catch (JsonException) { body = default; }
            if (!response.IsSuccessStatusCode)
            {
                var error = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("error", out var e) ? e.GetString() : null;
                throw new SsoException("sso.token_exchange_failed",
                    $"The provider refused the code ({(int)response.StatusCode}{(error is null ? "" : ", " + error)}).");
            }
            if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("id_token", out var id) || id.GetString() is not { Length: > 0 } token)
                throw new SsoException("sso.token_exchange_failed", "The provider's answer holds no id_token (is 'openid' in the scopes?).");
            return token;
        }
    }

    private Task<TokenValidationResult> ValidateAsync(SsoSettings settings, OpenIdConnectConfiguration config, string idToken)
        => _tokens.ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuer = config.Issuer,
            ValidAudience = settings.ClientId,
            IssuerSigningKeys = config.SigningKeys,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = ClockSkew,
        });

    private async Task<OpenIdConnectConfiguration> MetadataAsync(SsoSettings settings, bool refresh, CancellationToken ct)
    {
        var authority = settings.Authority.TrimEnd('/');
        if (!Uri.TryCreate(authority, UriKind.Absolute, out var uri) || (settings.RequireHttps && uri.Scheme != Uri.UriSchemeHttps))
            throw new SsoException("sso.not_configured",
                "Authentication:Sso:Authority must be an absolute https address: keys read over plain http can be replaced in transit.");
        var cache = _metadata.GetOrAdd((authority, settings.RequireHttps), _ => new Metadata());
        await cache.Gate.WaitAsync(ct);
        try
        {
            var age = _utcNow() - cache.ReadUtc;
            if (cache.Config is { } known && (refresh ? age < MinimumForcedRead : age < MetadataLifetime)) return known;
            try
            {
                var read = await OpenIdConnectConfigurationRetriever.GetAsync(authority + "/.well-known/openid-configuration",
                    new HttpDocumentRetriever(_http) { RequireHttps = settings.RequireHttps }, ct);
                // The document names the addresses the browser and the client secret are sent to. An https authority
                // whose document names an http one would put both on the wire in the clear.
                if (settings.RequireHttps && !(IsHttps(read.AuthorizationEndpoint) && IsHttps(read.TokenEndpoint)))
                    throw new SsoException("sso.not_configured",
                        "The provider's discovery document names an authorization or token endpoint that is not https.");
                cache.Config = read;
                cache.ReadUtc = _utcNow();
                return cache.Config;
            }
            catch (Exception ex) when (ex is not SsoException && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
            {
                // A provider that cannot be read now keeps its last known keys rather than stopping every sign-in.
                if (cache.Config is { } stale) return stale;
                throw new SsoException("sso.provider_unreachable", "The provider's discovery document could not be read.", ex);
            }
        }
        finally { cache.Gate.Release(); }
    }

    private static bool IsHttps(string? address)
        => Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}

/// <summary>What one sign-in keeps between sending the browser to the provider and its return: never shown to the
/// browser in a form it can change (keep it in a protected cookie).</summary>
/// <param name="State">Compared with the <c>state</c> the provider sends back — the return belongs to this sign-in.</param>
/// <param name="Nonce">Must come back inside the id_token — the token was issued for this sign-in.</param>
/// <param name="CodeVerifier">The PKCE secret; only its SHA-256 (<see cref="CodeChallenge"/>) is sent first.</param>
public sealed record SsoChallenge(string State, string Nonce, string CodeVerifier)
{
    /// <summary>A new challenge: three independent 256-bit random values.</summary>
    public static SsoChallenge Create() => new(Random32(), Random32(), Random32());

    /// <summary>The PKCE challenge sent with the authorization request: base64url(SHA-256(verifier)), RFC 7636 S256.</summary>
    public string CodeChallenge => Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(CodeVerifier)));

    private static string Random32() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
}

/// <summary>What the authorization address carries from a <see cref="SsoChallenge"/>: everything but the verifier.</summary>
/// <param name="State">The sign-in's state.</param>
/// <param name="Nonce">The sign-in's nonce.</param>
/// <param name="CodeChallenge">base64url(SHA-256(verifier)).</param>
public sealed record SsoAuthorizeRequest(string State, string Nonce, string CodeChallenge);

/// <summary>Who the provider says signed in.</summary>
/// <param name="Issuer">The provider (the id_token's <c>iss</c>).</param>
/// <param name="Subject">The provider's stable id of the person (<c>sub</c>). Link an account by
/// (<paramref name="Issuer"/>, <paramref name="Subject"/>) — a user name or an e-mail can change hands.</param>
/// <param name="UserName">The claim named by <see cref="SsoSettings.UserClaim"/>, when present.</param>
/// <param name="Email">The <c>email</c> claim, when present — null when the provider says <c>email_verified: false</c>.</param>
/// <param name="Name">The <c>name</c> claim, when present.</param>
public sealed record SsoIdentity(string Issuer, string Subject, string? UserName, string? Email, string? Name);

/// <summary>A single sign-on that did not complete, with a stable error key (<see cref="Code"/>) the caller turns
/// into a localized message. The message is English and names no secret.</summary>
public sealed class SsoException : Exception
{
    /// <summary>Creates the exception.</summary>
    public SsoException(string code, string message, Exception? inner = null) : base(message, inner) => Code = code;

    /// <summary>The stable key: <c>sso.not_configured</c>, <c>sso.provider_unreachable</c>, <c>sso.token_exchange_failed</c>,
    /// <c>sso.id_token_invalid</c>, <c>sso.nonce_mismatch</c>, <c>sso.request_invalid</c>, or one the application adds.</summary>
    public string Code { get; }
}
