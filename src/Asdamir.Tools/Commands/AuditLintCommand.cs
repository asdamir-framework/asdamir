// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.CommandLine;
using System.Text.RegularExpressions;

namespace Asdamir.Tools.Commands;

/// <summary>
/// <c>asdamir audit lint [--path dir] [--min-severity info|warning|error] [--format text|json]</c>
///
/// Scans .cs files for the Asdamir audit pattern set (see <see cref="AuditRuleSet"/>).
/// Each rule corresponds to a real finding from the v1 → v2 audit; running this
/// before a commit catches the regressions before review.
///
/// Exit codes:
///   0  no findings at or above --min-severity
///   1  at least one finding at or above --min-severity
///   2  invalid arguments
///
/// Skipped directories: <c>bin</c>, <c>obj</c>, <c>node_modules</c>, <c>.git</c>, <c>artifacts</c>.
/// Files annotated <c>// &lt;auto-generated&gt;</c> on their first line are skipped — we
/// don't want the lint to fail on its own scaffolds, and re-running the generator
/// is the correct fix for those anyway.
///
/// Scanning detail: single-line <c>//</c> comments are stripped before regex matching,
/// so docstrings that reference an anti-pattern by name ("Audit fix: v1 allocated
/// <c>new HttpClient()</c>") don't trigger a false positive. String literals are
/// preserved — if you really wrote the anti-pattern as a hard-coded string, that's
/// worth seeing.
///
/// To suppress a specific line: append <c>// audit-lint:ignore AUD003</c> (case-sensitive).
/// To skip an entire file (e.g. this rule set, which contains the anti-pattern names
/// in its <c>Title:</c> string literals): put <c>// audit-lint:skip-file</c> in the
/// first 10 lines of the file.
/// </summary>
public static class AuditLintCommand
{
    private static readonly HashSet<string> SkippedDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "node_modules", ".git", "artifacts", "publish", "TestResults",
    };

    // Test directories are skipped by default — test infrastructure legitimately uses
    // patterns the rules flag (handler-injected `new HttpClient(handler)`, isolated
    // `BuildServiceProvider()` per test, unbounded `new MemoryCache(...)` stubs). Use
    // `--include-tests` if you want to run the rules across tests too.
    private static readonly HashSet<string> TestDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "tests", "test",
    };

    // File globs scanned. .cs = the C# anti-pattern rules; .razor/.sbn = the markup rules
    // (e.g. AUD013 inline-style gate). Per-rule AuditRule.FileExtensions keeps each rule on its own files.
    private static readonly string[] ScannedGlobs = { "*.cs", "*.razor", "*.sbn" };

    public static Command Build()
    {
        // Repeatable, like `audit permissions` / `audit seeds`: the four audit commands take one shape, so a
        // script runs them over the same scopes (`--path src --path AppManagement`) with the same flags.
        var pathOpt = new Option<List<DirectoryInfo>>(
            new[] { "--path", "-p" },
            description: "Directory to scan recursively. Repeatable — pass once per tree (e.g. src and tests). " +
                         "Defaults to the current working directory.",
            getDefaultValue: () => new List<DirectoryInfo> { new(Directory.GetCurrentDirectory()) })
        {
            AllowMultipleArgumentsPerToken = true,
        };

        var severityOpt = new Option<string>(
            new[] { "--min-severity", "-s" },
            description: "Minimum severity to surface and to use for the exit code. One of: info, warning, error.",
            getDefaultValue: () => "warning");

        var formatOpt = new Option<string>(
            new[] { "--format", "-f" },
            description: "Output format. One of: text (default), json.",
            getDefaultValue: () => "text");

        var includeTestsOpt = new Option<bool>(
            new[] { "--include-tests" },
            description: "Also scan `tests/` and `test/` directories. Off by default — test infra uses patterns the rules flag.",
            getDefaultValue: () => false);

        var lintCmd = new Command("lint", "Scan .cs files for Asdamir audit anti-patterns and report findings.")
        {
            pathOpt, severityOpt, formatOpt, includeTestsOpt,
        };

        // ctx.ExitCode, never Environment.Exit — see ExitCodes. Environment.Exit tears the process down from
        // inside the handler, which skips the rest of the invocation pipeline and makes the command
        // untestable: the CLI-wide contract test drives the real parse-and-invoke path, and a handler that
        // kills the process aborts the whole test run instead of returning a code to assert on.
        lintCmd.SetHandler(
            ctx => ctx.ExitCode = Run(
                ctx.ParseResult.GetValueForOption(pathOpt)!,
                ctx.ParseResult.GetValueForOption(severityOpt)!,
                ctx.ParseResult.GetValueForOption(formatOpt)!,
                ctx.ParseResult.GetValueForOption(includeTestsOpt)));

        return lintCmd;
    }

    private static int Run(List<DirectoryInfo> paths, string severityRaw, string formatRaw, bool includeTests)
    {
        var roots = (paths is { Count: > 0 } ? paths : new List<DirectoryInfo> { new(Directory.GetCurrentDirectory()) })
            .Select(p => Path.GetFullPath(p.FullName)).Distinct(StringComparer.Ordinal).ToList();

        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
            {
                Console.Error.WriteLine($"Path '{root}' does not exist.");
                return ExitCodes.Usage;
            }
        }

        if (!Enum.TryParse<AuditSeverity>(severityRaw, ignoreCase: true, out var minSeverity))
        {
            Console.Error.WriteLine($"Invalid --min-severity '{severityRaw}'. Use: info, warning, error.");
            return ExitCodes.Usage;
        }

        var format = formatRaw.ToLowerInvariant();
        if (format != "text" && format != "json")
        {
            Console.Error.WriteLine($"Invalid --format '{formatRaw}'. Use: text, json.");
            return ExitCodes.Usage;
        }

        var rules = AuditRuleSet.All;
        var findings = new List<Finding>();
        var filesScanned = 0;

        // A file reachable from two roots (`--path . --path src`) is scanned once — counted twice, its
        // findings would be reported twice.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in roots)
        {
            foreach (var file in EnumerateFiles(root, includeTests))
            {
                if (!seen.Add(Path.GetFullPath(file))) continue;
                filesScanned++;
                ScanFile(file, rules, findings);
            }
        }

        // Filter by min severity threshold *after* scanning so JSON output is also filtered.
        findings.RemoveAll(f => f.Severity < minSeverity);

        if (format == "json") EmitJson(findings, filesScanned, minSeverity);
        else EmitText(findings, filesScanned, minSeverity, roots);

        // ExitCodes.Findings only if findings at or above the threshold remain.
        return findings.Count == 0 ? ExitCodes.Success : ExitCodes.Findings;
    }

    private static IEnumerable<string> EnumerateFiles(string root, bool includeTests)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (SkippedDirNames.Contains(name)) continue;
                if (!includeTests && TestDirNames.Contains(name)) continue;
                stack.Push(sub);
            }
            // .cs for the C# anti-pattern rules; .razor/.sbn for the markup rules (inline-style gate).
            // Each rule declares which extensions it applies to (see AuditRule.FileExtensions), so a
            // C# rule never fires on markup and vice-versa.
            foreach (var pattern in ScannedGlobs)
                foreach (var file in Directory.EnumerateFiles(dir, pattern))
                    yield return file;
        }
    }

    private static void ScanFile(string path, IReadOnlyList<AuditRule> rules, List<Finding> sink)
    {
        string[] lines;
        try { lines = File.ReadAllLines(path); }
        catch { return; }

        foreach (var (line, column, rule, text) in ScanLines(lines, Path.GetExtension(path), rules))
            sink.Add(new Finding(path, line, column, rule, text));
    }

    /// <summary>
    /// Scans one file's lines against <paramref name="rules"/> and returns every finding — the whole lint
    /// engine minus the file system, so the rules can be tested against text.
    /// </summary>
    /// <remarks>
    /// <para><b>A file is NOT skipped for starting with <c>// &lt;auto-generated&gt;</c>.</b> It used to be —
    /// "generated scaffolds skip the lint". That made one comment line a universal off-switch: any file,
    /// hand-written or not, opted out of every rule by putting it first, with no directive a reviewer would
    /// search for. Generated code is still code that ships; if a template emits an anti-pattern the template
    /// is what gets fixed. The explicit, greppable <c>audit-lint:skip-file</c> directive is the only file-level
    /// opt-out.</para>
    /// <para>Line rules run per line. <see cref="AuditRule.WholeFile"/> / <see cref="AuditRule.BlockMatcher"/>
    /// rules run once over the comment-stripped text, so they can see across a line break; their finding is
    /// reported on the line where the match starts, and suppressed by a marker on that same line.</para>
    /// </remarks>
    /// <param name="lines">The file's lines.</param>
    /// <param name="extension">The file extension (with the dot) — selects which rules apply.</param>
    /// <param name="rules">The rules to apply.</param>
    /// <returns>One tuple per finding: 1-based line and column, the rule, and the original line text.</returns>
    internal static List<(int Line, int Column, AuditRule Rule, string Text)> ScanLines(
        IReadOnlyList<string> lines, string extension, IReadOnlyList<AuditRule> rules)
    {
        var findings = new List<(int, int, AuditRule, string)>();

        // File-level opt-out: useful for meta-files like the rule set itself, whose
        // Title strings contain the anti-pattern names by design. Scan the WHOLE file — a
        // prepended license header must not push the marker out of view. Match the DIRECTIVE
        // form only (a comment line that, once leading slashes/space are stripped, *starts*
        // with the marker) so a mere mention inside a string/Title doesn't exempt a file.
        foreach (var l in lines)
        {
            if (l.TrimStart(' ', '\t', '/').StartsWith("audit-lint:skip-file", StringComparison.Ordinal))
                return findings;
        }

        var applicable = rules.Where(r => r.FileExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)).ToList();
        if (applicable.Count == 0) return findings;

        // Match against lines with single-line `//` comments removed (string literals preserved). Findings
        // still report the original line text so the reviewer can read the surrounding context.
        var stripped = new string[lines.Count];
        var suppressed = new HashSet<string>[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            stripped[i] = StripLineComments(lines[i]);
            suppressed[i] = ExtractSuppressedRules(lines[i]);
        }

        foreach (var rule in applicable.Where(r => !r.WholeFile && r.BlockMatcher is null))
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (suppressed[i].Contains(rule.Id)) continue;
                var match = rule.Pattern.Match(stripped[i]);
                if (match.Success) findings.Add((i + 1, match.Index + 1, rule, lines[i].TrimEnd()));
            }
        }

        var fileRules = applicable.Where(r => r.WholeFile || r.BlockMatcher is not null).ToList();
        if (fileRules.Count > 0)
        {
            // One text, with the offset at which each line starts, so a match offset maps back to a line.
            var starts = new int[lines.Count];
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < lines.Count; i++)
            {
                starts[i] = sb.Length;
                sb.Append(stripped[i]).Append('\n');
            }

            var text = sb.ToString();
            foreach (var rule in fileRules)
            {
                var offsets = rule.BlockMatcher is not null
                    ? rule.BlockMatcher(text)
                    : rule.Pattern.Matches(text).Select(m => m.Index);

                foreach (var offset in offsets.Distinct())
                {
                    var line = Array.BinarySearch(starts, offset);
                    if (line < 0) line = ~line - 1;
                    if (suppressed[line].Contains(rule.Id)) continue;
                    findings.Add((line + 1, offset - starts[line] + 1, rule, lines[line].TrimEnd()));
                }
            }
        }

        findings.Sort((a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : string.CompareOrdinal(a.Item3.Id, b.Item3.Id));
        return findings;
    }

    /// <summary>
    /// Returns the line with the trailing <c>//</c> comment removed, while preserving
    /// any <c>"..."</c> or <c>@"..."</c> string literal content. This keeps the lint
    /// from firing on documentation prose that names an anti-pattern by example.
    /// Multi-line comments (<c>/* */</c>) aren't handled — single-line scanning,
    /// and the audit rules don't currently target patterns hidden in block comments.
    /// </summary>
    /// <summary>
    /// Returns <paramref name="line"/> with any trailing <c>//</c> line comment removed, but ONLY when the
    /// <c>//</c> is outside a string literal (verbatim <c>@"…"</c> and escaped <c>\"</c> aware). Shared with
    /// the localization gate (<see cref="LocalizationScan"/>) so a key named in a comment isn't matched.
    /// </summary>
    internal static string StripLineComments(string line)
    {
        var inString = false;
        var isVerbatim = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (!inString)
            {
                // Detect start of a string literal.
                if (c == '@' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    inString = true;
                    isVerbatim = true;
                    i++; // consume the quote on the next iteration via loop step
                    continue;
                }
                if (c == '"')
                {
                    inString = true;
                    isVerbatim = false;
                    continue;
                }
                // Comment found outside any string — strip from here on.
                if (c == '/' && i + 1 < line.Length && line[i + 1] == '/')
                    return line[..i];
            }
            else
            {
                // End-of-string handling. Verbatim string: `""` is a literal quote, a lone
                // `"` ends the string. Regular string: `\"` is an escaped quote.
                if (isVerbatim)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { i++; continue; }
                        inString = false;
                    }
                }
                else
                {
                    if (c == '\\' && i + 1 < line.Length) { i++; continue; }
                    if (c == '"') inString = false;
                }
            }
        }
        return line;
    }

    private static HashSet<string> ExtractSuppressedRules(string line)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        const string marker = "audit-lint:ignore";
        var idx = line.IndexOf(marker, StringComparison.Ordinal);
        if (idx < 0) return result;
        var tail = line[(idx + marker.Length)..];
        foreach (Match m in Regex.Matches(tail, @"AUD\d{3}"))
            result.Add(m.Value);
        return result;
    }

    private static void EmitText(List<Finding> findings, int filesScanned, AuditSeverity minSeverity, IReadOnlyList<string> roots)
    {
        if (findings.Count == 0)
        {
            Console.WriteLine($"audit lint: {filesScanned} files scanned, 0 findings at or above {minSeverity.ToString().ToLowerInvariant()}.");
            return;
        }

        // Group by rule for a readable, action-oriented report.
        var byRule = findings
            .GroupBy(f => f.Rule.Id)
            .OrderByDescending(g => g.First().Rule.Severity)
            .ThenBy(g => g.Key);

        foreach (var group in byRule)
        {
            var rule = group.First().Rule;
            Console.WriteLine();
            Console.WriteLine($"[{rule.Severity.ToString().ToUpperInvariant()}] {rule.Id}: {rule.Title}");
            Console.WriteLine($"  Why: {rule.Rationale}");
            Console.WriteLine($"  Fix: {rule.Fix}");
            foreach (var finding in group.OrderBy(f => f.FilePath).ThenBy(f => f.Line))
            {
                var rel = TryRelativize(RootOf(roots, finding.FilePath), finding.FilePath);
                Console.WriteLine($"    {rel}:{finding.Line}:{finding.Column}");
                Console.WriteLine($"      {finding.LineText.Trim()}");
            }
        }

        var errors = findings.Count(f => f.Severity == AuditSeverity.Error);
        var warnings = findings.Count(f => f.Severity == AuditSeverity.Warning);
        var infos = findings.Count(f => f.Severity == AuditSeverity.Info);
        Console.WriteLine();
        Console.WriteLine($"audit lint: {filesScanned} files scanned — {errors} error(s), {warnings} warning(s), {infos} info(s) at or above {minSeverity.ToString().ToLowerInvariant()}.");
        Console.WriteLine("  (Suppress a line with `// audit-lint:ignore AUDxxx` — please leave a comment explaining why.)");
    }

    private static void EmitJson(List<Finding> findings, int filesScanned, AuditSeverity minSeverity)
    {
        // Hand-rolled JSON to keep the dependency footprint at zero. Schema is stable
        // enough for CI consumers to parse with `jq` or System.Text.Json.
        var sb = new System.Text.StringBuilder();
        sb.Append("{\"filesScanned\":").Append(filesScanned);
        sb.Append(",\"minSeverity\":\"").Append(minSeverity.ToString().ToLowerInvariant()).Append("\"");
        sb.Append(",\"findings\":[");
        for (var i = 0; i < findings.Count; i++)
        {
            if (i > 0) sb.Append(',');
            var f = findings[i];
            sb.Append('{');
            sb.Append("\"ruleId\":\"").Append(f.Rule.Id).Append("\",");
            sb.Append("\"severity\":\"").Append(f.Rule.Severity.ToString().ToLowerInvariant()).Append("\",");
            sb.Append("\"title\":\"").Append(JsonEscape(f.Rule.Title)).Append("\",");
            sb.Append("\"file\":\"").Append(JsonEscape(f.FilePath)).Append("\",");
            sb.Append("\"line\":").Append(f.Line).Append(',');
            sb.Append("\"column\":").Append(f.Column).Append(',');
            sb.Append("\"text\":\"").Append(JsonEscape(f.LineText.Trim())).Append("\"");
            sb.Append('}');
        }
        sb.Append("]}");
        Console.WriteLine(sb.ToString());
    }

    private static string JsonEscape(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length + 8);
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    // The directory a finding's path is shown relative to. One root: that root, as always. Several: the
    // PARENT of the root that holds the file, so the root's own name stays in the path — two roots can hold
    // files with the same relative path (`src/X.cs` and `AppManagement/X.cs`).
    private static string RootOf(IReadOnlyList<string> roots, string file)
    {
        var full = Path.GetFullPath(file);
        var root = roots
            .Where(r => full.StartsWith(r.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .OrderByDescending(r => r.Length)
            .FirstOrDefault() ?? roots[0];
        return roots.Count == 1 ? root : Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar)) ?? root;
    }

    private static string TryRelativize(string root, string file)
    {
        try { return Path.GetRelativePath(root, file); }
        catch { return file; }
    }

    private sealed record Finding(string FilePath, int Line, int Column, AuditRule Rule, string LineText)
    {
        public AuditSeverity Severity => Rule.Severity;
    }
}
