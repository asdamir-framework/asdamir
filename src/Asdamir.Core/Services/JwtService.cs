// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Microsoft.IdentityModel.Tokens;
using System.Security.Cryptography;
using Asdamir.Core.Contracts;
using Asdamir.Core.Dtos;
using Asdamir.Core.Models;
using Microsoft.Extensions.Configuration;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Asdamir.Core.Services;

/// <summary>
/// Mints signed access and refresh tokens (<see cref="IJwtService"/> implementation). Access tokens are
/// JWTs carrying identity, tenant/company and permission claims, signed <c>ES256</c> (with a <c>kid</c>) when
/// <c>Jwt:SigningKeyPem</c> is configured and <c>HS256</c> with <c>Jwt:Key</c> otherwise; refresh tokens are
/// opaque 256-bit CSPRNG values (the caller stores only their hash and rotates on use). The signing key
/// (see <see cref="JwtKeyMaterial"/>), issuer/audience and lifetimes come from <c>Jwt:*</c> configuration.
/// </summary>
public class JwtService : IJwtService
{
    /// <summary>Default lifetimes if Jwt:AccessTokenLifetimeMinutes / Jwt:RefreshTokenLifetimeDays not set.</summary>
    private const int DefaultAccessTokenLifetimeMinutes = 15;
    private const int DefaultRefreshTokenLifetimeDays = 14;

    private readonly SigningCredentials _signingCredentials;
    private readonly string? _issuer;
    private readonly string? _audience;
    private readonly string? _consoleAudience;
    private readonly TimeSpan _accessLifetime;
    private readonly TimeSpan _refreshLifetime;

    /// <summary>
    /// Builds the service from <c>Jwt:*</c> configuration (<c>SigningKeyPem</c> or <c>Key</c>, optional
    /// <c>Issuer</c>/<c>Audience</c>, and optional <c>AccessTokenLifetimeMinutes</c>/<c>RefreshTokenLifetimeDays</c>).
    /// The signing key is held in memory only; never log it.
    /// </summary>
    /// <param name="configuration">Application configuration supplying the <c>Jwt:*</c> section.</param>
    /// <exception cref="InvalidOperationException">No signing key is configured, <c>Jwt:Key</c> is shorter than 32 bytes, or <c>Jwt:SigningKeyPem</c> is not an EC P-256 private key.</exception>
    public JwtService(IConfiguration configuration)
    {
        var keys = JwtKeyMaterial.FromConfiguration(configuration);
        if (!keys.CanSign)
            throw new InvalidOperationException(
                "JwtService needs a signing key: set Jwt:SigningKeyPem (ES256) or Jwt:Key (HS256). " +
                "Jwt:PublicKeyPem alone can only validate tokens.");
        _signingCredentials = keys.SigningCredentials;
        _issuer = configuration["Jwt:Issuer"];
        _audience = configuration["Jwt:Audience"];
        // Optional cryptographic audience boundary: when set, a control-plane ("console") token is stamped
        // with THIS audience instead of Jwt:Audience, so a validator scoped to the console audience rejects
        // managed-app ("app") tokens at the signature/audience layer — not merely by a claim check. Unset →
        // console tokens fall back to Jwt:Audience (legacy behavior; free-mode apps mint only app tokens).
        _consoleAudience = configuration["Jwt:ConsoleAudience"];

        var accessMinutes = configuration.GetValue<int?>("Jwt:AccessTokenLifetimeMinutes")
                            ?? DefaultAccessTokenLifetimeMinutes;
        var refreshDays = configuration.GetValue<int?>("Jwt:RefreshTokenLifetimeDays")
                          ?? DefaultRefreshTokenLifetimeDays;
        _accessLifetime = TimeSpan.FromMinutes(accessMinutes);
        _refreshLifetime = TimeSpan.FromDays(refreshDays);
    }

    /// <inheritdoc/>
    public TokenResponseDto IssueTokens(UserAuth user, IEnumerable<string> permissions, string? company = null,
        string? tokenUse = null, string? appCode = null, string? tenantId = null)
        => IssueTokens(user, permissions, _accessLifetime, _refreshLifetime, company, tokenUse, appCode, tenantId);

