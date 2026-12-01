// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.CSharp;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.CSharp;

public class CSharpFileAnalyzerTests
{
    private const string Circle = """
        using System;

        namespace Demo.Shapes;

        /// <summary>A circle.</summary>
        [Serializable]
        public sealed class Circle : IShape
        {
            private readonly double radius;

            /// <summary>Creates a circle.</summary>
            public Circle(double radius) => this.radius = radius;

            public double Area()
            {
                return Math.PI * radius * radius;
            }

            public enum Kind { Small, Large }
        }

        public interface IShape
        {
            double Area();
        }
        """;

    private static Task<DocumentAnalysis> AnalyzeAsync(string path, string content, int target = 1200, int max = 2400) =>
        new CSharpFileAnalyzer().AnalyzeAsync(
            new AnalysisContext
            {
                ProjectId = "p", SourceName = "s", SourceKind = SourceKind.Code, DocumentKey = EntityKey.Document("s", path),
                ChunkTargetCharacters = target, ChunkMaxCharacters = max,
            },
            new SourceFile(path, ".cs", content, SourceKind.Code),
            TestContext.Current.CancellationToken);

    [Fact]
    public void Metadata_and_applicability()
    {
        var analyzer = new CSharpFileAnalyzer();
        Assert.Equal("csharp-syntax", analyzer.Id);
        Assert.Equal("C# syntax structure", analyzer.DisplayName);
        Assert.Equal("1.0.0", analyzer.Version);
        Assert.Equal(100, analyzer.Priority);
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("x/Y.cs", ".cs", 1, SourceKind.Code)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("x/y.dart", ".dart", 1, SourceKind.Code)));
    }

    [Fact]
    public async Task Title_sections_and_no_entities()
    {
        var analysis = await AnalyzeAsync("src/Shapes/Circle.cs", Circle);
        Assert.Equal("Circle", analysis.Title);
        Assert.Empty(analysis.Entities);
        Assert.Empty(analysis.Relations);
        Assert.Empty(analysis.Diagnostics);
        Assert.Equal(
        [
            new ExtractedSection(null, "Circle", 1, 6, 20),
            new ExtractedSection(null, "radius", 2, 9, 9),
            new ExtractedSection(null, "Circle(double)", 2, 12, 12),
            new ExtractedSection(null, "Area()", 2, 14, 17),
            new ExtractedSection(null, "Kind", 2, 19, 19),
            new ExtractedSection(null, "IShape", 1, 22, 25),
            new ExtractedSection(null, "Area()", 2, 24, 24),
        ], analysis.Sections);
    }

    [Fact]
    public async Task Chunks_follow_declaration_boundaries_with_exact_lines()
    {
        var analysis = await AnalyzeAsync("src/Shapes/Circle.cs", Circle);
        var chunks = analysis.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)).ToList();
        Assert.Equal(
        [
            (1, 3, "Demo.Shapes"),
            (5, 17, "Demo.Shapes.Circle"),
            (19, 20, "Demo.Shapes.Circle.Kind"),
            (22, 25, "Demo.Shapes.IShape"),
        ], chunks);
        var lines = Circle.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        foreach (var chunk in analysis.Chunks!)
            Assert.Equal(string.Join('\n', lines[(chunk.StartLine - 1)..chunk.EndLine]), chunk.Text);
        Assert.StartsWith("/// <summary>A circle.</summary>", analysis.Chunks![1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Small_chunks_carry_member_heading_paths_and_include_doc_comments()
    {
        var analysis = await AnalyzeAsync("src/Shapes/Circle.cs", Circle, target: 200, max: 400);
        var member = Assert.Single(analysis.Chunks!, c => c.HeadingPath == "Demo.Shapes.Circle > Circle(double)");
        Assert.Equal((11, 17), (member.StartLine, member.EndLine));
        Assert.StartsWith("    /// <summary>Creates a circle.</summary>", member.Text, StringComparison.Ordinal);
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath == "Demo.Shapes.Circle" && c.StartLine == 5 && c.EndLine == 9);
    }

    [Fact]
    public async Task Title_prefers_type_matching_file_name_then_first_type_then_file_name()
    {
        var matching = await AnalyzeAsync("src/Orders.Designer.cs", "namespace N; class Helper {} public partial class Orders {}");
        Assert.Equal("Orders", matching.Title);
        var first = await AnalyzeAsync("src/Misc.cs", "namespace N { class Alpha {} class Beta {} }");
        Assert.Equal("Alpha", first.Title);
        var program = await AnalyzeAsync("src/Program.cs", "var x = 1;\nConsole.WriteLine(x);\n");
        Assert.Equal("Program.cs", program.Title);
        Assert.Empty(program.Sections);
        var chunk = Assert.Single(program.Chunks!);
        Assert.Equal((1, 2, null), (chunk.StartLine, chunk.EndLine, chunk.HeadingPath));
    }

    [Fact]
    public async Task Block_namespaces_and_crlf_line_endings_keep_exact_lines()
    {
        var source = "namespace A.B\r\n{\r\n    public record Point(int X, int Y);\r\n\r\n    public struct Size\r\n    {\r\n        public int W;\r\n    }\r\n}\r\n";
        var analysis = await AnalyzeAsync("Geometry.cs", source);
        Assert.Equal("Point", analysis.Title);
        Assert.Equal(
        [
            new ExtractedSection(null, "Point", 1, 3, 3),
            new ExtractedSection(null, "Size", 1, 5, 8),
            new ExtractedSection(null, "W", 2, 7, 7),
        ], analysis.Sections);
        var chunks = analysis.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)).ToList();
        Assert.Equal([(1, 2, "A.B"), (3, 3, "A.B.Point"), (5, 9, "A.B.Size")], chunks);
    }

    [Fact]
    public async Task Malformed_code_does_not_throw()
    {
        var analysis = await AnalyzeAsync("Bad.cs", "namespace X { public class Bad : { void M( { } \n class");
        Assert.NotNull(analysis.Chunks);
        Assert.NotEmpty(analysis.Chunks);
        Assert.Contains(analysis.Diagnostics, d => d.AnalyzerId == CSharpFileAnalyzer.AnalyzerId && d.Severity == DiagnosticSeverity.Info);
        Assert.Equal("Bad", analysis.Title);
    }

    [Fact]
    public async Task Empty_file_yields_no_chunks()
    {
        var analysis = await AnalyzeAsync("Empty.cs", "");
        Assert.Equal("Empty.cs", analysis.Title);
        Assert.Empty(analysis.Chunks!);
        Assert.Empty(analysis.Sections);
    }
}
