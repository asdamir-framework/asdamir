// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace Asdamir.Data.Audit;

/// <summary>
/// One audit entry of a managed app on its way to the control plane's central audit trail. This is the wire
/// shape of <c>POST api/admin/audit/ingest</c>: the app serializes it, the control plane binds it.
/// <para>It carries no app id. The control plane takes the app from the service token that authenticates the
/// request, so an entry can only ever land under the app that sent it.</para>
/// </summary>
/// <param name="EventId">An id the app assigns once per entry. A retried delivery of the same entry is stored once.</param>
/// <param name="OccurredAtUtc">When the action happened in the app (UTC).</param>
/// <param name="Action">What was done, e.g. <c>orders.post</c>. Required.</param>
/// <param name="UserId">The acting user's id, when the subject is numeric.</param>
/// <param name="UserName">The acting user's name or e-mail.</param>
/// <param name="TargetType">What was acted on.</param>
/// <param name="TargetId">Its id.</param>
/// <param name="Result"><c>success</c> or <c>failure</c>.</param>
/// <param name="IpAddress">The caller's address.</param>
/// <param name="UserAgent">The caller's user agent.</param>
/// <param name="PayloadJson">Optional detail as JSON.</param>
/// <param name="ErrorMessage">Why it failed, for a failure.</param>
/// <param name="CorrelationId">The request's trace id.</param>
public sealed record CentralAuditEntry(
    Guid EventId,
    DateTime OccurredAtUtc,
    string Action,
    int? UserId = null,
    string? UserName = null,
    string? TargetType = null,
    string? TargetId = null,
    string Result = "success",
    string? IpAddress = null,
    string? UserAgent = null,
    string? PayloadJson = null,
    string? ErrorMessage = null,
    string? CorrelationId = null);

/// <summary>The body of <c>POST api/admin/audit/ingest</c>.</summary>
/// <param name="Entries">The entries of one delivery.</param>
public sealed record CentralAuditIngestRequest(IReadOnlyList<CentralAuditEntry> Entries);

/// <summary>The control plane's answer to one delivery. The three numbers add up to the entries sent.</summary>
/// <param name="Written">Entries stored by this delivery.</param>
/// <param name="Duplicates">Entries this app had already delivered (a retry); not stored again.</param>
/// <param name="Rejected">Entries refused as malformed (no action, no event id). They are not stored and
/// resending them will not help.</param>
public sealed record CentralAuditIngestResponse(int Written, int Duplicates, int Rejected);

/// <summary>Accepts an audit entry for delivery to the central audit trail.</summary>
public interface ICentralAuditWriter
{
    /// <summary>
    /// Hands an entry over for delivery and returns at once; it never waits for the network and never throws.
    /// An entry that cannot be taken or delivered is written to the application log in full.
    /// </summary>
    /// <param name="entry">The entry.</param>
    void Write(CentralAuditEntry entry);
}

/// <summary>
/// The short-lived service token a managed app presents when it delivers audit entries. It says "this is app
/// <c>app_code</c>, delivering its audit trail" and nothing else: <c>token_use</c> = <see cref="TokenUse"/>, so
/// no user endpoint and no other ingest endpoint accepts it.
/// </summary>
public static class AppAuditServiceToken
{
    /// <summary>The <c>token_use</c> value that marks an audit-delivery token.</summary>
    public const string TokenUse = "app-audit";

    /// <summary>Mints a token for one app.</summary>
    /// <param name="credentials">The app's service key (or, before an app has one, the shared key).</param>
    /// <param name="issuer">The issuer the control plane expects, if it validates one.</param>
    /// <param name="audience">The audience the control plane expects, if it validates one.</param>
    /// <param name="appCode">The app's registered code.</param>
    /// <param name="lifetime">How long the token is valid.</param>
    /// <returns>The serialized token.</returns>
    public static string Mint(SigningCredentials credentials, string? issuer, string? audience, string appCode,
        TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (string.IsNullOrWhiteSpace(appCode))
            throw new ArgumentException("An app code is required to mint an app-audit token.", nameof(appCode));

        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            issuer: string.IsNullOrWhiteSpace(issuer) ? null : issuer,
            audience: string.IsNullOrWhiteSpace(audience) ? null : audience,
            claims:
            [
                new Claim("token_use", TokenUse),
                new Claim("app_code", appCode),
                new Claim("sub", $"app-audit:{appCode}"),
            ],
            notBefore: now,
            expires: now.Add(lifetime),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

/// <summary>Settings of <see cref="CentralAuditForwarder"/>.</summary>
public sealed class CentralAuditOptions
{
    /// <summary>The control plane's ingest path, relative to the named client's base address.</summary>
    public string IngestPath { get; set; } = "api/admin/audit/ingest";

    /// <summary>The app's registered code. Required.</summary>
    public string AppCode { get; set; } = string.Empty;

    /// <summary>The app's service private key (PEM). Preferred.</summary>
    public string? ServiceKeyPem { get; set; }

    /// <summary>The shared key, for a deployment that has not given the app a service key yet.</summary>
    public string? SigningKey { get; set; }

    /// <summary>Token issuer, if the control plane validates one.</summary>
    public string? Issuer { get; set; }

    /// <summary>Token audience, if the control plane validates one.</summary>
    public string? Audience { get; set; }

    /// <summary>Most entries in one delivery. The control plane refuses more than 200.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>
    /// Entries held in memory while the control plane cannot be reached. Beyond this, a new entry is written to
    /// the application log instead of being queued. With a <see cref="SpoolDirectory"/> the memory queue is only
    /// the fallback for an entry the disk refused.
    /// </summary>
    public int QueueCapacity { get; set; } = 5000;

    /// <summary>
    /// A directory in which entries are kept on disk until the control plane has accepted them. With it, entries
    /// survive the process being killed or restarted during an outage; without it (the default, for
    /// compatibility) they are held in memory only. The directory is created readable by its owner only — the
    /// files hold what the audit trail holds (user names, addresses, targets). Give each app its own directory.
    /// </summary>
    public string? SpoolDirectory { get; set; }

    /// <summary>
    /// Most bytes the spool may hold. Beyond it, a new entry is written to the application log instead.
    /// Default 64 MB — in the order of a hundred thousand entries.
    /// </summary>
    public long SpoolMaxBytes { get; set; } = 64L * 1024 * 1024;

    /// <summary>Wait before the first retry of a failed delivery; it doubles up to <see cref="MaxRetryDelay"/>.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Longest wait between retries.</summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>How long a stopping host keeps trying to deliver what is still queued.</summary>
    public TimeSpan ShutdownFlush { get; set; } = TimeSpan.FromSeconds(5);
}
