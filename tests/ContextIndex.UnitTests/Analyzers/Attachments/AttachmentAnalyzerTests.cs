// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Attachments;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Tests.Shared;

namespace ContextIndex.UnitTests.Analyzers.Attachments;

public sealed class AttachmentAnalyzerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AnalysisContext Context(string path) => new()
    {
        ProjectId = "p", SourceName = "docs", SourceKind = SourceKind.Documentation, DocumentKey = EntityKey.Document("docs", path),
        FactCertainty = Certainty.Documented,
    };

    private static BinarySourceFile File(string path, byte[] bytes) => new()
    {
        RelativePath = path, Extension = Path.GetExtension(path).ToLowerInvariant(), SizeBytes = bytes.Length, SourceKind = SourceKind.Documentation,
        OpenAsync = _ => Task.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
    };

    private static Task<BinaryDocumentAnalysis> AnalyzeAsync(AttachmentAnalyzerBase analyzer, string path, byte[] bytes, BinaryAnalysisLimits? limits = null) =>
        analyzer.AnalyzeBinaryAsync(Context(path), File(path, bytes), limits ?? new BinaryAnalysisLimits(), Ct);

    private static string[] Lines(BinaryDocumentAnalysis result) => result.Text.Split('\n');

    [Fact]
    public async Task Pdf_pages_become_parts_with_page_anchors_and_exact_lines()
    {
        var pdf = AttachmentFixtures.Pdf(["Order processing overview", "Refund policy\nRefunds are issued within 14 days.", "Glossary of terms"], title: "Operations handbook");
        var result = await AnalyzeAsync(new PdfAttachmentAnalyzer(), "manuals/handbook.pdf", pdf);

        Assert.False(result.Skipped);
        Assert.Equal("Operations handbook", result.Analysis.Title);
        var lines = Lines(result);
        Assert.Equal("Page 1", lines[0]);
        Assert.Equal(3, result.Analysis.Sections.Count);
        var second = result.Analysis.Sections[1];
        Assert.Equal("Page 2", second.Title);
        Assert.Equal("Page 2", lines[second.StartLine - 1]);
        Assert.Contains("Refunds are issued", string.Join('\n', lines[(second.StartLine - 1)..second.EndLine]));
        // Chunks never span two pages and carry the page as heading path.
        var refund = Assert.Single(result.Analysis.Chunks!, c => c.Text.Contains("Refunds are issued", StringComparison.Ordinal));
        Assert.Equal("Page 2", refund.HeadingPath);
        Assert.Equal(new AttachmentAnchor(AttachmentAnchor.Page, 2), AttachmentAnchor.FromHeadingPath(refund.HeadingPath));
        Assert.DoesNotContain("Glossary", refund.Text, StringComparison.Ordinal);

        var attachment = Assert.Single(result.Analysis.Entities, e => e.Kind == EntityKinds.Attachment);
        Assert.Equal("attachment:docs/manuals/handbook.pdf", attachment.Key);
        Assert.Equal("pdf", attachment.Properties!["format"]);
        Assert.Equal("3", attachment.Properties["pages"]);
        Assert.Equal("page", attachment.Properties["partKind"]);
        var page = Assert.Single(result.Analysis.Entities, e => e.Key == "attachment_part:docs/manuals/handbook.pdf#page=2");
        Assert.Equal(EntityKinds.AttachmentPart, page.Kind);
        Assert.Equal(attachment.Key, page.ContainerKey);
        Assert.Equal(second.StartLine, page.StartLine);
    }

    [Fact]
    public async Task Password_protected_pdf_is_skipped_as_encrypted()
    {
        var result = await AnalyzeAsync(new PdfAttachmentAnalyzer(), "secret.pdf", AttachmentFixtures.EncryptedPdf());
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
        var result = await AnalyzeAsync(new PdfAttachmentAnalyzer(), "broken.pdf", System.Text.Encoding.ASCII.GetBytes(content));
        Assert.True(result.Skipped);
        Assert.Equal(BinarySkipReasons.Unreadable, result.SkipReason);
    }

    [Fact]
    public async Task Pdf_text_limit_and_part_limit_are_reported()
    {
        var pdf = AttachmentFixtures.Pdf(Enumerable.Range(1, 12).Select(i => $"Page text number {i} with some words").ToList());
        var limited = await AnalyzeAsync(new PdfAttachmentAnalyzer(), "long.pdf", pdf, new BinaryAnalysisLimits { MaxParts = 5 });
        Assert.Equal(5, limited.Analysis.Sections.Count);
        Assert.Contains(limited.Analysis.Diagnostics, d => d.Reason == FileLimitReasons.Analyzer && d.Message.Contains("5 of 12 pages", StringComparison.Ordinal));

        var short_ = await AnalyzeAsync(new PdfAttachmentAnalyzer(), "long.pdf", pdf, new BinaryAnalysisLimits { MaxTextCharacters = 200 });
        Assert.True(short_.Text.Length <= 200);
        Assert.Contains(short_.Analysis.Diagnostics, d => d.Reason == FileLimitReasons.Analyzer && d.Message.Contains("characters", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Word_headings_become_sections_with_heading_paths_and_tables_rows()
    {
        var docx = AttachmentFixtures.Docx(["# Installation", "Run the installer on the server.", "## Requirements", "At least 8 GB of memory.",
            "|Component|Version|\n|Database|16|", "# Operation", "Back up every night."], title: "Admin guide");
        var result = await AnalyzeAsync(new WordAttachmentAnalyzer(), "guides/admin.docx", docx);

        Assert.False(result.Skipped);
        Assert.Equal("Admin guide", result.Analysis.Title);
        Assert.Equal(["Installation", "Requirements", "Operation"], result.Analysis.Sections.Select(s => s.Title));
        Assert.Equal([1, 2, 1], result.Analysis.Sections.Select(s => s.Level));
        var memory = Assert.Single(result.Analysis.Chunks!, c => c.Text.Contains("8 GB", StringComparison.Ordinal));
        Assert.Equal("Installation > Requirements", memory.HeadingPath);
        Assert.Contains("Database | 16", result.Text, StringComparison.Ordinal);
        Assert.Contains(result.Analysis.Entities, e => e.Kind == EntityKinds.Attachment && e.Properties!["format"] == "docx");
        // A Word file has no fixed pages: no part entities.
        Assert.DoesNotContain(result.Analysis.Entities, e => e.Kind == EntityKinds.AttachmentPart);
    }

    [Fact]
    public async Task PowerPoint_slides_have_titles_text_notes_and_slide_anchors()
    {
        var pptx = AttachmentFixtures.Pptx([("Roadmap 2027", "Search everywhere\nFaster indexing", "Mention the beta."), ("Pricing", "Free core", null)]);
        var result = await AnalyzeAsync(new PowerPointAttachmentAnalyzer(), "slides/roadmap.pptx", pptx);

        Assert.False(result.Skipped);
        Assert.Equal("Roadmap 2027", result.Analysis.Title);
        Assert.Equal(["Slide 1 › Roadmap 2027", "Slide 2 › Pricing"], result.Analysis.Sections.Select(s => s.Title));
        var first = Assert.Single(result.Analysis.Chunks!, c => c.Text.Contains("Faster indexing", StringComparison.Ordinal));
        Assert.Equal(new AttachmentAnchor(AttachmentAnchor.Slide, 1, "Roadmap 2027"), AttachmentAnchor.FromHeadingPath(first.HeadingPath));
        Assert.Contains("Notes: Mention the beta.", result.Text, StringComparison.Ordinal);
        // The title is the header line, not repeated as body text.
        Assert.Equal(1, result.Text.Split('\n').Count(l => l.Contains("Roadmap 2027", StringComparison.Ordinal)));
        Assert.Contains(result.Analysis.Entities, e => e.Key == "attachment_part:docs/slides/roadmap.pptx#slide=2");
    }

    [Fact]
    public async Task Excel_sheets_become_rows_with_sheet_anchors()
    {
        var xlsx = AttachmentFixtures.Xlsx([("Revenue", [["Region", "Quarter", "Amount"], ["North", "Q1", 1200], ["South", "Q1", 980]]), ("Notes", [["Figures are in EUR"]])]);
        var result = await AnalyzeAsync(new ExcelAttachmentAnalyzer(), "finance/report.xlsx", xlsx);

        Assert.False(result.Skipped);
        Assert.Equal(["Sheet Revenue", "Sheet Notes"], result.Analysis.Sections.Select(s => s.Title));
        Assert.Contains("North | Q1 | 1200", result.Text, StringComparison.Ordinal);
        var notes = Assert.Single(result.Analysis.Chunks!, c => c.Text.Contains("EUR", StringComparison.Ordinal));
        Assert.Equal("Sheet Notes", notes.HeadingPath);
        Assert.Equal("Revenue, Notes", Assert.Single(result.Analysis.Entities, e => e.Kind == EntityKinds.Attachment).Properties!["sheetNames"]);
    }

    [Fact]
    public async Task Excel_cell_limit_is_reported()
    {
        var rows = Enumerable.Range(1, 50).Select(i => new object[] { "row" + i, i }).ToList();
        var result = await AnalyzeAsync(new ExcelAttachmentAnalyzer(), "big.xlsx", AttachmentFixtures.Xlsx([("Data", rows)]), new BinaryAnalysisLimits { MaxCells = 20 });
        Assert.Contains(result.Analysis.Diagnostics, d => d.Reason == FileLimitReasons.Analyzer && d.Message.Contains("20 cells", StringComparison.Ordinal));
        Assert.DoesNotContain("row40", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Zip_bomb_is_refused_before_it_is_inflated()
    {
        var bomb = AttachmentFixtures.ZipBomb(64L * 1024 * 1024);
        Assert.True(bomb.Length < 1024 * 1024);
        var result = await AnalyzeAsync(new WordAttachmentAnalyzer(), "bomb.docx", bomb);
        Assert.True(result.Skipped);
        Assert.Equal(BinarySkipReasons.Unreadable, result.SkipReason);
        Assert.Contains("zip bomb", result.SkipMessage, StringComparison.Ordinal);

        var total = await AnalyzeAsync(new WordAttachmentAnalyzer(), "bomb.docx", AttachmentFixtures.ZipBomb(3L * 1024 * 1024),
            new BinaryAnalysisLimits { MaxUncompressedBytes = 2L * 1024 * 1024 });
        Assert.Contains("unpack to more than", total.SkipMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Encrypted_and_malformed_office_files_are_skipped()
    {
        // Password-protected Office files are OLE compound files (an encrypted package), not ZIP containers.
        byte[] compound = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0];
        var encrypted = await AnalyzeAsync(new PowerPointAttachmentAnalyzer(), "locked.pptx", compound);
        Assert.Equal(BinarySkipReasons.Encrypted, encrypted.SkipReason);

        var garbage = await AnalyzeAsync(new ExcelAttachmentAnalyzer(), "garbage.xlsx", System.Text.Encoding.UTF8.GetBytes("plain text, no zip"));
        Assert.Equal(BinarySkipReasons.Unreadable, garbage.SkipReason);

        var truncated = AttachmentFixtures.Docx(["# Title", "Body"]);
        var cut = await AnalyzeAsync(new WordAttachmentAnalyzer(), "cut.docx", truncated[..(truncated.Length / 2)]);
        Assert.Equal(BinarySkipReasons.Unreadable, cut.SkipReason);
    }

    [Theory]
    [InlineData("png", 640, 480)]
    [InlineData("jpeg", 1920, 1080)]
    [InlineData("gif", 32, 16)]
    public async Task Images_are_registered_with_their_dimensions(string format, int width, int height)
    {
        var (path, bytes) = format switch
        {
            "png" => ("img/order-flow_v2.png", AttachmentFixtures.Png(width, height)),
            "jpeg" => ("img/photo.jpg", AttachmentFixtures.JpegHeader(width, height)),
            _ => ("img/spinner.gif", AttachmentFixtures.GifHeader(width, height)),
        };
        var result = await AnalyzeAsync(new ImageAttachmentAnalyzer(), path, bytes);

        Assert.False(result.Skipped);
        var attachment = Assert.Single(result.Analysis.Entities, e => e.Kind == EntityKinds.Attachment);
        Assert.Equal(format, attachment.Properties!["format"]);
        Assert.Equal(width.ToString(System.Globalization.CultureInfo.InvariantCulture), attachment.Properties["width"]);
        Assert.Equal(height.ToString(System.Globalization.CultureInfo.InvariantCulture), attachment.Properties["height"]);
        Assert.Contains($"{width} × {height} pixels", result.Text, StringComparison.Ordinal);
        if (format == "png") Assert.Equal("order flow v2", result.Analysis.Title);
    }

    [Fact]
    public async Task Unknown_image_header_is_unreadable()
    {
        var result = await AnalyzeAsync(new ImageAttachmentAnalyzer(), "fake.png", "GIF? no"u8.ToArray());
        Assert.Equal(BinarySkipReasons.Unreadable, result.SkipReason);
    }

    [Fact]
    public void Analyzers_claim_only_their_formats()
    {
        Assert.True(new PdfAttachmentAnalyzer().CanAnalyze(new SourceFileDescriptor("a.PDF", ".pdf", 1, SourceKind.Documentation)));
        Assert.False(new PdfAttachmentAnalyzer().CanAnalyze(new SourceFileDescriptor("a.md", ".md", 1, SourceKind.Documentation)));
        Assert.True(new ImageAttachmentAnalyzer().CanAnalyze(new SourceFileDescriptor("a.jpeg", ".jpeg", 1, SourceKind.Documentation)));
        Assert.False(new ImageAttachmentAnalyzer().CanAnalyze(new SourceFileDescriptor("a.svg", ".svg", 1, SourceKind.Documentation)));
        Assert.All(ContextIndex.Analyzers.BuiltInAnalyzers.ContentAnalyzers().OfType<IBinaryContentAnalyzer>(), a => Assert.StartsWith("attachment-", a.Id, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Page 12", "page", 12, null)]
    [InlineData("Page 3 · Recognized text", "page", 3, null)]
    [InlineData("Slide 4 › Quarterly results", "slide", 4, "Quarterly results")]
    [InlineData("Slide 7", "slide", 7, null)]
    [InlineData("Sheet 2", "sheet", 2, null)]
    public void Anchors_parse_from_heading_paths(string heading, string kind, int number, string? name)
    {
        var anchor = AttachmentAnchor.FromHeadingPath(heading);
        Assert.NotNull(anchor);
        Assert.Equal(kind, anchor.Kind);
        Assert.Equal(number, anchor.Number);
        Assert.Equal(name, anchor.Name);
        Assert.Null(AttachmentAnchor.FromHeadingPath("Installation > Requirements"));
        Assert.Equal("page=3", new AttachmentAnchor("page", 3).ToFragment());
    }
}
