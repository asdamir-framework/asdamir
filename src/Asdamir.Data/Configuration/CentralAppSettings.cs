// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Asdamir.Core.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Asdamir.Data.Configuration;

/// <summary>One setting of a managed app, as the control plane answers it.</summary>
/// <param name="Key">The configuration key (<c>RateLimiting:Auth:PermitLimit</c>).</param>
/// <param name="Value">Its value.</param>
public sealed record CentralAppSetting(string Key, string? Value);

/// <summary>What the control plane answers: the asking app's own settings that are not secrets.</summary>
/// <param name="Settings">The rows.</param>
public sealed record CentralAppSettingsResponse(IReadOnlyList<CentralAppSetting>? Settings);

/// <summary>
/// The short-lived service token a managed app presents when it asks for its settings. It says "this is app
/// <c>app_code</c>, asking for its settings" and nothing else: <c>token_use</c> = <see cref="TokenUse"/>, so
/// no user endpoint and no ingest endpoint accepts it.
/// </summary>
public static class AppSettingsServiceToken
{
    /// <summary>The <c>token_use</c> value that marks a settings token.</summary>
    public const string TokenUse = "app-settings";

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
            throw new ArgumentException("An app code is required to mint an app-settings token.", nameof(appCode));

        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            issuer: string.IsNullOrWhiteSpace(issuer) ? null : issuer,
            audience: string.IsNullOrWhiteSpace(audience) ? null : audience,
            claims:
            [
                new Claim("token_use", TokenUse),
                new Claim("app_code", appCode),
                new Claim("sub", $"app-settings:{appCode}"),
            ],
            notBefore: now,
            expires: now.Add(lifetime),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

/// <summary>Settings of <see cref="CentralAppSettings"/>.</summary>
public sealed class CentralAppSettingsOptions
{
    /// <summary>The control plane's path, relative to the named client's base address.</summary>
    public string Path { get; set; } = "api/admin/auth/app-settings";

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
    /// The keys this app accepts from the control plane, as prefixes (<c>RateLimiting:</c>) or whole keys.
    /// Nothing is accepted by default: a row applies only when the app's own code listed where it may land.
    /// Whatever is listed, a key that decides whom the app trusts (see
    /// <see cref="DatabaseConfigurationOptions.ProtectedKeys"/>) is never accepted.
    /// </summary>
    public IList<string> AllowedPrefixes { get; } = new List<string>();

    /// <summary>How often the settings are read again once they have been received. Default five minutes.</summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How often the control plane is asked again while it has not answered yet. Default 30 seconds.</summary>
    public TimeSpan RetryInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long the app waits for the first answer before it starts serving. When the time runs out, or the
    /// control plane refuses or cannot be reached, the app starts on its local values and keeps asking.
    /// Default five seconds; zero does not wait.
    /// </summary>
    public TimeSpan StartupWait { get; set; } = TimeSpan.FromSeconds(5);
}

/// <summary>The configuration source <see cref="CentralAppSettings"/> writes into. Holds nothing until then.</summary>
public sealed class CentralAppSettingsConfigurationSource : IConfigurationSource
{
    /// <inheritdoc />
    public IConfigurationProvider Build(IConfigurationBuilder builder) => new CentralAppSettingsConfigurationProvider();
}

/// <summary>
/// The app's settings as last received from the control plane. It does no I/O of its own:
/// <see cref="CentralAppSettings"/> replaces its content, and readers of <see cref="IConfiguration"/> and
/// <c>IOptionsMonitor</c> see the change.
/// </summary>
public sealed class CentralAppSettingsConfigurationProvider : ConfigurationProvider
{
    /// <summary>Replaces every value with <paramref name="values"/> and signals the change.</summary>
    /// <param name="values">The accepted settings.</param>
    /// <returns>True when anything changed.</returns>
    public bool Replace(IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (Data.Count == values.Count && values.All(v => Data.TryGetValue(v.Key, out var old) && old == v.Value))
            return false;

        Data = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase);
        OnReload();
        return true;
    }
}

