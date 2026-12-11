// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Documentation;

/// <summary>When each documentation page was last edited, and the repository as it was then.</summary>
public interface IPageHistory
{
    /// <summary>The last commit of the file; null when it was never committed or has uncommitted changes (edited now).</summary>
    string? LastCommit(string file);

    IRepoFiles At(string commit);

    /// <summary>The files that differ between the commit and the working tree.</summary>
    IReadOnlyCollection<string> ChangedSince(string commit);
}

/// <summary>
/// The history of the documentation pages from Git. Commits listed in <c>.git-blame-ignore-revs</c> (mechanical changes such as adding
/// licence headers) are not edits of a page.
/// </summary>
public sealed class GitPageHistory : IPageHistory, IDisposable
{
    public const string IgnoreFile = ".git-blame-ignore-revs";

    private readonly string repository;
    private readonly Dictionary<string, string> last = new(StringComparer.Ordinal);
    private readonly HashSet<string> uncommitted;
    private readonly Dictionary<string, GitTreeFiles> trees = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyCollection<string>> changes = new(StringComparer.Ordinal);

    public GitPageHistory(string repository, string docs)
    {
        this.repository = repository;
        uncommitted = [];
        if (!Git.TryRun(repository, out var log, "log", "--format=%x01%H", "--name-only", "--no-renames", "--", docs)) return;
        var ignorePath = Path.Combine(repository, IgnoreFile);
        var ignored = File.Exists(ignorePath)
            ? File.ReadAllLines(ignorePath).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').ToHashSet(StringComparer.OrdinalIgnoreCase)
            : [];
        var commit = "";
        foreach (var line in log.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            if (line[0] == '\u0001') commit = line[1..].Trim();
            else if (!ignored.Contains(commit)) last.TryAdd(RepoPaths.Normalize(line.Trim()), commit);
        uncommitted.UnionWith(Git.ChangedFiles(repository, "HEAD", null));
    }

    public string? LastCommit(string file) => uncommitted.Contains(file) ? null : last.GetValueOrDefault(file);

    public IRepoFiles At(string commit) => trees.TryGetValue(commit, out var tree) ? tree : trees[commit] = new GitTreeFiles(repository, commit);

    public IReadOnlyCollection<string> ChangedSince(string commit) =>
        changes.TryGetValue(commit, out var list) ? list : changes[commit] = Git.ChangedFiles(repository, commit, null).ToHashSet(StringComparer.Ordinal);

    public void Dispose()
    {
        foreach (var tree in trees.Values) tree.Dispose();
    }
}

/// <summary>A feature that changed since a page that describes it was last edited.</summary>
public sealed record StaleFeature(string Feature, IReadOnlyList<string> Parts)
{
    /// <summary>A change of the English UI strings or of settings (what a page describes); a change of source files alone may not show.</summary>
    public bool Visible => Parts.Contains("strings") || Parts.Contains("settings");

    public override string ToString() => $"{Feature}: {string.Join(", ", Parts)}";
}

/// <summary>
/// The documentation pages whose features changed since the page was last edited: for every feature the page's text describes, its source
/// files, English strings and settings now against the same at the page's last commit. A page with uncommitted changes counts as edited.
/// </summary>
public static class DocsStaleness
{
    public static SortedDictionary<string, List<StaleFeature>> Find(CatalogSet set, IReadOnlyList<FeatureDoc> rows, IRepoFiles files, MediaConfig config,
        UiLanguage neutral, IPageHistory history)
    {
        var result = new SortedDictionary<string, List<StaleFeature>>(StringComparer.Ordinal);
        var pages = DocsMapping.Pages(files, config.Translations);
        var byId = set.Features.GroupBy(f => f.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var languages = new[] { neutral };
        var now = new ResxIndex(files, config, languages);
        var nowSettings = new Lazy<SettingsIndex>(() => new SettingsIndex(files));
        var nowSources = new Dictionary<string, string>(StringComparer.Ordinal);
        var resources = config.Web.ResourceSets.Select(s => config.Web.Resources + s + ".resx").ToHashSet(StringComparer.Ordinal);

        var wanted = rows.Where(r => r.ByText && pages.ContainsKey(r.Page) && byId.ContainsKey(r.Feature))
            .Select(r => (r.Page, r.Feature, Commit: history.LastCommit(pages[r.Page])))
            .Where(r => r.Commit is not null).GroupBy(r => r.Commit!, StringComparer.Ordinal);
        foreach (var commit in wanted)
        {
            var changed = history.ChangedSince(commit.Key);
            if (changed.Count == 0) continue;
            var old = history.At(commit.Key);
            var stringsChanged = changed.Any(resources.Contains);
            var codeChanged = changed.Any(f => f.StartsWith("src/", StringComparison.Ordinal));
            var oldResx = stringsChanged ? new ResxIndex(old, config, languages) : null;
            var oldSettings = new Lazy<SettingsIndex>(() => new SettingsIndex(old));
            var compared = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var (page, id, _) in commit)
            {
                if (!compared.TryGetValue(id, out var parts))
                {
                    var f = byId[id];
                    compared[id] = parts = [];
                    if (f.Sources.Any(s => changed.Any(c => c == s || c.StartsWith(s.EndsWith('/') ? s : s + "/", StringComparison.Ordinal))))
                    {
                        if (!nowSources.TryGetValue(id, out var hash)) nowSources[id] = hash = CatalogPropagation.SourcesHash(f, files);
                        if (CatalogPropagation.SourcesHash(f, old) != hash) parts.Add("sources");
                    }
                    if (oldResx is not null && f.Resx.Count > 0 && oldResx.HashOf(neutral.Code, f.Resx) != now.HashOf(neutral.Code, f.Resx)) parts.Add("strings");
                    if (codeChanged && f.Settings.Any(s => oldSettings.Value.HashOf(s) != nowSettings.Value.HashOf(s))) parts.Add("settings");
                }
                if (parts.Count == 0) continue;
                if (!result.TryGetValue(page, out var list)) result[page] = list = [];
                list.Add(new StaleFeature(id, parts));
            }
        }
        foreach (var list in result.Values) list.Sort((a, b) => string.CompareOrdinal(a.Feature, b.Feature));
        return result;
    }
}
