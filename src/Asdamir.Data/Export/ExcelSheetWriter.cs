// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Runtime.CompilerServices;
using System.Text;
using ClosedXML.Excel;

namespace Asdamir.Data.Export;

/// <summary>
/// THE Excel writer: one worksheet of typed cells, a bold header row that stays in view, a filter and
/// fitted columns. Compiled into Asdamir.Data (<c>TabularExport</c>, the API tier) AND, by a source
/// link in its project file, into Asdamir.Web (the grid's export menu): the UI package cannot reference
/// Asdamir.Data, and two copies drifted — the grid's refused a sheet title Excel cannot name and a cell
/// longer than Excel allows, and wrote a DateTimeOffset as text. Internal in both assemblies, so the two
/// compilations never meet as public types. Change it here; GridExcelExportTests compares both packages'
/// files cell by cell.
/// </summary>
/// <summary>
/// How the writer treats numbers. Internal and in this file because the writer is compiled into two
/// packages and neither may see the other's public types.
/// </summary>
/// <param name="NumberFormats">A number format per column (0-based index), overriding the one derived from the values.</param>
/// <param name="ThrowOnUnrepresentableDecimal">
/// When a <see cref="decimal"/> cannot be stored exactly as a spreadsheet number (Excel keeps an IEEE 754 double,
/// about 15 significant digits): false = write it as TEXT, digit for digit; true = refuse the export.
/// </param>
/// <param name="TextCulture">
/// The culture such a decimal is written in when it becomes text: null = invariant, no grouping
/// (<c>123456789012345.6789</c>); a culture = grouped with its own separators, every digit kept
/// (<c>tr-TR</c>: <c>123.456.789.012.345,6789</c>).
/// </param>
internal sealed record ExcelNumberSettings(IReadOnlyDictionary<int, string>? NumberFormats = null, bool ThrowOnUnrepresentableDecimal = false,
    System.Globalization.CultureInfo? TextCulture = null)
{
    /// <summary>The defaults: formats derived from the values, an unrepresentable decimal written as text.</summary>
    public static ExcelNumberSettings Default { get; } = new();
}

internal static class ExcelSheetWriter
{
    /// <summary>The longest text a cell holds; longer text is cut here.</summary>
    internal const int CellTextLimit = 32_767;

    /// <summary>The most decimal places a derived number format shows.</summary>
    internal const int MaxFormatScale = 10;