/// <summary>
/// Brings a managed app's own settings from the control plane into the app's configuration: once before the
/// app starts serving, then on a timer.
/// </summary>
/// <remarks>
/// <para>A managed app keeps no settings table: its rows live in the control plane's database under its
/// <c>AppId</c>. What the control plane does for the app (token lifetimes, sign-in rules) it reads there.
/// What the app's OWN process must apply — a request limit, a connection timeout — has to reach the app,
/// and this is how.</para>
/// <para><b>When the control plane cannot be reached</b> the app starts on its local values
/// (<c>appsettings.json</c>, environment) and asks again every <see cref="CentralAppSettingsOptions.RetryInterval"/>;
/// once an answer was received it stays in force through later failures. The failure is logged once, and
/// again when it recovers. The app never refuses to start for this.</para>
/// <para><b>What is accepted</b> is decided by the app: only keys under
/// <see cref="CentralAppSettingsOptions.AllowedPrefixes"/>, and never a key that decides whom the app trusts.
/// A row that is refused is logged by key, once.</para>
/// </remarks>
public sealed class CentralAppSettings : BackgroundService
{
    /// <summary>The name of the HTTP client the host registers with the control plane's API as base address.</summary>
    public const string HttpClientName = "central-settings";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly DatabaseConfigurationOptions Protected = new();

    private readonly CentralAppSettingsOptions _options;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<CentralAppSettings> _logger;
    private readonly CentralAppSettingsConfigurationProvider _provider;
    private readonly Lazy<SigningCredentials> _credentials;
    private readonly HashSet<string> _refusedLogged = new(StringComparer.OrdinalIgnoreCase);
    private bool _failing;

    /// <summary>True once the control plane has answered at least once.</summary>
    public bool Received { get; private set; }

    /// <summary>Creates the service.</summary>
    /// <param name="options">The settings.</param>
    /// <param name="http">Supplies the client named <see cref="HttpClientName"/>.</param>
    /// <param name="configuration">The app's configuration; must contain the source added by
    /// <see cref="CentralAppSettingsExtensions.AddCentralAppSettings(IConfigurationBuilder)"/>.</param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="InvalidOperationException">The configuration source was not added.</exception>
    public CentralAppSettings(IOptions<CentralAppSettingsOptions> options, IHttpClientFactory http,
        IConfiguration configuration, ILogger<CentralAppSettings> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _http = http;
        _logger = logger;
        _provider = (configuration as IConfigurationRoot)?.Providers.OfType<CentralAppSettingsConfigurationProvider>().LastOrDefault()
            ?? throw new InvalidOperationException(
                "services.AddCentralAppSettings(...) needs its configuration source: call builder.Configuration.AddCentralAppSettings() first. Without it the settings would be fetched and applied nowhere.");
        _credentials = new(() => AppServiceKey.CredentialsFor(_options.ServiceKeyPem, _options.SigningKey ?? string.Empty));
    }

    /// <summary>Asks once and waits up to <see cref="CentralAppSettingsOptions.StartupWait"/>, so the app
    /// starts serving with its settings in place whenever the control plane is there to answer.</summary>
    /// <param name="cancellationToken">Cancels the start.</param>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_options.AllowedPrefixes.Count == 0)
            _logger.LogWarning("Central app settings are registered with no AllowedPrefixes: nothing the control plane answers will be applied.");

        if (_options.StartupWait > TimeSpan.Zero)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(_options.StartupWait);
            try
            {
                await RefreshAsync(wait.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The wait ran out; RefreshAsync reports and logs its own failures.
            }
            if (!Received && !cancellationToken.IsCancellationRequested)
                Failing($"no answer within {_options.StartupWait.TotalSeconds:0.#} s of starting");
        }

        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Asks the control plane now. True when it answered and the answer is in force.</summary>
    /// <param name="ct">Cancels the request.</param>
    public async Task<bool> RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var token = AppSettingsServiceToken.Mint(_credentials.Value, _options.Issuer, _options.Audience,
                _options.AppCode, TimeSpan.FromMinutes(2));
            using var request = new HttpRequestMessage(HttpMethod.Get, _options.Path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.CreateClient(HttpClientName).SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Failing($"HTTP {(int)response.StatusCode}");
                return false;
            }

