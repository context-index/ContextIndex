// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.UnitTests.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Mermaid.DiagramTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Html;

public sealed class HtmlDiagramTests
{
    private const string DocumentKey = "document:docs/architecture.html";
    private static readonly string Page = HtmlAnalyzerTests.Page;

    private static string NodeKey(string id) => Node(id, DocumentKey);

    private static string DiagramKey(int line) => Diagram(line, DocumentKey);

    private static string SectionKey(string html, string marker) => "section:docs/architecture.html#l" + LineOf(html, marker);

    internal static readonly string GraphvizSvg = Lines(
        "<svg width=\"206pt\" height=\"188pt\" viewBox=\"0.00 0.00 206.00 188.00\" xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">",
        "<g id=\"graph0\" class=\"graph\" transform=\"scale(1 1) rotate(0) translate(4 184)\">",
        "<title>Pipeline</title>",
        "<polygon fill=\"white\" stroke=\"none\" points=\"-4,4 -4,-184 202,-184 202,4 -4,4\"/>",
        "<g id=\"clust1\" class=\"cluster\">",
        "<title>cluster_backend</title>",
        "<polygon fill=\"none\" stroke=\"black\" points=\"8,-8 8,-136 110,-136 110,-8 8,-8\"/>",
        "<text text-anchor=\"middle\" x=\"59\" y=\"-120.8\" font-family=\"Times,serif\" font-size=\"14.00\">Backend</text>",
        "</g>",
        "<!-- api -->",
        "<g id=\"node1\" class=\"node\">",
        "<title>api</title>",
        "<ellipse fill=\"none\" stroke=\"black\" cx=\"59\" cy=\"-88\" rx=\"27\" ry=\"18\"/>",
        "<text text-anchor=\"middle\" x=\"59\" y=\"-84.3\" font-family=\"Times,serif\" font-size=\"14.00\">API</text>",
        "</g>",
        "<!-- db -->",
        "<g id=\"node2\" class=\"node\">",
        "<title>db</title>",
        "<ellipse fill=\"none\" stroke=\"black\" cx=\"59\" cy=\"-34\" rx=\"27\" ry=\"18\"/>",
        "<text text-anchor=\"middle\" x=\"59\" y=\"-30.3\" font-family=\"Times,serif\" font-size=\"14.00\">Database</text>",
        "</g>",
        "<!-- client -->",
        "<g id=\"node3\" class=\"node\">",
        "<title>client</title>",
        "<ellipse fill=\"none\" stroke=\"black\" cx=\"160\" cy=\"-162\" rx=\"34\" ry=\"18\"/>",
        "<text text-anchor=\"middle\" x=\"160\" y=\"-158.3\" font-family=\"Times,serif\" font-size=\"14.00\">Client</text>",
        "</g>",
        "<!-- api&#45;&gt;db -->",
        "<g id=\"edge1\" class=\"edge\">",
        "<title>api&#45;&gt;db</title>",
        "<path fill=\"none\" stroke=\"black\" d=\"M59,-69.7C59,-62.41 59,-53.73 59,-45.54\"/>",
        "<polygon fill=\"black\" stroke=\"black\" points=\"62.5,-45.62 59,-35.62 55.5,-45.62 62.5,-45.62\"/>",
        "<text text-anchor=\"middle\" x=\"76\" y=\"-57.8\" font-family=\"Times,serif\" font-size=\"14.00\">SQL</text>",
        "</g>",
        "<!-- client&#45;&gt;api:n -->",
        "<g id=\"edge2\" class=\"edge\">",
        "<title>client&#45;&gt;api:n</title>",
        "<path fill=\"none\" stroke=\"black\" d=\"M141.37,-146.5C124.89,-133.65 100.45,-114.6 82.5,-100.61\"/>",
        "<polygon fill=\"black\" stroke=\"black\" points=\"84.82,-97.98 74.79,-94.6 80.52,-103.5 84.82,-97.98\"/>",
        "</g>",
        "</g>",
        "</svg>");

