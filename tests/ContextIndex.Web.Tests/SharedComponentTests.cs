// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using static ContextIndex.Web.Tests.Dom;
using AngleSharp.Dom;
using System.Globalization;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Tests;

public sealed class SharedComponentTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public SharedComponentTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    [Theory]
    [InlineData("verified", "verified", "Verified")]
    [InlineData("documented", "documented", "Documented")]
    [InlineData("inferred", "inferred", "Inferred")]
    [InlineData("potential", "inferred", "Inferred")]
    [InlineData("unresolved", "unknown", "Unknown")]
    public void CertaintyBadge_uses_label_and_style_per_certainty(string certainty, string expectedCertainty, string expectedLabel)
    {
        var cut = context.Render<CertaintyBadge>(p => p.Add(c => c.Certainty, certainty));

        var badge = One(cut, ".ci-certainty");
        Assert.Equal(expectedCertainty, badge.GetAttribute("data-certainty"));
        Assert.Contains("ci-certainty-" + expectedCertainty, badge.ClassName, StringComparison.Ordinal);
        Assert.Contains(expectedLabel, badge.TextContent, StringComparison.OrdinalIgnoreCase);
        // Never color only: an icon and a tooltip explaining the certainty accompany the label.
        Assert.NotNull(badge.QuerySelector("svg"));
        Assert.False(string.IsNullOrEmpty(badge.GetAttribute("title")));
    }

    [Fact]
    public void CertaintyBadge_is_localized_in_german()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<CertaintyBadge>(p => p.Add(c => c.Certainty, "verified"));
        Assert.Contains("verifiziert", One(cut, ".ci-certainty").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("sqlite", "SQLite", "ci-badge-neutral")]
    [InlineData("postgresql", "PostgreSQL", "ci-badge-info")]
    [InlineData("shared-postgresql", "Shared PostgreSQL", "ci-badge-warning")]
    [InlineData("shared-sqlite", "Shared SQLite", "ci-badge-warning")]
    public void StorageBadge_names_the_database_provider_with_icon_and_accessible_label(string storage, string name, string toneClass)
    {
        var cut = context.Render<StorageBadge>(p => p.Add(c => c.Storage, storage));
        var badge = One(cut, "[data-testid=storage-badge]");
        Assert.Equal(storage, badge.GetAttribute("data-storage"));
        Assert.Contains(toneClass, badge.ClassName, StringComparison.Ordinal);
        Assert.NotNull(badge.QuerySelector("svg"));
        // Never color only: the provider name is visible text, prefixed for screen readers, and in the tooltip.
        Assert.Equal("Database: " + name, badge.TextContent.Trim());
        Assert.Equal("Database: " + name, badge.GetAttribute("title"));
        Assert.Null(badge.GetAttribute("aria-hidden"));
        Assert.Equal(storage.StartsWith("shared-", StringComparison.Ordinal), badge.ClassName!.Contains("ci-badge-dashed", StringComparison.Ordinal));
    }

    [Fact]
    public void StorageBadge_is_localized_hidden_when_decorative_and_empty_without_storage()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var german = context.Render<StorageBadge>(p => p.Add(c => c.Storage, "shared-postgresql").Add(c => c.Decorative, true));
        var badge = One(german, "[data-testid=storage-badge]");
        Assert.Equal("Datenbank: Gemeinsames PostgreSQL", badge.TextContent.Trim());
        Assert.Equal("true", badge.GetAttribute("aria-hidden"));
        Assert.Empty(context.Render<StorageBadge>(p => p.Add(c => c.Storage, null)).Markup.Trim());
    }

    [Fact]
    public void StatTile_renders_label_value_and_hint()
    {
        var cut = context.Render<StatTile>(p => p
            .Add(c => c.Label, "Documents")
            .Add(c => c.Value, "1,234")
            .Add(c => c.Hint, "12 code files"));

        Assert.Contains("Documents", One(cut, ".ci-stat-label").TextContent, StringComparison.Ordinal);
        Assert.Equal("1,234", One(cut, ".ci-stat-value").TextContent.Trim());
        Assert.Contains("12 code files", One(cut, ".ci-stat-hint").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void LineNumberedContent_numbers_lines_from_start_and_highlights_target()
    {
        var lines = LineNumberedContent.Split("first\r\nsecond\nthird");
        var cut = context.Render<LineNumberedContent>(p => p
            .Add(c => c.Lines, lines)
            .Add(c => c.StartLine, 41)
            .Add(c => c.HighlightStart, 42));

        var rows = All(cut, ".ci-line");
        Assert.Equal(3, rows.Count);
        Assert.Equal("L41", rows[0].Id);
        Assert.Equal("L43", rows[2].Id);
        Assert.Equal("42", One(cut, "#L42 .ci-ln").TextContent);
        Assert.Contains("ci-line-hl", One(cut, "#L42").ClassName, StringComparison.Ordinal);
        Assert.DoesNotContain("ci-line-hl", One(cut, "#L41").ClassName, StringComparison.Ordinal);
        Assert.Equal("second", One(cut, "#L42 .ci-lc").TextContent);
    }

    [Fact]
    public void BarList_scales_bars_relative_to_maximum()
    {
        var cut = context.Render<BarList>(p => p.Add(c => c.Items, new List<BarList.Bar> { new("markdown", 50), new("sql", 25) }));

        var fills = All(cut, ".ci-bar-fill");
        Assert.Equal(2, fills.Count);
        Assert.Contains("width:100%", fills[0].GetAttribute("style"), StringComparison.Ordinal);
        Assert.Contains("width:50%", fills[1].GetAttribute("style"), StringComparison.Ordinal);
    }

    [Fact]
    public void BarList_shows_empty_state()
    {
        var cut = context.Render<BarList>(p => p.Add(c => c.Items, new List<BarList.Bar>()));
        Assert.Contains("No data.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void RunStatusChip_localizes_known_status_and_passes_through_unknown()
    {
        var known = context.Render<RunStatusChip>(p => p.Add(c => c.Status, "CompletedWithErrors"));
        Assert.Contains("Completed with errors", known.Markup, StringComparison.Ordinal);

        var unknown = context.Render<RunStatusChip>(p => p.Add(c => c.Status, "Mystery"));
        Assert.Contains("Mystery", unknown.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void DependencyGraph_renders_node_buttons_certainty_edges_and_reports_selection()
    {
        var nodes = new List<GraphNode>
        {
            Node("table:dbo.orders", "Orders", "table", 0),
            Node("type:orderservice", "OrderService", "class", 1),
            Node("type:ordercontroller", "OrderController", "class", 2),
        };
        var edges = new List<GraphEdge>
        {
            Edge("type:orderservice", "table:dbo.orders", "verified"),
            Edge("type:ordercontroller", "type:orderservice", "inferred"),
        };
        string? selected = null;
        var cut = context.Render<DependencyGraph>(p => p
            .Add(c => c.Nodes, nodes)
            .Add(c => c.Edges, edges)
            .Add(c => c.RootKey, "table:dbo.orders")
            .Add(c => c.Direction, "upstream")
            .Add(c => c.SelectedKeyChanged, key => selected = key));

        Assert.Equal(3, All(cut, "button.ci-dnode").Count);
        Assert.Single(All(cut, "button.ci-dnode-root"));
        Assert.Single(All(cut, "path.ci-dedge-verified"));
        Assert.Single(All(cut, "path.ci-dedge-inferred"));
        Assert.Contains("OrderController", One(cut, "button[data-key='type:ordercontroller']").GetAttribute("aria-label"), StringComparison.Ordinal);

        One(cut, "button[data-key='type:orderservice']").Click();
        Assert.Equal("type:orderservice", selected);
        Assert.Equal("true", One(cut, "button[data-key='type:orderservice']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void GraphLayout_places_dependents_left_and_dependencies_right_of_root()
    {
        var nodes = new List<GraphNode>
        {
            Node("root", "Root", "class", 0),
            Node("caller", "Caller", "class", 1),
            Node("dependency", "Dependency", "table", 1),
            Node("deep", "Deep", "column", 2),
        };
        var edges = new List<GraphEdge>
        {
            Edge("caller", "root", "verified"),
            Edge("root", "dependency", "documented"),
            Edge("dependency", "deep", "verified"),
        };

        var layout = GraphLayout.Compute(nodes, edges, "root", "both");
        var x = layout.Nodes.ToDictionary(n => n.Key, n => n.X);

        Assert.True(x["caller"] < x["root"]);
        Assert.True(x["root"] < x["dependency"]);
        Assert.True(x["dependency"] < x["deep"]);
        Assert.Equal(3, layout.Edges.Count);
        Assert.All(layout.Edges, e => Assert.StartsWith("M", e.Path, StringComparison.Ordinal));
        Assert.True(layout.Width > 4 * GraphLayout.NodeWidth);
    }

    [Fact]
    public void GraphLayout_handles_empty_graph()
    {
        var layout = GraphLayout.Compute([], [], null, null);
        Assert.Empty(layout.Nodes);
        Assert.Empty(layout.Edges);
    }

    private static GraphNode Node(string key, string name, string kind, int distance) =>
        new() { Key = key, Name = name, Kind = kind, Distance = distance, Projects = ["shop"] };

    private static GraphEdge Edge(string from, string to, string certainty) => new()
    {
        From = from, To = to, Kind = "uses", Certainty = certainty, Resolution = "exact",
        Evidence = new EntityLocation(1, "shop", "src", "a.cs", 1, 1, certainty),
    };

    public ValueTask DisposeAsync() => context.DisposeAsync();
}
