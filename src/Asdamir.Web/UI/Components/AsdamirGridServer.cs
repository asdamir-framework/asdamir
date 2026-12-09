// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

namespace Asdamir.Web.UI.Components;

/// <summary>
/// What <see cref="AsdamirGrid{TItem}"/> asks its <c>ItemsProvider</c> for in server mode: one page of the
/// result the user is looking at. The API applies the search and the sort and answers with that page and the
/// total, so the browser never holds more than a page.
/// </summary>
/// <param name="Offset">How many rows of the result to skip (0 for the first page).</param>
/// <param name="Count">How many rows to return — the grid's page size.</param>
/// <param name="Search">The text in the grid's search box, trimmed; null when empty.</param>
/// <param name="SortKey">The <see cref="AsdamirGridColumn{TItem}.SortKey"/> of the column the user sorted by; null when unsorted.</param>
/// <param name="SortDescending">Whether that sort is descending.</param>
public sealed record GridRequest(int Offset, int Count, string? Search, string? SortKey, bool SortDescending);

/// <summary>One page of a server-side result, as an <c>ItemsProvider</c> answers.</summary>
/// <typeparam name="TItem">Row model type.</typeparam>
/// <param name="Items">The rows of the page (at most <see cref="GridRequest.Count"/>).</param>
/// <param name="Total">How many rows the WHOLE result has — the pager and the footer count from it.</param>
public sealed record GridPage<TItem>(IReadOnlyList<TItem> Items, int Total);

/// <summary>The file formats a server-mode grid asks its <c>ExportProvider</c> for.</summary>
public enum GridExportFormat
{
    /// <summary>A CSV file — no row limit; what a large result is exported as.</summary>
    Csv = 0,

    /// <summary>An Excel workbook — limited in rows (an API answers <see cref="GridExportTooLargeException"/> above it).</summary>
    Excel = 1,
}

/// <summary>
/// What a server-mode grid asks its <c>ExportProvider</c> for: the WHOLE result under the user's current
/// search and sort — never the page on screen, which would be a silently incomplete file.
/// </summary>
/// <param name="Format">CSV or Excel.</param>
/// <param name="Search">The search box's text, trimmed; null when empty.</param>
/// <param name="SortKey">The sorted column's <see cref="AsdamirGridColumn{TItem}.SortKey"/>; null when unsorted.</param>
/// <param name="SortDescending">Whether that sort is descending.</param>
public sealed record GridExportRequest(GridExportFormat Format, string? Search, string? SortKey, bool SortDescending);

/// <summary>A file an <c>ExportProvider</c> produced (typically an API's answer, written with <c>TabularExport</c>).</summary>
/// <param name="Content">The file's bytes. The grid reads it to the end and disposes it.</param>
/// <param name="FileName">The name the browser saves it under, with its extension.</param>
/// <param name="ContentType">Its media type.</param>
public sealed record GridExportFile(Stream Content, string FileName, string ContentType);

/// <summary>
/// Thrown by an <c>ExportProvider</c> when the result holds more rows than an Excel file is made for (an API
/// answering <c>ExportTooLargeException</c>). The grid shows a message offering the same export as CSV.
/// </summary>
public sealed class GridExportTooLargeException : Exception
{
    /// <summary>The row limit that was exceeded, when known.</summary>
    public int? MaxRows { get; }

    /// <summary>Creates the exception.</summary>
    /// <param name="maxRows">The row limit that was exceeded, when known.</param>
    public GridExportTooLargeException(int? maxRows = null)
        : base(maxRows is int n ? $"The result holds more than {n} rows, the most an Excel file is made for." : "The result holds more rows than an Excel file is made for.")
        => MaxRows = maxRows;
}
