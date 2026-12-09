// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Net.Http.Headers;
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

    /// <summary>
    /// A number format per column, by 0-based column index (<c>"#,##0.0000"</c>, <c>"0.00%"</c>), overriding
    /// the one derived from the values. Without an entry a column of <see cref="decimal"/>s shows as many
    /// decimal places as its values carry (a <c>decimal(19,4)</c> amount shows four, at most ten); a column
    /// holding a <see cref="double"/> shows two; whole numbers none.
    /// </summary>
    public IDictionary<int, string> NumberFormats { get; } = new Dictionary<int, string>();

    /// <summary>
    /// What happens to a <see cref="decimal"/> a spreadsheet cannot store exactly. Excel keeps a number as an
    /// IEEE 754 double — about 15 significant digits — so <c>123456789012345.6789</c> would be stored, and
    /// shown, as <c>123456789012346</c>. Never rounded silently: <see cref="UnrepresentableDecimal.WriteAsText"/>
    /// (the default) writes the digits as a text cell; <see cref="UnrepresentableDecimal.Refuse"/> throws
    /// <see cref="ExportPrecisionException"/> and writes nothing.
    /// </summary>
    public UnrepresentableDecimal UnrepresentableDecimals { get; set; } = UnrepresentableDecimal.WriteAsText;

    /// <summary>
    /// The culture a decimal written as TEXT (<see cref="UnrepresentableDecimal.WriteAsText"/>) is spelled in. A
    /// number cell is shown in the reader's own Excel language; a text cell shows exactly what was written, so
    /// the two can look different side by side. Null (the default): invariant and ungrouped —
    /// <c>123456789012345.6789</c>, the same on every machine and parseable back. A culture: grouped with that
    /// culture's separators, every digit kept — with <c>tr-TR</c>, <c>123.456.789.012.345,6789</c>, as the
    /// number cells beside it read in Turkish Excel. Set it when the file's readers share one language.
    /// </summary>
    public System.Globalization.CultureInfo? TextCulture { get; set; }
}

/// <summary>What an Excel export does with a <see cref="decimal"/> a spreadsheet number cannot hold exactly.</summary>
public enum UnrepresentableDecimal
{
    /// <summary>Write the digits as a text cell: nothing is lost, but a spreadsheet does not calculate with it.</summary>
    WriteAsText = 0,

    /// <summary>Refuse the export with <see cref="ExportPrecisionException"/>; nothing is written.</summary>
    Refuse = 1,
}

/// <summary>A <see cref="decimal"/> could not be stored exactly as a spreadsheet number and the export refuses rounding.</summary>
public sealed class ExportPrecisionException : Exception
{
    /// <summary>The data row (1 = the first row under the header).</summary>
    public int Row { get; }

    /// <summary>The column (1 = the first).</summary>
    public int Column { get; }

    /// <summary>The value that does not fit.</summary>
    public decimal Value { get; }

    /// <summary>Creates the exception.</summary>
    /// <param name="row">The data row (1 = the first row under the header).</param>
    /// <param name="column">The column (1 = the first).</param>
    /// <param name="value">The value that does not fit.</param>
    public ExportPrecisionException(int row, int column, decimal value)
        : base($"Row {row}, column {column}: {value} has more significant digits than a spreadsheet number keeps (about 15). Export as CSV, or write such values as text.")
        => (Row, Column, Value) = (row, column, value);
}

