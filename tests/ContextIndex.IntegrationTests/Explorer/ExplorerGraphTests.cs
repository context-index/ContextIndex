// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge.Explorer;

namespace ContextIndex.IntegrationTests.Explorer;

/// <summary>Graph building blocks of the explorer: aggregation, limits, collapsing, cycle detection and the Mermaid export.</summary>
public sealed class ExplorerGraphTests
{
    private static ExplorerNode Node(string id, string? parent = null, bool group = false) => new()
    {
        Id = id, Kind = group ? "module" : "class", Category = group ? ExplorerCategories.Module : ExplorerCategories.Entity, Label = id, Parent = parent, IsGroup = group,
    };

    private static ExplorerEdge Edge(string source, string target, string kind = "calls", string certainty = "verified") => new()
    {
        Id = source + "->" + target + "#" + kind, Source = source, Target = target, Kind = kind, Certainty = certainty,
    };

    private static RelationRecord Relation(string from, string to, Certainty certainty, int line = 1, string kind = RelationKinds.Calls) => new()
    {
        Id = line, ProjectId = "p", DocumentId = 1, DocumentPath = "a.cs", SourceName = "src", FromKey = from, ToKey = to, ResolvedKey = to,
        ResolvedProjectId = "p", Resolution = "exact", Kind = kind, Certainty = certainty, Line = line,
    };

    private static ExplorerContext Context() => new()
    {
        Scope = AccessScope.LocalAdministrator("test"), ProjectIds = ["p"], ProjectNames = new Dictionary<string, string>(), MaxCertainty = Certainty.Inferred,
        Evidence = null, Depth = 2, MaxNodes = 100, MaxEdges = 400, Request = new ExplorerRequest(),
    };

    [Fact]
    public void Cycles_are_found_as_strongly_connected_components_with_a_shortest_path()
    {
        var nodes = new[] { "a", "b", "c", "d", "x", "y" }.Select(id => Node(id)).ToList();
        var edges = new[] { Edge("a", "b"), Edge("b", "c"), Edge("c", "a"), Edge("c", "d"), Edge("x", "y"), Edge("y", "x") };
        var (cycles, cycleEdges) = ExplorerCycles.Find(nodes, edges);
        Assert.Equal(2, cycles.Count);
        Assert.Equal(["a", "b", "c", "a"], cycles[0]);
        Assert.Equal(["x", "y", "x"], cycles[1]);
        Assert.Equal(5, cycleEdges.Count);
        Assert.DoesNotContain("c->d#calls", cycleEdges);
    }

    [Fact]
    public void Cycle_detection_handles_long_chains_without_recursion()
    {
        const int count = 50000;
        var nodes = Enumerable.Range(0, count).Select(i => Node("n" + i)).ToList();
        var edges = Enumerable.Range(0, count).Select(i => Edge("n" + i, "n" + ((i + 1) % count))).ToList();
        var (cycles, cycleEdges) = ExplorerCycles.Find(nodes, edges);
        Assert.Single(cycles);
        Assert.Equal(count + 1, cycles[0].Count);
        Assert.Equal(count, cycleEdges.Count);
        // Without the closing edge there is no cycle.
        Assert.Empty(ExplorerCycles.Find(nodes, edges.Take(count - 1).ToList()).Cycles);
    }

    [Fact]
    public void Declared_edges_and_edges_of_expanded_groups_are_not_cycles()
    {
        var nodes = new[] { Node("g", group: true), Node("a", "g"), Node("b") };
        var edges = new[] { Edge("a", "b"), Edge("b", "g") };
        Assert.Empty(ExplorerCycles.Find(nodes, edges).Cycles);
        var declared = new[] { Edge("a", "b"), Edge("b", "a") with { Declared = true } };
        Assert.Empty(ExplorerCycles.Find([Node("a"), Node("b")], declared).Cycles);
    }

