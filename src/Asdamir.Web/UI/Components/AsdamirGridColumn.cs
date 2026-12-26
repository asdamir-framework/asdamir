// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using Microsoft.AspNetCore.Components;

namespace Asdamir.Web.UI.Components;

/// <summary>
/// Optional column descriptor for <see cref="AsdamirGrid{TItem}"/>. When a caller supplies a
/// <c>Columns</c> list, the grid renders its own header + data cells from these descriptors, which
/// unlocks built-in <b>sorting</b> (per <see cref="Sortable"/> column, via <see cref="Value"/>) and
/// <b>export, copy and print</b> (via <see cref="Value"/>). A cell that needs markup (a status pill, a link)
/// sets <see cref="Template"/>; its data stays <see cref="Value"/>. A grid given only
/// <c>HeaderTemplate</c>/<c>RowTemplate</c> has no columns to sort or export by, so it shows neither.
/// </summary>
/// <typeparam name="TItem">Row model type.</typeparam>
public sealed class AsdamirGridColumn<TItem>
{
    /// <summary>Header label.</summary>
    public string Title { get; set; } = "";

    /// <summary>
    /// Value accessor — the single source for sorting, Excel export and (by default) the rendered
    /// cell text. Keep it cheap; it can be called once per row per render/sort/export.
    /// </summary>
    public Func<TItem, object?> Value { get; set; } = _ => null;

    /// <summary>
    /// Optional cell-text override (e.g. an em-dash for empty values). Falls back to
    /// <c>Value(item)?.ToString()</c>. Does not affect sort/export, which always use <see cref="Value"/>.
    /// </summary>
    public Func<TItem, string>? Display { get; set; }

    /// <summary>
    /// <see cref="Value"/> is an INSTANT (a <see cref="DateTime"/> in UTC). The cell, the search and every export,
    /// copy and print then use its time in the display zone (<c>DisplayTime</c>), and the exported header names that
    /// zone — a file has no page around it to say so. The cell is written with <see cref="InstantFormat"/> unless
    /// <see cref="Display"/> or <see cref="Template"/> is set. Leave it off for a business date, which has no zone.
    /// A file written by the server (<c>ExportProvider</c>) is the server's to label.
    /// </summary>
    public bool IsInstant { get; set; }

    /// <summary>How the cell of an <see cref="IsInstant"/> column is written.</summary>
    public string InstantFormat { get; set; } = "dd.MM.yyyy HH:mm:ss";

    /// <summary>
    /// Optional cell markup (Web 2.16.0) — a status pill, a link to the row's detail page, a formatted amount.
    /// It decides only how the cell LOOKS: search, sorting, export, copy and print keep using
    /// <see cref="Value"/>, so a file carries the value and never the markup. When set, <see cref="Display"/>
    /// and <see cref="Mono"/> are not used for the cell; <see cref="CssClass"/> still applies to it.
    /// </summary>
    public RenderFragment<TItem>? Template { get; set; }

    /// <summary>When true the header is clickable and toggles ascending/descending sort on this column.</summary>
    public bool Sortable { get; set; }

    /// <summary>
    /// The name a SERVER sorts this column by (a grid with an <c>ItemsProvider</c> sends it in
    /// <see cref="GridRequest.SortKey"/>; the API maps it to its own column, never interpolates it). In
    /// server mode a column without one is not sortable, whatever <see cref="Sortable"/> says — its title is
    /// localized text, not a name an API can sort by. Unused in in-memory mode, which sorts by <see cref="Value"/>.
    /// </summary>
    public string? SortKey { get; set; }

    /// <summary>When false the column is omitted from Excel export (e.g. an actions column).</summary>
    public bool Exportable { get; set; } = true;

    /// <summary>Render the cell value in a monospace <c>&lt;code&gt;</c> wrapper.</summary>
    public bool Mono { get; set; }

    /// <summary>
    /// Optional CSS class for the column (e.g. "num", "wrap", "cell-long"). It always reaches the header
    /// <c>&lt;th&gt;</c>; it reaches the <c>&lt;td&gt;</c> only when the grid draws the row from <see cref="AsdamirGrid{TItem}.Columns"/>.
    /// A grid given a <c>RowTemplate</c> draws its own cells, so the template puts the class on its <c>&lt;td&gt;</c>
    /// itself — setting it here then changes only the header (measured on nine console pages, 2026-12-15).
    /// <c>cell-long</c> (Web 2.20.0) lets a long value with no space in it wrap instead of widening the table.
    /// </summary>
    public string? CssClass { get; set; }
}
