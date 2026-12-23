// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

namespace Asdamir.Web.UI.Services;

/// <summary>
/// Told each time an <c>AsdamirGrid</c> hands its data to the user: a copy to the clipboard, a print, or a
/// CSV / Excel / PDF file. Register ONE implementation to record exports for every grid of the app — an audit
/// entry, a metric — without wiring anything on a page. Optional: with none registered the grid tells nobody.
/// <para>The grid calls it after the export succeeded, on the server (the circuit), so the user cannot skip
/// it; an exception it throws is logged and never undoes the export.</para>
/// </summary>
public interface IGridExportObserver
{
    /// <summary>Called once per successful export.</summary>
    /// <param name="notice">What was exported.</param>
    /// <param name="ct">Cancellation token.</param>
    Task ExportedAsync(GridExportNotice notice, CancellationToken ct = default);
}

/// <summary>One export a grid made.</summary>
/// <param name="Format">How it left: <c>copy</c>, <c>print</c>, <c>csv</c>, <c>excel</c> or <c>pdf</c>.</param>
/// <param name="RowCount">The number of data rows handed over; null when the file was produced by the page's
/// own <c>ExportProvider</c> (server mode) and the grid never held the rows.</param>
/// <param name="FileName">The grid's export file name without its extension (<c>ExportFileName</c>).</param>
/// <param name="SheetName">The grid's sheet / print title.</param>
/// <param name="Columns">The titles of the exported columns.</param>
public sealed record GridExportNotice(string Format, int? RowCount, string FileName, string SheetName, IReadOnlyList<string> Columns);
