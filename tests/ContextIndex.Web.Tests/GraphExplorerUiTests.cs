// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Explorer;
using ContextIndex.Web.Components.Shared.Explorer;
using ContextIndex.Web.Components.UI;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>The graph explorer UI: client-side grouping/collapsing/filtering, the table alternative, the evidence panel and the workbench.</summary>
public sealed class GraphExplorerUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public GraphExplorerUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static EntityLocation Location(string path, int line) => new(42, "shop", "src", path, line, line + 2, "verified");

    private static ExplorerEvidence Evidence(string path, int line, string certainty) => new()
    {
        Location = Location(path, line), FromKey = "method:a.run()", ToKey = "table:sales.orders", Kind = "reads", Certainty = certainty, Resolution = "exact",
        Origin = "csharp",
    };

    /// <summary>Project → module → two classes and a table; the service reads the table, the controller calls the service.</summary>
    private static ExplorerGraph Graph() => new()
    {
        View = ExplorerViews.Architecture,
        Nodes =
        [
            new() { Id = "p:shop", Kind = "project", Category = ExplorerCategories.Project, Label = "Shop", ProjectId = "shop", IsGroup = true, MemberCount = 3 },
            new() { Id = "m:shop/src", Kind = "module", Category = ExplorerCategories.Module, Label = "src", ProjectId = "shop", Parent = "p:shop", IsGroup = true, MemberCount = 2 },
            new()
            {
                Id = "e:shop|type:orderservice", Kind = "class", Category = ExplorerCategories.Entity, Label = "OrderService", Key = "type:orderservice", ProjectId = "shop",
                Parent = "m:shop/src", Role = "service", RoleCertainty = "inferred", Certainty = "verified", Location = Location("Orders.cs", 10),
            },
            new()
            {
                Id = "e:shop|type:orderscontroller", Kind = "class", Category = ExplorerCategories.Entity, Label = "OrdersController", Key = "type:orderscontroller",
                ProjectId = "shop", Parent = "m:shop/src", Role = "api", RoleCertainty = "verified", Certainty = "verified", Location = Location("Orders.cs", 40), Focus = true,
            },
            new()
            {
                Id = "e:db|table:sales.orders", Kind = "table", Category = ExplorerCategories.Entity, Label = "Orders", Key = "table:sales.orders", ProjectId = "db",
                Certainty = "verified", Location = Location("schema.sql", 3),
            },
        ],
        Edges =
        [
            new()
            {
                Id = "e1", Source = "e:shop|type:orderservice", Target = "e:db|table:sales.orders", Kind = "reads", Certainty = "inferred", Count = 3, Aggregated = true,
                CrossProject = true, Evidence = [Evidence("Orders.cs", 12, "inferred"), Evidence("Orders.cs", 20, "inferred")],
            },
            new()
            {
                Id = "e2", Source = "e:shop|type:orderscontroller", Target = "e:shop|type:orderservice", Kind = "calls", Certainty = "verified", Count = 1, Verified = true,
                Evidence = [Evidence("Orders.cs", 44, "verified") with { Kind = "calls" }],
            },
        ],
        FocusId = "e:shop|type:orderscontroller",
        Completeness = new ExplorerCompleteness { NodeLimit = 150, EdgeLimit = 600 },
        NodeKinds = ["class", "table"],
        RelationKinds = ["calls", "reads"],
    };

    [Fact]
    public void Display_groups_by_structure_project_kind_or_not_at_all()
    {
        var graph = Graph();
        var structure = ExplorerDisplay.Build(graph, new ExplorerDisplayOptions());
        Assert.Equal("m:shop/src", structure.Nodes.Single(n => n.Id == "e:shop|type:orderservice").Parent);
        Assert.Equal(2, structure.Edges.Count);

        var byProject = ExplorerDisplay.Build(graph, new ExplorerDisplayOptions { GroupBy = ExplorerGrouping.Project });
        Assert.Equal("grp:project:shop", byProject.Nodes.Single(n => n.Id == "e:shop|type:orderservice").Parent);
        Assert.Equal("grp:project:db", byProject.Nodes.Single(n => n.Id == "e:db|table:sales.orders").Parent);
        Assert.DoesNotContain(byProject.Nodes, n => n.Id == "m:shop/src");

        var byKind = ExplorerDisplay.Build(graph, new ExplorerDisplayOptions { GroupBy = ExplorerGrouping.Kind });
        Assert.Equal("grp:kind:class", byKind.Nodes.Single(n => n.Id == "e:shop|type:orderscontroller").Parent);

        var flat = ExplorerDisplay.Build(graph, new ExplorerDisplayOptions { GroupBy = ExplorerGrouping.None });
        Assert.All(flat.Nodes, n => Assert.Null(n.Parent));
        Assert.Equal(3, flat.Nodes.Count);
    }

    [Fact]
    public void Display_collapses_groups_filters_kinds_and_certainty_and_searches()
    {
        var graph = Graph();
        var collapsed = ExplorerDisplay.Build(graph, new ExplorerDisplayOptions { Collapsed = new HashSet<string> { "m:shop/src" } });
        Assert.DoesNotContain(collapsed.Nodes, n => n.Id.StartsWith("e:shop|", StringComparison.Ordinal));
        var module = collapsed.Nodes.Single(n => n.Id == "m:shop/src");
        Assert.True(module.Collapsed);
        Assert.Equal(2, module.HiddenMembers);
        // The service's edge is lifted to the module; the internal controller → service edge disappears.
        var lifted = Assert.Single(collapsed.Edges);
        Assert.Equal(("m:shop/src", "e:db|table:sales.orders", 3, true), (lifted.Source, lifted.Target, lifted.Count, lifted.Aggregated));

        var withoutTables = ExplorerDisplay.Build(graph, new ExplorerDisplayOptions { HiddenKinds = new HashSet<string> { "table" } });
        Assert.DoesNotContain(withoutTables.Nodes, n => n.Id == "e:db|table:sales.orders");
        Assert.Equal(1, withoutTables.HiddenNodes);
        Assert.Single(withoutTables.Edges);
        // The focus is never hidden by a kind filter.
        Assert.Contains(ExplorerDisplay.Build(graph, new ExplorerDisplayOptions { HiddenKinds = new HashSet<string> { "class" } }).Nodes, n => n.Node.Focus);

        var documentedOnly = ExplorerDisplay.Build(graph, new ExplorerDisplayOptions { MinimumCertainty = "documented" });
        Assert.Equal(["e2"], documentedOnly.Edges.Select(e => e.Id));
        Assert.Equal(1, documentedOnly.HiddenEdges);

        Assert.Empty(ExplorerDisplay.Search(collapsed, "orderserv"));
        Assert.Equal(["e:shop|type:orderservice"], ExplorerDisplay.Search(ExplorerDisplay.Build(graph, new ExplorerDisplayOptions()), "orderserv"));
        Assert.Contains("e:db|table:sales.orders", ExplorerDisplay.Search(ExplorerDisplay.Build(graph, new ExplorerDisplayOptions()), "schema.sql"));
        var mermaid = ExplorerMermaid.Render(ExplorerDisplay.ToGraph(graph, collapsed));
        Assert.Contains("src (2)", mermaid, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService", mermaid, StringComparison.Ordinal);
    }

    [Fact]
    public void Table_lists_nodes_and_relationships_and_selects_rows()
    {
        string? selectedNode = null, selectedEdge = null;
        var display = ExplorerDisplay.Build(Graph(), new ExplorerDisplayOptions());
        var cut = context.Render<ExplorerTable>(p => p
            .Add(c => c.Display, display)
            .Add(c => c.OnNodeSelected, (string id) => selectedNode = id)
            .Add(c => c.OnEdgeSelected, (string id) => selectedEdge = id));
        Assert.Contains("Nodes (5)", One(cut, "[data-testid=graph-node-table]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Relationships (2)", One(cut, "[data-testid=graph-edge-table]").TextContent, StringComparison.Ordinal);
        All(cut, "[data-node-id]").Single(b => b.TextContent == "OrderService").Click();
        Assert.Equal("e:shop|type:orderservice", selectedNode);
        One(cut, "[data-edge-id='e1']").Click();
        Assert.Equal("e1", selectedEdge);
        // Certainty is labelled in text, not only by color.
        Assert.Contains(All(cut, "[data-testid=graph-edge-table] .ci-certainty"), b => b.TextContent.Contains("Inferred", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Evidence_panel_shows_a_node_with_role_and_actions_and_a_relationship_with_its_evidence_rows()
    {
        var graph = Graph();
        var display = ExplorerDisplay.Build(graph, new ExplorerDisplayOptions());
        ExplorerExpansion? expansion = null;
        var cut = context.Render<ExplorerEvidencePanel>(p => p
            .Add(c => c.Graph, graph).Add(c => c.Display, display).Add(c => c.View, ExplorerViews.Architecture)
            .Add(c => c.NodeId, "e:shop|type:orderservice")
            .Add(c => c.OnExpand, (ExplorerExpansion e) => expansion = e));
        Assert.Equal("OrderService", One(cut, "[data-testid=evidence-subject]").TextContent);
        Assert.Equal("Service", One(cut, "[data-testid=evidence-role]").TextContent.Trim());
        Assert.Contains("Role: Inferred", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("shop/src/Orders.cs:10-12", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(2, All(cut, "[data-testid=evidence-edges] li").Count);
        One(cut, "[data-testid=evidence-expand-in]").Click();
        Assert.Equal(("e:shop|type:orderservice", "incoming"), (expansion!.Node.Id, expansion.Direction));
        Assert.Equal("/documents/42?line=10", One(cut, "[data-testid=evidence-open-source]").GetAttribute("href"));

        cut.Render(p => p.Add(c => c.NodeId, null).Add(c => c.EdgeId, "e1"));
        Assert.Contains("reads", One(cut, "[data-testid=evidence-subject]").TextContent, StringComparison.Ordinal);
        Assert.Equal("3 relations", One(cut, "[data-testid=evidence-count]").TextContent);
        var rows = All(cut, "[data-testid=evidence-rows] li");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Orders.cs:12-14", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("1 more evidence row is not listed.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Cross-project", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Workbench_filters_kinds_switches_to_the_table_and_exports_mermaid()
    {
        var cut = context.Render<GraphExplorerView>(p => p.Add(c => c.View, ExplorerViews.Architecture).Add(c => c.Graph, Graph()).Add(c => c.Title, "Architecture map"));
        Assert.NotEmpty(All(cut, "[data-testid=graph-canvas-host]"));
        Assert.Contains("5 nodes · 2 relationships shown", One(cut, "[data-testid=graph-counts]").TextContent, StringComparison.Ordinal);
        // The focus is selected initially.
        Assert.Equal("OrdersController", One(cut, "[data-testid=evidence-subject]").TextContent);

        var tableChip = All(cut, "[data-testid=graph-kind-filter] button").Single(b => b.TextContent.Trim() == "table");
        Assert.Equal("true", tableChip.GetAttribute("aria-pressed"));
        tableChip.Click();
        Assert.Equal("false", All(cut, "[data-testid=graph-kind-filter] button").Single(b => b.TextContent.Trim() == "table").GetAttribute("aria-pressed"));
        Assert.Contains("4 nodes · 1 relationship shown", One(cut, "[data-testid=graph-counts]").TextContent, StringComparison.Ordinal);

        All(cut, "[role=tab]").Single(t => t.TextContent.Contains("Table", StringComparison.Ordinal)).Click();
        Assert.NotEmpty(All(cut, "[data-testid=graph-node-table]"));
        Assert.Empty(All(cut, "[data-testid=graph-canvas-host]"));

        One(cut, "[data-testid=graph-mermaid]").Click();
        Assert.Contains("flowchart LR", One(cut, "[data-testid=graph-mermaid-source]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Orders\"", One(cut, "[data-testid=graph-mermaid-source]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Workbench_is_localized_in_german()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<GraphExplorerView>(p => p.Add(c => c.View, ExplorerViews.Architecture).Add(c => c.Graph, Graph()));
        Assert.Contains("Knoten finden", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Gruppieren nach", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Mermaid-Export", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_explorer_is_part_of_the_workspace_navigation()
    {
        var match = NavCatalog.Find("graph/knowledge?focus=x");
        Assert.NotNull(match);
        Assert.Equal("NavGraphExplorer", match.Value.Entry.LabelKey);
        Assert.Equal("NavWorkspace", match.Value.Section.LabelKey);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
