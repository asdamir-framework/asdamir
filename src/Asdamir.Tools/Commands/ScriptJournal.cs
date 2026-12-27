// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Text.RegularExpressions;

namespace Asdamir.Tools.Commands;

/// <summary>What <c>db apply</c> does with one script, given what the journal says.</summary>
internal enum JournalAnswer
{
    /// <summary>Not applied yet: run it.</summary>
    Run,

    /// <summary>Applied, with this content.</summary>
    Applied,

    /// <summary>Applied with other content: an applied script is never run again.</summary>
    AppliedThenChanged,

    /// <summary>A script of this name was applied before the journal knew apps, with other content: it may have been another app's.</summary>
    PerhapsAnotherApps,
}

/// <summary>
/// The name a script has in the journal. A migration folder belongs to one database, so the file name is enough. The
/// scripts in an app's <c>db/admin-onboarding</c> all go to the ONE vault, and every app has files of the same names
/// (<c>seed_app_texts.sql</c>): by file name alone, the second app's script counted as applied and its pages showed text
/// keys. There the name is <c>&lt;app code&gt;/&lt;file&gt;</c>.
/// </summary>
internal sealed class ScriptJournal
{
    // How a vault script names its app: `@AppCode NVARCHAR(64) = N'Shop'` (SQL Server), `v_code NVARCHAR2(100) := N'Shop'` (Oracle).
    private static readonly Regex Declared = new(
        @"^\s*(?:DECLARE\s+@AppCode\s+N?VARCHAR\s*\(\s*\d+\s*\)\s*=|v_code\s+N?VARCHAR2\s*\(\s*\d+\s*\)\s*:=)\s*N?'([^']+)'",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private readonly string? _appCode;
    private readonly IReadOnlyDictionary<string, string?> _applied;
    private readonly bool _askedByName;

    /// <param name="migrations">The folder given to <c>db apply</c>.</param>
    /// <param name="applied">The journal: name → checksum.</param>
    /// <param name="askedByName">True when the person named this one script (<c>--file</c>).</param>
    public ScriptJournal(DirectoryInfo migrations, IReadOnlyDictionary<string, string?> applied, bool askedByName)
    {
        _appCode = DbApplyCommand.IsVaultScriptsFolder(migrations) ? AppCodeOf(migrations) : null;
        _applied = applied;
        _askedByName = askedByName;
    }

    /// <summary>The one app the folder's scripts name, or null when they name none or several.</summary>
    internal static string? AppCodeOf(DirectoryInfo folder)
    {
        var codes = folder.GetFiles("*.sql")
            .SelectMany(f => Declared.Matches(File.ReadAllText(f.FullName)).Select(m => m.Groups[1].Value))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToList();
        return codes.Count == 1 ? codes[0] : null;
    }

    /// <summary>The name the script is recorded under.</summary>
    public string IdOf(string fileName) => _appCode is null ? fileName : $"{_appCode}/{fileName}";

    /// <summary>What to do with the script.</summary>
    public JournalAnswer Ask(string fileName, string checksum)
    {
        if (_applied.TryGetValue(IdOf(fileName), out var prior))
            return Same(prior, checksum) ? JournalAnswer.Applied : JournalAnswer.AppliedThenChanged;
        // Recorded by an older tool, under the bare name. The same content names the same app: it is ours.
        if (_appCode is null || !_applied.TryGetValue(fileName, out var old)) return JournalAnswer.Run;
        if (Same(old, checksum)) return JournalAnswer.Applied;
        return _askedByName ? JournalAnswer.Run : JournalAnswer.PerhapsAnotherApps;
    }

    /// <summary>The line to print for a script that is not run, or null.</summary>
    public static string? Say(JournalAnswer answer, string fileName) => answer switch
    {
        JournalAnswer.AppliedThenChanged => $"  ~ {fileName} (already applied, but its content CHANGED since — not re-run; add a NEW migration instead)",
        JournalAnswer.PerhapsAnotherApps => $"  ? {fileName} NOT APPLIED: a script of this name but with other content was applied by an older tool, for this app or for another one. "
            + $"If this app never had it, apply it by name: --file {fileName}",
        _ => null,
    };

    private static bool Same(string? prior, string checksum) => prior is null || string.Equals(prior, checksum, StringComparison.OrdinalIgnoreCase);
}