    /// <summary>Builds a workbook with one sheet. The caller saves it and disposes it.</summary>
    /// <param name="headers">Column titles.</param>
    /// <param name="rows">Rows, one value per column; a shorter row is padded with empty cells.</param>
    /// <param name="sheetName">The sheet's name; characters Excel refuses are removed, 31 kept at most.</param>
    /// <param name="maxRows">The most data rows; one more calls <paramref name="tooLarge"/>.</param>
    /// <param name="tooLarge">Builds the exception thrown when there are more than <paramref name="maxRows"/> rows.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <param name="numbers">How numbers are written; <see cref="ExcelNumberSettings.Default"/> when null.</param>
    /// <param name="unrepresentable">Builds the exception for an unrepresentable decimal when the settings refuse one (row, column, value).</param>
    internal static async Task<(XLWorkbook Workbook, int Rows)> BuildAsync(IReadOnlyList<string> headers,
        IAsyncEnumerable<IReadOnlyList<object?>> rows, string? sheetName, int maxRows, Func<int, Exception> tooLarge,
        CancellationToken cancellationToken, ExcelNumberSettings? numbers = null, Func<int, int, decimal, Exception>? unrepresentable = null)
    {
        var workbook = new XLWorkbook();
        try
        {
            var written = await AddSheetAsync(workbook, headers, rows, sheetName, maxRows, tooLarge, numbers, unrepresentable, cancellationToken).ConfigureAwait(false);
            workbook.Properties.Title = sheetName;
            workbook.Properties.Created = DateTime.UtcNow;
            return (workbook, written);
        }
        catch
        {
            workbook.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Adds one sheet to <paramref name="workbook"/> and returns its data rows. A name already used in the
    /// workbook (Excel compares names without case) gets " (2)", " (3)" … appended.
    /// </summary>
    internal static async Task<int> AddSheetAsync(XLWorkbook workbook, IReadOnlyList<string> headers,
        IAsyncEnumerable<IReadOnlyList<object?>> rows, string? sheetName, int maxRows, Func<int, Exception> tooLarge,
        ExcelNumberSettings? numbers, Func<int, int, decimal, Exception>? unrepresentable, CancellationToken cancellationToken)
    {
        numbers ??= ExcelNumberSettings.Default;
        var sheet = workbook.Worksheets.Add(UniqueSheetName(workbook, SheetName(sheetName)));

        for (var c = 0; c < headers.Count; c++)
            sheet.Cell(1, c + 1).SetValue(Limit(headers[c] ?? ""));

        // Which kinds of value each column held, and the most decimal places a decimal in it carried, so a
        // format is set once per COLUMN (a style per cell is what makes a large workbook heavy).
        var kinds = new ColumnKind[headers.Count];
        var scales = new int[headers.Count];
        var written = 0;
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (written == maxRows) throw tooLarge(maxRows);
            written++;
            var count = Math.Min(headers.Count, row.Count);
            for (var c = 0; c < count; c++)
            {
                if (row[c] is decimal m)
                {
                    scales[c] = Math.Max(scales[c], m.Scale);
                    if (!FitsADouble(m))
                    {
                        if (numbers.ThrowOnUnrepresentableDecimal)
                            throw unrepresentable?.Invoke(written, c + 1, m)
                                  ?? new InvalidOperationException($"Row {written}, column {c + 1}: {m} cannot be stored exactly as a spreadsheet number.");
                        // Digit for digit, as TEXT: a spreadsheet number would silently round it. The column keeps
                        // its number kind, so the other rows still get the column's format.
                        sheet.Cell(written + 1, c + 1).SetValue(numbers.TextCulture is { } culture
                            ? m.ToString("N" + m.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture), culture)
                            : m.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        kinds[c] |= ColumnKind.Fraction;
                        continue;
                    }
                    kinds[c] |= ColumnKind.Decimal;
                }
                kinds[c] |= Set(sheet.Cell(written + 1, c + 1), row[c]);
            }
        }

        if (headers.Count > 0)
        {
            var header = sheet.Range(1, 1, 1, headers.Count);
            header.Style.Font.Bold = true;
            header.Style.Font.FontColor = XLColor.White;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#0066CC");
            sheet.SheetView.FreezeRows(1);
            sheet.Range(1, 1, written + 1, headers.Count).SetAutoFilter();

            for (var c = 0; c < headers.Count; c++)
            {
                var column = sheet.Column(c + 1);
                if (numbers.NumberFormats is { } formats && formats.TryGetValue(c, out var format) && !string.IsNullOrWhiteSpace(format))
                {
                    column.Style.NumberFormat.Format = format;
                }
                else
                {
                    // A column that only ever held one kind gets that kind's format; a mixed one is left general.
                    // A column of decimals shows the places its values carry (a decimal(19,4) amount shows four);
                    // a double carries no scale, so a column with one keeps two places.
                    switch (kinds[c] & ~(ColumnKind.Decimal | ColumnKind.Double))
                    {
                        case ColumnKind.DateTime: column.Style.DateFormat.Format = "yyyy-mm-dd hh:mm"; break;
                        case ColumnKind.Date: column.Style.DateFormat.Format = "yyyy-mm-dd"; break;
                        case ColumnKind.Fraction:
                            column.Style.NumberFormat.Format = FractionFormat(kinds[c].HasFlag(ColumnKind.Double) ? Math.Max(2, scales[c]) : scales[c]);
                            break;
                        case ColumnKind.Whole: column.Style.NumberFormat.Format = "#,##0"; break;
                    }
                }
                // Fitted to the header and the first rows only: measuring every row of a large sheet costs
                // more than building it.
                column.AdjustToContents(1, Math.Min(written + 1, 200), 6, 60);
            }
        }
        return written;
    }

    /// <summary>
    /// Whether <paramref name="value"/> survives being stored as a spreadsheet number: Excel keeps an IEEE 754
    /// double and shows at most 15 significant digits, and the conversion back to decimal reads it the same way.
    /// </summary>
    internal static bool FitsADouble(decimal value) => (decimal)(double)value == value;

    /// <summary>A thousands-separated number format with <paramref name="scale"/> decimal places (at most <see cref="MaxFormatScale"/>).</summary>
    internal static string FractionFormat(int scale)
    {
        scale = Math.Clamp(scale, 0, MaxFormatScale);
        return scale == 0 ? "#,##0" : "#,##0." + new string('0', scale);
    }

    private static string UniqueSheetName(XLWorkbook workbook, string name)
    {
        bool Taken(string n) => workbook.Worksheets.Any(w => string.Equals(w.Name, n, StringComparison.OrdinalIgnoreCase));
        if (!Taken(name)) return name;
        for (var i = 2; ; i++)
        {
            var suffix = $" ({i})";
            var candidate = (name.Length + suffix.Length > 31 ? name[..(31 - suffix.Length)] : name) + suffix;
            if (!Taken(candidate)) return candidate;
        }
    }

    /// <summary>The rows of a list, read as the asynchronous sequence the writer takes.</summary>
    internal static async IAsyncEnumerable<IReadOnlyList<object?>> Async(IEnumerable<IReadOnlyList<object?>> rows,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
        }
        await Task.CompletedTask.ConfigureAwait(false);
    }