    [Fact]
    public async Task Data_attribute_diagrams_yield_nodes_and_typed_edges()
    {
        var analysis = await HtmlAnalyzerTests.AnalyzeAsync(Page);

        var line = LineOf(Page, "<div class=\"architecture-diagram\"");
        var diagram = Entity(analysis, DiagramKey(line));
        Assert.Equal(EntityKinds.Diagram, diagram.Kind);
        Assert.Equal("Service Map", diagram.Name);
        Assert.Equal("html", Prop(diagram, "diagramType"));
        Assert.Equal(line, diagram.StartLine);
        Assert.Equal(LineOf(Page, "  </div>\n  <h2>1.2"), diagram.EndLine);
        Assert.Equal(SectionKey(Page, "<h3>1.1.1"), diagram.ContainerKey);
        Assert.Equal(Certainty.Documented, diagram.Certainty);

        var web = Entity(analysis, NodeKey("web"));
        Assert.Equal(EntityKinds.DiagramNode, web.Kind);
        Assert.Equal("Web Shop", web.Name);
        Assert.Equal(LineOf(Page, "data-node-id=\"web\""), web.StartLine);
        Assert.Equal(diagram.Key, web.ContainerKey);
        Assert.Equal("Order Service", Entity(analysis, NodeKey("orders")).Name);
        Assert.Equal("service", Prop(Entity(analysis, NodeKey("orders")), "nodeType"));
        Assert.Equal("Orders DB", Entity(analysis, NodeKey("db")).Name);
        Assert.Equal("Backend group", Entity(analysis, NodeKey("group")).Name);
        var cache = Entity(analysis, NodeKey("cache"));
        Assert.Equal("Cache", cache.Name);
        Assert.Equal(NodeKey("group"), cache.ContainerKey);
        var billing = Entity(analysis, NodeKey("billing"));
        Assert.Equal("true", Prop(billing, "implicit"));
        Assert.Equal(diagram.Key, billing.ContainerKey);

        var calls = Relation(analysis, NodeKey("web"), NodeKey("orders"));
        Assert.Equal(RelationKinds.Calls, calls.Kind);
        Assert.Equal("places order", Prop(calls, "label"));
        Assert.Equal(LineOf(Page, "data-from=\"web\""), calls.Line);
        Assert.Equal(Certainty.Documented, calls.Certainty);
        Assert.Equal(RelationKinds.Writes, Relation(analysis, NodeKey("orders"), NodeKey("db")).Kind);
        var sends = Relation(analysis, NodeKey("orders"), NodeKey("billing"));
        Assert.Equal(RelationKinds.FlowsTo, sends.Kind);
        Assert.Equal("invoice", Prop(sends, "label"));
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == LineOf(Page, "dangling"));
    }

    [Fact]
    public async Task Relationship_tables_produce_name_only_relations()
    {
        var analysis = await HtmlAnalyzerTests.AnalyzeAsync(Page);

        var reads = Relation(analysis, "any:orderservice", "any:customerdb");
        Assert.Equal(RelationKinds.Reads, reads.Kind);
        Assert.Equal("liest", Prop(reads, "label"));
        Assert.Equal("Kundendaten", reads.Description);
        Assert.Equal(LineOf(Page, "<td>CustomerDb"), reads.Line);
        Assert.Equal(Certainty.Documented, reads.Certainty);

        Assert.Equal(RelationKinds.Calls, Relation(analysis, "any:orderservice", "any:paymentservice").Kind);
        Assert.Equal(RelationKinds.Calls, Relation(analysis, "any:orderservice", "any:auditservice").Kind);
        var exports = Relation(analysis, "any:reporting", "any:orderservice");
        Assert.Equal(RelationKinds.DependsOn, exports.Kind);
        Assert.Equal("Exports", Prop(exports, "label"));
        Assert.Equal(4, analysis.Relations.Count(r => r.FromKey.StartsWith("any:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Relationship_tables_without_thead_use_the_first_row()
    {
        var html = Lines(
            "<table>",
            "<tr><th>Source</th><th>Target</th></tr>",
            "<tr><td>`Billing`</td><td>Ledger; Tax</td></tr>",
            "</table>",
            "<table><tr><th>Name</th><th>Type</th></tr><tr><td>a</td><td>b</td></tr></table>");

        var analysis = await HtmlAnalyzerTests.AnalyzeAsync(html);

        Assert.Equal(RelationKinds.DependsOn, Relation(analysis, "any:billing", "any:ledger").Kind);
        Assert.Equal(3, Relation(analysis, "any:billing", "any:tax").Line);
        Assert.Equal(2, analysis.Relations.Count);
    }

    [Fact]
    public async Task Graphviz_svg_output_yields_nodes_clusters_and_edges()
    {
        var html = Lines("<html><body>", "<h2>4 Pipeline</h2>", "<figure>", GraphvizSvg, "</figure>", "</body></html>");

        var analysis = await HtmlAnalyzerTests.AnalyzeAsync(html);

        var svgLine = LineOf(html, "<svg");
        var diagram = Entity(analysis, DiagramKey(svgLine));
        Assert.Equal("Pipeline", diagram.Name);
        Assert.Equal("graphviz", Prop(diagram, "diagramType"));
        Assert.Equal(LineOf(html, "</svg>"), diagram.EndLine);
        Assert.Equal(SectionKey(html, "<h2>4 Pipeline"), diagram.ContainerKey);

        var cluster = Entity(analysis, NodeKey("cluster_backend"));
        Assert.Equal("Backend", cluster.Name);
        Assert.Equal("true", Prop(cluster, "subgraph"));
        Assert.Equal(diagram.Key, cluster.ContainerKey);

        var api = Entity(analysis, NodeKey("api"));
        Assert.Equal("API", api.Name);
        Assert.Equal(LineOf(html, "<g id=\"node1\""), api.StartLine);
        Assert.Equal(LineOf(html, "<g id=\"node1\"") + 4, api.EndLine);
        Assert.Equal(cluster.Key, api.ContainerKey);
        Assert.Equal(cluster.Key, Entity(analysis, NodeKey("db")).ContainerKey);
        Assert.Equal(diagram.Key, Entity(analysis, NodeKey("client")).ContainerKey);
        Assert.Equal("Client", Entity(analysis, NodeKey("client")).Name);

        var sql = Relation(analysis, NodeKey("api"), NodeKey("db"));
        Assert.Equal(RelationKinds.FlowsTo, sql.Kind);
        Assert.Equal("SQL", Prop(sql, "label"));
        Assert.Equal("->", Prop(sql, "arrow"));
        Assert.Equal(LineOf(html, "<g id=\"edge1\""), sql.Line);
        Assert.Equal(LineOf(html, "<g id=\"edge2\""), Relation(analysis, NodeKey("client"), NodeKey("api")).Line);
        Assert.Equal(2, analysis.Relations.Count);
        AssertNoWarnings(analysis);
    }

    [Fact]
    public async Task Svg_files_are_parsed_as_html()
    {
        var svg = Lines(
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>",
            "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\"",
            " \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">",
            "<!-- Generated by graphviz version 9.0.0 (20230911.1827)",
            " -->",
            "<!-- Title: deps Pages: 1 -->",
            "<svg width=\"62pt\" height=\"116pt\"",
            " viewBox=\"0.00 0.00 62.00 116.00\" xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">",
            "<g id=\"graph0\" class=\"graph\" transform=\"scale(1 1) rotate(0) translate(4 112)\">",
            "<title>deps</title>",
            "<polygon fill=\"white\" stroke=\"none\" points=\"-4,4 -4,-112 58,-112 58,4 -4,4\"/>",
            "<!-- a -->",
            "<g id=\"node1\" class=\"node\">",
            "<title>a</title>",
            "<ellipse fill=\"none\" stroke=\"black\" cx=\"27\" cy=\"-90\" rx=\"27\" ry=\"18\"/>",
            "<text text-anchor=\"middle\" x=\"27\" y=\"-84.95\" font-family=\"Times,serif\" font-size=\"14.00\">Service A</text>",
            "</g>",
            "<!-- b -->",
            "<g id=\"node2\" class=\"node\">",
            "<title>b</title>",
            "<ellipse fill=\"none\" stroke=\"black\" cx=\"27\" cy=\"-18\" rx=\"27\" ry=\"18\"/>",
            "<text text-anchor=\"middle\" x=\"27\" y=\"-12.95\" font-family=\"Times,serif\" font-size=\"14.00\">Service B</text>",
            "</g>",
            "<!-- a&#45;&#45;b -->",
            "<g id=\"edge1\" class=\"edge\">",
            "<title>a&#45;&#45;b</title>",
            "<path fill=\"none\" stroke=\"black\" d=\"M27,-71.7C27,-60.85 27,-46.92 27,-36.1\"/>",
            "</g>",
            "</g>",
            "</svg>");
        var context = Context(documentKey: "document:docs/diagrams/deps.svg");

        var analysis = await HtmlAnalyzerTests.AnalyzeAsync(svg, "docs/diagrams/deps.svg", context);

        Assert.Equal("deps", analysis.Title);
        var diagram = Entity(analysis, "diagram:docs/diagrams/deps.svg#l7");
        Assert.Equal("deps", diagram.Name);
        Assert.Null(diagram.ContainerKey);
        var a = Entity(analysis, "diagram_node:docs/diagrams/deps.svg#a");
        Assert.Equal("Service A", a.Name);
        Assert.Equal(13, a.StartLine);
        var edge = Relation(analysis, a.Key, "diagram_node:docs/diagrams/deps.svg#b");
        Assert.Equal("--", Prop(edge, "arrow"));
        Assert.Equal("false", Prop(edge, "directed"));
        Assert.Equal(25, edge.Line);
        Assert.Contains(analysis.Chunks!, c => c.Text.Contains("Service A") && c.Text.Contains("Service B"));
        Assert.All(analysis.Chunks!, c => Assert.DoesNotContain("a--b", c.Text));
    }

    [Fact]
    public async Task Embedded_mermaid_is_delegated_to_the_fragment_analyzer()
    {
        var html = MermaidPage();
        var fragments = new RecordingFragmentAnalyzer((content, firstLine) =>
        {
            var result = new DocumentAnalysis();
            result.Entities.Add(new ExtractedEntity { Key = "diagram:fake#l" + firstLine, Kind = EntityKinds.Diagram, Name = "fake", StartLine = firstLine });
            result.Relations.Add(new ExtractedRelation { FromKey = "x", ToKey = "y" + firstLine, Kind = RelationKinds.FlowsTo, Line = firstLine });
            return result;
        });

        var analysis = await HtmlAnalyzerTests.AnalyzeAsync(html, context: Context(documentKey: DocumentKey, fragments: fragments));

        Assert.Equal(3, fragments.Calls.Count);
        Assert.Equal(("mermaid", "graph LR\n  A --> B\n", LineOf(html, "<pre class=\"mermaid\">") + 1), fragments.Calls[0]);
        Assert.Equal(("mermaid", "\nsequenceDiagram\n  A->>B: hi\n", LineOf(html, "<div class=\"mermaid\">")), fragments.Calls[1]);
        Assert.Equal(("mermaid", "classDiagram\n  Animal <|-- Duck", LineOf(html, "<code")), fragments.Calls[2]);
        var fake = Entity(analysis, "diagram:fake#l" + (LineOf(html, "<pre class=\"mermaid\">") + 1));
        Assert.Equal(SectionKey(html, "<h2>3.4 Flows"), fake.ContainerKey);
        Assert.Equal(3, analysis.Relations.Count(r => r.FromKey == "x"));
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Info && d.Line == LineOf(html, "data-processed"));
    }

    [Fact]
    public async Task Embedded_mermaid_is_parsed_directly_without_fragment_analyzer()
    {
        var html = MermaidPage();

        var withoutFragments = await HtmlAnalyzerTests.AnalyzeAsync(html);
        var withNullFragments = await HtmlAnalyzerTests.AnalyzeAsync(html,
            context: Context(documentKey: DocumentKey, fragments: new RecordingFragmentAnalyzer()));

        foreach (var analysis in new[] { withoutFragments, withNullFragments })
        {
            var flow = Entity(analysis, DiagramKey(LineOf(html, "<pre class=\"mermaid\">") + 1));
            Assert.Equal("flowchart", Prop(flow, "diagramType"));
            Assert.Equal(SectionKey(html, "<h2>3.4 Flows"), flow.ContainerKey);
            Assert.Equal(LineOf(html, "  A --&gt; B"), Assert.Single(analysis.Relations, r => r.Kind == RelationKinds.FlowsTo).Line);
            var call = Assert.Single(analysis.Relations, r => r.Kind == RelationKinds.Calls);
            Assert.Equal(LineOf(html, "  A-&gt;&gt;B: hi"), call.Line);
            Assert.Equal(LineOf(html, "  Animal &lt;|-- Duck"), Relation(analysis, NodeKey("Duck"), NodeKey("Animal")).Line);
            Entity(analysis, DiagramKey(LineOf(html, "<div class=\"mermaid\">")));
            Entity(analysis, DiagramKey(LineOf(html, "<code")));
        }
    }

    private static string MermaidPage() => Lines(
        "<html><body>",
        "<h2>3.4 Flows</h2>",
        "<pre class=\"mermaid\">",
        "graph LR",
        "  A --&gt; B",
        "</pre>",
        "<div class=\"mermaid\">",
        "sequenceDiagram",
        "  A-&gt;&gt;B: hi",
        "</div>",
        "<pre><code class=\"language-mermaid\">classDiagram",
        "  Animal &lt;|-- Duck</code></pre>",
        "<div class=\"mermaid\" data-processed=\"true\"><svg><g><text>A</text></g></svg></div>",
        "</body></html>");
}
