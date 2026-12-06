using System.Globalization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Asdamir.Web.Hosting;

/// <summary>
/// The Blazor Server connection settings of a UI host, read from that host's OWN configuration
/// (appsettings, environment, user secrets) under the <c>Blazor</c> section.
/// </summary>
/// <remarks>
/// <para>
/// These are deployment settings of the process that serves the screens, not rows in a central settings
/// table: ASP.NET Core builds the circuit and hub options while the endpoints are mapped, before the host
/// listens, so a value that arrives later (from a control plane, every five minutes) can never apply. A
/// change takes effect at the next start of the host.
/// </para>
/// <para>
/// Every key is optional; an absent key leaves the ASP.NET Core default in place. Keys and defaults:
/// <c>Blazor:ClientTimeoutSeconds</c> (30, the longest the server waits for a message from the browser),
/// <c>Blazor:KeepAliveIntervalSeconds</c> (15, how often the server pings the browser),
/// <c>Blazor:HandshakeTimeoutSeconds</c> (15), <c>Blazor:JSInteropTimeoutSeconds</c> (60) and
/// <c>Blazor:DisconnectedCircuitRetentionMinutes</c> (3, how long a lost screen session waits for the
/// browser to reconnect).
/// </para>
/// <para>
/// A value that cannot work stops the host at startup with a message naming the key, instead of
/// dropping connections later: the browser gives up on a server it has not heard from for 30 seconds,
/// so a keep-alive above 15 seconds disconnects every screen, and the browser pings every 15 seconds, so a
/// client timeout under 30 seconds drops healthy connections. The pre-release key
/// <c>Blazor:ClientTimeoutMinutes</c> (read by nothing) is refused with the name of its replacement.
/// </para>
/// </remarks>
public static class BlazorConnectionSettings
{
    /// <summary>The configuration section the settings are read from.</summary>
    public const string Section = "Blazor";

    // The browser client's own defaults (blazor.web.js / SignalR): it pings every 15 s and treats a server
    // it has not heard from for 30 s as gone. The server-side values must leave room for both.
    private const int BrowserKeepAliveSeconds = 15;
    private const int BrowserServerTimeoutSeconds = 30;

    /// <summary>
    /// Applies the <c>Blazor:*</c> connection settings of <paramref name="configuration"/> to the circuit
    /// and hub options. The configuration is read when the options are built (at startup, after every
    /// configuration source has been added), never at registration.
    /// </summary>
    /// <param name="builder">The builder returned by <c>AddInteractiveServerComponents()</c>.</param>
    /// <param name="configuration">The host's configuration (<c>builder.Configuration</c>).</param>
    /// <returns>The same builder.</returns>
    public static IServerSideBlazorBuilder AddAsdamirConnectionSettings(
        this IServerSideBlazorBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        builder.AddCircuitOptions(o =>
        {
            var v = Read(configuration);
            if (v.DisconnectedCircuitRetentionMinutes is int retention)
                o.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(retention);
            if (v.JSInteropTimeoutSeconds is int interop)
                o.JSInteropDefaultCallTimeout = TimeSpan.FromSeconds(interop);
        });
        builder.AddHubOptions(o =>
        {
            var v = Read(configuration);
            if (v.ClientTimeoutSeconds is int client)
                o.ClientTimeoutInterval = TimeSpan.FromSeconds(client);
            if (v.KeepAliveIntervalSeconds is int keepAlive)
                o.KeepAliveInterval = TimeSpan.FromSeconds(keepAlive);
            if (v.HandshakeTimeoutSeconds is int handshake)
                o.HandshakeTimeout = TimeSpan.FromSeconds(handshake);
        });
        return builder;
    }

    /// <summary>
    /// Reads and checks the <c>Blazor:*</c> connection settings. An absent key is <see langword="null"/>.
    /// </summary>
    /// <param name="configuration">The configuration to read.</param>
    /// <returns>The configured values.</returns>
    /// <exception cref="InvalidOperationException">A value is not a whole number, is out of its range, or
    /// cannot work with the browser client's timing; or the retired key is set.</exception>
    public static BlazorConnectionValues Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var s = configuration.GetSection(Section);

        if (s["ClientTimeoutMinutes"] is not null)
            throw new InvalidOperationException(
                "Blazor:ClientTimeoutMinutes is not read. Use Blazor:ClientTimeoutSeconds (default 30, minimum 30).");

        return new BlazorConnectionValues(
            ClientTimeoutSeconds: Number(s, "ClientTimeoutSeconds", 2 * BrowserKeepAliveSeconds, 3600,
                $"the browser pings every {BrowserKeepAliveSeconds} seconds, so it must be at least {2 * BrowserKeepAliveSeconds}"),
            KeepAliveIntervalSeconds: Number(s, "KeepAliveIntervalSeconds", 1, BrowserServerTimeoutSeconds / 2,
                $"the browser treats a server silent for {BrowserServerTimeoutSeconds} seconds as gone, so it must be at most {BrowserServerTimeoutSeconds / 2}"),
            HandshakeTimeoutSeconds: Number(s, "HandshakeTimeoutSeconds", 1, 300, null),
            JSInteropTimeoutSeconds: Number(s, "JSInteropTimeoutSeconds", 1, 600, null),
            DisconnectedCircuitRetentionMinutes: Number(s, "DisconnectedCircuitRetentionMinutes", 1, 1440, null));
    }

    private static int? Number(IConfigurationSection section, string key, int min, int max, string? why)
    {
        var raw = section[key];
        if (raw is null) return null;
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            throw new InvalidOperationException($"Blazor:{key} is '{raw}', which is not a whole number.");
        if (n < min || n > max)
            throw new InvalidOperationException(why is null
                ? $"Blazor:{key} is {n}; it must be between {min} and {max}."
                : $"Blazor:{key} is {n}; {why} (allowed {min}-{max}).");
        return n;
    }
}

/// <summary>The <c>Blazor:*</c> connection settings a host configured; <see langword="null"/> = the ASP.NET Core default.</summary>
/// <param name="ClientTimeoutSeconds">Seconds the server waits for a message from the browser.</param>
/// <param name="KeepAliveIntervalSeconds">Seconds between the server's pings to the browser.</param>
/// <param name="HandshakeTimeoutSeconds">Seconds the browser has to complete the connection handshake.</param>
/// <param name="JSInteropTimeoutSeconds">Seconds a script call in the browser may take.</param>
/// <param name="DisconnectedCircuitRetentionMinutes">Minutes a lost screen session waits for a reconnect.</param>
public sealed record BlazorConnectionValues(
    int? ClientTimeoutSeconds,
    int? KeepAliveIntervalSeconds,
    int? HandshakeTimeoutSeconds,
    int? JSInteropTimeoutSeconds,
    int? DisconnectedCircuitRetentionMinutes);
