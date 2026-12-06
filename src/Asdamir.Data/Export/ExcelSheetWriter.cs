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
internal static class ExcelSheetWriter
{
    /// <summary>The longest text a cell holds; longer text is cut here.</summary>
    internal const int CellTextLimit = 32_767;

    /// <summary>Builds the workbook. The caller saves it and disposes it.</summary>
    /// <param name="headers">Column titles.</param>
    /// <param name="rows">Rows, one value per column; a shorter row is padded with empty cells.</param>
    /// <param name="sheetName">The sheet's name; characters Excel refuses are removed, 31 kept at most.</param>
    /// <param name="maxRows">The most data rows; one more calls <paramref name="tooLarge"/>.</param>
    /// <param name="tooLarge">Builds the exception thrown when there are more than <paramref name="maxRows"/> rows.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    internal static async Task<(XLWorkbook Workbook, int Rows)> BuildAsync(IReadOnlyList<string> headers,
        IAsyncEnumerable<IReadOnlyList<object?>> rows, string? sheetName, int maxRows, Func<int, Exception> tooLarge,
        CancellationToken cancellationToken)
    {
        var workbook = new XLWorkbook();
        try
        {
            var sheet = workbook.Worksheets.Add(SheetName(sheetName));

            for (var c = 0; c < headers.Count; c++)
                sheet.Cell(1, c + 1).SetValue(Limit(headers[c] ?? ""));

            // Which kinds of value each column held, so a format is set once per COLUMN (a style per cell is
            // what makes a large workbook heavy).
            var kinds = new ColumnKind[headers.Count];
            var written = 0;
            await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                if (written == maxRows) throw tooLarge(maxRows);
                written++;
                var count = Math.Min(headers.Count, row.Count);
                for (var c = 0; c < count; c++)
                    kinds[c] |= Set(sheet.Cell(written + 1, c + 1), row[c]);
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
                    // A column that only ever held one kind gets that kind's format; a mixed one is left general.
                    switch (kinds[c])
                    {
                        case ColumnKind.DateTime: column.Style.DateFormat.Format = "yyyy-mm-dd hh:mm"; break;
                        case ColumnKind.Date: column.Style.DateFormat.Format = "yyyy-mm-dd"; break;
                        case ColumnKind.Fraction: column.Style.NumberFormat.Format = "#,##0.00"; break;
                        case ColumnKind.Whole: column.Style.NumberFormat.Format = "#,##0"; break;
                    }
                    // Fitted to the header and the first rows only: measuring every row of a large sheet costs
                    // more than building it.
                    column.AdjustToContents(1, Math.Min(written + 1, 200), 6, 60);
                }
            }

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
    private enum ColumnKind { None = 0, Text = 1, Whole = 2, Fraction = 4, DateTime = 8, Date = 16, Bool = 32 }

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
            case decimal or double or float:
                cell.SetValue(Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture));
                return ColumnKind.Fraction;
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