            var answer = await response.Content.ReadFromJsonAsync<CentralAppSettingsResponse>(Web, ct).ConfigureAwait(false);
            if (answer is null)
            {
                Failing("an empty answer");
                return false;
            }

            var accepted = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in answer.Settings ?? [])
            {
                if (string.IsNullOrWhiteSpace(row.Key)) continue;
                if (IsAccepted(row.Key)) accepted[row.Key] = row.Value;
                else if (Protected.IsProtected(row.Key) && _refusedLogged.Add(row.Key))
                    _logger.LogWarning("Central app setting {Key} was refused: a key that decides whom this app trusts is never taken from the control plane.", row.Key);
            }

            var changed = _provider.Replace(accepted);
            if (_failing || !Received)
                _logger.LogInformation("App settings received from the control plane ({Count} applied).", accepted.Count);
            else if (changed)
                _logger.LogInformation("App settings changed in the control plane ({Count} applied).", accepted.Count);
            _failing = false;
            Received = true;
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
        var retry = _options.RetryInterval < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : _options.RetryInterval;
        var refresh = _options.RefreshInterval < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : _options.RefreshInterval;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(Received ? refresh : retry, stoppingToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            await RefreshAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private bool IsAccepted(string key)
    {
        if (Protected.IsProtected(key)) return false;
        foreach (var allowed in _options.AllowedPrefixes)
        {
            if (string.IsNullOrWhiteSpace(allowed)) continue;
            if (allowed.EndsWith(':') || allowed.EndsWith('.'))
            {
                if (key.StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (key.Equals(allowed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private void Failing(string reason)
    {
        if (_failing) return;
        _failing = true;
        _logger.LogWarning(
            Received
                ? "App settings cannot be read from the control plane ({Reason}). The last received settings stay in force; this is logged once and again when it recovers."
                : "App settings cannot be read from the control plane ({Reason}). The app runs on its local values and keeps asking; this is logged once and again when it recovers.",
            reason);
    }
}

/// <summary>Registration of <see cref="CentralAppSettings"/>.</summary>
public static class CentralAppSettingsExtensions
{
    /// <summary>
    /// Adds the (empty) configuration source the app's central settings are written into. Add it LAST, so a
    /// setting an operator changed in the control plane wins over <c>appsettings.json</c> and the environment
    /// for the keys the app accepts. Pair it with
    /// <see cref="AddCentralAppSettings(IServiceCollection, Action{CentralAppSettingsOptions})"/>.
    /// </summary>
    /// <param name="builder">The configuration builder.</param>
    /// <returns>The same builder.</returns>
    public static IConfigurationBuilder AddCentralAppSettings(this IConfigurationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.Add(new CentralAppSettingsConfigurationSource());
    }

    /// <summary>
    /// Registers the background reader that fills the source added by
    /// <see cref="AddCentralAppSettings(IConfigurationBuilder)"/>. The host must also register the HTTP client
    /// named <see cref="CentralAppSettings.HttpClientName"/> with the control plane's API as its base address.
    /// Read the settings where they are USED (per request, or through <c>IOptionsMonitor</c>): a value copied
    /// into a variable while the app is being built is the local one, taken before the first answer.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets at least the app code, a key and the accepted prefixes.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddCentralAppSettings(this IServiceCollection services,
        Action<CentralAppSettingsOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.Configure(configure);
        services.AddHttpClient();
        services.AddSingleton<CentralAppSettings>();
        services.AddHostedService(sp => sp.GetRequiredService<CentralAppSettings>());
        return services;
    }
}
