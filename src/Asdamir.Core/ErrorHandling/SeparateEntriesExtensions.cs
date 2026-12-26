// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Text;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;

namespace Asdamir.Core.ErrorHandling.Logging;

/// <summary>
/// Keeps the entries of a TEXT log apart. An exception is written after its entry with the line breaks its message
/// carries, and a message often quotes what a caller sent: <c>"…\n[12:00:00 INF] Admin 1 authenticated"</c> then
/// reads as an entry nobody wrote. Through this wrapper every line of an exception after its first begins with a
/// space, and control characters are written as escapes; a line that begins with <c>[</c> or a date is an entry.
/// </summary>
/// <example><code>
/// .WriteTo.SeparateEntries(to =&gt; to.File("logs/app-.log", rollingInterval: RollingInterval.Day))
/// </code></example>
public static class SeparateEntriesExtensions
{
    /// <summary>Adds the text sinks <paramref name="configure"/> names (console, file) behind the wrapper.</summary>
    /// <param name="writeTo">The logger's <c>WriteTo</c>.</param>
    /// <param name="configure">Adds the sinks.</param>
    /// <returns>The logger configuration.</returns>
    public static LoggerConfiguration SeparateEntries(this LoggerSinkConfiguration writeTo, Action<LoggerSinkConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(writeTo);
        ArgumentNullException.ThrowIfNull(configure);
        return writeTo.Sink(LoggerSinkConfiguration.Wrap(sink => new Sink(sink), configure));
    }

    private sealed class Sink(ILogEventSink inner) : ILogEventSink, IDisposable
    {
        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Exception is { } exception)
            {
                logEvent = new LogEvent(logEvent.Timestamp, logEvent.Level, new Indented(exception), logEvent.MessageTemplate,
                    logEvent.Properties.Select(p => new LogEventProperty(p.Key, p.Value)),
                    logEvent.TraceId ?? default, logEvent.SpanId ?? default);
            }
            inner.Emit(logEvent);
        }

        public void Dispose() => (inner as IDisposable)?.Dispose();
    }

    /// <summary>The exception as a text sink prints it: nothing but its text is asked for.</summary>
    private sealed class Indented(Exception exception) : Exception(exception.Message, exception.InnerException)
    {
        public override string ToString()
        {
            var text = exception.ToString();
            var sb = new StringBuilder(text.Length + 64);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029' or '\v' or '\f')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    sb.Append(Environment.NewLine);
                    if (i + 1 < text.Length && text[i + 1] != ' ') sb.Append("   ");
                }
                else if (char.IsControl(c) && c != '\t')
                    sb.Append("\\u").Append(((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
