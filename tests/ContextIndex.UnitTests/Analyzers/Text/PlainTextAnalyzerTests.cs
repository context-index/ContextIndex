// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.Text;

public sealed class PlainTextAnalyzerTests
{
    private static string Doc(params string[] lines) => string.Join("\n", lines) + "\n";

    private static string DocumentKey(string path) => EntityKey.Document("docs", path);

    private static Task<DocumentAnalysis> AnalyzeAsync(string path, string content, int targetCharacters = 1200) =>
        new PlainTextAnalyzer().AnalyzeAsync(
            new AnalysisContext
            {
                ProjectId = "webshop",
                SourceName = "docs",
                SourceKind = SourceKind.Documentation,
                DocumentKey = DocumentKey(path),
                FactCertainty = Certainty.Documented,
                ChunkTargetCharacters = targetCharacters,
                ChunkMaxCharacters = targetCharacters * 2,
            },
            new SourceFile(path, System.IO.Path.GetExtension(path), content, SourceKind.Documentation),
            TestContext.Current.CancellationToken);

    [Fact]
    public void Metadata_and_file_selection()
    {
        var analyzer = new PlainTextAnalyzer();
        Assert.Equal("text", analyzer.Id);
        Assert.Equal("Plain text", analyzer.DisplayName);
        Assert.Equal("1.0.0", analyzer.Version);
        Assert.Equal(10, analyzer.Priority);
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("a/readme.txt", ".txt", 1, SourceKind.Documentation)));
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("a/NOTES.TEXT", ".TEXT", 1, SourceKind.Documentation)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("a/readme.md", ".md", 1, SourceKind.Documentation)));
    }

    [Fact]
    public async Task Numbered_headings_become_sections_with_hierarchy()
    {
        const string path = "interfaces/export.txt";
        var content = Doc(
            "1 Introduction",                                          // 1
            "",                                                        // 2
            "This document describes the order export interface.",     // 3
            "",                                                        // 4
            "1.1 Scope",                                               // 5
            "",                                                        // 6
            "The export runs nightly and writes CSV files.",           // 7
            "",                                                        // 8
            "1.2 Terms",                                               // 9
            "",                                                        // 10
            "1. First list item",                                      // 11
            "2. Second list item",                                     // 12
            "",                                                        // 13
            "2 Interfaces",                                            // 14
            "============",                                            // 15
            "",                                                        // 16
            "The interfaces are listed below.",                        // 17
            "",                                                        // 18
            "3.5 percent of the files are compressed",                 // 19
            "with gzip.");                                             // 20

        var analysis = await AnalyzeAsync(path, content);

        Assert.Equal("Introduction", analysis.Title);
        Assert.Equal("1", analysis.Numbering);
        Assert.Equal("en", analysis.Language);
        Assert.Equal(
        [
            new ExtractedSection("1", "Introduction", 1, 1, 13),
            new ExtractedSection("1.1", "Scope", 2, 5, 8),
            new ExtractedSection("1.2", "Terms", 2, 9, 13),
            new ExtractedSection("2", "Interfaces", 1, 14, 20),
        ], analysis.Sections);

        var documentKey = DocumentKey(path);
        var root = Assert.Single(analysis.Entities, e => e.Key == EntityKey.Section(documentKey, 1));
        var scope = Assert.Single(analysis.Entities, e => e.Key == EntityKey.Section(documentKey, 5));
        var interfaces = Assert.Single(analysis.Entities, e => e.Key == EntityKey.Section(documentKey, 14));
        Assert.Equal(EntityKinds.Section, scope.Kind);
        Assert.Equal("Scope", scope.Name);
        Assert.Equal("1.1 Scope", scope.QualifiedName);
        Assert.Equal(root.Key, scope.ContainerKey);
        Assert.Equal(Certainty.Verified, scope.Certainty);
        Assert.Equal((5, 8), (scope.StartLine, scope.EndLine));
        Assert.Null(interfaces.ContainerKey);
        Assert.Equal(4, analysis.Entities.Count);
        Assert.Empty(analysis.Relations);

        Assert.Equal(
        [
            (1, 3, "1 Introduction"),
            (5, 7, "1 Introduction > 1.1 Scope"),
            (9, 12, "1 Introduction > 1.2 Terms"),
            (14, 20, "2 Interfaces"),
        ], analysis.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)));
    }

    [Fact]
    public async Task Underlined_headings_use_setext_levels()
    {
        var content = Doc(
            "Release Notes",       // 1
            "=============",       // 2
            "",                    // 3
            "Highlights",          // 4
            "----------",          // 5
            "",                    // 6
            "Faster indexing.",    // 7
            "",                    // 8
            "Fixes",               // 9
            "-----",               // 10
            "Several crashes.");   // 11

        var analysis = await AnalyzeAsync("RELEASE.txt", content);

        Assert.Equal("Release Notes", analysis.Title);
        Assert.Null(analysis.Numbering);
        Assert.Equal(
        [
            new ExtractedSection(null, "Release Notes", 1, 1, 11),
            new ExtractedSection(null, "Highlights", 2, 4, 8),
            new ExtractedSection(null, "Fixes", 2, 9, 11),
        ], analysis.Sections);
        var highlights = Assert.Single(analysis.Entities, e => e.Key == EntityKey.Section(DocumentKey("RELEASE.txt"), 4));
        Assert.Equal(EntityKey.Section(DocumentKey("RELEASE.txt"), 1), highlights.ContainerKey);
    }

    [Fact]
    public async Task German_document_without_headings_is_chunked_by_paragraphs()
    {
        var content = Doc(
            "Hinweise zur Datenübernahme",                                                   // 1
            "Die Daten werden nachts aus dem Altsystem übernommen und sind nicht sofort sichtbar.", // 2
            "",                                                                              // 3
            "Fehler werden in der Protokolltabelle gespeichert und sind für alle Nutzer lesbar.");  // 4

        var analysis = await AnalyzeAsync("migration/hinweise.txt", content, targetCharacters: 200);

        Assert.Equal("Hinweise zur Datenübernahme", analysis.Title);
        Assert.Null(analysis.Numbering);
        Assert.Equal("de", analysis.Language);
        Assert.Empty(analysis.Sections);
        var chunk = Assert.Single(analysis.Chunks!);
        Assert.Equal((1, 4, (string?)null), (chunk.StartLine, chunk.EndLine, chunk.HeadingPath));
    }

    [Fact]
    public async Task Long_first_line_is_truncated_for_the_title()
    {
        var first = new string('x', 150);
        var analysis = await AnalyzeAsync("long.txt", Doc(first, "", "Body."));

        Assert.Equal(new string('x', 120), analysis.Title);
        Assert.Empty(analysis.Sections);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n   \n")]
    public async Task Empty_file_uses_file_name(string content)
    {
        var analysis = await AnalyzeAsync("specs/4.2 Export Format.txt", content);

        Assert.Equal("Export Format", analysis.Title);
        Assert.Equal("4.2", analysis.Numbering);
        Assert.Empty(analysis.Sections);
        Assert.Empty(analysis.Entities);
        Assert.NotNull(analysis.Chunks);
        Assert.Empty(analysis.Chunks);
        Assert.Empty(analysis.Diagnostics);
    }

    [Fact]
    public async Task Crlf_content_keeps_line_numbers()
    {
        var analysis = await AnalyzeAsync("crlf.txt", "1 Overview\r\n\r\nText one.\r\n\r\n1.1 Detail\r\n\r\nText two.\r\n");

        Assert.Equal(
        [
            new ExtractedSection("1", "Overview", 1, 1, 7),
            new ExtractedSection("1.1", "Detail", 2, 5, 7),
        ], analysis.Sections);
    }
}
