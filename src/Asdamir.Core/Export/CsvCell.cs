// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Globalization;

namespace Asdamir.Core.Export;

/// <summary>
/// How one value becomes one CSV cell — the single place for it, so the UI's grid export and an API's
/// streamed export quote and defuse a value the same way.
/// </summary>
public static class CsvCell
{
    /// <summary>
    /// The value as a quoted CSV cell (RFC 4180: wrapped in double quotes, inner quotes doubled). Numbers are
    /// written in the invariant culture, dates as <c>yyyy-MM-dd HH:mm</c>; text a spreadsheet would run as a
    /// formula is defused (<see cref="NeutralizeFormula"/>).
    /// </summary>
    /// <param name="value">The cell's value; <c>null</c> is an empty cell.</param>
    public static string Quote(object? value) => "\"" + Text(value).Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>The cell's text before quoting.</summary>
    /// <param name="value">The cell's value; <c>null</c> is empty.</param>
    public static string Text(object? value) => value switch
    {
        null => "",
        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        // A typed number can only ever render as a number (a leading '-' is a sign, not a formula).
        sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
            => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        _ => NeutralizeFormula(value.ToString() ?? ""),
    };

    /// <summary>
    /// Defuses CSV / formula injection: a cell whose text starts with <c>=</c>, <c>+</c>, <c>-</c>,
    /// <c>@</c> (or their full-width forms), TAB, CR or LF is evaluated as a FORMULA by Excel, LibreOffice and Google Sheets when the file is
    /// opened — exported user input such as <c>=HYPERLINK(...)</c> or a DDE payload then runs on the
    /// reader's machine. Such a cell is prefixed with a single quote (the OWASP mitigation), which makes the
    /// spreadsheet treat it as text.
    /// </summary>
    /// <remarks>
    /// A value made up only of an optional sign, digits, separators and spaces (<c>-12.50</c>,
    /// <c>+90 532 123 45 67</c>) is left alone: it cannot carry a function call, and prefixing it would
    /// deface every negative amount and phone number in an export.
    /// </remarks>
    /// <param name="text">The cell text, before CSV quoting.</param>
    /// <returns>The text, prefixed with <c>'</c> when it would otherwise be read as a formula.</returns>
    public static string NeutralizeFormula(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (text[0] is not ('=' or '+' or '-' or '@' or '\t' or '\r' or '\n'
                or '\uFF1D' or '\uFF0B' or '\uFF0D' or '\uFF20')) return text;   // the full-width = + - @

        if (text[0] is '+' or '-')
        {
            var digits = 0;
            var plain = true;
            for (var i = 1; i < text.Length && plain; i++)
            {
                var c = text[i];
                if (char.IsAsciiDigit(c)) digits++;
                else if (c is not ('.' or ',' or ' ')) plain = false;
            }
            if (plain && digits > 0) return text;
        }

        return "'" + text;
    }
}
