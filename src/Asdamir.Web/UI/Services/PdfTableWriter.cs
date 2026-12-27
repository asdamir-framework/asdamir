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
using SkiaSharp;

namespace Asdamir.Web.UI.Services;

/// <summary>
/// Writes one table as an A4 PDF: the title, a header band repeated on every page, text that wraps, page numbers.
/// </summary>
/// <remarks>
/// Drawn with SkiaSharp (MIT). The letters come from the Inter fonts embedded in this assembly, so Turkish and
/// Russian text looks the same on a server that has no fonts. A letter Inter does not have is drawn with a font of
/// the machine when it has one, and as an empty box otherwise. Text is laid out left to right, letter by letter:
/// scripts whose letters join or run right to left (Arabic, Hebrew) are not shaped.
/// </remarks>
internal static class PdfTableWriter
{
    private const float ShortSide = 595f, LongSide = 842f, Margin = 42f;
    private const float TitleSize = 16f, TextSize = 8f, LineHeight = 10.5f, CellPadding = 4f, FooterHeight = 20f;

    private static readonly SKColor Band = new(0x1E, 0x66, 0xC8), Rule = new(0xDD, 0xDD, 0xDD), Ink = new(0x22, 0x22, 0x22);
    private static readonly Lazy<SKTypeface> Regular = new(() => Load("Inter-Regular.ttf"));
    private static readonly Lazy<SKTypeface> SemiBold = new(() => Load("Inter-SemiBold.ttf"));

    /// <summary>One piece of a row that fits on one page: for each column, its lines.</summary>
    private sealed record Piece(string[][] Cells, float Height, bool EndsRow);

    public static byte[] Write(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows, string title, bool landscape = true)
    {
        var (width, height) = landscape ? (LongSide, ShortSide) : (ShortSide, LongSide);
        using var regular = NewFont(Regular.Value, TextSize);
        using var bold = NewFont(SemiBold.Value, TextSize);
        using var heading = NewFont(SemiBold.Value, TitleSize);

        var bodyWidth = width - 2 * Margin;
        var titleLines = Wrap(title, heading, bodyWidth);
        var firstTop = Margin + titleLines.Length * TitleSize * 1.3f + 6f;
        var bottom = height - Margin - FooterHeight;

        var columns = ColumnWidths(headers, rows, regular, bold, bodyWidth);
        // A header taller than a third of the page would leave no room for rows; it is cut there.
        var most = Math.Max(1, (int)((height / 3 - 2 * CellPadding) / LineHeight));
        var head = headers.Select((h, c) => Wrap(h, bold, columns[c] - 2 * CellPadding).Take(most).ToArray()).ToArray();
        var headHeight = headers.Count == 0 ? 0 : HeightOf(head);

        // Lay everything out first: the footer says how many pages there are.
        var pages = new List<List<Piece>> { new() };
        var room = bottom - firstTop - headHeight;
        foreach (var row in rows)
        {
            var rest = headers.Select((_, c) => Wrap(c < row.Count ? row[c] : "", regular, columns[c] - 2 * CellPadding)).ToArray();
            if (rest.Length == 0) break;
            var fullPage = bottom - Margin - headHeight;
            // A row that fits on a page of its own is never cut in two; one that does not is continued.
            if (HeightOf(rest) > room && (HeightOf(rest) <= fullPage || room < 2 * CellPadding + LineHeight))
            {
                pages.Add([]);
                room = fullPage;
            }
            while (true)
            {
                var lines = Math.Max(1, (int)((room - 2 * CellPadding + 0.01f) / LineHeight));
                var longest = rest.Max(c => c.Length);
                var piece = longest <= lines ? rest : [.. rest.Select(c => c.Take(lines).ToArray())];
                pages[^1].Add(new Piece(piece, HeightOf(piece), longest <= lines));
                room -= HeightOf(piece);
                if (longest <= lines) break;
                rest = [.. rest.Select(c => c.Skip(lines).ToArray())];
                pages.Add([]);
                room = fullPage;
            }
        }

        using var buffer = new MemoryStream();
        using (var document = SKDocument.CreatePdf(buffer, new SKDocumentPdfMetadata { Title = title, Creator = "Asdamir", Creation = DateTime.UtcNow }))
        {
            using var ink = Paint(Ink);
            using var white = Paint(SKColors.White);
            using var band = Paint(Band);
            using var rule = Paint(Rule);
            for (var p = 0; p < pages.Count; p++)
            {
                var canvas = document.BeginPage(width, height);
                var y = Margin;
                if (p == 0)
                {
                    foreach (var line in titleLines)
                    {
                        Draw(canvas, line, Margin, y + TitleSize, heading, band);
                        y += TitleSize * 1.3f;
                    }
                    y = firstTop;
                }
                if (headers.Count > 0)
                {
                    canvas.DrawRect(Margin, y, bodyWidth, headHeight, band);
                    DrawCells(canvas, head, columns, y, bold, white);
                    y += headHeight;
                }
                foreach (var piece in pages[p])
                {
                    DrawCells(canvas, piece.Cells, columns, y, regular, ink);
                    y += piece.Height;
                    if (piece.EndsRow) canvas.DrawRect(Margin, y - 0.5f, bodyWidth, 0.5f, rule);
                }
                // No word: the numbers read the same in every language.
                var number = $"{p + 1} / {pages.Count}";
                Draw(canvas, number, (width - Measure(number, regular)) / 2, height - Margin, regular, ink);
                document.EndPage();
            }
            document.Close();
        }
        return buffer.ToArray();
    }

    private static float HeightOf(string[][] cells) => Math.Max(1, cells.Max(c => c.Length)) * LineHeight + 2 * CellPadding;

