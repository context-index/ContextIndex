// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Modules.Knowledge;

namespace ContextIndex.Web.Components.Shared;

/// <summary>URL builders and display helpers shared by the pages.</summary>
public static class Ui
{
    public static string DocumentUrl(long documentId, int? line = null) =>
        line is > 0 ? $"/documents/{documentId}?line={line}" : $"/documents/{documentId}";

    public static string EntityUrl(string key) => "/explore/entity?key=" + Uri.EscapeDataString(key);

    public static string TableUrl(string nameOrKey) => "/explore/table?name=" + Uri.EscapeDataString(nameOrKey);

    public static string HierarchyUrl(string projectId) => "/explore/hierarchy?project=" + Uri.EscapeDataString(projectId);

    public static string ProjectUrl(string projectId) => "/projects/" + Uri.EscapeDataString(projectId);

    /// <summary>Entities that have a dedicated table view.</summary>
    public static bool IsTableKind(string? kind) => kind is "table" or "view";

    public static string Location(EntityLocation location) =>
        $"{location.ProjectId}/{location.Source}/{location.Path}:{Lines(location.StartLine, location.EndLine)}";

    /// <summary>
    /// A path split before its last segment ("shop/code/src/", "Orders.cs:6-13"), for a middle ellipsis that keeps the file name.
    /// </summary>
    public static (string Head, string Tail) SplitPath(string path)
    {
        var slash = path.LastIndexOfAny(['/', '\\']);
        return slash < 0 || slash == path.Length - 1 ? ("", path) : (path[..(slash + 1)], path[(slash + 1)..]);
    }

    public static string Lines(int start, int end) =>
        end > start ? $"{start}-{end}" : start.ToString(CultureInfo.InvariantCulture);

    public static string Date(DateTimeOffset? value) => value?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "–";

    public static string Time(DateTimeOffset? value) => value?.ToLocalTime().ToString("t", CultureInfo.CurrentCulture) ?? "–";

    /// <summary>"now", "5 min ago", "3 h ago", "2 d ago" (localized), falling back to the date after a week.</summary>
    public static string Relative(Microsoft.Extensions.Localization.IStringLocalizer localizer, DateTimeOffset? value)
    {
        if (value is not { } at) return "–";
        var age = DateTimeOffset.UtcNow - at;
        if (age < TimeSpan.FromMinutes(1)) return localizer["AgoNow"];
        if (age < TimeSpan.FromHours(1)) return localizer["AgoMinutes", (int)age.TotalMinutes];
        if (age < TimeSpan.FromDays(1)) return localizer["AgoHours", (int)age.TotalHours];
        if (age < TimeSpan.FromDays(7)) return localizer["AgoDays", (int)age.TotalDays];
        return Date(at);
    }

    /// <summary>Compact number (12.3k, 4.1M) for metric tiles.</summary>
    public static string Compact(long value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000d).ToString("0.#", CultureInfo.CurrentCulture) + "M",
        >= 100_000 => (value / 1_000d).ToString("0", CultureInfo.CurrentCulture) + "k",
        >= 10_000 => (value / 1_000d).ToString("0.#", CultureInfo.CurrentCulture) + "k",
        _ => value.ToString("N0", CultureInfo.CurrentCulture),
    };

    public static string Bytes(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0.0} KB",
        _ => $"{bytes} B",
    };

    public static string ShortCommit(string? commit) => string.IsNullOrEmpty(commit) ? "–" : commit.Length > 10 ? commit[..10] : commit;

    /// <summary>
    /// A Git branch for display: the detached-HEAD marker (<see cref="Core.Plugins.SourceRevision.DetachedBranch"/>, stored untranslated)
    /// becomes the localized "detached HEAD"; other branch names are shown as they are.
    /// </summary>
    public static string? Branch(Microsoft.Extensions.Localization.IStringLocalizer localizer, string? branch) =>
        branch == Core.Plugins.SourceRevision.DetachedBranch ? localizer["DetachedHead"].Value : branch;

    /// <summary>
    /// Branch and short commit of a folder's last indexing ("main @ 1a2b3c4d5e"), or null when neither is known. A detached HEAD is
    /// shown as its commit with the localized "detached HEAD".
    /// </summary>
    public static string? IndexedRevision(Microsoft.Extensions.Localization.IStringLocalizer localizer, string? branch, string? commit, int commitLength = 10)
    {
        if (branch is null && commit is null) return null;
        var shortCommit = commit is null ? null : ShortCommit(commit) is var c && c.Length > commitLength ? c[..commitLength] : ShortCommit(commit);
        if (branch == Core.Plugins.SourceRevision.DetachedBranch && shortCommit is not null) return $"{shortCommit} ({localizer["DetachedHead"].Value})";
        var name = Branch(localizer, branch);
        return name is null ? shortCommit : shortCommit is null ? name : $"{name} @ {shortCommit}";
    }


    /// <summary>Stroke colors used by the SVG graph (work in light and dark mode).</summary>
    public static string CertaintyStroke(string? certainty) => certainty?.ToLowerInvariant() switch
    {
        "verified" => "#2e9d5b",
        "documented" => "#2f81f7",
        "inferred" or "potential" => "#d29922",
        _ => "#8b949e",
    };





    /// <summary>Splits a comma/semicolon/whitespace separated list.</summary>
    public static List<string> SplitList(string? text) =>
        (text ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Splits text into lines, dropping blank lines.</summary>
    public static List<string> SplitLines(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    public static string Truncate(string? text, int length) =>
        string.IsNullOrEmpty(text) || text.Length <= length ? text ?? "" : text[..Math.Max(1, length - 1)] + "…";

    /// <summary>Document kinds produced by the built-in analyzers (used for search filters): documentation formats, then the languages.</summary>
    public static readonly IReadOnlyList<string> DocumentKinds =
        ["markdown", "text", "html", "svg", "mermaid", .. ContextIndex.Core.Text.SourceLanguages.All.Select(l => l.Id)];

    /// <summary>Document kinds of source code (the "code" search tab): every code language except SQL, which has its own tab.</summary>
    public static readonly IReadOnlyList<string> CodeDocumentKinds =
        [.. ContextIndex.Core.Text.SourceLanguages.All.Where(l => l.IsCode && l.Id != "sql").Select(l => l.Id)];

    /// <summary>Entity kinds offered as explorer filters.</summary>
    public static readonly IReadOnlyList<string> EntityKinds =
    [
        "application", "feature", "service", "module", "endpoint", "class", "interface", "record", "struct", "enum", "widget",
        "method", "function", "property", "table", "view", "column", "trigger", "procedure", "sql_function", "index",
        "diagram", "diagram_node", "document", "section",
    ];

    /// <summary>Relation kinds offered as trace filters.</summary>
    public static readonly IReadOnlyList<string> RelationKinds =
    [
        "calls", "reads", "writes", "references", "depends_on", "foreign_key", "on_table", "inherits", "implements", "uses",
        "imports", "exposes", "maps_to", "flows_to", "links_to", "mentions", "describes", "depicts", "part_of", "state_of",
    ];
}
