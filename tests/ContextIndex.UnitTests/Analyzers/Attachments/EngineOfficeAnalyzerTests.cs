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

/// <summary>
/// The engine's Word, PowerPoint and Excel readers behind the product analyzers (docs/design/ENGINE-ADOPTION.md, slice 2): the same text, parts,
/// anchors and skip reasons as the previous readers, the known differences, hostile files refused, and the switch back to the previous readers.
/// </summary>
public sealed class EngineOfficeAnalyzerTests
{
    private const string Arabic = "يحفظ الخادم السجل اليومي.";
    private const string Hebrew = "השרת שומר את היומן.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The analyzer owns and disposes every stream it opens.
    private static MemoryStream Open(byte[] bytes) => new(bytes, writable: false);

    private static Task<BinaryDocumentAnalysis> AnalyzeAsync(AttachmentAnalyzerBase analyzer, string path, byte[] bytes, BinaryAnalysisLimits? limits = null) =>
        analyzer.AnalyzeBinaryAsync(new AnalysisContext
        {
            ProjectId = "p", SourceName = "docs", SourceKind = SourceKind.Documentation, DocumentKey = EntityKey.Document("docs", path),
            FactCertainty = Certainty.Documented,
        }, new BinarySourceFile
        {
            RelativePath = path, Extension = Path.GetExtension(path), SizeBytes = bytes.Length, SourceKind = SourceKind.Documentation,
            OpenAsync = _ => Task.FromResult<Stream>(Open(bytes)),
        }, limits ?? new BinaryAnalysisLimits(), Ct);

    private static string Text(params string[] lines) => string.Join('\n', lines);

    private static async Task AssertSameAsync(AttachmentAnalyzerBase previousReader, AttachmentAnalyzerBase engineReader, string path, byte[] file)
    {
        var previous = await AnalyzeAsync(previousReader, path, file);
        var engine = await AnalyzeAsync(engineReader, path, file);
        Assert.False(engine.Skipped, engine.SkipMessage);
        Assert.Equal(previous.Text, engine.Text);
        Assert.Equal(previous.Analysis.Title, engine.Analysis.Title);
        Assert.Equal(previous.Analysis.Sections.Select(s => (s.Title, s.Level, s.StartLine, s.EndLine)),
            engine.Analysis.Sections.Select(s => (s.Title, s.Level, s.StartLine, s.EndLine)));
        Assert.Equal(previous.Analysis.Chunks!.Select(c => (c.Text, c.HeadingPath)), engine.Analysis.Chunks!.Select(c => (c.Text, c.HeadingPath)));
        Assert.Equal(previous.Analysis.Entities.Select(e => (e.Key, e.Kind, e.Name, e.StartLine, e.EndLine)),
            engine.Analysis.Entities.Select(e => (e.Key, e.Kind, e.Name, e.StartLine, e.EndLine)));
    }

    [Fact]
    public async Task Word_text_sections_and_chunks_equal_the_previous_reader()
    {
        byte[][] files =
        [
            AttachmentFixtures.Docx(["Before the first heading.", "# Installation", "Run the installer on the server.", "## Requirements", "At least 8 GB of memory.",
                "|Component|Version|\n|Database|16|\n|Cache||", "# Operation", "Back up every night."], title: "Admin guide"),
            AttachmentFixtures.Docx(["# Installation", "Run the installer."]),
            AttachmentFixtures.Docx(["# دليل المشغّل", Arabic, "|الخدمة|المنفذ|\n|قاعدة البيانات|5432|", "# מדריך", Hebrew]),
            AttachmentFixtures.Docx([.. Enumerable.Range(1, 200).Select(i => $"Paragraph {i} with enough words to fill more than one chunk of the index.")]),
        ];
        foreach (var file in files) await AssertSameAsync(new WordAttachmentAnalyzer(), new EngineWordAnalyzer(), "guide.docx", file);
    }

    [Fact]
    public async Task Excel_text_sections_and_chunks_equal_the_previous_reader_hidden_sheets_included()
    {
        var workbook = AttachmentFixtures.Xlsx([("Revenue", [["Region", "Quarter", "Amount"], ["North", "Q1", 1200], ["South", "Q1", 980.5]]), ("Empty", []),
            ("Internal", [["Hidden figure", 42]]), ("المبيعات", [["المنطقة", "المبلغ"], ["الشمال", 1200]]),
            ("Long", [.. Enumerable.Range(1, 60).Select(i => new object[] { "row" + i, i })])]);
        await AssertSameAsync(new ExcelAttachmentAnalyzer(), new EngineExcelAnalyzer(), "report.xlsx", workbook);

        var hidden = AttachmentFixtures.HideSheet(workbook, 3);
        await AssertSameAsync(new ExcelAttachmentAnalyzer(), new EngineExcelAnalyzer(), "report.xlsx", hidden);
        var result = await AnalyzeAsync(new EngineExcelAnalyzer(), "report.xlsx", hidden);
        Assert.Contains("Hidden figure | 42", result.Text, StringComparison.Ordinal);
        var properties = Assert.Single(result.Analysis.Entities, e => e.Kind == EntityKinds.Attachment).Properties!;
        Assert.Equal("5", properties["sheets"]);
        Assert.Equal("Revenue, Empty, Internal, المبيعات, Long", properties["sheetNames"]);
    }