    [Flags]
    private enum ColumnKind { None = 0, Text = 1, Whole = 2, Fraction = 4, DateTime = 8, Date = 16, Bool = 32, Decimal = 64, Double = 128 }

    private static ColumnKind Set(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null:
                return ColumnKind.None;
            case DateTime dt:
                cell.SetValue(dt);
                return ColumnKind.DateTime;
            case DateTimeOffset dto:
                // A spreadsheet has no time zones: the moment is written in UTC.
                cell.SetValue(dto.UtcDateTime);
                return ColumnKind.DateTime;
            case DateOnly d:
                cell.SetValue(d.ToDateTime(TimeOnly.MinValue));
                return ColumnKind.Date;
            case decimal m:
                // Exact (the caller checked FitsADouble): a number a spreadsheet can calculate with.
                cell.SetValue((double)m);
                return ColumnKind.Fraction;
            case double or float:
                cell.SetValue(Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture));
                return ColumnKind.Fraction | ColumnKind.Double;
            case sbyte or byte or short or ushort or int or uint or long or ulong:
                cell.SetValue(Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture));
                return ColumnKind.Whole;
            case bool b:
                cell.SetValue(b);
                return ColumnKind.Bool;
            default:
                // SetValue(string) stores TEXT: "=1+1" stays the five characters it is.
                cell.SetValue(Limit(value.ToString() ?? ""));
                return ColumnKind.Text;
        }
    }

    private static string Limit(string text) => text.Length <= CellTextLimit ? text : text[..CellTextLimit];

    private static string SheetName(string? name)
    {
        var sb = new StringBuilder();
        foreach (var c in name ?? "")
            if (c is not (':' or '\\' or '/' or '?' or '*' or '[' or ']') && !char.IsControl(c)) sb.Append(c);
        var clean = sb.ToString().Trim().Trim('\'');
        if (clean.Length > 31) clean = clean[..31];
        return clean.Length == 0 ? "Data" : clean;
    }
}