/// <summary>One worksheet of a workbook written by <see cref="TabularExport.WriteExcelWorkbookAsync"/>.</summary>
/// <param name="Name">The sheet's name. Characters Excel refuses are removed, at most 31 are kept, and a name
/// already used in the workbook gets " (2)", " (3)" … appended.</param>
/// <param name="Headers">The column titles; one per column.</param>
/// <param name="Rows">The rows, each with one value per column.</param>
/// <param name="NumberFormats">A number format per column of this sheet (0-based), as <see cref="ExcelExportOptions.NumberFormats"/>.</param>
public sealed record ExcelSheet(string Name, IReadOnlyList<string> Headers, IAsyncEnumerable<IReadOnlyList<object?>> Rows,
    IReadOnlyDictionary<int, string>? NumberFormats = null);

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
        return WriteCsvAsync(destination, headers, ExcelSheetWriter.Async(rows, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Writes the rows as an Excel workbook with one worksheet. The workbook is completed before anything is
    /// written, so a failure (too many rows, a cancelled read) leaves the destination untouched.
    /// </summary>
    /// <param name="destination">Where the file goes (a response body). Need not be seekable. Not closed.</param>
    /// <param name="headers">The column titles; one per column.</param>
    /// <param name="rows">The rows, each with one value per column. A shorter row is padded with empty cells.</param>
    /// <param name="options">Sheet name, row limit, column number formats and the treatment of decimals a
    /// spreadsheet number cannot hold; defaults when <c>null</c>.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The number of data rows written.</returns>
    /// <exception cref="ExportTooLargeException">There are more rows than <see cref="ExcelExportOptions.MaxRows"/>.</exception>
    /// <exception cref="ExportPrecisionException">A decimal does not fit a spreadsheet number and
    /// <see cref="ExcelExportOptions.UnrepresentableDecimals"/> is <see cref="UnrepresentableDecimal.Refuse"/>.</exception>
    public static async Task<int> WriteExcelAsync(Stream destination, IReadOnlyList<string> headers,
        IAsyncEnumerable<IReadOnlyList<object?>> rows, ExcelExportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        options ??= new ExcelExportOptions();
        var maxRows = Math.Clamp(options.MaxRows, 0, ExcelExportOptions.SheetRowLimit);

        // The workbook is built by ExcelSheetWriter — the same code the grid's export menu (Asdamir.Web) runs.
        var (workbook, written) = await ExcelSheetWriter.BuildAsync(headers, rows, options.SheetName, maxRows,
            limit => new ExportTooLargeException(limit), cancellationToken,
            Numbers(options, options.NumberFormats.Count == 0 ? null : new Dictionary<int, string>(options.NumberFormats)),
            (row, column, value) => new ExportPrecisionException(row, column, value)).ConfigureAwait(false);
        using var _ = workbook;
        await SaveAsync(workbook, destination, cancellationToken).ConfigureAwait(false);
        return written;
    }

    /// <summary>
    /// Writes several worksheets into one Excel workbook — each with its own headers and rows (a report's
    /// summary, its matches and its exceptions). Like <see cref="WriteExcelAsync(Stream, IReadOnlyList{string}, IAsyncEnumerable{IReadOnlyList{object}}, ExcelExportOptions, CancellationToken)"/>
    /// the workbook is completed before anything is written. <see cref="ExcelExportOptions.MaxRows"/> limits the
    /// rows of ALL sheets together (the workbook is built in memory as a whole);
    /// <see cref="ExcelExportOptions.SheetName"/> and <see cref="ExcelExportOptions.NumberFormats"/> are not used —
    /// each <see cref="ExcelSheet"/> carries its own.
    /// </summary>
    /// <param name="destination">Where the file goes. Need not be seekable. Not closed.</param>
    /// <param name="sheets">The worksheets, in order. At least one.</param>
    /// <param name="options">Row limit and the treatment of unrepresentable decimals; defaults when <c>null</c>.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The number of data rows written, all sheets together.</returns>
    /// <exception cref="ExportTooLargeException">The sheets hold more rows together than <see cref="ExcelExportOptions.MaxRows"/>.</exception>
    public static async Task<int> WriteExcelWorkbookAsync(Stream destination, IReadOnlyList<ExcelSheet> sheets,
        ExcelExportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(sheets);
        if (sheets.Count == 0) throw new ArgumentException("A workbook needs at least one sheet.", nameof(sheets));
        options ??= new ExcelExportOptions();
        var maxRows = Math.Clamp(options.MaxRows, 0, ExcelExportOptions.SheetRowLimit);

        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var written = 0;
        foreach (var sheet in sheets)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            var total = written;
            written += await ExcelSheetWriter.AddSheetAsync(workbook, sheet.Headers, sheet.Rows, sheet.Name, maxRows - total,
                _ => new ExportTooLargeException(maxRows), Numbers(options, sheet.NumberFormats),
                (row, column, value) => new ExportPrecisionException(row, column, value), cancellationToken).ConfigureAwait(false);
        }
        workbook.Properties.Created = DateTime.UtcNow;
        await SaveAsync(workbook, destination, cancellationToken).ConfigureAwait(false);
        return written;
    }

    private static ExcelNumberSettings Numbers(ExcelExportOptions options, IReadOnlyDictionary<int, string>? formats)
        => new(formats, options.UnrepresentableDecimals == UnrepresentableDecimal.Refuse, options.TextCulture);

    // Saved to a file that deletes itself, then copied: saving needs a seekable stream and writes
    // synchronously, and a response body is neither seekable nor allowed synchronous writes.
    private static async Task SaveAsync(ClosedXML.Excel.XLWorkbook workbook, Stream destination, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(Path.Combine(Path.GetTempPath(), "asd-export-" + Guid.NewGuid().ToString("N") + ".xlsx"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        workbook.SaveAs(file);
        file.Position = 0;
        await file.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc cref="WriteExcelAsync(Stream, IReadOnlyList{string}, IAsyncEnumerable{IReadOnlyList{object}}, ExcelExportOptions, CancellationToken)"/>
    public static Task<int> WriteExcelAsync(Stream destination, IReadOnlyList<string> headers,
        IEnumerable<IReadOnlyList<object?>> rows, ExcelExportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return WriteExcelAsync(destination, headers, ExcelSheetWriter.Async(rows, cancellationToken), options, cancellationToken);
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
}
