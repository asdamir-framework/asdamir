// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using Asdamir.Core.Export;
using ClosedXML.Excel;

namespace Asdamir.Data.Export;

/// <summary>Settings of an Excel export.</summary>
public sealed class ExcelExportOptions
{
    /// <summary>The most data rows an Excel export may hold by default.</summary>
    public const int DefaultMaxRows = 50_000;

    /// <summary>The most data rows one worksheet can hold (Excel's limit, less the header row).</summary>
    public const int SheetRowLimit = 1_048_575;

    /// <summary>The worksheet's name. Characters Excel refuses are removed; at most 31 are kept.</summary>
    public string SheetName { get; set; } = "Data";

    /// <summary>
    /// The most data rows written. One more row than this throws <see cref="ExportTooLargeException"/> and
    /// nothing is written to the destination. An Excel file is built in memory as a whole — the memory it
    /// takes grows with the rows (measured with twelve columns: about 325 MB for 100,000 rows, 1 GB for
    /// 500,000) — so the default, 50,000, is deliberately far below what a worksheet can hold; offer
    /// CSV (<see cref="TabularExport.WriteCsvAsync(Stream, IReadOnlyList{string}, IAsyncEnumerable{IReadOnlyList{object}}, CancellationToken)"/>,
    /// which is written row by row) for anything larger. Values above <see cref="SheetRowLimit"/> are
    /// treated as that limit.
    /// </summary>
    public int MaxRows { get; set; } = DefaultMaxRows;
}

/// <summary>An Excel export was asked for more rows than <see cref="ExcelExportOptions.MaxRows"/> allows.</summary>
public sealed class ExportTooLargeException : Exception
{
    /// <summary>The limit that was exceeded.</summary>
    public int MaxRows { get; }

    /// <summary>Creates the exception.</summary>
    /// <param name="maxRows">The limit that was exceeded.</param>
    public ExportTooLargeException(int maxRows)
        : base($"The export holds more than {maxRows} rows, the most an Excel file is produced for here. Narrow the selection or export as CSV.")
        => MaxRows = maxRows;
}

/// <summary>
/// Writes rows as a file an API can answer with: CSV, row by row as the rows arrive, or an Excel workbook.
/// For the API tier (a Gateway) — the tier that owns the data. A page then hands the answer to the browser
/// with <c>IFileDownloadService</c> (Asdamir.Web).
/// </summary>
/// <remarks>
/// <para><b>CSV</b> is written as the rows are read: memory does not grow with the row count, so it is the
/// format for large exports. UTF-8 with a byte-order mark (spreadsheets then read Turkish and Cyrillic
/// letters correctly), RFC 4180 quoting, text that would run as a formula defused
/// (<see cref="CsvCell.NeutralizeFormula"/>).</para>
/// <para><b>Excel</b> gives typed cells (numbers, dates and booleans stay what they are), a header row that
/// stays in view, a filter and fitted columns — and is built in memory before a single byte is written,
/// hence <see cref="ExcelExportOptions.MaxRows"/>. Text is stored as text: a value starting with <c>=</c>
/// is not a formula in the file.</para>
/// </remarks>
public static class TabularExport
{
    /// <summary>The media type of an Excel workbook.</summary>
    public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>The media type of the CSV this class writes.</summary>
    public const string CsvContentType = "text/csv; charset=utf-8";

    private const int ExcelCellTextLimit = 32_767;

    /// <summary>
    /// A <c>Content-Disposition</c> value that names the file for a download, in both spellings: a plain
    /// ASCII name for old clients and <c>filename*</c> carrying the real letters.
    /// </summary>
    /// <param name="fileName">The file's name, with its extension.</param>
    public static string ContentDisposition(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var ascii = new StringBuilder(fileName.Length);
        foreach (var c in fileName)
            ascii.Append(c is >= ' ' and <= '~' and not ('"' or '\\' or '/' or ';') ? c : '_');
        return new ContentDispositionHeaderValue("attachment") { FileName = ascii.ToString(), FileNameStar = fileName }.ToString();
    }

    /// <summary>Writes the rows as CSV, each row as it is read.</summary>
    /// <param name="destination">Where the file goes (a response body). Not closed.</param>
    /// <param name="headers">The column titles; one per column.</param>
    /// <param name="rows">The rows, each with one value per column. A shorter row is padded with empty cells.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The number of data rows written.</returns>
    public static async Task<long> WriteCsvAsync(Stream destination, IReadOnlyList<string> headers,
        IAsyncEnumerable<IReadOnlyList<object?>> rows, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);

