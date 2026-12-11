// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Documentation;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Translations;

namespace ContextIndex.Media.Cli;

/// <summary><c>media docs coverage</c>: which features have a documentation page (tools/media/README.md, "Documentation coverage").</summary>
public sealed partial class MediaCli
{
    /// <summary>
    /// Rebuilds the feature → documentation page mapping and the state of every page (missing languages, features changed since its last
    /// edit) from the working tree and the Git history. Shared by <c>sync</c> and <c>docs coverage</c>.
    /// </summary>
    private (DocsMappingResult Mapping, SortedDictionary<string, List<StaleFeature>> Stale) UpdateDocsCoverage(CatalogSet set, IRepoFiles files,
        ResourceStrings strings, IReadOnlyList<UiLanguage> languages, List<DocsQuote> quotes)
    {
        var mapping = DocsMapping.Build(set, files, config, quotes, strings.Neutral);
        set.FeatureDocs = mapping.Rows;
        using var history = new GitPageHistory(root, config.Translations.Docs);
        var stale = languages.Count > 0
            ? DocsStaleness.Find(set, mapping.Rows, files, config, languages[0], history)
            : new SortedDictionary<string, List<StaleFeature>>(StringComparer.Ordinal);
        var pending = PendingWork.PendingDocsPages(files, config.Translations, strings.Languages);
        set.DocsPages = mapping.Pages.Select(page => new DocsPageState
        {
            Page = page,
            MissingLanguages = pending.Where(p => p.Value.Contains(page)).Select(p => p.Key).ToList(),
            Stale = stale.GetValueOrDefault(page)?.Where(s => s.Visible).Select(s => s.ToString()).ToList() ?? [],
            SourcesChanged = stale.GetValueOrDefault(page)?.Where(s => !s.Visible).Select(s => s.Feature).ToList() ?? [],
        }).ToList();
        return (mapping, stale);
    }

    private void PrintDocsSummary(CatalogSet set)
    {
        output($"docs coverage: {DocsReport.Undocumented(set).Count} feature(s) without a documentation page, "
               + $"{set.DocsPages.Count(p => p.Stale.Count > 0)} page(s) with changed strings or settings, "
               + $"{set.DocsPages.Sum(p => p.MissingLanguages.Count)} missing language page(s) (media docs coverage)");
    }

    /// <summary>Pages or features that the front matter or the mapping file name but that do not exist.</summary>
    private IEnumerable<Finding> DocsFindings(CatalogSet set, IRepoFiles files) =>
        DocsMapping.Build(set, files, config, [], "en").Problems.Select(p => new Finding("error", p));

    private int Docs()
    {
        var sub = args.SkipWhile(a => a != "docs").Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? "coverage";
        if (sub != "coverage") return Help();
        var files = new WorkingTreeFiles(root);
        var set = CatalogSet.Load(root, config);
        var registry = ScreenshotRegistry.Load(RegistryPath);
        var model = Model(files, registry);
        set.Screenshots = registry;
        var shots = new ShotSet(model, registry);
        CatalogPropagation.LinkAutomatically(set, id => shots.Deps.TryGetValue(id, out var d) ? d.Keys : new SortedSet<string>());
        var (strings, _, quotes) = UpdateTranslations(set, files, model, shots);
        var (mapping, _) = UpdateDocsCoverage(set, files, strings, model.Languages, quotes);

        var kinds = List("--kind");
        var area = Value("--area");
        var all = Has("--all");
        var undocumented = DocsReport.Undocumented(set, kinds)
            .Where(f => area is null || f.Id == area || f.Id.StartsWith(area + ".", StringComparison.Ordinal)).ToList();
        foreach (var line in DocsReport.Summary(set)) output(line);
        output("");
        output($"features without a documentation page: {undocumented.Count}");
        var areas = undocumented.GroupBy(f => DocsReport.Area(f.Id)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        foreach (var group in areas.Take(all ? int.MaxValue : 40))
            output($"  {group.Key} ({group.Count()}): {string.Join(", ", group.Select(f => f.Id).Take(all ? int.MaxValue : 6))}{(!all && group.Count() > 6 ? " ..." : "")}");
        if (!all && areas.Count > 40) output($"  ... {areas.Count - 40} more areas (--all)");
        var stale = set.DocsPages.Where(p => p.Stale.Count > 0).OrderByDescending(p => p.Stale.Count).ThenBy(p => p.Page, StringComparer.Ordinal).ToList();
        output($"pages whose features changed since the page was last edited (English strings or settings): {stale.Count}");
        foreach (var page in stale.Take(all ? int.MaxValue : 30))
            output($"  {page.Page} ({page.Stale.Count}): {string.Join("; ", page.Stale.Take(all ? int.MaxValue : 4))}{(!all && page.Stale.Count > 4 ? " ..." : "")}");
        if (!all && stale.Count > 30) output($"  ... {stale.Count - 30} more pages (--all)");
        output($"pages with changed source files only: {set.DocsPages.Count(p => p.SourcesChanged.Count > 0)}");
        var missing = set.DocsPages.Where(p => p.MissingLanguages.Count > 0).ToList();
        output($"missing language pages: {missing.Sum(p => p.MissingLanguages.Count)}");
        foreach (var page in missing.Take(all ? int.MaxValue : 30)) output($"  {page.Page}: {string.Join(", ", page.MissingLanguages)}");
        foreach (var problem in mapping.Problems) output("error: " + problem);
        if (Value("--out") is { } path)
        {
            WriteText(Path.GetFullPath(path), DocsReport.Markdown(set));
            output($"written {path}");
        }
        var fail = mapping.Problems.Count > 0 && (Has("--fail-on-missing") || Has("--fail-on-stale"))
                   || Has("--fail-on-missing") && (undocumented.Count > 0 || missing.Count > 0)
                   || Has("--fail-on-stale") && stale.Count > 0;
        return fail ? 1 : 0;
    }
}
