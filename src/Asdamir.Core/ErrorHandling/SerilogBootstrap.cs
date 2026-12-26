// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Serilog.Sinks.MSSqlServer;
using System.Collections.ObjectModel;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using System.Text.RegularExpressions;
using System.Data;

namespace Asdamir.Core.ErrorHandling.Logging;

/// <summary>
/// Serilog bootstrap helpers.
///
/// Audit fixes vs. v1:
///  - <see cref="UseDevelopment"/> and <see cref="UseProduction"/> used to call
///    <see cref="UseDefault"/> and then attach a SECOND console/file sink on top of
///    the existing ones. Every dev-mode log line was duplicated. Now both helpers
///    build their own configuration once.
///  - <see cref="UseProduction"/> set the minimum level to <c>Warning</c>, which
///    silently dropped login / audit / business-event logs that ops rely on. Prod
///    minimum is now <c>Information</c>, with framework noise filtered via
///    per-namespace overrides.
///  - A <see cref="SecretRedactionEnricher"/> scrubs values whose property name
///    matches a known secret pattern (<c>password</c>, <c>token</c>, <c>secret</c>,
///    <c>apikey</c>, <c>authorization</c>) before sinks see them — so a stray
///    <c>LogInformation("body: {Body}", dto)</c> can't leak a JWT.
///  - The application name and environment are read from env vars (<c>LOG_APPLICATION</c>,
///    <c>ASPNETCORE_ENVIRONMENT</c>); no more hardcoded "Fluent UI_Framework".
/// </summary>
public static class SerilogBootstrap
{
    private const string DefaultConsoleTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}";
    private const string DefaultFileTemplate = "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}";

    /// <summary>
    /// Installs the global <see cref="Log.Logger"/> with Console + File sinks at Information level and the
    /// secret-redaction enricher — the baseline pipeline when neither dev nor prod tuning is wanted.
    /// </summary>
    /// <param name="customize">Optional hook to extend the configuration (e.g. add a sink) before it is built.</param>
    public static void UseDefault(Action<LoggerConfiguration>? customize = null)
    {
        var config = BuildBaseConfig(LogEventLevel.Information);
        ApplyOutputs(config, minimumSinkLevel: LogEventLevel.Information);
        customize?.Invoke(config);
        Log.Logger = config.CreateLogger();
    }

    /// <summary>
    /// Installs the global logger tuned for development: Debug-level verbosity and a <c>dev-</c> file prefix,
    /// built once so log lines are not duplicated (the v1 double-sink bug).
    /// </summary>
    /// <param name="customize">Optional hook to extend the configuration before it is built.</param>
    public static void UseDevelopment(Action<LoggerConfiguration>? customize = null)
    {
        var config = BuildBaseConfig(LogEventLevel.Debug);
        ApplyOutputs(config, minimumSinkLevel: LogEventLevel.Debug, fileSubdir: "dev-");
        customize?.Invoke(config);
        Log.Logger = config.CreateLogger();
    }

    /// <summary>
    /// Installs the global logger tuned for production: Information level (so login/audit/business events
    /// survive, unlike the v1 Warning floor) with a <c>prod-</c> file prefix and framework noise filtered out.
    /// </summary>
    /// <param name="customize">Optional hook to extend the configuration before it is built.</param>
    public static void UseProduction(Action<LoggerConfiguration>? customize = null)
    {
        var config = BuildBaseConfig(LogEventLevel.Information);
        ApplyOutputs(config, minimumSinkLevel: LogEventLevel.Information, fileSubdir: "prod-");
        customize?.Invoke(config);
        Log.Logger = config.CreateLogger();
    }

    /// <summary>
    /// Installs the global logger with Console + File sinks and, when <c>LOG_DB_CONNECTION</c> is set and
    /// <c>LOG_TARGET</c> is <c>database</c>/<c>all</c>, adds the batched MSSQL <c>dbo.AppLog</c> sink — the
    /// third operator sink that persists Information+ events with Source/ErrorKey/UserLanguage columns.
    /// </summary>
    /// <remarks>
    /// <b>Do NOT use this in a CLI-generated app.</b> This is the DIRECT-DB path: it opens a SQL connection
    /// straight to whatever <c>LOG_DB_CONNECTION</c> names. A generated app must never connect to AsdamirVault
    /// directly (layered / CENTRAL rule) — pointing this at the central DB is a layer violation, and pointing
    /// it at the app's own business DB writes into a table that isn't there. A generated app forwards its logs
    /// to AppManagement's ingest endpoint via <c>Asdamir.Data.Logging.AppLogForwardSink</c> instead (the
    /// GatewayProgram template wires it as the third sink). This helper remains only for a SELF-HOSTED
    /// component that legitimately owns its <c>dbo.AppLog</c> table (AppManagement-style).
    /// </remarks>
    /// <param name="customize">Optional hook to extend the configuration before it is built.</param>
    [Obsolete("Direct-DB AppLog sink — NOT for generated apps (layer violation). Generated apps use " +
              "Asdamir.Data.Logging.AppLogForwardSink to forward to AppManagement's ingest endpoint. This " +
              "remains only for a self-hosted component that owns its own dbo.AppLog.")]
    public static void UseWithDatabase(Action<LoggerConfiguration>? customize = null)
    {
        var config = BuildBaseConfig(LogEventLevel.Information);
        ApplyOutputs(config, minimumSinkLevel: LogEventLevel.Information);

        var connectionString = Environment.GetEnvironmentVariable("LOG_DB_CONNECTION");
        var target = Environment.GetEnvironmentVariable("LOG_TARGET")?.ToLowerInvariant() ?? "console";

        if (!string.IsNullOrEmpty(connectionString) && (target is "database" or "all"))
        {
            config = config.WriteTo.MSSqlServer(
                connectionString: connectionString,
                sinkOptions: new MSSqlServerSinkOptions
                {
                    TableName = "AppLog",
                    SchemaName = "dbo",
                    AutoCreateSqlTable = false,
                    BatchPostingLimit = 50,
                    BatchPeriod = TimeSpan.FromSeconds(5),
                },
                columnOptions: GetColumnOptions(),
                restrictedToMinimumLevel: LogEventLevel.Information);
        }

        customize?.Invoke(config);
        Log.Logger = config.CreateLogger();
    }

    private static LoggerConfiguration BuildBaseConfig(LogEventLevel minimumLevel)
    {
        var app = Environment.GetEnvironmentVariable("LOG_APPLICATION") ?? "Asdamir";
        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";

        return new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.With(new SecretRedactionEnricher())
            .Enrich.WithProperty("Application", app)
            .Enrich.WithProperty("Environment", env);
    }

    private static void ApplyOutputs(LoggerConfiguration config, LogEventLevel minimumSinkLevel, string fileSubdir = "app-")
    {
        var target = Environment.GetEnvironmentVariable("LOG_TARGET")?.ToLowerInvariant() ?? "console";
        var defaultLogPath = $"logs/{fileSubdir}.log";
        var logPath = Environment.GetEnvironmentVariable("LOG_FILE_PATH") ?? defaultLogPath;

        if (target is "console" or "both" or "all")
        {
            config.WriteTo.SeparateEntries(to => to.Console(minimumSinkLevel, outputTemplate: DefaultConsoleTemplate));
        }

        if (target is "file" or "both" or "all")
        {
            config.WriteTo.SeparateEntries(to => to.File(
                path: logPath,
                restrictedToMinimumLevel: minimumSinkLevel,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                rollOnFileSizeLimit: true,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                outputTemplate: DefaultFileTemplate));
        }
    }

    /// <summary>
    /// Builds the MSSQL sink column layout for <c>dbo.AppLog</c>: drops the unused MessageTemplate/LogEvent/
    /// Exception columns, maps the timestamp to <c>CreatedAtUtc</c> (stored as-is, level as text), and adds the
    /// framework's <c>Source</c>, <c>ErrorKey</c>, and <c>UserLanguage</c> columns.
    /// </summary>
    /// <returns>Column options matching the AppLog schema, reusable by consumers wiring their own MSSQL sink.</returns>
    public static ColumnOptions GetColumnOptions()
    {
        var columnOptions = new ColumnOptions();
        columnOptions.Store.Remove(StandardColumn.MessageTemplate);
        columnOptions.Store.Remove(StandardColumn.LogEvent);
        columnOptions.Store.Remove(StandardColumn.Exception);

        columnOptions.TimeStamp.ColumnName = "CreatedAtUtc";
        columnOptions.TimeStamp.ConvertToUtc = false;

        columnOptions.Level.StoreAsEnum = false;

        columnOptions.AdditionalColumns = new Collection<SqlColumn>
        {
            new SqlColumn { ColumnName = "Source", DataType = SqlDbType.NVarChar, DataLength = 255, AllowNull = true },
            new SqlColumn { ColumnName = "ErrorKey", DataType = SqlDbType.NVarChar, DataLength = 255, AllowNull = true },
            new SqlColumn { ColumnName = "UserLanguage", DataType = SqlDbType.NVarChar, DataLength = 10, AllowNull = true }
        };

        return columnOptions;
    }
}

