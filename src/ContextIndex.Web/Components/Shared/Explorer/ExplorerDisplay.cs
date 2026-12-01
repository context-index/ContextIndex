// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Knowledge.Explorer;

namespace ContextIndex.Web.Components.Shared.Explorer;

/// <summary>How the client groups nodes: the server's structure (directories, modules, projects), by project, by kind, or flat.</summary>
public static class ExplorerGrouping
{
    public const string Structure = "structure";
    public const string Project = "project";
    public const string Kind = "kind";
    public const string None = "none";
}

/// <summary>Client-side view options (no server round trip): grouping, collapsed groups, hidden kinds and projects.</summary>
public sealed record ExplorerDisplayOptions
{
    public string GroupBy { get; init; } = ExplorerGrouping.Structure;
    public IReadOnlySet<string> Collapsed { get; init; } = new HashSet<string>(StringComparer.Ordinal);
    public IReadOnlySet<string> HiddenKinds { get; init; } = new HashSet<string>(StringComparer.Ordinal);
    public IReadOnlySet<string> HiddenProjects { get; init; } = new HashSet<string>(StringComparer.Ordinal);
    /// <summary>Hide relations weaker than this certainty (verified, documented, inferred, unknown).</summary>
    public string? MinimumCertainty { get; init; }
}

/// <summary>A node as displayed (after grouping and collapsing).</summary>
public sealed record DisplayNode(ExplorerNode Node, string? Parent, bool IsGroup, bool Collapsed, int HiddenMembers)
{
    public string Id => Node.Id;
}

/// <summary>An edge as displayed; collapsed groups aggregate the edges of their members.</summary>
public sealed record DisplayEdge(string Id, string Source, string Target, string Kind, string Certainty, int Count, bool Aggregated, bool InCycle,
    bool CrossProject, bool Declared, bool CrossBoundary, IReadOnlyList<ExplorerEdge> Members);

public sealed record DisplayGraph(IReadOnlyList<DisplayNode> Nodes, IReadOnlyList<DisplayEdge> Edges, int HiddenNodes, int HiddenEdges)
{
    public static DisplayGraph Empty { get; } = new([], [], 0, 0);
}

/// <summary>
/// Turns a server graph into what the canvas and the table show: hides filtered kinds/projects/certainties, applies the
/// grouping and collapses groups (their members' edges are lifted to the group and aggregated). Pure and deterministic.
/// </summary>
public static class ExplorerDisplay
{
    public static DisplayGraph Build(ExplorerGraph graph, ExplorerDisplayOptions options)
    {
        var byId = graph.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        bool Hidden(ExplorerNode n) => !n.IsGroup && !n.Focus
            && (options.HiddenKinds.Contains(n.Kind) || (n.ProjectId is not null && options.HiddenProjects.Contains(n.ProjectId)));
        var visible = graph.Nodes.Where(n => !Hidden(n)).ToList();
        var hiddenNodes = graph.Nodes.Count - visible.Count;

        // Grouping: structural parents, or synthetic groups per project/kind, or none.
        var nodes = new List<(ExplorerNode Node, string? Parent, bool IsGroup)>();
        switch (options.GroupBy)
        {
            case ExplorerGrouping.Project:
            case ExplorerGrouping.Kind:
            {
                var byProject = options.GroupBy == ExplorerGrouping.Project;
                var groups = new SortedDictionary<string, ExplorerNode>(StringComparer.Ordinal);
                foreach (var node in visible)
                {
                    // Expanded structural groups disappear; collapsed ones stay as leaves (they stand for hidden content).
                    if (node.IsGroup && !node.Collapsed) continue;
                    var value = byProject ? node.ProjectId : node.Kind;
                    string? parent = null;
                    if (!string.IsNullOrEmpty(value))
                    {
                        parent = (byProject ? "grp:project:" : "grp:kind:") + value;
                        groups.TryAdd(parent, new ExplorerNode
                        {
                            Id = parent, Kind = byProject ? "project" : value, Category = byProject ? ExplorerCategories.Project : ExplorerCategories.Module,
                            Label = value, ProjectId = byProject ? value : null, IsGroup = true,
                        });
                    }
                    nodes.Add((node, parent, node.IsGroup));
                }
                foreach (var group in groups.Values) nodes.Insert(0, (group, null, true));
                break;
            }
            case ExplorerGrouping.None:
                foreach (var node in visible.Where(n => !n.IsGroup || n.Collapsed)) nodes.Add((node, null, node.IsGroup));
                break;
            default:
                foreach (var node in visible) nodes.Add((node, node.Parent is not null && byId.ContainsKey(node.Parent) && !Hidden(byId[node.Parent]) ? node.Parent : null, node.IsGroup));
                break;
        }

        // Collapse: members of collapsed groups are replaced by the group.
        var parents = nodes.ToDictionary(n => n.Node.Id, n => n.Parent, StringComparer.Ordinal);
        string? CollapsedAncestor(string id)
        {
            string? result = null;
            var guard = 0;
            for (var current = parents.GetValueOrDefault(id); current is not null && guard++ < 64; current = parents.GetValueOrDefault(current))
                if (options.Collapsed.Contains(current)) result = current;
            return result;
        }
        var replacement = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (node, _, _) in nodes)
            if (CollapsedAncestor(node.Id) is { } ancestor) replacement[node.Id] = ancestor;
        var hiddenMembers = replacement.Values.GroupBy(v => v, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var displayNodes = nodes.Where(n => !replacement.ContainsKey(n.Node.Id))
            .Select(n => new DisplayNode(n.Node, n.Parent, n.IsGroup, n.Node.Collapsed || options.Collapsed.Contains(n.Node.Id),
                hiddenMembers.GetValueOrDefault(n.Node.Id)))
            .ToList();
        var present = displayNodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);

