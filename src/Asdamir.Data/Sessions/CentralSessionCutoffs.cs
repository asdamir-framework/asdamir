// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Collections.Frozen;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Asdamir.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Asdamir.Data.Sessions;

/// <summary>
/// Answers "was this user's session ended by an operator after this token was issued?" for a managed app.
/// </summary>
/// <remarks>
/// A user token is self-contained: the app's Gateway checks its signature and its lifetime and has no other
/// way to learn that the control plane ended the session. Without this, a user an operator signed out keeps
/// working in the app until the access token runs out.
/// </remarks>
public interface ISessionCutoffs
{
    /// <summary>
    /// True when the control plane ended every session, or this user's sessions, at a moment later than
    /// <paramref name="tokenIssuedAtUtc"/>. A token issued after that moment (a new sign-in) is not ended.
    /// </summary>
    /// <param name="userId">The token's subject. A subject that is not a user number is never ended.</param>
    /// <param name="tokenIssuedAtUtc">When the token became valid (its <c>nbf</c>).</param>
    bool IsEnded(string? userId, DateTime tokenIssuedAtUtc);

    /// <summary>
    /// Whether the SESSION a token belongs to was ended by a sign-out — the token's <c>sid</c> claim. Unlike
    /// <see cref="IsEnded"/> this ends one session of a user and leaves the user's other sessions alone.
    /// </summary>
    /// <param name="sessionId">The token's <c>sid</c> claim; null or empty for a token without one.</param>
    /// <returns><c>true</c> when the control plane lists the session as ended. The default body answers
    /// <c>false</c> (an implementation written before sessions had ids knows of none).</returns>
    bool IsSessionEnded(string? sessionId) => false;
}

/// <summary>One user's cutoff: sessions that began before <see cref="BeforeUtc"/> are over.</summary>
/// <param name="UserId">The user.</param>
/// <param name="BeforeUtc">The moment the operator ended the user's sessions.</param>
public sealed record CentralSessionCutoff(int UserId, DateTime BeforeUtc);

/// <summary>What the control plane answers: the recent cutoffs that concern this app.</summary>
/// <param name="EveryoneBeforeUtc">Set when every session was ended; sessions that began before it are over.</param>
/// <param name="Users">Users of this app whose sessions were ended recently.</param>
public sealed record CentralSessionCutoffsResponse(DateTime? EveryoneBeforeUtc, IReadOnlyList<CentralSessionCutoff>? Users)
{
    /// <summary>
    /// The sessions of this app that were ended by a sign-out and may still have a valid access token — the
    /// value of those tokens' <c>sid</c> claim. Absent in the answer of a control plane from before sessions
    /// had ids.
    /// </summary>
    public IReadOnlyList<string>? EndedSessions { get; init; }
}

/// <summary>
/// The short-lived service token a managed app presents when it asks for session cutoffs. It says "this is app
/// <c>app_code</c>, asking which sessions were ended" and nothing else: <c>token_use</c> =
/// <see cref="TokenUse"/>, so no user endpoint and no ingest endpoint accepts it.
/// </summary>
public static class AppSessionServiceToken
{
    /// <summary>The <c>token_use</c> value that marks a session-cutoff token.</summary>
    public const string TokenUse = "app-sessions";

    /// <summary>Mints a token for one app.</summary>
    /// <param name="credentials">The app's service key.</param>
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
            throw new ArgumentException("An app code is required to mint an app-sessions token.", nameof(appCode));

        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            issuer: string.IsNullOrWhiteSpace(issuer) ? null : issuer,
            audience: string.IsNullOrWhiteSpace(audience) ? null : audience,
            claims:
            [
                new Claim("token_use", TokenUse),
                new Claim("app_code", appCode),
                new Claim("sub", $"app-sessions:{appCode}"),
            ],
            notBefore: now,
            expires: now.Add(lifetime),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

/// <summary>Settings of <see cref="CentralSessionCutoffs"/>.</summary>
public sealed class CentralSessionCutoffOptions
{
    /// <summary>The control plane's path, relative to the named client's base address.</summary>
    public string Path { get; set; } = "api/admin/auth/app-session-cutoffs";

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

    /// <summary>
    /// How often the control plane is asked. This is the longest an ended session keeps working in the app.
    /// Default 30 seconds; values under one second are raised to one second.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Keeps the recent session cutoffs of the control plane in memory, asking for them on a timer (one request
/// per interval for the whole app, whatever the number of users).
/// </summary>
/// <remarks>
/// <para>When the control plane cannot be reached the last answer stays in force and the failure is logged
/// once; it is logged again when the control plane answers. Nothing is ended on a guess: an app whose control
/// plane is down cannot sign anyone in or renew a token either, so sessions end on their own within the access
/// token's lifetime.</para>
/// <para>Each answer replaces the previous one. The control plane sends only cutoffs recent enough to matter
/// (a token older than an omitted cutoff has expired by then).</para>
/// </remarks>
public sealed class CentralSessionCutoffs : BackgroundService, ISessionCutoffs
{
    /// <summary>The name of the HTTP client the host registers with the control plane's API as base address.</summary>
    public const string HttpClientName = "central-sessions";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private sealed record State(DateTime? Everyone, FrozenDictionary<int, DateTime> Users, FrozenSet<string> Sessions);
    private static readonly State Empty = new(null, FrozenDictionary<int, DateTime>.Empty, FrozenSet<string>.Empty);