    /// <summary>Slides without notes and tables are the same; the notes lose their "Notes: " label (the engine does not mark them).</summary>
    [Fact]
    public async Task PowerPoint_text_equals_the_previous_reader_except_for_the_label_of_the_notes()
    {
        await AssertSameAsync(new PowerPointAttachmentAnalyzer(), new EnginePowerPointAnalyzer(), "deck.pptx",
            AttachmentFixtures.Pptx([("Roadmap 2027", "Search everywhere\nFaster indexing", null), ("خارطة الطريق", Arabic, null)]));

        var notes = AttachmentFixtures.Pptx([("Roadmap 2027", "Search everywhere\nFaster indexing", "Mention the beta."), ("Pricing", "Free core", null)]);
        var previous = await AnalyzeAsync(new PowerPointAttachmentAnalyzer(), "deck.pptx", notes);
        var engine = await AnalyzeAsync(new EnginePowerPointAnalyzer(), "deck.pptx", notes);
        Assert.Contains("Notes: Mention the beta.", previous.Text, StringComparison.Ordinal);
        Assert.Equal(previous.Text.Replace("Notes: ", "", StringComparison.Ordinal), engine.Text);
        Assert.Equal(["Slide 1 › Roadmap 2027", "Slide 2 › Pricing"], engine.Analysis.Sections.Select(s => s.Title));
        Assert.Equal("Roadmap 2027", engine.Analysis.Title);
        Assert.Contains(engine.Analysis.Entities, e => e.Key == "attachment_part:docs/deck.pptx#slide=2");
    }

    /// <summary>
    /// What the engine's Word reader adds: footnotes, content controls and nested tables. Comments and deleted text are in neither text; right-to-left
    /// text is the same.
    /// </summary>
    [Fact]
    public async Task Word_differences_footnotes_content_controls_and_nested_tables_are_added()
    {
        var file = AttachmentFixtures.RichDocx();
        Assert.Equal(Text("Contract", "", "The price is 100.", "", "Item | Details", "Server | rack", "", Arabic, "", Hebrew),
            (await AnalyzeAsync(new WordAttachmentAnalyzer(), "contract.docx", file)).Text);
        Assert.Equal(Text("Contract", "", "The price is 100.", "", "Valid until the end of 2027 (zqxfootnote).", "", "Text of a content control.", "",
                "Item | Details", "Server | 64 GB rack", "", Arabic, "", Hebrew),
            (await AnalyzeAsync(new EngineWordAnalyzer(), "contract.docx", file)).Text);
    }

    /// <summary>A table on a slide becomes a line per row (previously a paragraph per cell), and a slide without text is no part of its own.</summary>
    [Fact]
    public async Task PowerPoint_differences_table_rows_and_slides_without_text()
    {
        var file = AttachmentFixtures.AddSlideTable(AttachmentFixtures.Pptx([("Plans", "Compare", null), ("", "", null), ("End", "Questions", null)]),
            [["Plan", "Price"], ["Free", "0"]]);
        var previous = await AnalyzeAsync(new PowerPointAttachmentAnalyzer(), "deck.pptx", file);
        var engine = await AnalyzeAsync(new EnginePowerPointAnalyzer(), "deck.pptx", file);
        Assert.Contains(Text("Plan", "", "Price", "", "Free", "", "0"), previous.Text, StringComparison.Ordinal);
        Assert.Equal(Text("Slide 1 › Plans", "", "Compare", "", "Plan | Price", "", "Free | 0", "Slide 3 › End", "", "Questions"), engine.Text);
        Assert.Equal(["Slide 1 › Plans", "Slide 2", "Slide 3 › End"], previous.Analysis.Sections.Select(s => s.Title));
        Assert.Equal(["Slide 1 › Plans", "Slide 3 › End"], engine.Analysis.Sections.Select(s => s.Title));
        Assert.Equal("3", Assert.Single(engine.Analysis.Entities, e => e.Kind == EntityKinds.Attachment).Properties!["slides"]);
    }