        var minimum = CertaintyRank(options.MinimumCertainty ?? "unknown");
        var hiddenEdges = 0;
        var lifted = new Dictionary<(string, string, string), List<ExplorerEdge>>();
        foreach (var edge in graph.Edges)
        {
            if (CertaintyRank(edge.Certainty) > minimum && !edge.Declared) { hiddenEdges++; continue; }
            var source = replacement.GetValueOrDefault(edge.Source, edge.Source);
            var target = replacement.GetValueOrDefault(edge.Target, edge.Target);
            if (!present.Contains(source) || !present.Contains(target)) { hiddenEdges++; continue; }
            if (source == target) continue;
            if (!lifted.TryGetValue((source, target, edge.Kind), out var list)) lifted[(source, target, edge.Kind)] = list = [];
            list.Add(edge);
        }
        var displayEdges = lifted.Select(item =>
        {
            var ((source, target, kind), members) = (item.Key, item.Value);
            var best = members.MinBy(m => CertaintyRank(m.Certainty))!;
            var aggregated = members.Count > 1 || members.Any(m => m.Aggregated) || source != members[0].Source || target != members[0].Target;
            var id = members.Count == 1 && source == members[0].Source && target == members[0].Target ? members[0].Id : source + "->" + target + "#" + kind;
            return new DisplayEdge(id, source, target, kind, best.Certainty, members.Sum(m => m.Count), aggregated, members.Any(m => m.InCycle),
                members.Any(m => m.CrossProject), members.All(m => m.Declared), members.Any(m => m.CrossBoundary), members);
        }).OrderBy(e => e.Source, StringComparer.Ordinal).ThenBy(e => e.Target, StringComparer.Ordinal).ThenBy(e => e.Kind, StringComparer.Ordinal).ToList();
        return new DisplayGraph(displayNodes, displayEdges, hiddenNodes, hiddenEdges);
    }

    /// <summary>The displayed graph as an explorer graph (for the Mermaid export of exactly what is shown).</summary>
    public static ExplorerGraph ToGraph(ExplorerGraph source, DisplayGraph display) => source with
    {
        Nodes = display.Nodes.Select(n => n.Node with { Parent = n.Parent, IsGroup = n.IsGroup, Collapsed = n.Collapsed }).ToList(),
        Edges = display.Edges.Select(e => new ExplorerEdge
        {
            Id = e.Id, Source = e.Source, Target = e.Target, Kind = e.Kind, Certainty = e.Certainty, Count = e.Count, Aggregated = e.Aggregated,
            InCycle = e.InCycle, CrossProject = e.CrossProject, Declared = e.Declared, CrossBoundary = e.CrossBoundary,
        }).ToList(),
    };

    /// <summary>Ids of nodes whose label, key or path contains <paramref name="text"/> (case-insensitive).</summary>
    public static IReadOnlyList<string> Search(DisplayGraph display, string? text)
    {
        var query = text?.Trim();
        if (string.IsNullOrEmpty(query)) return [];
        return display.Nodes.Where(n => n.Node.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
                                        || (n.Node.Key?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
                                        || (n.Node.Location?.Path.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            .Select(n => n.Id).ToList();
    }

    public static int CertaintyRank(string? certainty) => certainty?.ToLowerInvariant() switch
    {
        "verified" => 0,
        "documented" => 1,
        "inferred" => 2,
        _ => 3,
    };

    /// <summary>Visual class of a node kind: code, db, docs, api or arch (styling; never the only signal).</summary>
    public static string KindClass(ExplorerNode node) => node.Kind switch
    {
        "table" or "view" or "column" or "procedure" or "sql_function" or "trigger" or "index" or "foreign_key" or "primary_key" or "database" or "schema" or "sequence" or "sql" => "db",
        "document" or "section" or "feature" or "diagram" or "diagram_node" or "markdown" or "html" or "text" => "docs",
        "endpoint" => "api",
        "application" or "service" or "module" or "package" or "library" => "arch",
        _ => "code",
    };
}

/// <summary>A request to load more around a node: <c>both</c>, <c>outgoing</c> or <c>incoming</c> neighbours, or a group's members.</summary>
public sealed record ExplorerExpansion(ExplorerNode Node, string Direction);