    private readonly CentralSessionCutoffOptions _options;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<CentralSessionCutoffs> _logger;
    private readonly Lazy<SigningCredentials> _credentials;
    private volatile State _state = Empty;
    private bool _failing;

    /// <summary>Creates the service.</summary>
    /// <param name="options">The settings.</param>
    /// <param name="http">Supplies the client named <see cref="HttpClientName"/>.</param>
    /// <param name="logger">The logger.</param>
    public CentralSessionCutoffs(IOptions<CentralSessionCutoffOptions> options, IHttpClientFactory http,
        ILogger<CentralSessionCutoffs> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _http = http;
        _logger = logger;
        _credentials = new(() => AppServiceKey.CredentialsFor(_options.ServiceKeyPem, _options.SigningKey ?? string.Empty));
    }

    /// <inheritdoc />
    public bool IsEnded(string? userId, DateTime tokenIssuedAtUtc)
    {
        var state = _state;
        var issued = tokenIssuedAtUtc.Kind == DateTimeKind.Local ? tokenIssuedAtUtc.ToUniversalTime() : tokenIssuedAtUtc;
        if (state.Everyone is { } everyone && issued < everyone) return true;
        return int.TryParse(userId, out var id) && state.Users.TryGetValue(id, out var cutoff) && issued < cutoff;
    }

    /// <inheritdoc/>
    public bool IsSessionEnded(string? sessionId)
        => !string.IsNullOrEmpty(sessionId) && _state.Sessions.Contains(sessionId);

    /// <summary>Asks the control plane now. True when it answered and the answer is in force.</summary>
    /// <param name="ct">Cancels the request.</param>
    public async Task<bool> RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var token = AppSessionServiceToken.Mint(_credentials.Value, _options.Issuer, _options.Audience,
                _options.AppCode, TimeSpan.FromMinutes(2));
            using var request = new HttpRequestMessage(HttpMethod.Get, _options.Path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.CreateClient(HttpClientName).SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Failing($"HTTP {(int)response.StatusCode}");
                return false;
            }

            var answer = await response.Content.ReadFromJsonAsync<CentralSessionCutoffsResponse>(Web, ct).ConfigureAwait(false);
            if (answer is null)
            {
                Failing("an empty answer");
                return false;
            }

            var users = new Dictionary<int, DateTime>();
            foreach (var u in answer.Users ?? [])
                users[u.UserId] = AsUtc(u.BeforeUtc);
            _state = new State(answer.EveryoneBeforeUtc is { } e ? AsUtc(e) : null, users.ToFrozenDictionary(),
                (answer.EndedSessions ?? []).ToFrozenSet(StringComparer.OrdinalIgnoreCase));

            if (_failing) _logger.LogInformation("Session cutoffs are being received from the control plane again.");
            _failing = false;
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       or InvalidOperationException or ArgumentException or SecurityTokenException)
        {
            Failing(ex.Message);
            return false;
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = _options.PollInterval < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : _options.PollInterval;
        while (!stoppingToken.IsCancellationRequested)
        {
            await RefreshAsync(stoppingToken).ConfigureAwait(false);
            try { await Task.Delay(interval, stoppingToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private void Failing(string reason)
    {
        if (_failing) return;
        _failing = true;
        _logger.LogWarning(
            "Session cutoffs cannot be read from the control plane ({Reason}). A session an operator ends there keeps working here until its access token runs out; this is logged once and again when it recovers.",
            reason);
    }
}

/// <summary>Registration of <see cref="CentralSessionCutoffs"/>.</summary>
public static class CentralSessionCutoffServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ISessionCutoffs"/> and the background reader behind it. The host must also register
    /// the HTTP client named <see cref="CentralSessionCutoffs.HttpClientName"/> with the control plane's API as
    /// its base address, and call <see cref="ISessionCutoffs.IsEnded"/> where it validates a user token.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets at least <see cref="CentralSessionCutoffOptions.AppCode"/> and a key.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddCentralSessionCutoffs(this IServiceCollection services,
        Action<CentralSessionCutoffOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.Configure(configure);
        services.AddHttpClient();
        services.AddSingleton<CentralSessionCutoffs>();
        services.AddSingleton<ISessionCutoffs>(sp => sp.GetRequiredService<CentralSessionCutoffs>());
        services.AddHostedService(sp => sp.GetRequiredService<CentralSessionCutoffs>());
        return services;
    }
}
