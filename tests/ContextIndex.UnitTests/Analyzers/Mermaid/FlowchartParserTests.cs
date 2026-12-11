// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Mermaid.DiagramTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Mermaid;

public sealed class FlowchartParserTests
{
    private readonly MermaidDiagramParser parser = new();

    [Fact]
    public void Parses_all_node_shapes_with_labels_and_exact_lines()
    {
        var text = Lines(
            "%% leading comment",
            "%%{init: {\"theme\": \"dark\"}}%%",
            "flowchart LR",
            "    %% shapes",
            "    A[Rectangle] --> B(Rounded)",
            "    C([Stadium]) --> D[[Subroutine]]",
            "    E[(Orders DB)] --> F((Circle))",
            "    G>Asymmetric] --> H{Decision?}",
            "    I{{Hexagon}} --> J[/Parallelogram/]",
            "    K[\\Alt parallelogram\\] --> L[/Trapezoid\\]",
            "    M[\\Alt trapezoid/] --> N(((Double circle)))",
            "    O[\"Quoted (with parens)\"] --> P[\"`**Markdown** string`\"]",
            "    Q@{ shape: cyl, label: \"Shape data\" }",
            "    R");

        var analysis = parser.Parse(Context(), text, 10);

        AssertNoWarnings(analysis);
        var diagram = Entity(analysis, Diagram(10));
        Assert.Equal(EntityKinds.Diagram, diagram.Kind);
        Assert.Equal("Mermaid flowchart (line 10)", diagram.Name);
        Assert.Equal("flowchart", Prop(diagram, "diagramType"));
        Assert.Equal("LR", Prop(diagram, "direction"));
        Assert.Equal(10, diagram.StartLine);
        Assert.Equal(23, diagram.EndLine);
        Assert.Equal(Certainty.Documented, diagram.Certainty);
        Assert.Null(diagram.ContainerKey);

        var expected = new (string Id, string Label, string Shape, int Line)[]
        {
            ("A", "Rectangle", "rect", 14), ("B", "Rounded", "rounded", 14),
            ("C", "Stadium", "stadium", 15), ("D", "Subroutine", "subroutine", 15),
            ("E", "Orders DB", "database", 16), ("F", "Circle", "circle", 16),
            ("G", "Asymmetric", "asymmetric", 17), ("H", "Decision?", "diamond", 17),
            ("I", "Hexagon", "hexagon", 18), ("J", "Parallelogram", "parallelogram", 18),
            ("K", "Alt parallelogram", "parallelogram-alt", 19), ("L", "Trapezoid", "trapezoid", 19),
            ("M", "Alt trapezoid", "trapezoid-alt", 20), ("N", "Double circle", "double-circle", 20),
            ("O", "Quoted (with parens)", "rect", 21), ("P", "Markdown string", "rect", 21),
            ("Q", "Shape data", "database", 22), ("R", "R", "rect", 23),
        };
        foreach (var (id, label, shape, line) in expected)
        {
            var node = Entity(analysis, Node(id));
            Assert.Equal(EntityKinds.DiagramNode, node.Kind);
            Assert.Equal(label, node.Name);
            Assert.Equal(id, Prop(node, "nodeId"));
            Assert.Equal(label, Prop(node, "label"));
            Assert.Equal(shape, Prop(node, "shape"));
            Assert.Equal(line, node.StartLine);
            Assert.Equal(Diagram(10), node.ContainerKey);
            Assert.Equal(Certainty.Documented, node.Certainty);
        }
        Assert.Equal("diagram_node:docs/architecture.md#a", Node("A"));
        Assert.Equal(8, analysis.Relations.Count);
        Assert.All(analysis.Relations, r => Assert.Equal(RelationKinds.FlowsTo, r.Kind));
    }