    [Fact]
    public void Builder_aggregates_edges_keeps_the_strongest_evidence_and_enforces_limits()
    {
        var builder = new ExplorerGraphBuilder(ExplorerViews.Knowledge, nodeLimit: 3, edgeLimit: 2);
        foreach (var id in new[] { "a", "b", "c" }) Assert.True(builder.TryAdd(Node(id)));
        Assert.False(builder.TryAdd(Node("d")));
        Assert.True(builder.TryAdd(Node("a")));
        for (var line = 1; line <= 10; line++)
            builder.AddRelation("a", "b", Relation("x", "y", line == 7 ? Certainty.Verified : Certainty.Inferred, line), line == 7 ? Certainty.Verified : Certainty.Inferred, aggregated: true);
        builder.AddRelation("a", "b", Relation("x", "y", Certainty.Inferred, 3), Certainty.Inferred, aggregated: true); // same row again: counted once
        builder.AddRelation("b", "c", Relation("y", "z", Certainty.Documented), Certainty.Documented, aggregated: false);
        builder.AddRelation("c", "a", Relation("z", "x", Certainty.Inferred), Certainty.Inferred, aggregated: false);
        builder.AddRelation("a", "d", Relation("x", "w", Certainty.Verified), Certainty.Verified, aggregated: false);
        builder.AddRelation("a", "a", Relation("x", "x", Certainty.Verified), Certainty.Verified, aggregated: false);

        var graph = builder.Build(Context());
        Assert.Equal(3, graph.Nodes.Count);
        Assert.Equal(2, graph.Edges.Count);
        var ab = graph.Edges.Single(e => e.Source == "a" && e.Target == "b");
        Assert.Equal(10, ab.Count);
        Assert.Equal("verified", ab.Certainty);
        Assert.True(ab.Verified);
        Assert.False(ab.InferredOnly);
        Assert.Equal(ExplorerLimits.EvidencePerEdge, ab.Evidence.Count);
        Assert.Equal(7, ab.Evidence[0].Location.StartLine);
        var c = graph.Completeness;
        Assert.True(c.Truncated);
        Assert.Equal(1, c.OmittedNodes);
        // a→d (missing node) and the weakest edge c→a (edge limit) are left out.
        Assert.Equal(2, c.OmittedEdges);
        Assert.DoesNotContain(graph.Edges, e => e.Source == "c");
    }

    [Fact]
    public void Collapsing_a_group_lifts_and_merges_the_edges_of_its_members()
    {
        var builder = new ExplorerGraphBuilder(ExplorerViews.Files, 100, 100);
        builder.TryAdd(Node("dir", group: true));
        builder.TryAdd(Node("a", "dir"));
        builder.TryAdd(Node("b", "dir"));
        builder.TryAdd(Node("x"));
        builder.AddRelation("a", "x", Relation("a1", "x1", Certainty.Inferred, 1), Certainty.Inferred, aggregated: false);
        builder.AddRelation("b", "x", Relation("b1", "x1", Certainty.Documented, 2), Certainty.Documented, aggregated: false);
        builder.AddRelation("a", "b", Relation("a1", "b1", Certainty.Verified, 3), Certainty.Verified, aggregated: false);
        builder.Collapse(new HashSet<string> { "dir" });
        var graph = builder.Build(Context());
        Assert.Equal(["dir", "x"], graph.Nodes.Select(n => n.Id).Order());
        Assert.True(graph.Nodes.Single(n => n.Id == "dir").Collapsed);
        var lifted = Assert.Single(graph.Edges);
        Assert.Equal(("dir", "x", 2, "documented"), (lifted.Source, lifted.Target, lifted.Count, lifted.Certainty));
        Assert.True(lifted.Aggregated);
    }

    [Fact]
    public void Mermaid_export_nests_groups_marks_certainty_and_escapes_labels()
    {
        var graph = new ExplorerGraph
        {
            View = ExplorerViews.Architecture,
            Nodes =
            [
                Node("p", group: true) with { Label = "Shop \"backend\"" },
                Node("m", "p", group: true) with { Label = "src" },
                Node("a", "m") with { Label = "OrderService" },
                Node("t") with { Label = "Orders", Kind = "table" },
                Node("f") with { Label = "Focus", Focus = true },
            ],
            Edges = [Edge("a", "t", "reads") with { Count = 3 }, Edge("a", "f", "uses", "inferred"), Edge("t", "f", "maps_to", "unknown"), Edge("m", "a")],
            Completeness = new ExplorerCompleteness(),
        };
        var mermaid = ExplorerMermaid.Render(graph);
        Assert.StartsWith("flowchart LR\n", mermaid, StringComparison.Ordinal);
        Assert.Contains("subgraph n0[\"Shop #quot;backend#quot;\"]", mermaid, StringComparison.Ordinal);
        Assert.Contains("        subgraph n1[\"src\"]", mermaid, StringComparison.Ordinal);
        Assert.Contains("n2 -->|\"reads ×3\"| n3", mermaid, StringComparison.Ordinal);
        Assert.Contains("n2 -.->|\"uses (inferred)\"| n4", mermaid, StringComparison.Ordinal);
        Assert.Contains("n3 -.->|\"maps_to (unknown) ?\"| n4", mermaid, StringComparison.Ordinal);
        Assert.Contains("n3[(\"table: Orders\")]", mermaid, StringComparison.Ordinal);
        Assert.Contains("class n4 focus;", mermaid, StringComparison.Ordinal);
        // A group cannot be linked to its own member.
        Assert.DoesNotContain("n1 -->", mermaid, StringComparison.Ordinal);
    }
}
