// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Mermaid.DiagramTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Mermaid;

public sealed class MermaidFileAnalyzerTests
{
    private const string DocumentKey = "document:docs/flows/checkout.mmd";
    private readonly MermaidFileAnalyzer analyzer = new();

    [Theory]
    [InlineData("flows/checkout.mmd", ".mmd", true)]
    [InlineData("flows/checkout.MERMAID", ".MERMAID", true)]
    [InlineData("flows/checkout.mmd", "", true)]
    [InlineData("flows/checkout.md", ".md", false)]
    [InlineData("flows/checkout.html", ".html", false)]
    public void Handles_mmd_and_mermaid_files(string path, string extension, bool expected)
    {
        Assert.Equal(expected, analyzer.CanAnalyze(new SourceFileDescriptor(path, extension, 10, SourceKind.Documentation)));
        Assert.Equal("mermaid-file", analyzer.Id);
        Assert.Equal("Mermaid files", analyzer.DisplayName);
        Assert.Equal("1.0.0", analyzer.Version);
        Assert.Equal(100, analyzer.Priority);
    }

    [Fact]
    public async Task Uses_the_front_matter_title_chunks_the_file_and_extracts_facts()
    {
        var content = Lines(
            "---",
            "title: 4.2 Checkout",
            "---",
            "flowchart LR",
            "  cart[Cart] --> pay{Pay?}",
            "",
            "  pay -->|ok| done([Done])");
        var file = new SourceFile("flows/checkout.mmd", ".mmd", content, SourceKind.Documentation);

        var analysis = await analyzer.AnalyzeAsync(Context(documentKey: DocumentKey), file, TestContext.Current.CancellationToken);

        Assert.Equal("4.2 Checkout", analysis.Title);
        Assert.Equal("4.2", analysis.Numbering);
        Assert.NotNull(analysis.Chunks);
        // Small paragraphs separated by blank lines are merged into one chunk with exact line provenance.
        Assert.Single(analysis.Chunks);
        Assert.Equal(1, analysis.Chunks[0].StartLine);
        Assert.Equal(7, analysis.Chunks[0].EndLine);
        Assert.Equal("4.2 Checkout", analysis.Chunks[0].HeadingPath);
        Assert.Equal("diagram:docs/flows/checkout.mmd#l1", Entity(analysis, "diagram:docs/flows/checkout.mmd#l1").Key);
        Assert.Equal(7, Relation(analysis, Node("pay", DocumentKey), Node("done", DocumentKey)).Line);
        Assert.Equal("flowchart", analysis.Metadata["diagramType"]);
        Assert.Empty(analysis.Sections);
    }

    [Fact]
    public async Task Falls_back_to_the_file_name_and_survives_garbage()
    {
        var file = new SourceFile("flows/order-states.mermaid", ".mermaid", "}}}{{{ -->\n<<>>", SourceKind.Documentation);

        var analysis = await analyzer.AnalyzeAsync(Context(documentKey: DocumentKey), file, TestContext.Current.CancellationToken);

        Assert.Equal("order-states", analysis.Title);
        Assert.Null(analysis.Numbering);
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);
    }
}
