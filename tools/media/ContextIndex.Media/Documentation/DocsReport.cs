// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Media.Catalog;

namespace ContextIndex.Media.Documentation;

/// <summary>How well a feature is documented, from the strongest evidence down.</summary>
public enum DocsEvidence
{
    None,
    /// <summary>Only through something inside it.</summary>
    Child,
    /// <summary>Only shown in a screenshot of a page.</summary>
    Screenshot,
    /// <summary>A page describes it in its text.</summary>
    Text,
}

/// <summary>The documentation coverage of the catalog, from the stored mapping (<c>feature-docs.jsonl</c>, <c>docs-pages.jsonl</c>).</summary>
public static class DocsReport
{
    /// <summary>The kinds of features that must have a documentation page (elements and behaviours belong to their section).</summary>
    public static readonly string[] Kinds = ["page", "section", "setting", "dialog", "action"];

    public static Dictionary<string, DocsEvidence> Evidence(CatalogSet set)
    {
        var result = set.Features.GroupBy(f => f.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, _ => DocsEvidence.None, StringComparer.Ordinal);
        foreach (var row in set.FeatureDocs)
        {
            if (!result.TryGetValue(row.Feature, out var current)) continue;
            var found = row.ByText ? DocsEvidence.Text : row.ByScreenshot ? DocsEvidence.Screenshot : DocsEvidence.Child;
            if (found > current) result[row.Feature] = found;
        }
        return result;
    }

    /// <summary>The features of the covered kinds that no documentation page documents.</summary>
    public static List<Feature> Undocumented(CatalogSet set, IReadOnlyCollection<string>? kinds = null)
    {
        var evidence = Evidence(set);
        return set.Features.Where(f => (kinds ?? Kinds).Contains(f.Kind) && evidence[f.Id] == DocsEvidence.None)
            .OrderBy(f => f.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>The first two segments of an id: the area a gap list is grouped by (<c>admin.ai-models</c>).</summary>
    public static string Area(string id)
    {
        var parts = id.Split('.');
        return parts.Length == 1 ? parts[0] : parts[0] + "." + parts[1];
    }

    public static IEnumerable<string> Summary(CatalogSet set)
    {
        var evidence = Evidence(set);
        yield return "| Kind | Features | Described in text | Only in a screenshot | Only through a child | Without a page |";
        yield return "|---|---|---|---|---|---|";
        foreach (var kind in Kinds)
        {
            var found = set.Features.Where(f => f.Kind == kind).Select(f => evidence[f.Id]).ToList();
            yield return $"| {kind} | {found.Count} | {found.Count(e => e == DocsEvidence.Text)} | {found.Count(e => e == DocsEvidence.Screenshot)} | "
                         + $"{found.Count(e => e == DocsEvidence.Child)} | {found.Count(e => e == DocsEvidence.None)} |";
        }
    }

    /// <summary>The documentation section of <c>CATALOG.md</c> (also what <c>media docs coverage --out</c> writes).</summary>
    public static string Markdown(CatalogSet set)
    {
        var b = new StringBuilder();
        b.AppendLine("## Documentation");
        b.AppendLine();
        if (set.DocsPages.Count == 0)
        {
            b.AppendLine("No documentation mapping yet: run `media sync`.");
            return b.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        }
        b.AppendLine("Which English documentation page documents which feature, derived by `media sync` from the pages' UI quotes by key, the screenshots "
                     + "they embed, the configuration keys they write and, where that cannot work, front matter `features:` or `docs-map.jsonl` (`media docs coverage`; `feature-docs.jsonl`, "
                     + "`docs-pages.jsonl`).");
        b.AppendLine();
        foreach (var line in Summary(set)) b.AppendLine(line);
        b.AppendLine();
        var missing = Undocumented(set);
        b.AppendLine($"### Features without a documentation page ({missing.Count})");
        b.AppendLine();
        if (missing.Count == 0) b.AppendLine("None.");
        foreach (var area in missing.GroupBy(f => Area(f.Id)))
            b.AppendLine($"- **{area.Key}** ({area.Count()}): {string.Join(", ", area.Select(f => $"`{f.Id}` ({f.Kind})"))}");
        b.AppendLine();
        var stale = set.DocsPages.Where(p => p.Stale.Count > 0).ToList();
        b.AppendLine($"### Pages whose features changed since the page was last edited ({stale.Count})");
        b.AppendLine();
        b.AppendLine("English strings or settings of a feature the page describes changed after the page's last commit.");
        b.AppendLine();
        if (stale.Count == 0) b.AppendLine("None.");
        foreach (var page in stale) b.AppendLine($"- `{page.Page}` ({page.Stale.Count}): {string.Join("; ", page.Stale)}");
        b.AppendLine();
        var sources = set.DocsPages.Where(p => p.SourcesChanged.Count > 0).ToList();
        b.AppendLine($"### Pages with changed source files only ({sources.Count})");
        b.AppendLine();
        if (sources.Count == 0) b.AppendLine("None.");
        foreach (var page in sources) b.AppendLine($"- `{page.Page}`: {page.SourcesChanged.Count} feature(s)");
        b.AppendLine();
        var languages = set.DocsPages.Where(p => p.MissingLanguages.Count > 0).ToList();
        b.AppendLine($"### Missing language pages ({languages.Sum(p => p.MissingLanguages.Count)})");
        b.AppendLine();
        if (languages.Count == 0) b.AppendLine("None: every English page has a page in every language.");
        foreach (var page in languages) b.AppendLine($"- `{page.Page}`: {string.Join(", ", page.MissingLanguages)}");
        b.AppendLine();
        b.AppendLine("### Pages");
        b.AppendLine();
        b.AppendLine("| Page | Features described in text | Only in a screenshot |");
        b.AppendLine("|---|---|---|");
        var rows = set.FeatureDocs.ToLookup(r => r.Page, StringComparer.Ordinal);
        foreach (var page in set.DocsPages)
            b.AppendLine($"| `{page.Page}` | {rows[page.Page].Count(r => r.ByText)} | {rows[page.Page].Count(r => !r.ByText && r.ByScreenshot)} |");
        return b.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