        // leaveOpen: the destination is the caller's. The writer adds the byte-order mark itself.
        await using var writer = new StreamWriter(destination, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), 64 * 1024, leaveOpen: true);
        var line = new StringBuilder(256);

        AppendLine(line, headers, headers.Count);
        await writer.WriteAsync(line, cancellationToken).ConfigureAwait(false);

        long written = 0;
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            line.Clear();
            AppendLine(line, row, headers.Count);
            await writer.WriteAsync(line, cancellationToken).ConfigureAwait(false);
            written++;
        }

        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return written;
    }

    /// <inheritdoc cref="WriteCsvAsync(Stream, IReadOnlyList{string}, IAsyncEnumerable{IReadOnlyList{object}}, CancellationToken)"/>
    public static Task<long> WriteCsvAsync(Stream destination, IReadOnlyList<string> headers,
        IEnumerable<IReadOnlyList<object?>> rows, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return WriteCsvAsync(destination, headers, Async(rows, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Writes the rows as an Excel workbook with one worksheet. The workbook is completed before anything is
    /// written, so a failure (too many rows, a cancelled read) leaves the destination untouched.
    /// </summary>
    /// <param name="destination">Where the file goes (a response body). Need not be seekable. Not closed.</param>
    /// <param name="headers">The column titles; one per column.</param>
    /// <param name="rows">The rows, each with one value per column. A shorter row is padded with empty cells.</param>
    /// <param name="options">Sheet name and row limit; defaults when <c>null</c>.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The number of data rows written.</returns>
    /// <exception cref="ExportTooLargeException">There are more rows than <see cref="ExcelExportOptions.MaxRows"/>.</exception>
    public static async Task<int> WriteExcelAsync(Stream destination, IReadOnlyList<string> headers,
        IAsyncEnumerable<IReadOnlyList<object?>> rows, ExcelExportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        options ??= new ExcelExportOptions();
        var maxRows = Math.Clamp(options.MaxRows, 0, ExcelExportOptions.SheetRowLimit);

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(SheetName(options.SheetName));

        for (var c = 0; c < headers.Count; c++)
            sheet.Cell(1, c + 1).SetValue(Limit(headers[c] ?? ""));

        // Which kinds of value each column held, so a format is set once per COLUMN (a style per cell is
        // what makes a large workbook heavy).
        var kinds = new ColumnKind[headers.Count];
        var written = 0;
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (written == maxRows) throw new ExportTooLargeException(maxRows);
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

        workbook.Properties.Title = options.SheetName;
        workbook.Properties.Created = DateTime.UtcNow;

        // Saved to a file that deletes itself, then copied: saving needs a seekable stream and writes
        // synchronously, and a response body is neither seekable nor allowed synchronous writes.
        await using var file = new FileStream(Path.Combine(Path.GetTempPath(), "asd-export-" + Guid.NewGuid().ToString("N") + ".xlsx"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        workbook.SaveAs(file);
        file.Position = 0;
        await file.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
        return written;
    }

    /// <inheritdoc cref="WriteExcelAsync(Stream, IReadOnlyList{string}, IAsyncEnumerable{IReadOnlyList{object}}, ExcelExportOptions, CancellationToken)"/>
    public static Task<int> WriteExcelAsync(Stream destination, IReadOnlyList<string> headers,
        IEnumerable<IReadOnlyList<object?>> rows, ExcelExportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return WriteExcelAsync(destination, headers, Async(rows, cancellationToken), options, cancellationToken);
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

    /// <summary>A cell holds at most 32,767 characters; a longer text is cut there.</summary>
    private static string Limit(string text) => text.Length <= ExcelCellTextLimit ? text : text[..ExcelCellTextLimit];

    private static string SheetName(string? name)
    {
        var sb = new StringBuilder();
        foreach (var c in name ?? "")
            if (c is not (':' or '\\' or '/' or '?' or '*' or '[' or ']') && !char.IsControl(c)) sb.Append(c);
        var clean = sb.ToString().Trim().Trim('\'');
        if (clean.Length > 31) clean = clean[..31];
        return clean.Length == 0 ? "Data" : clean;
    }

    private static void AppendLine(StringBuilder line, IReadOnlyList<object?> values, int columns)
    {
        for (var c = 0; c < columns; c++)
        {
            if (c > 0) line.Append(',');
            line.Append(CsvCell.Quote(c < values.Count ? values[c] : null));
        }
        line.Append("\r\n");
    }

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Async(IEnumerable<IReadOnlyList<object?>> rows,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
        }
        await Task.CompletedTask.ConfigureAwait(false);
    }
}
