// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;

namespace ContextIndex.Media.Catalog;

/// <summary>
/// The gaps between the UI and the catalog that <c>media sync</c> reports and <c>media validate</c> enforces: <c>data-ui-id</c> values in
/// the markup without a catalog entry (an error: a stable id must name a catalog feature), changed Razor components that no feature lists
/// as a source or that carry no <c>data-ui-id</c> yet (reported, to be catalogued), and resource keys of the neutral language that a
/// language lacks (missing translations).
/// </summary>
public static partial class CatalogCoverage
{
    /// <summary>Every <c>data-ui-id</c> literal in the components, with the files that carry it.</summary>
    public static IReadOnlyDictionary<string, List<string>> UiIdsInMarkup(IRepoFiles files, MediaConfig config)
    {
        var result = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var file in files.List(config.Web.Components).Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal)))
            foreach (Match m in UiIdAttribute().Matches(files.ReadText(file) ?? ""))
            {
                if (!result.TryGetValue(m.Groups[1].Value, out var list)) result[m.Groups[1].Value] = list = [];
                if (!list.Contains(file)) list.Add(file);
            }
        return result;
    }

    /// <summary><c>data-ui-id</c> values that name no catalog feature.</summary>
    public static IEnumerable<Finding> UncataloguedUiIds(CatalogSet set, IRepoFiles files, MediaConfig config)
    {
        var ids = set.Features.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (id, where) in UiIdsInMarkup(files, config).Where(p => !ids.Contains(p.Key)))
            yield return new Finding("error", $"data-ui-id \"{id}\" ({string.Join(", ", where)}) has no catalog entry: add it to tools/media/catalog/features.jsonl (media catalog import-features)");
    }

    public sealed record Gaps(IReadOnlyList<string> UiIdsWithoutEntry, IReadOnlyList<string> ComponentsWithoutFeature, IReadOnlyList<string> ComponentsWithoutUiId,
        IReadOnlyDictionary<string, IReadOnlyList<string>> MissingTranslations);

    /// <summary>The gaps of the changed files (Razor components and resource files).</summary>
    public static Gaps Find(CatalogSet set, IRepoFiles files, MediaConfig config, IReadOnlyCollection<string> changed)
    {
        var sources = set.Features.SelectMany(f => f.Sources).ToHashSet(StringComparer.Ordinal);
        var ids = set.Features.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        var razor = changed.Where(f => f.StartsWith(config.Web.Components, StringComparison.Ordinal) && f.EndsWith(".razor", StringComparison.Ordinal) && files.Exists(f)).ToList();
        var uiIds = new SortedSet<string>(StringComparer.Ordinal);
        var withoutUiId = new List<string>();
        foreach (var file in razor)
        {
            var found = UiIdAttribute().Matches(files.ReadText(file) ?? "").Select(m => m.Groups[1].Value).ToList();
            uiIds.UnionWith(found.Where(id => !ids.Contains(id)));
            if (found.Count == 0) withoutUiId.Add(file);
        }
        var missing = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (changed.Any(f => f.StartsWith(config.Web.Resources, StringComparison.Ordinal)))
        {
            var languages = LanguageCatalog.Discover(files, config);
            var resx = new ResxIndex(files, config, languages);
            foreach (var language in languages.Skip(1))
            {
                var lacking = resx.Keys.Where(k => !resx.HasOwnValue(language.Code, k)).Order(StringComparer.Ordinal).ToList();
                if (lacking.Count > 0) missing[language.Code] = lacking;
            }
        }
        return new Gaps(uiIds.ToList(), razor.Where(f => !sources.Contains(f)).ToList(), withoutUiId, missing);
    }

    [GeneratedRegex(@"\bdata-ui-id=""([a-z0-9][a-z0-9.-]*)""")]
    private static partial Regex UiIdAttribute();
}
