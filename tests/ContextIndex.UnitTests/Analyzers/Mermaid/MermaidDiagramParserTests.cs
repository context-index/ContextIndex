// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Mermaid.DiagramTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Mermaid;

public sealed class MermaidDiagramParserTests
{
    private readonly MermaidDiagramParser parser = new();

    [Fact]
    public void Describes_itself_and_accepts_mermaid_language_tags()
    {
        Assert.Equal("mermaid", parser.Id);
        Assert.Equal("Mermaid", parser.DisplayName);
        Assert.Equal("1.0.0", parser.Version);
        Assert.True(parser.CanParse("mermaid"));
        Assert.True(parser.CanParse("MMD"));
        Assert.True(parser.CanParse(" Mermaid "));
        Assert.False(parser.CanParse("sql"));
        Assert.False(parser.CanParse(""));
    }

    [Theory]
    [InlineData("pie title Pets adopted\n    \"Dogs\" : 386\n    \"Cats\" : 85", "pie", "Pets adopted")]
    [InlineData("stateDiagram-v2\n    [*] --> Still\n    Still --> [*]", "stateDiagram", "Mermaid stateDiagram (line 7)")]
    [InlineData("gantt\n    title Release plan\n    section A\n    Task :a1, 2024-01-01, 30d", "gantt", "Release plan")]
    [InlineData("mindmap\n  root((Root))\n    A", "mindmap", "Mermaid mindmap (line 7)")]
    [InlineData("journey\n    title My day", "journey", "My day")]
    public void Unsupported_diagram_types_yield_only_the_diagram_entity_and_an_info(string text, string type, string name)
    {
        var analysis = parser.Parse(Context(), text, 7);

        var diagram = Assert.Single(analysis.Entities);
        Assert.Equal(Diagram(7), diagram.Key);
        Assert.Equal(EntityKinds.Diagram, diagram.Kind);
        Assert.Equal(type, Prop(diagram, "diagramType"));
        Assert.Equal(name, diagram.Name);
        Assert.Empty(analysis.Relations);
        var info = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Info, info.Severity);
        Assert.Contains("unsupported mermaid diagram type", info.Message);
        Assert.Equal(7, info.Line);
    }

    [Fact]
    public void Unknown_diagram_keyword_warns_and_still_names_the_diagram()
    {
        var analysis = parser.Parse(Context(), "notADiagram\n  A --> B", 3);

        var diagram = Assert.Single(analysis.Entities);
        Assert.Equal("notADiagram", Prop(diagram, "diagramType"));
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\n  ")]
    [InlineData("%% only a comment\n%%{init: {}}%%")]
    public void Empty_diagrams_produce_a_warning_and_no_entities(string text)
    {
        var analysis = parser.Parse(Context(), text, 1);

        Assert.Empty(analysis.Entities);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Message.Contains("empty"));
    }

    [Fact]
    public void Directives_comments_and_accessibility_blocks_are_skipped_with_line_numbers_preserved()
    {
        var text = Lines(
            "%%{",
            "  init: { \"flowchart\": { \"curve\": \"basis\" } }",
            "}%%",
            "flowchart LR",
            "  accTitle: Ordering",
            "  accDescr {",
            "    Shows how orders flow",
            "  }",
            "  %% A --> Hidden",
            "  A --> B");

        var analysis = parser.Parse(Context(), text, 100);

        AssertNoWarnings(analysis);
        Assert.Equal(109, Relation(analysis, Node("A"), Node("B")).Line);
        Assert.Single(analysis.Relations);
        Assert.Equal(100, Entity(analysis, Diagram(100)).StartLine);
        Assert.Equal(109, Entity(analysis, Diagram(100)).EndLine);
    }

    [Fact]
    public void Markdown_strings_and_entity_codes_become_plain_labels()
    {
        var text = Lines(
            "flowchart LR",
            "  a[\"`Some _italic_ and **bold** snake_case`\"] --> b[\"Quote #quot;x#quot; and #9829;\"]",
            "  b --> c[\"line<br/>break\"]");

        var analysis = parser.Parse(Context(), text, 1);

        Assert.Equal("Some italic and bold snake_case", Entity(analysis, Node("a")).Name);
        Assert.Equal("Quote \"x\" and ♥", Entity(analysis, Node("b")).Name);
        Assert.Equal("line break", Entity(analysis, Node("c")).Name);
    }

    [Fact]
    public void Document_keys_without_prefix_do_not_throw()
    {
        var analysis = parser.Parse(Context(documentKey: "x"), "graph TD\n A-->B", 1);

        Assert.Contains(analysis.Entities, e => e.Key == "diagram:x#l1");
        Assert.Contains(analysis.Entities, e => e.Key == "diagram_node:x#a");
    }

    [Theory]
    [InlineData("flowchart TD")]
    [InlineData("erDiagram")]
    [InlineData("sequenceDiagram")]
    [InlineData("classDiagram")]
    public void Random_garbage_never_throws_or_produces_internal_errors(string header)
    {
        var random = new Random(4711);
        const string alphabet = "AB xo<>-=.~|{}[]()/\\\"`:;&@#%*+!?\n\töäü";
        for (var round = 0; round < 300; round++)
        {
            var sb = new StringBuilder(header).Append('\n');
            var length = random.Next(0, 120);
            for (var i = 0; i < length; i++) sb.Append(alphabet[random.Next(alphabet.Length)]);
            var analysis = parser.Parse(Context(), sb.ToString(), random.Next(1, 50));
            Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
            Assert.All(analysis.Entities, e => Assert.True(e.StartLine >= 1 && e.EndLine >= e.StartLine));
        }
    }
}