    private static void DrawCells(SKCanvas canvas, string[][] cells, float[] columns, float top, SKFont font, SKPaint paint)
    {
        var x = Margin;
        for (var c = 0; c < cells.Length; x += columns[c++])
            for (var i = 0; i < cells[c].Length; i++)
                Draw(canvas, cells[c][i], x + CellPadding, top + CellPadding + TextSize + i * LineHeight, font, paint);
    }

    /// <summary>Shares the width out by what the columns hold: a short one gets what it needs, long ones divide the rest.</summary>
    private static float[] ColumnWidths(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows, SKFont regular, SKFont bold, float total)
    {
        if (headers.Count == 0) return [];
        var wanted = new float[headers.Count];
        for (var c = 0; c < wanted.Length; c++)
        {
            wanted[c] = Measure(Clean(headers[c]), bold);
            // The first rows are enough to share the width out; every row is wrapped to the result.
            for (var r = 0; r < rows.Count && r < 500; r++)
                if (c < rows[r].Count && rows[r][c].Length > 0)
                    wanted[c] = Math.Max(wanted[c], rows[r][c].Length > 200 ? total : Measure(Clean(rows[r][c]), regular));
            wanted[c] += 2 * CellPadding + 1;
        }

        var widths = new float[wanted.Length];
        var open = Enumerable.Range(0, wanted.Length).ToList();
        var left = total;
        while (open.Count > 0)
        {
            var share = left / open.Count;
            var small = open.Where(c => wanted[c] <= share).ToList();
            if (small.Count == 0) { foreach (var c in open) widths[c] = share; return widths; }
            foreach (var c in small) { widths[c] = wanted[c]; left -= wanted[c]; open.Remove(c); }
        }
        // Everything fits: what is left over is divided evenly, so that the table fills the page.
        for (var c = 0; c < widths.Length; c++) widths[c] += left / widths.Length;
        return widths;
    }

    /// <summary>Breaks a text into lines at spaces, and inside a word only when the word alone is too wide.</summary>
    private static string[] Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = "";
            foreach (var word in Clean(paragraph).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var longer = line.Length == 0 ? word : line + " " + word;
                if (Measure(longer, font) <= width) { line = longer; continue; }
                if (line.Length > 0) lines.Add(line);
                line = word;
                while (line.Length > 0 && Measure(line, font) > width)
                {
                    var fits = Fitting(line, font, width);
                    if (fits >= line.Length) break;
                    lines.Add(line[..fits]);
                    line = line[fits..];
                }
            }
            lines.Add(line);
        }
        return [.. lines];
    }

    /// <summary>How many characters of a word fit; at least one letter, and never half of a surrogate pair.</summary>
    private static int Fitting(string word, SKFont font, float width)
    {
        var used = 0f;
        var at = 0;
        foreach (var rune in word.EnumerateRunes())
        {
            used += Measure(rune.ToString(), font);
            if (used > width && at > 0) break;
            at += rune.Utf16SequenceLength;
        }
        return at;
    }

    private static string Clean(string text)
    {
        if (!text.Any(c => char.IsControl(c) || char.IsSurrogate(c))) return text;
        var clean = new StringBuilder(text.Length);
        // EnumerateRunes turns a lone surrogate into U+FFFD, so nothing broken reaches the drawing library.
        foreach (var rune in text.EnumerateRunes())
            if (!Rune.IsControl(rune)) clean.Append(rune.ToString());
            else if (rune.Value is '\t' or '\n' or '\r') clean.Append(' ');
        return clean.ToString();
    }

    private static float Measure(string text, SKFont font)
    {
        if (font.ContainsGlyphs(text)) return font.MeasureText(text);
        var width = 0f;
        foreach (var (run, typeface) in Runs(text, font))
        {
            using var other = NewFont(typeface, font.Size);
            width += other.MeasureText(run);
        }
        return width;
    }

    private static void Draw(SKCanvas canvas, string text, float x, float y, SKFont font, SKPaint paint)
    {
        if (text.Length == 0) return;
        if (font.ContainsGlyphs(text)) { canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint); return; }
        foreach (var (run, typeface) in Runs(text, font))
        {
            using var other = NewFont(typeface, font.Size);
            canvas.DrawText(run, x, y, SKTextAlign.Left, other, paint);
            x += other.MeasureText(run);
        }
    }

    /// <summary>Splits a text into runs of one font: ours, or the machine's for a letter ours does not have.</summary>
    private static List<(string Text, SKTypeface Typeface)> Runs(string text, SKFont font)
    {
        var runs = new List<(string Text, SKTypeface Typeface)>();
        foreach (var rune in text.EnumerateRunes())
        {
            var typeface = font.ContainsGlyph(rune.Value) ? font.Typeface! : SKFontManager.Default.MatchCharacter(rune.Value) ?? font.Typeface!;
            if (runs.Count > 0 && runs[^1].Typeface.Handle == typeface.Handle) runs[^1] = (runs[^1].Text + rune, typeface);
            else runs.Add((rune.ToString(), typeface));
        }
        return runs;
    }

    private static SKPaint Paint(SKColor color) => new() { Color = color, IsAntialias = true };

    private static SKFont NewFont(SKTypeface typeface, float size) => new(typeface, size) { Subpixel = true, Hinting = SKFontHinting.None, LinearMetrics = true };

    private static SKTypeface Load(string name)
    {
        using var stream = typeof(PdfTableWriter).Assembly.GetManifestResourceStream("Asdamir.Web.PdfFonts." + name)
            ?? throw new InvalidOperationException($"The font '{name}' is not embedded in Asdamir.Web.");
        using var data = SKData.Create(stream);
        return SKTypeface.FromData(data) ?? throw new InvalidOperationException($"The font '{name}' could not be read.");
    }
}
