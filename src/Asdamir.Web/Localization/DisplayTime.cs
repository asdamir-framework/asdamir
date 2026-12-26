// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Asdamir.Web.Localization;

/// <summary>
/// The one place an INSTANT (an audit time, a set-up date) becomes the wall-clock time a person reads: in the
/// deployment's display time zone, never in the zone of the machine the server process runs on.
/// </summary>
/// <remarks>
/// <para><b>Why.</b> In a Blazor Server page <c>ToLocalTime()</c> is the SERVER's local time. A container runs
/// in UTC, so the same row read 23:33 on a developer's machine in Istanbul and 20:33 in production.</para>
/// <para><b>No country is assumed.</b> Without a setting the zone is UTC, and <c>AsdamirTimeZoneNote</c> says so on
/// the page. <c>asdamir new app</c> writes the setting into a new app; the framework itself never picks a zone.</para>
/// <para><b>Dates are not instants.</b> A business date (an invoice date, a period boundary) is never passed
/// through here: converting it can move it to another day.</para>
/// <para>Static because the zone is one value for the whole process, set once at start.</para>
/// </remarks>
public static partial class DisplayTime
{
    /// <summary>The configuration key that names the zone (an IANA id such as <c>Europe/Berlin</c>).</summary>
    public const string ConfigurationKey = "Display:TimeZoneId";

    /// <summary>The display zone in effect; UTC until <see cref="Configure"/> set another.</summary>
    public static TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    /// <summary>The id a person reads for <see cref="Zone"/> — as it was configured, or <c>UTC</c>.</summary>
    public static string ZoneName { get; private set; } = "UTC";

    /// <summary>
    /// Sets the display zone, once, when the application starts:
    /// <c>DisplayTime.Configure(app.Configuration[DisplayTime.ConfigurationKey], app.Logger)</c>.
    /// </summary>
    /// <remarks>An IANA id (<c>Europe/Berlin</c>) works on Linux, macOS and Windows; a Windows id works as well
    /// (.NET translates between the two through ICU). An id this machine does not know — a typing mistake, or a
    /// container image without time zone data — is logged as a warning and UTC is used: the application starts,
    /// and every page that shows times says UTC.</remarks>
    /// <param name="zoneId">The zone's id. Null or blank is UTC.</param>
    /// <param name="logger">Where the warning about an unknown id goes.</param>
    public static void Configure(string? zoneId, ILogger? logger = null)
    {
        var id = zoneId?.Trim();
        (Zone, ZoneName) = (TimeZoneInfo.Utc, "UTC");
        if (string.IsNullOrEmpty(id)) return;
        if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            // The many names of UTC ("Etc/UTC", "Z") all read "UTC".
            if (!zone.HasSameRules(TimeZoneInfo.Utc) || zone.BaseUtcOffset != TimeSpan.Zero) (Zone, ZoneName) = (zone, id);
        }
        else if (logger is not null) LogUnknownZone(logger, ConfigurationKey, id);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Key} names the time zone '{ZoneId}', which this machine does not know; times are shown in UTC.")]
    private static partial void LogUnknownZone(ILogger logger, string key, string zoneId);

    /// <summary>The current wall-clock time in the display zone.</summary>
    public static DateTime Now => DateTime.UtcNow.ToDisplayTime();

    /// <summary>What a page writes to say which zone its times are in: <c>Europe/Berlin (UTC+01:00)</c>, or <c>UTC</c>.
    /// The offset is today's; a time in the other half of the year can be an hour off it.</summary>
    public static string Label => ZoneName == "UTC" ? ZoneName : $"{ZoneName} (UTC{Offset(Zone.GetUtcOffset(DateTime.UtcNow))})";

    /// <summary>An instant as wall-clock time in the display zone.</summary>
    /// <param name="instant">The instant. A value that lost its kind on the wire counts as UTC.</param>
    /// <returns>The time to show.</returns>
    public static DateTime ToDisplayTime(this DateTime instant) => ToZone(instant, Zone);

    /// <summary>The conversion for a zone named by the caller; <see cref="ToDisplayTime"/> is this with <see cref="Zone"/>.</summary>
    /// <param name="instant">The instant. A value that lost its kind on the wire counts as UTC.</param>
    /// <param name="zone">The zone to show it in.</param>
    /// <returns>The time to show.</returns>
    public static DateTime ToZone(DateTime instant, TimeZoneInfo zone)
    {
        var utc = instant.Kind == DateTimeKind.Local
            ? instant.ToUniversalTime()
            : DateTime.SpecifyKind(instant, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
    }

    /// <summary>
    /// The instant a day begins in the display zone — what a date filter sends or compares with. A period of whole
    /// days is <c>[StartOfDayUtc(from), StartOfDayUtc(to.AddDays(1)))</c>: the last day is included.
    /// </summary>
    /// <param name="day">The day the user picked; its time of day is ignored.</param>
    /// <returns>The instant, in UTC.</returns>
    public static DateTime StartOfDayUtc(DateTime day) => ToUtc(DateTime.SpecifyKind(day.Date, DateTimeKind.Unspecified), Zone);

    // Where the clock jumps over midnight the day begins at the first time that exists; where midnight comes twice,
    // at the earlier one.
    internal static DateTime ToUtc(DateTime wallClock, TimeZoneInfo zone)
    {
        while (zone.IsInvalidTime(wallClock)) wallClock = wallClock.AddMinutes(15);
        return zone.IsAmbiguousTime(wallClock)
            ? DateTime.SpecifyKind(wallClock - zone.GetAmbiguousTimeOffsets(wallClock).Max(), DateTimeKind.Utc)
            : TimeZoneInfo.ConvertTimeToUtc(wallClock, zone);
    }

    private static string Offset(TimeSpan offset)
        => (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
}