    /// <inheritdoc/>
    public TokenResponseDto IssueTokens(UserAuth user, IEnumerable<string> permissions,
        TimeSpan accessLifetime, TimeSpan refreshLifetime, string? company = null,
        string? tokenUse = null, string? appCode = null, string? tenantId = null)
        => Issue(user, permissions, accessLifetime, refreshLifetime, company, tokenUse, appCode, tenantId, sessionId: null);

    /// <summary>
    /// The claim that names the session an access token belongs to. Every token of one sign-in — the first
    /// and each renewed one — carries the same value, so a sign-out can end exactly that session's tokens.
    /// </summary>
    public const string SessionIdClaim = "sid";

    /// <inheritdoc/>
    public TokenResponseDto IssueSessionTokens(UserAuth user, IEnumerable<string> permissions, string sessionId,
        TimeSpan? accessLifetime = null, TimeSpan? refreshLifetime = null, string? company = null,
        string? tokenUse = null, string? appCode = null, string? tenantId = null)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            throw new ArgumentException("A session id is required.", nameof(sessionId));
        return Issue(user, permissions, accessLifetime ?? _accessLifetime, refreshLifetime ?? _refreshLifetime,
            company, tokenUse, appCode, tenantId, sessionId);
    }

    private TokenResponseDto Issue(UserAuth user, IEnumerable<string> permissions,
        TimeSpan accessLifetime, TimeSpan refreshLifetime, string? company,
        string? tokenUse, string? appCode, string? tenantId, string? sessionId)
    {
        var now = DateTime.UtcNow;
        var expiresAtUtc = now.Add(accessLifetime);
        var refreshExpiresAtUtc = now.Add(refreshLifetime);

        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString()),
            new("email", user.Email),
            new("name", user.Name)
        };
        // Multi-company: the selected company travels in the token so every subsequent request
        // resolves the right management database (consumed by ICompanyContext middleware).
        if (!string.IsNullOrWhiteSpace(company))
            claims.Add(new Claim("company", company));
        // Audience boundary: token_use marks whether this is a control-plane ("console") token or a
        // managed-app end-user ("app") token (app_code names the app). It is kept as defense-in-depth, but
        // the primary boundary is now the audience below: a console token carries the console audience, so a
        // console-scoped validator rejects app tokens cryptographically (not merely by this claim).
        if (!string.IsNullOrWhiteSpace(tokenUse))
            claims.Add(new Claim("token_use", tokenUse));
        if (!string.IsNullOrWhiteSpace(appCode))
            claims.Add(new Claim("app_code", appCode));
        // Tenant: the signed `tid` claim is the only source ClaimsTenantResolver trusts. It is stamped
        // explicitly or not at all — never defaulted here — so "no tenant" stays visible downstream.
        if (!string.IsNullOrWhiteSpace(tenantId))
            claims.Add(new Claim(Asdamir.Core.MultiTenancy.TenantIds.ClaimType, tenantId));

        // The session: what a sign-out names to end this token and its renewals, and no other session's.
        if (!string.IsNullOrWhiteSpace(sessionId))
            claims.Add(new Claim(SessionIdClaim, sessionId));

        claims.AddRange(permissions.Select(p => new Claim("perm", p)));

        // A console token gets the (distinct) console audience when configured; every other token keeps
        // Jwt:Audience — so app tokens are unchanged and already-deployed Gateways keep validating them.
        var audience = string.Equals(tokenUse, "console", StringComparison.Ordinal) && _consoleAudience is not null
            ? _consoleAudience
            : _audience;

        var jwtToken = new JwtSecurityToken(
            issuer: _issuer,
            audience: audience,
            claims: claims,
            notBefore: now,
            expires: expiresAtUtc,
            signingCredentials: _signingCredentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(jwtToken);

        // Refresh token: 32 cryptographically strong random bytes, base64url-encoded.
        // The caller is expected to store the SHA-256 hash in the database (not the raw value)
        // and rotate the token on every use (reuse detection).
        var refreshTokenBytes = RandomNumberGenerator.GetBytes(32);
        var refreshToken = Convert.ToBase64String(refreshTokenBytes)
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

        return new TokenResponseDto(accessToken, refreshToken, expiresAtUtc, refreshExpiresAtUtc);
    }
}