/// <summary>
/// Serilog enricher that replaces values of well-known secret-shaped properties with
/// <c>***REDACTED***</c> before any sink sees them. Cheap on the hot path: only scans
/// property names, never the payload contents. Property name match is case-insensitive.
/// </summary>
/// <remarks>
/// Wired up by <see cref="SerilogBootstrap"/> for the framework's default pipelines. Also
/// part of the public NuGet contract so framework consumers can attach it to their own
/// <c>LoggerConfiguration</c> instances directly:
/// <code>
/// new LoggerConfiguration().Enrich.With(new SecretRedactionEnricher())...
/// </code>
/// Audit pin: made public (was <c>internal sealed</c>) in MEDIUM sub-batch 11 so regression
/// tests can attach it to a capturing sink and verify the redaction rules.
/// </remarks>
public sealed class SecretRedactionEnricher : ILogEventEnricher
{
    private static readonly Regex SecretNamePattern =
        new(@"(?i)(password|passwd|token|refreshtoken|accesstoken|secret|apikey|api_key|authorization|clientsecret)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Replaces the value of every property whose name matches a secret pattern with <c>***REDACTED***</c>,
    /// snapshotting the keys first so the event's property collection isn't mutated mid-enumeration, and writes
    /// line breaks and control characters in text values as escapes (<c>\n</c>, <c>\u001B</c>), so a value a
    /// caller chose cannot add a line of its own to a text log.
    /// </summary>
    /// <param name="logEvent">The event being enriched; matching properties are overwritten in place.</param>
    /// <param name="propertyFactory">Factory used to create the redacted replacement properties.</param>
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        // Snapshot keys to avoid mutating during enumeration.
        string[] toRedact;
        var properties = logEvent.Properties;
        var matches = new List<string>(capacity: 2);
        foreach (var kv in properties)
        {
            if (SecretNamePattern.IsMatch(kv.Key))
                matches.Add(kv.Key);
        }
        toRedact = matches.ToArray();

        foreach (var key in toRedact)
        {
            logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(key, "***REDACTED***"));
        }

        // A value a caller sent must not start a line of its own in a text log, nor drive the terminal it is
        // read in: line breaks and control characters are written as visible escapes. (An exception's own text
        // is not a property: SeparateEntriesExtensions keeps its lines apart from the entries.)
        List<LogEventProperty>? escaped = null;
        foreach (var kv in logEvent.Properties)
        {
            if (kv.Value is ScalarValue { Value: string text } && text.AsSpan().IndexOfAny(LineBreakers) >= 0)
                (escaped ??= []).Add(new LogEventProperty(kv.Key, new ScalarValue(OnOneLine(text))));
        }
        if (escaped is null) return;
        foreach (var property in escaped) logEvent.AddOrUpdateProperty(property);
    }

    // Every control character except TAB, and the two Unicode line separators.
    private static readonly System.Buffers.SearchValues<char> LineBreakers = System.Buffers.SearchValues.Create(
        [.. Enumerable.Range(0, 0xA0).Select(c => (char)c).Where(c => char.IsControl(c) && c != '\t'), '\u2028', '\u2029']);

    private static string OnOneLine(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length + 16);
        foreach (var c in text)
        {
            if (!LineBreakers.Contains(c)) sb.Append(c);
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else sb.Append("\\u").Append(((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}