    [Fact]
    public async Task Limits_of_text_parts_and_cells_index_the_first_part_and_are_reported()
    {
        static void Limited(BinaryDocumentAnalysis result, string message) =>
            Assert.Contains(result.Analysis.Diagnostics, d => d.Reason == FileLimitReasons.Analyzer && d.Message.Contains(message, StringComparison.Ordinal));

        var rows = Enumerable.Range(1, 50).Select(i => new object[] { "row" + i, i }).ToList();
        var cells = await AnalyzeAsync(new EngineExcelAnalyzer(), "big.xlsx", AttachmentFixtures.Xlsx([("Data", rows), ("Next", rows)]), new BinaryAnalysisLimits { MaxCells = 20 });
        Limited(cells, "20 cells");
        Assert.Contains("row10 | 10", cells.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("row11", cells.Text, StringComparison.Ordinal);
        Assert.Equal(["Sheet Data"], cells.Analysis.Sections.Select(s => s.Title));

        var deck = AttachmentFixtures.Pptx([.. Enumerable.Range(1, 6).Select((string, string, string?) (i) => ($"Slide title {i}", $"Some text of slide {i}", null))]);
        var parts = await AnalyzeAsync(new EnginePowerPointAnalyzer(), "deck.pptx", deck, new BinaryAnalysisLimits { MaxParts = 4 });
        Limited(parts, "4 of 6 slides");
        Assert.Equal(4, parts.Analysis.Sections.Count);

        var docx = AttachmentFixtures.Docx(["# Title", .. Enumerable.Range(1, 30).Select(i => $"Paragraph {i} of the document.")]);
        var text = await AnalyzeAsync(new EngineWordAnalyzer(), "long.docx", docx, new BinaryAnalysisLimits { MaxTextCharacters = 200 });
        Limited(text, "200 characters");
        Assert.True(text.Text.Length <= 200);
    }

    [Fact]
    public async Task Encrypted_malformed_and_hostile_files_are_skipped_with_their_reason()
    {
        byte[] compound = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0];
        Assert.Equal(BinarySkipReasons.Encrypted, (await AnalyzeAsync(new EnginePowerPointAnalyzer(), "locked.pptx", compound)).SkipReason);
        Assert.Equal(BinarySkipReasons.Unreadable, (await AnalyzeAsync(new EngineExcelAnalyzer(), "garbage.xlsx", "plain text, no zip"u8.ToArray())).SkipReason);
        var docx = AttachmentFixtures.Docx(["# Title", "Body"]);
        Assert.Equal(BinarySkipReasons.Unreadable, (await AnalyzeAsync(new EngineWordAnalyzer(), "cut.docx", docx[..(docx.Length / 2)])).SkipReason);
        // A Word file with the extension of an Excel file.
        Assert.Equal(BinarySkipReasons.Unreadable, (await AnalyzeAsync(new EngineExcelAnalyzer(), "wrong.xlsx", docx)).SkipReason);

        var bomb = await AnalyzeAsync(new EngineWordAnalyzer(), "bomb.docx", AttachmentFixtures.ZipBomb(64L * 1024 * 1024));
        Assert.Equal(BinarySkipReasons.Unreadable, bomb.SkipReason);
        Assert.Contains("zip bomb", bomb.SkipMessage, StringComparison.Ordinal);

        // XML nested deeper than the engine follows. (The previous reader loads elements with recursion, so it is not run here.)
        var nested = await AnalyzeAsync(new EngineWordAnalyzer(), "nested.docx", AttachmentFixtures.NestedDocx(5_000));
        Assert.Equal(BinarySkipReasons.Unreadable, nested.SkipReason);
        Assert.Contains("Depth", nested.SkipMessage, StringComparison.Ordinal);
        Assert.Equal("Deep", (await AnalyzeAsync(new EngineWordAnalyzer(), "flat.docx", AttachmentFixtures.NestedDocx(10))).Text);
    }

    [Fact]
    public async Task The_engine_reader_is_the_default_the_previous_reader_an_opt_out_and_untrusted_input_always_uses_the_engine()
    {
        var analyzers = ContextIndex.Analyzers.BuiltInAnalyzers.ContentAnalyzers().OfType<EngineOfficeAnalyzer>().ToList();
        Assert.Equal(["attachment-docx", "attachment-pptx", "attachment-xlsx"], analyzers.Select(a => a.Id));
        Assert.All(analyzers, a => Assert.Equal("2.0.0", a.Version));

        var file = AttachmentFixtures.RichDocx();
        const string onlyEngine = "Valid until the end of 2027 (zqxfootnote).";
        Assert.Contains(onlyEngine, (await AnalyzeAsync(analyzers[0], "contract.docx", file)).Text, StringComparison.Ordinal);

        // Turned off: the previous readers with their own version (the indexed files are read again).
        var selection = new OfficeReaderSelection();
        Assert.True(selection.UseEngineReader);
        selection.UseEngineReader = false;
        AttachmentAnalyzerBase[] switched = [new EngineWordAnalyzer(selection), new EnginePowerPointAnalyzer(selection), new EngineExcelAnalyzer(selection)];
        Assert.All(switched, a => Assert.Equal("1.0.0", a.Version));
        Assert.DoesNotContain(onlyEngine, (await AnalyzeAsync(switched[0], "contract.docx", file)).Text, StringComparison.Ordinal);

        // Input of lower trust (chat uploads): the engine's reader whatever the setting.
        using (PdfReaderSelection.UntrustedInput())
        {
            Assert.Contains(onlyEngine, (await AnalyzeAsync(switched[0], "contract.docx", file)).Text, StringComparison.Ordinal);
            Assert.Equal(BinarySkipReasons.Unreadable, (await AnalyzeAsync(switched[0], "nested.docx", AttachmentFixtures.NestedDocx(5_000))).SkipReason);
        }
        Assert.Equal("1.0.0", switched[0].Version);
    }
}
