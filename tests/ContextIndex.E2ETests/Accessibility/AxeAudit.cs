// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.Json.Serialization;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;

namespace ContextIndex.E2ETests.Accessibility;

/// <summary>
/// The automated part of the accessibility audit (docs/ACCESSIBILITY-AUDIT.md): axe-core, run in the real browser through Playwright, with the
/// WCAG 2.0, 2.1 and 2.2 level A and AA rules. A serious or critical violation fails the test unless the reviewed baseline
/// (<c>Accessibility/axe-baseline.json</c>) lists it with a reason; every finding (all impacts) is written to
/// <c>playwright-artifacts/axe/</c> (one JSON file per page, language and theme) so that the audit numbers can be counted again.
/// </summary>
public static class AxeAudit
{
    /// <summary>
    /// The WCAG 2.2 AA conformance target (it includes the WCAG 2.1 AA that eCH-0059 refers to): the level A and AA rules of WCAG 2.0,
    /// 2.1 and 2.2 (the axe tag <c>wcag22aa</c> adds 2.5.8 Target Size).
    /// </summary>
    public static readonly IReadOnlyList<string> Tags = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];

    /// <summary>The impacts that fail the test (the others are reported in the audit document and the artifacts).</summary>
    public static readonly IReadOnlySet<string> Blocking = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "serious", "critical" };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly Lazy<Baseline> LoadedBaseline = new(LoadBaseline);

    /// <summary>The reviewed baseline of known violations (each with its reason and planned fix).</summary>
    public static Baseline KnownViolations => LoadedBaseline.Value;

    public static string ArtifactsDirectory => Path.Combine(AppContext.BaseDirectory, "playwright-artifacts", "axe");

    /// <summary>
    /// Runs axe on the page (or on <paramref name="scope"/>, e.g. an open dialog) and returns its findings. Nothing on the page is
    /// excluded: the baseline is the only way to accept a finding.
    /// </summary>
    public static async Task<IReadOnlyList<Finding>> RunAsync(IPage page, ILocator? scope = null)
    {
        var options = new AxeRunOptions
        {
            RunOnly = new RunOnlyOptions { Type = "tag", Values = [.. Tags] },
            // Results of rules that passed or could not decide are not needed and make the run much slower on large pages.
            ResultTypes = [ResultType.Violations],
        };
        var result = scope is null ? await page.RunAxe(options) : await scope.RunAxe(options);
        return result.Violations.Select(v => new Finding(
            v.Id,
            v.Impact ?? "unknown",
            v.Help,
            v.HelpUrl,
            v.Tags?.Where(t => t.StartsWith("wcag", StringComparison.Ordinal) && t.Any(char.IsDigit)).ToArray() ?? [],
            v.Nodes.Select(n => new FindingNode(n.Target?.ToString() ?? "", Shorten(n.Html), Summary(n))).ToArray())).ToList();
    }

    /// <summary>The blocking findings the baseline does not list for this page and language.</summary>
    public static IReadOnlyList<Finding> NewBlocking(IEnumerable<Finding> findings, string page, string language, string theme = "light") =>
        findings.Where(f => Blocking.Contains(f.Impact))
            .Select(f => f with { Nodes = f.Nodes.Where(n => !KnownViolations.Covers(f.Rule, page, language, theme, n.Target)).ToArray() })
            .Where(f => f.Nodes.Count > 0)
            .ToList();

    /// <summary>Writes the findings of one page and language to <see cref="ArtifactsDirectory"/> (one JSON file each).</summary>
    public static void Save(string page, string language, string theme, IReadOnlyList<Finding> findings)
    {
        Directory.CreateDirectory(ArtifactsDirectory);
        var name = $"{language}-{theme}-{Safe(page)}.json";
        var report = new PageReport(page, language, theme, DateTimeOffset.UtcNow, findings);
        File.WriteAllText(Path.Combine(ArtifactsDirectory, name), JsonSerializer.Serialize(report, Json));
    }

    /// <summary>A readable failure message: rule, impact, help and the first elements of every new finding.</summary>
    public static string Describe(string page, string language, IEnumerable<Finding> findings) => Describe(page, language, "light", findings);

    public static string Describe(string page, string language, string theme, IEnumerable<Finding> findings) =>
        $"New serious or critical accessibility violations on {page} ({language}, {theme}) - fix them, or add a reviewed entry with a reason to " +
        "tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json:" + Environment.NewLine +
        string.Join(Environment.NewLine, findings.Select(f =>
            $"  [{f.Impact}] {f.Rule}: {f.Help} ({f.HelpUrl})" + Environment.NewLine +
            string.Join(Environment.NewLine, f.Nodes.Take(5).Select(n => $"      {n.Target}  {n.Html}  {n.Summary}"))));

    private static string? Summary(AxeResultNode node)
    {
        var messages = (node.Any ?? []).Concat(node.All ?? []).Concat(node.None ?? []).Select(c => c.Message).Where(m => !string.IsNullOrEmpty(m)).ToList();
        return messages.Count == 0 ? null : string.Join(" | ", messages);
    }

    private static string Shorten(string? html) =>
        html is null ? "" : html.Length <= 300 ? html : html[..300] + "...";

    private static string Safe(string page)
    {
        var chars = page.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
        var safe = new string(chars).Trim('_');
        return safe.Length == 0 ? "home" : safe.Length > 100 ? safe[..100] : safe;
    }

    private static Baseline LoadBaseline()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Accessibility", "axe-baseline.json");
        var baseline = JsonSerializer.Deserialize<Baseline>(File.ReadAllText(path), Json) ?? new Baseline();
        foreach (var entry in baseline.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Rule) || string.IsNullOrWhiteSpace(entry.Page) || string.IsNullOrWhiteSpace(entry.Reason))
                throw new InvalidOperationException($"axe-baseline.json: every entry needs a rule, a page and a reason ({entry.Rule} on {entry.Page}).");
        }
        return baseline;
    }

    public sealed record Finding(string Rule, string Impact, string Help, string HelpUrl, IReadOnlyList<string> Criteria, IReadOnlyList<FindingNode> Nodes);

    public sealed record FindingNode(string Target, string Html, string? Summary);

    public sealed record PageReport(string Page, string Language, string Theme, DateTimeOffset At, IReadOnlyList<Finding> Findings);

    /// <summary>The reviewed baseline file.</summary>
    public sealed class Baseline
    {
        public List<BaselineEntry> Entries { get; init; } = [];

        /// <summary>
        /// True when an entry accepts the rule for the element (its axe target selector contains the entry's target; no target: any element)
        /// on the page (or on every page: "*") in the language and the theme (none or "*": every one).
        /// </summary>
        public bool Covers(string rule, string page, string language, string theme, string target) => Entries.Any(e =>
            string.Equals(e.Rule, rule, StringComparison.Ordinal) &&
            (e.Page == "*" || string.Equals(e.Page, page, StringComparison.Ordinal)) &&
            (e.Language is null or "*" || string.Equals(e.Language, language, StringComparison.Ordinal)) &&
            (e.Theme is null or "*" || string.Equals(e.Theme, theme, StringComparison.Ordinal)) &&
            (string.IsNullOrEmpty(e.Target) || target.Contains(e.Target, StringComparison.Ordinal)));
    }

    /// <summary>
    /// One accepted violation: the axe rule, the page (route template, "*": every page), the language and the theme ("*" or none: all), the element
    /// (a part of its axe target selector; none: every element), why it is accepted and how it will be fixed.
    /// </summary>
    public sealed class BaselineEntry
    {
        public string Rule { get; init; } = "";
        public string Page { get; init; } = "";
        public string? Language { get; init; }
        public string? Theme { get; init; }
        public string? Target { get; init; }
        public string Reason { get; init; } = "";
        public string? Fix { get; init; }
    }
}
