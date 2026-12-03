// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Media.Documentation;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Translations;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Media.Catalog;

/// <summary>
/// Keeps the three committed forms of the catalog in step after every write of the tool: the JSON Lines and registries (the lossless,
/// mergeable source), the SQLite database (the main data and query store, committed as a binary file) and the Markdown
/// (<c>CATALOG.md</c>, the readable history). The database is written deterministically (fresh file, fixed page size, rows in canonical
/// order, VACUUM, no timestamps of its own) and only replaced when its content changed, so a rebuild does not churn the binary.
/// </summary>
public static class CatalogSync
{
    public const string MarkdownFile = "CATALOG.md";

    /// <summary>Rebuilds the database (when its content differs) and the Markdown from the text; returns what was written.</summary>
    public static IReadOnlyList<string> Write(string root, MediaConfig config)
    {
        var written = new List<string>();
        var set = CatalogSet.Load(root, config);
        var database = Path.Combine(root, config.Catalog.Database);
        if (!File.Exists(database) || !SameContent(database, set))
        {
            var temp = database + ".building";
            Build(temp, set);
            File.Move(temp, database, overwrite: true);
            written.Add(config.Catalog.Database);
        }
        var markdownPath = Path.Combine(root, config.Catalog.Directory, MarkdownFile);
        var markdown = Markdown(set);
        if (!File.Exists(markdownPath) || File.ReadAllText(markdownPath).Replace("\r\n", "\n", StringComparison.Ordinal) != markdown)
        {
            File.WriteAllText(markdownPath, markdown);
            written.Add(config.Catalog.Directory + MarkdownFile);
        }
        var translationsPath = Path.Combine(root, config.Catalog.Directory, TranslationCatalog.MarkdownFile);
        var translations = TranslationCatalog.Markdown(set, FirstSet(config));
        if (!File.Exists(translationsPath) || File.ReadAllText(translationsPath).Replace("\r\n", "\n", StringComparison.Ordinal) != translations)
        {
            File.WriteAllText(translationsPath, translations);
            written.Add(config.Catalog.Directory + TranslationCatalog.MarkdownFile);
        }
        return written;
    }