    [Fact]
    public void Parses_link_types_labels_chains_and_ampersands()
    {
        var text = Lines(
            "graph TD",
            "  A -->|yes| B",
            "  A -- no --> C",
            "  B -.-> D",
            "  C -. maybe .-> D",
            "  D ==> E",
            "  E == strong ==> F",
            "  F --o G",
            "  G --x H",
            "  H o--o I",
            "  I <--> J",
            "  J x--x K",
            "  K --- L",
            "  L ~~~ M",
            "  M --> N --> O",
            "  P & Q --> R & S",
            "  T ---> U",
            "  V -..-> W",
            "  X === Y",
            "  Y -->|\"quoted | pipe\"| Z",
            "  Z e1@--> A");

        var analysis = parser.Parse(Context(Certainty.Verified), text, 1);

        AssertNoWarnings(analysis);
        void Edge(string from, string to, string arrow, string? label, int line, bool bidirectional = false)
        {
            var relation = Relation(analysis, Node(from), Node(to));
            Assert.Equal(RelationKinds.FlowsTo, relation.Kind);
            Assert.Equal(arrow, Prop(relation, "arrow"));
            Assert.Equal(label, Prop(relation, "label"));
            Assert.Equal(line, relation.Line);
            Assert.Equal(Certainty.Verified, relation.Certainty);
            Assert.Equal(bidirectional ? "true" : null, Prop(relation, "bidirectional"));
        }

        Edge("A", "B", "-->", "yes", 2);
        Edge("A", "C", "-->", "no", 3);
        Edge("B", "D", "-.->", null, 4);
        Edge("C", "D", "-.->", "maybe", 5);
        Edge("D", "E", "==>", null, 6);
        Edge("E", "F", "==>", "strong", 7);
        Edge("F", "G", "--o", null, 8);
        Edge("G", "H", "--x", null, 9);
        Edge("H", "I", "o--o", null, 10, bidirectional: true);
        Edge("I", "J", "<-->", null, 11, bidirectional: true);
        Edge("J", "K", "x--x", null, 12, bidirectional: true);
        Edge("K", "L", "---", null, 13);
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == Node("L") && r.ToKey == Node("M"));
        Edge("M", "N", "-->", null, 15);
        Edge("N", "O", "-->", null, 15);
        foreach (var from in new[] { "P", "Q" })
        foreach (var to in new[] { "R", "S" })
            Edge(from, to, "-->", null, 16);
        Edge("T", "U", "--->", null, 17);
        Edge("V", "W", "-..->", null, 18);
        Edge("X", "Y", "===", null, 19);
        Edge("Y", "Z", "-->", "quoted | pipe", 20);
        Edge("Z", "A", "-->", null, 21);
        Entity(analysis, Node("M"));
        Assert.Equal("TD", Prop(Entity(analysis, Diagram(1)), "direction"));
        Assert.Equal("flowchart", Prop(Entity(analysis, Diagram(1)), "diagramType"));
        Assert.Equal("graph", Prop(Entity(analysis, Diagram(1)), "keyword"));
    }

    [Fact]
    public void Parses_subgraphs_unicode_labels_and_ignores_styling_statements()
    {
        var text = Lines(
            "flowchart TB",
            "    subgraph backend [Backend Services]",
            "        api[Bestell-API] --> svc(Größenprüfung)",
            "        subgraph data[\"Datenhaltung\"]",
            "            db[(Kundendatenbank)]",
            "        end",
            "        svc --> db",
            "    end",
            "    subgraph \"Externe Systeme\"",
            "        pay[Zahlungsanbieter]",
            "    end",
            "    client([Kunde 👤]) --> api",
            "    svc --> pay",
            "    classDef important fill:#f96",
            "    class api important",
            "    style db fill:#bbf",
            "    linkStyle 0 stroke:#ff3",
            "    click api \"https://example.com\"",
            "    api:::important --> audit[Prüfprotokoll]",
            "    Prüfung{Ist bezahlt?} -->|Ja ✓| pay");

        var analysis = parser.Parse(Context(), text, 5);

        AssertNoWarnings(analysis);
        var diagramKey = Diagram(5);
        var backend = Entity(analysis, Node("backend"));
        Assert.Equal("Backend Services", backend.Name);
        Assert.Equal("true", Prop(backend, "subgraph"));
        Assert.Null(Prop(backend, "shape"));
        Assert.Equal(diagramKey, backend.ContainerKey);
        Assert.Equal(6, backend.StartLine);
        Assert.Equal(12, backend.EndLine);

        var data = Entity(analysis, Node("data"));
        Assert.Equal("Datenhaltung", data.Name);
        Assert.Equal(backend.Key, data.ContainerKey);
        Assert.Equal(8, data.StartLine);
        Assert.Equal(10, data.EndLine);

        var external = Entity(analysis, Node("Externe Systeme"));
        Assert.Equal("Externe Systeme", external.Name);
        Assert.Equal("diagram_node:docs/architecture.md#externe systeme", external.Key);

        Assert.Equal(backend.Key, Entity(analysis, Node("api")).ContainerKey);
        Assert.Equal("Bestell-API", Entity(analysis, Node("api")).Name);
        Assert.Equal("Größenprüfung", Entity(analysis, Node("svc")).Name);
        Assert.Equal(data.Key, Entity(analysis, Node("db")).ContainerKey);
        Assert.Equal(external.Key, Entity(analysis, Node("pay")).ContainerKey);
        Assert.Equal(diagramKey, Entity(analysis, Node("client")).ContainerKey);
        Assert.Equal("Kunde 👤", Entity(analysis, Node("client")).Name);
        Assert.Equal(diagramKey, Entity(analysis, Node("audit")).ContainerKey);
        Assert.Equal("Prüfprotokoll", Entity(analysis, Node("audit")).Name);
        Assert.Equal("Ist bezahlt?", Entity(analysis, Node("Prüfung")).Name);

        Assert.Equal(7, Relation(analysis, Node("api"), Node("svc")).Line);
        Assert.Equal(11, Relation(analysis, Node("svc"), Node("db")).Line);
        Assert.Equal(16, Relation(analysis, Node("client"), Node("api")).Line);
        Assert.Equal(17, Relation(analysis, Node("svc"), Node("pay")).Line);
        Assert.Equal(23, Relation(analysis, Node("api"), Node("audit")).Line);
        Assert.Equal("Ja ✓", Prop(Relation(analysis, Node("Prüfung"), Node("pay")), "label"));
        Assert.Equal(6, analysis.Relations.Count);
        Assert.DoesNotContain(analysis.Entities, e => e.Key == Node("important") || e.Key == Node("classDef"));
    }

    [Fact]
    public void Splits_statements_on_semicolons_and_joins_multi_line_markdown_labels()
    {
        var text = Lines(
            "graph LR; A-->B; B-->C;",
            "  D[\"`Multi",
            "  line label`\"] --> A");

        var analysis = parser.Parse(Context(), text, 1);

        AssertNoWarnings(analysis);
        Assert.Equal(1, Relation(analysis, Node("A"), Node("B")).Line);
        Assert.Equal(1, Relation(analysis, Node("B"), Node("C")).Line);
        var d = Entity(analysis, Node("D"));
        Assert.Equal("Multi line label", d.Name);
        Assert.Equal(2, d.StartLine);
        Assert.Equal(2, Relation(analysis, Node("D"), Node("A")).Line);
    }

    [Fact]
    public void Front_matter_title_names_the_diagram()
    {
        var text = Lines(
            "---",
            "title: Checkout Flow",
            "config:",
            "  theme: forest",
            "---",
            "flowchart TD",
            "  A --> B");

        var analysis = parser.Parse(Context(), text, 3);

        var diagram = Entity(analysis, Diagram(3));
        Assert.Equal("Checkout Flow", diagram.Name);
        Assert.Equal("Checkout Flow", Prop(diagram, "title"));
        Assert.Equal(9, Relation(analysis, Node("A"), Node("B")).Line);
        AssertNoWarnings(analysis);
    }

    [Fact]
    public void Reports_malformed_statements_as_warnings_and_continues()
    {
        var text = Lines(
            "flowchart TD",
            "  A --> ",
            "  B[unclosed --> C",
            "  ??? weird",
            "  end",
            "  subgraph open",
            "  D --> E");

        var analysis = parser.Parse(Context(), text, 1);

        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 2);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 3);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 4);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 5);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 6 && d.Message.Contains("open"));
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.All(analysis.Diagnostics, d => Assert.Equal("mermaid", d.AnalyzerId));
        Assert.Equal(7, Relation(analysis, Node("D"), Node("E")).Line);
        Assert.Equal(Node("open"), Entity(analysis, Node("D")).ContainerKey);
    }
}
