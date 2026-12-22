// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Analyzers.Attachments;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Tests.Shared;

namespace ContextIndex.UnitTests.Analyzers.Attachments;

/// <summary>The right-to-left cases of <see cref="PdfRightToLeftTests"/> with the engine's reader: the same text as the previous reader.</summary>
public sealed class EnginePdfRightToLeftTests : PdfRightToLeftTests
{
    protected override AttachmentAnalyzerBase Analyzer { get; } = new EnginePdfAnalyzer();
}

/// <summary>
/// The engine's PDF reader behind the product analyzer (docs/design/ENGINE-ADOPTION.md, slice 1): the same parts, anchors and skip reasons as the
/// previous reader, hostile files refused instead of ending the process, and the switch back to the previous reader.
/// </summary>
public sealed class EnginePdfAnalyzerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<BinaryDocumentAnalysis> AnalyzeAsync(AttachmentAnalyzerBase analyzer, string path, byte[] bytes, BinaryAnalysisLimits? limits = null) =>
        analyzer.AnalyzeBinaryAsync(new AnalysisContext
        {
            ProjectId = "p", SourceName = "docs", SourceKind = SourceKind.Documentation, DocumentKey = EntityKey.Document("docs", path),
            FactCertainty = Certainty.Documented,
        }, new BinarySourceFile
        {
            RelativePath = path, Extension = ".pdf", SizeBytes = bytes.Length, SourceKind = SourceKind.Documentation,
            OpenAsync = _ => Task.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
        }, limits ?? new BinaryAnalysisLimits(), Ct);

    [Fact]
    public async Task Pdf_pages_become_parts_with_page_anchors_and_exact_lines()
    {
        var pdf = AttachmentFixtures.Pdf(["Order processing overview", "Refund policy\nRefunds are issued within 14 days.", "Glossary of terms"], title: "Operations handbook");
        var result = await AnalyzeAsync(new EnginePdfAnalyzer(), "manuals/handbook.pdf", pdf);

        Assert.False(result.Skipped);
        Assert.Equal("Operations handbook", result.Analysis.Title);
        var lines = result.Text.Split('\n');
        Assert.Equal("Page 1", lines[0]);
        Assert.Equal(["Page 1", "Page 2", "Page 3"], result.Analysis.Sections.Select(s => s.Title));
        var second = result.Analysis.Sections[1];
        Assert.Equal("Page 2", lines[second.StartLine - 1]);
        var refund = Assert.Single(result.Analysis.Chunks!, c => c.Text.Contains("Refunds are issued", StringComparison.Ordinal));
        Assert.Equal("Page 2", refund.HeadingPath);
        Assert.DoesNotContain("Glossary", refund.Text, StringComparison.Ordinal);
        var attachment = Assert.Single(result.Analysis.Entities, e => e.Kind == EntityKinds.Attachment);
        Assert.Equal("pdf", attachment.Properties!["format"]);
        Assert.Equal("3", attachment.Properties["pages"]);
        var page = Assert.Single(result.Analysis.Entities, e => e.Key == "attachment_part:docs/manuals/handbook.pdf#page=2");
        Assert.Equal(second.StartLine, page.StartLine);
    }

    /// <summary>
    /// Every PDF the test fixtures build gives the same text, sections and chunks with both readers. One known difference: a page without text
    /// is no part of its own with the engine's reader (it reports only the pages that have text).
    /// </summary>
    [Fact]
    public async Task The_text_of_the_fixture_pdfs_equals_the_previous_reader()
    {
        byte[][] files =
        [
            AttachmentFixtures.Pdf(["Order processing overview", "Refund policy\nRefunds are issued within 14 days.", "Glossary of terms"], title: "Operations handbook"),
            AttachmentFixtures.Pdf(Enumerable.Range(1, 12).Select(i => $"Page text number {i} with some words").ToList()),
            AttachmentFixtures.Pdf(["Introduction to operations", "Refund policy zqxrefundpolicy\nRefunds take 14 days.", "Glossary"], title: "Operations manual"),
            AttachmentFixtures.Pdf(["Indexed (a + b) = c; [x] {y} 100% \"quoted\" 'single' #42 & done"]),
            AttachmentFixtures.GlyphPdf([[.. ".ﺔﯾﻣوﯾﻟا تﺎﺑﻠطﻟا لﺟﺳ مدﺎﺧﻟا ظﻔﺣﯾ".Select(c => c.ToString())], [.. "x = 5 + 3 (12) [ok].".Select(c => c.ToString())]]),
            AttachmentFixtures.GlyphPdf([[.. "يحفظ الخادم السجل.".Select(c => c.ToString())]], rightToLeft: true),
        ];
        foreach (var file in files)
        {
            var previous = await AnalyzeAsync(new PdfAttachmentAnalyzer(), "a.pdf", file);
            var engine = await AnalyzeAsync(new EnginePdfAnalyzer(), "a.pdf", file);
            Assert.Equal(previous.Text, engine.Text);
            Assert.Equal(previous.Analysis.Title, engine.Analysis.Title);
            Assert.Equal(previous.Analysis.Sections.Select(s => (s.Title, s.StartLine, s.EndLine)), engine.Analysis.Sections.Select(s => (s.Title, s.StartLine, s.EndLine)));
            Assert.Equal(previous.Analysis.Chunks!.Select(c => (c.Text, c.HeadingPath)), engine.Analysis.Chunks!.Select(c => (c.Text, c.HeadingPath)));
        }

        var blank = AttachmentFixtures.Pdf(["First page", "", "Third page"]);
        Assert.Equal(["Page 1", "Page 2", "Page 3"], (await AnalyzeAsync(new PdfAttachmentAnalyzer(), "a.pdf", blank)).Analysis.Sections.Select(s => s.Title));
        Assert.Equal(["Page 1", "Page 3"], (await AnalyzeAsync(new EnginePdfAnalyzer(), "a.pdf", blank)).Analysis.Sections.Select(s => s.Title));
    }

    [Fact]
    public async Task Password_protected_pdf_is_skipped_as_encrypted()
    {
        var result = await AnalyzeAsync(new EnginePdfAnalyzer(), "secret.pdf", AttachmentFixtures.EncryptedPdf());
        Assert.True(result.Skipped);
        Assert.Equal(BinarySkipReasons.Encrypted, result.SkipReason);
        Assert.Contains("password", result.SkipMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("not a pdf at all")]
    [InlineData("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R")]
    [InlineData("")]
    public async Task Malformed_pdf_is_skipped_as_unreadable_never_thrown(string content)
    {
        var result = await AnalyzeAsync(new EnginePdfAnalyzer(), "broken.pdf", System.Text.Encoding.ASCII.GetBytes(content));
        Assert.True(result.Skipped);
        Assert.Equal(BinarySkipReasons.Unreadable, result.SkipReason);
    }

    [Fact]
    public async Task Pdf_text_limit_and_part_limit_are_reported()
    {
        var pdf = AttachmentFixtures.Pdf(Enumerable.Range(1, 12).Select(i => $"Page text number {i} with some words").ToList());
        var limited = await AnalyzeAsync(new EnginePdfAnalyzer(), "long.pdf", pdf, new BinaryAnalysisLimits { MaxParts = 5 });
        Assert.Equal(5, limited.Analysis.Sections.Count);
        Assert.Contains(limited.Analysis.Diagnostics, d => d.Reason == FileLimitReasons.Analyzer && d.Message.Contains("5 of 12 pages", StringComparison.Ordinal));

        var short_ = await AnalyzeAsync(new EnginePdfAnalyzer(), "long.pdf", pdf, new BinaryAnalysisLimits { MaxTextCharacters = 200 });
        Assert.True(short_.Text.Length <= 200);
        Assert.Contains(short_.Analysis.Diagnostics, d => d.Reason == FileLimitReasons.Analyzer && d.Message.Contains("characters", StringComparison.Ordinal));
    }

    /// <summary>
    /// A page tree or forms nested deeper than the engine reads: refused with the limit as an unreadable file, and this process goes on. (The previous
    /// reader follows the page tree with recursion in this process: 5,000 levels end its stack, so it is not run here.)
    /// </summary>
    [Theory]
    [InlineData("pages", "PageTreeDepth")]
    [InlineData("forms", "FormDepth")]
    public async Task A_deeply_nested_pdf_is_refused_not_a_crash(string nesting, string limit)
    {
        var pdf = nesting == "pages" ? AttachmentFixtures.NestedPageTreePdf(5_000) : AttachmentFixtures.NestedFormsPdf(500);
        var result = await AnalyzeAsync(new EnginePdfAnalyzer(), "nested.pdf", pdf);

        Assert.True(result.Skipped);
        Assert.Equal(BinarySkipReasons.Unreadable, result.SkipReason);
        Assert.Contains(limit, result.SkipMessage, StringComparison.Ordinal);
        // The same analyzer reads the next file.
        Assert.False((await AnalyzeAsync(new EnginePdfAnalyzer(), "next.pdf", AttachmentFixtures.Pdf(["Next file"]))).Skipped);
    }

    [Fact]
    public async Task The_engine_reader_is_the_default_the_previous_reader_an_opt_out_and_untrusted_input_always_uses_the_engine()
    {
        static bool Engine(BinaryDocumentAnalysis result) =>
            // Only the previous in-process reader reports the PDF version of the file.
            !result.Analysis.Entities.Any(e => e.Kind == EntityKinds.Attachment && e.Properties!.ContainsKey("pdfVersion"));
        var pdf = AttachmentFixtures.Pdf(["One", "Two"]);

        // The product's analyzer: the engine's reader by default.
        var analyzer = Assert.Single(ContextIndex.Analyzers.BuiltInAnalyzers.ContentAnalyzers().OfType<EnginePdfAnalyzer>());
        Assert.Equal("attachment-pdf", analyzer.Id);
        Assert.Equal("2.0.0", analyzer.Version);
        Assert.True(Engine(await AnalyzeAsync(analyzer, "a.pdf", pdf)));

        // Turned off: the previous reader, with its own version (the indexed PDF files are read again).
        var selection = new PdfReaderSelection();
        Assert.True(selection.UseEngineReader);
        analyzer = new EnginePdfAnalyzer(selection);
        selection.UseEngineReader = false;
        Assert.Equal(new PdfAttachmentAnalyzer().Version, analyzer.Version);
        var previous = await AnalyzeAsync(analyzer, "a.pdf", pdf);
        Assert.False(Engine(previous));

        // Input of lower trust (chat uploads): the engine's reader whatever the setting, also for a hostile file.
        using (PdfReaderSelection.UntrustedInput())
        {
            var engine = await AnalyzeAsync(analyzer, "a.pdf", pdf);
            Assert.True(Engine(engine));
            Assert.Equal(previous.Text, engine.Text);
            Assert.Equal(BinarySkipReasons.Unreadable, (await AnalyzeAsync(analyzer, "nested.pdf", AttachmentFixtures.NestedPageTreePdf(5_000))).SkipReason);
        }
        Assert.Equal(new PdfAttachmentAnalyzer().Version, analyzer.Version);
    }

    /// <summary>
    /// Folder indexing lets one helper process read up to 100 files; input of lower trust (chat uploads) gets a new helper for every file, so a
    /// helper never reads the uploads of two users. A hostile file between two files of a reused helper is refused, and the next file is read.
    /// </summary>
    [Fact]
    public async Task Indexing_reuses_helpers_and_untrusted_input_gets_one_helper_per_file()
    {
        Assert.Equal(100, EnginePdfAnalyzer.DocumentsPerHelper);
        using (PdfReaderSelection.UntrustedInput()) Assert.Equal(1, EnginePdfAnalyzer.DocumentsPerHelper);
        Assert.Equal(100, EnginePdfAnalyzer.DocumentsPerHelper);

        var analyzer = new EnginePdfAnalyzer();
        for (var i = 0; i < 5; i++)
            Assert.Contains($"File {i}", (await AnalyzeAsync(analyzer, $"f{i}.pdf", AttachmentFixtures.Pdf([$"File {i}"]))).Text, StringComparison.Ordinal);
        Assert.Equal(BinarySkipReasons.Unreadable, (await AnalyzeAsync(analyzer, "nested.pdf", AttachmentFixtures.NestedPageTreePdf(5_000))).SkipReason);
        Assert.Equal(BinarySkipReasons.Unreadable, (await AnalyzeAsync(analyzer, "broken.pdf", "not a pdf"u8.ToArray())).SkipReason);
        Assert.Contains("After the refusal", (await AnalyzeAsync(analyzer, "next.pdf", AttachmentFixtures.Pdf(["After the refusal"]))).Text, StringComparison.Ordinal);
    }
}
