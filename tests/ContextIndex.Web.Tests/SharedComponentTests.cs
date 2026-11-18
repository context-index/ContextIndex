using static ContextIndex.Web.Tests.Dom;
using AngleSharp.Dom;
using System.Globalization;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Web.Components.Shared;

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
    [InlineData("verified", "verified", "mud-chip-color-success")]
    [InlineData("documented", "documented", "mud-chip-color-info")]
    [InlineData("inferred", "inferred", "mud-chip-color-warning")]
    [InlineData("potential", "inferred", "mud-chip-color-warning")]
    [InlineData("unresolved", "unknown", "mud-chip-color-default")]
    public void CertaintyChip_uses_label_and_color_per_certainty(string certainty, string expectedLabel, string expectedClass)
    {
        var cut = context.Render<CertaintyChip>(p => p.Add(c => c.Certainty, certainty));

        var chip = One(cut, ".mud-chip");
        Assert.Contains(expectedLabel, chip.TextContent, StringComparison.Ordinal);
        Assert.Contains(expectedClass, chip.ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void CertaintyChip_is_localized_in_german()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<CertaintyChip>(p => p.Add(c => c.Certainty, "verified"));
        Assert.Contains("verifiziert", One(cut, ".mud-chip").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void StatCard_renders_label_value_and_hint()
    {
        var cut = context.Render<StatCard>(p => p
            .Add(c => c.Label, "Documents")
            .Add(c => c.Value, "1,234")
            .Add(c => c.Hint, "12 code files"));

        Assert.Contains("Documents", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("1,234", One(cut, "h5").TextContent, StringComparison.Ordinal);
        Assert.Contains("12 code files", cut.Markup, StringComparison.Ordinal);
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
    public void GraphSvg_renders_nodes_edges_and_reports_clicks()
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
        string? clicked = null;
        var cut = context.Render<GraphSvg>(p => p
            .Add(c => c.Nodes, nodes)
            .Add(c => c.Edges, edges)
            .Add(c => c.RootKey, "table:dbo.orders")
            .Add(c => c.Direction, "upstream")
            .Add(c => c.OnNodeClick, key => clicked = key));

        Assert.Equal(3, All(cut, "g.ci-node").Count);
        Assert.Single(All(cut, "g.ci-root"));
        var paths = All(cut, "path.ci-edge");
        Assert.Equal(2, paths.Count);
        Assert.Contains(paths, p => p.GetAttribute("stroke-dasharray") is not null);
        Assert.Contains("OrderController", cut.Markup, StringComparison.Ordinal);

        One(cut, "g[data-key='type:orderservice']").Click();
        Assert.Equal("type:orderservice", clicked);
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