    /// <summary>Writes a fresh database file deterministically.</summary>
    public static void Build(string file, CatalogSet set)
    {
        if (File.Exists(file)) File.Delete(file);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString()))
        {
            connection.Open();
            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA page_size = 4096; PRAGMA journal_mode = DELETE;";
                pragma.ExecuteNonQuery();
            }
            CatalogStore.Build(connection, set);
            using var vacuum = connection.CreateCommand();
            vacuum.CommandText = "VACUUM";
            vacuum.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
    }

    /// <summary>Whether the database holds exactly this catalog (compared by content, not by bytes).</summary>
    public static bool SameContent(string database, CatalogSet set)
    {
        var exported = Read(database);
        return exported is not null && Differences(set, exported).Count == 0;
    }

    public static CatalogSet? Read(string database)
    {
        if (!File.Exists(database)) return null;
        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            return CatalogStore.Export(connection);
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    /// <summary>The parts in which two catalogs differ (file names).</summary>
    public static IReadOnlyList<string> Differences(CatalogSet a, CatalogSet b)
    {
        var differences = a.Texts().Where(p => b.Texts()[p.Key] != p.Value).Select(p => p.Key).ToList();
        if (a.Screenshots.ToJson() != b.Screenshots.ToJson()) differences.Add("screenshots.registry.json");
        if (a.Videos.ToJson() != b.Videos.ToJson()) differences.Add("videos.registry.json");
        return differences;
    }

    /// <summary>
    /// The readable catalog: features as a tree (page, section, element …) with what covers them, the tutorials, the open flags and the
    /// coverage gaps. Generated; never edited by hand.
    /// </summary>
    public static string Markdown(CatalogSet set)
    {
        var b = new StringBuilder();
        var links = set.AllLinks().ToList();
        var flags = set.Flags.ToLookup(f => f.Asset, StringComparer.Ordinal);
        var states = set.States.ToDictionary(s => s.Feature, StringComparer.Ordinal);
        string Count(string feature, string type) => links.Count(l => l.Feature == feature && l.Asset.StartsWith(type + ":", StringComparison.Ordinal)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        b.AppendLine("# Feature catalog");
        b.AppendLine();
        b.AppendLine("<!-- Generated by tools/media (media catalog …) from tools/media/catalog/*.jsonl and the registries; also in media-catalog.sqlite. Do not edit. -->");
        b.AppendLine();
        var tutorialsCovered = links.Where(l => l.Asset.StartsWith("tutorial:", StringComparison.Ordinal)).Select(l => l.Feature).ToHashSet(StringComparer.Ordinal);
        b.AppendLine($"{set.Features.Count} features ({string.Join(", ", set.Features.GroupBy(f => f.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Count()} {g.Key}"))}), "
                     + $"{set.Screenshots.Shots.Count} screenshots, {set.Videos.Compositions.Count} videos, {set.Tutorials.Count} tutorials; "
                     + $"{links.Count} links, {set.Flags.Count} open flags; {set.Features.Count(f => !tutorialsCovered.Contains(f.Id))} features without a tutorial.");
        b.AppendLine();
        b.AppendLine("## Features");
        b.AppendLine();
        b.AppendLine("Screenshots / videos / tutorials that show or explain each feature; *changed* until the assets it flagged are confirmed.");
        b.AppendLine();
        var children = set.Features.Where(f => f.Parent is not null).ToLookup(f => f.Parent!, StringComparer.Ordinal);
        var ids = set.Features.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        void Write(Feature f, int depth)
        {
            var state = states.GetValueOrDefault(f.Id)?.Status is "changed" ? " — **changed**" : "";
            b.Append(' ', depth * 2).AppendLine($"- {Escape(f.Title)} `{f.Id}` ({f.Kind}{(f.Route is null || depth > 0 ? "" : ", " + f.Route)}): "
                                                  + $"{Count(f.Id, "screenshot")} / {Count(f.Id, "video")} / {Count(f.Id, "tutorial")}{state}");
            foreach (var child in children[f.Id].OrderBy(c => c.Id, StringComparer.Ordinal)) Write(child, depth + 1);
        }
        foreach (var root in set.Features.Where(f => f.Parent is null || !ids.Contains(f.Parent)).OrderBy(f => f.Id, StringComparer.Ordinal)) Write(root, 0);
        b.AppendLine();
        b.AppendLine("## Tutorials");
        b.AppendLine();
        b.AppendLine("| Id | Title | Video | Languages | Status | Features | Open flags |");
        b.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var t in set.Tutorials.OrderBy(t => t.Id, StringComparer.Ordinal))
        {
            var open = flags[CatalogSet.TutorialAsset(t.Id)].Count();
            b.AppendLine($"| `{t.Id}` | {Escape(t.Title)} | {(t.Composition is null ? "–" : $"`{t.Composition}`")} | {string.Join(", ", t.Languages)} | "
                         + $"{(open > 0 ? "needs-regeneration" : t.Status)} | {string.Join(", ", t.Features.Select(f => $"`{f}`"))} | {open} |");
        }
        b.AppendLine();
        b.AppendLine("## Open flags");
        b.AppendLine();
        if (set.Flags.Count == 0) b.AppendLine("None.");
        else
        {
            b.AppendLine("| Asset | Feature | Why | Raised |");
            b.AppendLine("|---|---|---|---|");
            foreach (var f in set.Flags.OrderBy(f => f.Asset, StringComparer.Ordinal).ThenBy(f => f.Feature, StringComparer.Ordinal))
                b.AppendLine($"| `{f.Asset}` | `{f.Feature}` | {Escape(f.Chain)} | {f.RaisedAt}{(f.RaisedCommit is null ? "" : $" ({f.RaisedCommit})")} |");
        }
        b.AppendLine();
        b.Append(DocsReport.Markdown(set));
        return b.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string Escape(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);

    /// <summary>Errors when the database or the Markdown do not hold what the text holds.</summary>
    public static IEnumerable<Finding> Check(string root, MediaConfig config, CatalogSet set)
    {
        var database = Path.Combine(root, config.Catalog.Database);
        var stored = Read(database);
        if (stored is null) yield return new Finding("error", $"{config.Catalog.Database} is missing or unreadable: run media catalog build");
        else
            foreach (var part in Differences(set, stored))
                yield return new Finding("error", $"{config.Catalog.Database} is out of sync with {part}: run media catalog build (after a merge: resolve the text, then build)");
        var markdownPath = Path.Combine(root, config.Catalog.Directory, MarkdownFile);
        if (!File.Exists(markdownPath) || File.ReadAllText(markdownPath).Replace("\r\n", "\n", StringComparison.Ordinal) != Markdown(set))
            yield return new Finding("error", $"{config.Catalog.Directory}{MarkdownFile} is not up to date: run media catalog build");
        var translationsPath = Path.Combine(root, config.Catalog.Directory, TranslationCatalog.MarkdownFile);
        if (!File.Exists(translationsPath) || File.ReadAllText(translationsPath).Replace("\r\n", "\n", StringComparison.Ordinal) != TranslationCatalog.Markdown(set, FirstSet(config)))
            yield return new Finding("error", $"{config.Catalog.Directory}{TranslationCatalog.MarkdownFile} is not up to date: run media catalog build");
    }

    private static string FirstSet(MediaConfig config) => config.Translations.ResourceSets.FirstOrDefault() ?? "SharedResource";
}
