// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Asdamir.Tools.Commands;

/// <summary>
/// The rows of a free-mode seed, read out of the SQL Server seed script and written as PL/SQL calls.
/// </summary>
/// <remarks>
/// A free-mode app seeds about a thousand texts, its permissions and its settings. Their ONE source is the SQL
/// Server seed (<c>FreeModeManagementSeed.sbn</c> and its companions), where every row is a tuple of
/// <c>N'…'</c> literals on a line of its own — the form the seed audit already requires. The Oracle seed is
/// derived from those lines when the app is generated, so a row added for SQL Server is in the Oracle app
/// without a second edit, and the two cannot drift.
/// </remarks>
internal static class OracleSeed
{
    // One row: ( N'…', N'…' [, N'…' …] ) with an optional trailing comma / semicolon / comment. A quote inside
    // a literal is doubled. A bare 0 or 1 (a flag) is accepted between the literals.
    private static readonly Regex Row = new(
        @"^\s*\(\s*(?<cells>(?:N'(?:[^']|'')*'|[01])(?:\s*,\s*(?:N'(?:[^']|'')*'|[01]))*)\s*\)\s*[,;]?\s*(?:--.*)?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex Cell = new(@"N'(?<text>(?:[^']|'')*)'|(?<flag>[01])", RegexOptions.CultureInvariant);

    // Marks a cell that was a bare 0 / 1 in the script, so it is not taken for the TEXT '0' or '1' (a setting's
    // type code is the text N'1'; written as a number it would reach the column through a silent conversion).
    private const char Flag = '\u0001';

    /// <summary>Every row of the script, each as its cells: a text literal unquoted, a bare flag marked as one.</summary>
    /// <param name="tsql">A rendered SQL Server seed script.</param>
    public static List<string[]> Rows(string tsql)
    {
        var rows = new List<string[]>();
        foreach (var line in tsql.Split('\n'))
        {
            var match = Row.Match(line.TrimEnd('\r'));
            if (!match.Success) continue;
            rows.Add(Cell.Matches(match.Groups["cells"].Value)
                .Select(c => c.Groups["flag"].Success ? Flag + c.Groups["flag"].Value : c.Groups["text"].Value.Replace("''", "'", StringComparison.Ordinal))
                .ToArray());
        }
        return rows;
    }

    /// <summary>The text rows: three cells whose middle one is a culture (<c>tr-TR</c>).</summary>
    public static List<string[]> Texts(IEnumerable<string[]> rows)
        => rows.Where(r => r.Length == 3 && Regex.IsMatch(r[1], "^[a-z]{2}-[A-Z]{2}$")).ToList();

    /// <summary>
    /// A text as an Oracle literal: <c>N'…'</c> when it is plain ASCII, <c>UNISTR('…')</c> otherwise (each other
    /// character as its UTF-16 code units, so the script is read the same whatever the client's character set).
    /// </summary>
    /// <param name="text">The text. An empty one is refused: Oracle reads it as NULL.</param>
    public static string Literal(string text)
    {
        if (text.Length == 0) throw new ArgumentException("An empty text has no Oracle literal (Oracle reads '' as NULL).");
        var plain = true;
        foreach (var ch in text) if (ch > 126 || ch < 32 || ch == '\\') { plain = false; break; }
        if (plain) return "N'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";

        var sb = new StringBuilder("UNISTR('");
        foreach (var ch in text)
        {
            if (ch == '\'') sb.Append("''");
            else if (ch == '\\') sb.Append("\\\\");
            else if (ch is >= ' ' and <= '~') sb.Append(ch);
            else sb.Append('\\').Append(((int)ch).ToString("X4", CultureInfo.InvariantCulture));
        }
        return sb.Append("')").ToString();
    }

    /// <summary>
    /// The texts as PL/SQL blocks that write each one through <c>LocalizationResource_UpsertValue</c> — the same
    /// writer, category and author the SQL Server seed uses. Several blocks, so no one block grows without bound.
    /// </summary>
    /// <param name="texts">Rows of key, culture, value.</param>
    /// <param name="perBlock">Calls per block.</param>
    /// <param name="category">The texts' category, as the SQL Server seed names it.</param>
    /// <param name="updatedBy">Who the rows say wrote them.</param>
    /// <param name="onlyMissing">True: a text the app already has is left as it is.</param>
    public static string TextBlocks(IReadOnlyList<string[]> texts, int perBlock = 250, string category = "AppShell", string updatedBy = "onboarding", bool onlyMissing = false)
    {
        var sb = new StringBuilder();
        for (var start = 0; start < texts.Count; start += perBlock)
        {
            sb.Append("DECLARE\n")
              .Append("  PROCEDURE text(p_key NVARCHAR2, p_culture NVARCHAR2, p_value NVARCHAR2) IS\n")
              .Append(onlyMissing ? "    v_has NUMBER;\n" : "")
              .Append("  BEGIN\n")
              .Append(onlyMissing ? "    SELECT COUNT(*) INTO v_has FROM LocalizationResource WHERE Key = p_key AND Culture = p_culture;\n    IF v_has > 0 THEN RETURN; END IF;\n" : "")
              .Append("    LocalizationResource_UpsertValue(p_key => p_key, p_category => ").Append(Literal(category)).Append(", p_culture => p_culture,\n")
              .Append("      p_value => TO_NCLOB(p_value), p_updatedBy => ").Append(Literal(updatedBy)).Append(");\n")
              .Append("  END;\n")
              .Append("BEGIN\n");
            foreach (var t in texts.Skip(start).Take(perBlock))
                sb.Append("  text(").Append(Literal(t[0])).Append(", ").Append(Literal(t[1])).Append(", ").Append(Literal(t[2])).Append(");\n");
            sb.Append("END;\n/\n");
        }
        return sb.ToString().TrimEnd('\n');
    }

    /// <summary>The text rows as T-SQL <c>VALUES</c> tuples, for a SQL Server seed written from the same list.</summary>
    /// <param name="texts">Rows of key, culture, value.</param>
    public static string TsqlRows(IReadOnlyList<string[]> texts)
        => string.Join(",\n", texts.Select(t => "    (" + string.Join(", ", t.Select(c => "N'" + c.Replace("'", "''", StringComparison.Ordinal) + "'")) + ")")) + ";";

    /// <summary>One PL/SQL call per row: <c>name(cell, cell, …);</c>, an empty cell written as NULL.</summary>
    /// <param name="procedure">The local procedure the seed block declares.</param>
    /// <param name="rows">The rows.</param>
    public static string Calls(string procedure, IEnumerable<string[]> rows)
        => string.Join("\n", rows.Select(r => $"  {procedure}({string.Join(", ", r.Select(c => c.Length == 0 ? "NULL" : c[0] == Flag ? c[1..] : Literal(c)))});"));
}
