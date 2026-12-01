// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Reports;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using PdfSharp.Pdf.IO;

namespace ContextIndex.IntegrationTests.Reports;

/// <summary>Layout of the PDF report: tables fit the page, headers repeat, empty data and Arabic/Greek names.</summary>
public sealed class ReportLayoutTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 14, 22, 0, TimeSpan.Zero);

    private static ProjectStatisticsRow Row(int i, string name, string id) => new()
    {
        ProjectId = id, Name = name, Enabled = true, Documents = 120 + i * 377L, MarkdownDocuments = 80 + i * 211L, SourceCodeFiles = 40 + i * 166L,
        Entities = 1500 + i * 12_345_678L, Relations = 4200 + i * 54_321_000L, UnresolvedRelations = i * 37_000L, EmbeddingCoverage = 87.5,
        LastSuccessfulIndex = i % 5 == 4 ? null : Now.AddHours(-i), LastRunStatus = i % 7 == 6 ? "Failed" : "Succeeded",
    };

    private static DashboardStatistics Many(int projects) => new()
    {
        GeneratedAt = Now, PeriodDays = 30, Projects = projects, Documents = 1_234_567, MarkdownDocuments = 456_789, SourceCodeFiles = 777_778,
        Chunks = 9_876_543, EmbeddedChunks = 9_000_001, Entities = 12_345_678, Relations = 98_765_432, UnresolvedRelations = 123_456,
        SearchRequests = 1_234_567, SearchAverageMs = 123, SearchP95Ms = 1234, McpRequests = 345_678, RunsInPeriod = 1234, FailedRunsInPeriod = 17,
        StorageProvider = "PostgreSQL + pgvector", DatabaseSizeBytes = 123_456_789_012, StorageDescription = "PostgreSQL on db.example.org",
        DocumentsByKind = [new("markdown", 456_789), new("csharp", 500_000), new("sql", 120_000)],
        EntitiesByKind = Enumerable.Range(0, 30).Select(i => new CountItem("kind-" + new string('x', i * 3), 1_000_000 / (i + 1))).ToList(),
        RelationsByCertainty = [new("verified", 60_000_000), new("documented", 30_000_000), new("inferred", 8_765_432)],
        McpByOperation = [new("tool:search_knowledge", 300_000)],
        PerProject = Enumerable.Range(0, projects).Select(i => Row(i, (i % 4) switch
        {
            0 => "An extremely long project name that keeps going and going to test the wrapping of table cells",
            1 => "مشروع البوابة الإلكترونية للعملاء",
            2 => "Αποθήκη δεδομένων πελατών",
            _ => "Billing",
        }, i == 3 ? "a-really-long-project-identifier-without-any-spaces-at-all-0123456789-abcdefghijklmnopqrstuvwxyz" : $"project-{i:00}")).ToList(),
    };

    private static IEnumerable<(Section Section, Table Table)> Tables(Document document)
    {
        foreach (var section in document.Sections.Cast<Section>())
        {
            var containers = new List<DocumentElements> { section.Elements };
            if (section.Headers.Primary is { } header) containers.Add(header.Elements);
            if (section.Footers.Primary is { } footer) containers.Add(footer.Elements);
            foreach (var table in containers.SelectMany(c => c.OfType<Table>())) yield return (section, table);
        }
    }

    private static double ContentWidth(Section section) =>
        section.PageSetup.PageWidth.Point - section.PageSetup.LeftMargin.Point - section.PageSetup.RightMargin.Point;

    public static TheoryData<int> ProjectCounts => [0, 1, 2, 40, 120];

    [Theory]
    [MemberData(nameof(ProjectCounts))]
    public void No_table_is_wider_than_the_page_content(int projects)
    {
        var document = PdfReportComposer.Compose(Many(projects), null);
        var tables = Tables(document).ToList();
        Assert.NotEmpty(tables);
        foreach (var (section, table) in tables)
        {
            var width = table.Columns.Cast<Column>().Sum(c => c.Width.Point);
            var indent = table.Rows.LeftIndent.Point;
            Assert.True(indent >= 0, "Tables must not start left of the margin.");
            Assert.True(width + indent <= ContentWidth(section) + 0.01, $"Table of {width + indent:0.0} pt exceeds {ContentWidth(section):0.0} pt.");
        }
        // A4 pages; landscape only for a projects table with extremely wide numbers (billions in every column).
        foreach (var section in document.Sections.Cast<Section>())
        {
            var size = new[] { section.PageSetup.PageWidth.Point, section.PageSetup.PageHeight.Point }.Order().ToArray();
            Assert.Equal(PdfReportComposer.PageWidth, size[0], 1);
            Assert.Equal(PdfReportComposer.PageHeight, size[1], 1);
        }
        Assert.Equal(PdfReportComposer.PageWidth, document.Sections.Cast<Section>().First().PageSetup.PageWidth.Point, 1);
    }

    [Fact]
    public void Typical_reports_stay_portrait()
    {
        var statistics = Many(12) with { PerProject = Many(12).PerProject.Select(p => p with { Entities = p.Entities / 100, Relations = p.Relations / 100 }).ToList() };
        var document = PdfReportComposer.Compose(statistics, null);
        Assert.Single(document.Sections.Cast<Section>());
        Assert.Equal(PdfReportComposer.PageWidth, document.Sections.Cast<Section>().Single().PageSetup.PageWidth.Point, 1);
    }

    [Fact]
    public void Rendered_pages_are_a4_portrait_and_numbered()
    {
        var pdf = ReportService.RenderPdf(Many(60), null);
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.True(document.PageCount >= 3, $"{document.PageCount} pages");
        foreach (var page in document.Pages)
        {
            var size = new[] { page.MediaBox.Width, page.MediaBox.Height }.Order().ToArray();
            Assert.Equal(595.28, size[0], 0);
            Assert.Equal(841.89, size[1], 0);
        }
        Assert.True(document.Pages[0].MediaBox.Width < document.Pages[0].MediaBox.Height, "The first page is portrait.");
        var text = System.Text.RegularExpressions.Regex.Replace(PdfText.Extract(pdf), @"\s+", " ");
        Assert.Contains($"Page 1 of {document.PageCount}", text);
        Assert.Contains($"Page {document.PageCount} of {document.PageCount}", text);
        Assert.Contains("Contents", text); // multi-project reports start with a table of contents …
        Assert.DoesNotContain("is not defined", text); // … whose page references resolve
        Assert.Contains("1,234,567", text); // thousands separators
    }

    [Fact]
    public void Table_headers_repeat_and_numbers_are_right_aligned()
    {
        var document = PdfReportComposer.Compose(Many(40), null);
        var projects = Tables(document).Select(t => t.Table).Single(t => t.Rows.Count == 41);
        var header = projects.Rows[0];
        Assert.True(header.HeadingFormat);
        Assert.Equal("Project", ((Text)((Paragraph)header.Cells[0].Elements[0]!).Elements[0]!).Content);
        var body = projects.Rows[1];
        Assert.Equal(ParagraphAlignment.Right, ((Paragraph)body.Cells[1].Elements[0]!).Format.Alignment);
        // Zebra stripes on every second body row.
        Assert.NotEqual(projects.Rows[1].Shading.Color, projects.Rows[2].Shading.Color);
    }

    [Fact]
    public void Empty_lists_show_a_note_instead_of_an_empty_table()
    {
        var empty = new DashboardStatistics { GeneratedAt = Now, PeriodDays = 7, StorageProvider = "SQLite" };
        var document = PdfReportComposer.Compose(empty, "shop-db");
        // Only the tile grid and the page header/footer tables remain.
        Assert.Single(Tables(document), t => t.Section.Elements.Contains(t.Table));
        var text = System.Text.RegularExpressions.Regex.Replace(PdfText.Extract(ReportService.RenderPdf(empty, "shop-db")), @"\s+", " ");
        Assert.Contains("No projects in this scope.", text);
        Assert.Contains("Documents by type No data for this period.", text);
        Assert.DoesNotContain("No data.", text);
        Assert.DoesNotContain("Contents", text); // single-scope reports need no table of contents
    }

    [Fact]
    public void Long_words_are_split_to_fit_their_cell()
    {
        const string id = "a-really-long-project-identifier-without-any-spaces-at-all-0123456789-abcdefghijklmnopqrstuvwxyz";
        var lines = PdfReportComposer.Wrap($"Project ({id})", 100, 8, false);
        Assert.True(lines.Count > 2);
        Assert.All(lines, l => Assert.True(PdfReportComposer.Measure(l, 8, false) <= 100, l));
        Assert.Equal($"Project({id})", string.Concat(lines).Replace(" ", "", StringComparison.Ordinal));
    }

    [Fact]
    public void Arabic_text_is_shaped_and_in_visual_order()
    {
        // سلام: initial sin, the lam-alef ligature in its final form, then an isolated mim (alef does not join forward).
        Assert.Equal("ﺳﻼﻡ", ReportText.Shape("سلام"));
        // كتب: initial, medial and final forms.
        Assert.Equal("ﻛﺘﺐ", ReportText.Shape("كتب"));
        // Lam-alef ligature.
        Assert.Equal("ﻻ", ReportText.Shape("لا"));
        // A right-to-left word is reversed; numbers and Latin words keep their order.
        Assert.Equal("2026 ﻡﻼﺳ", ReportText.Visual(ReportText.Shape("سلام 2026")));
        Assert.Equal("Shop ﻡﻼﺳ (x)", ReportText.Visual(ReportText.Shape("Shop سلام (x)")));
        var runs = ReportText.Runs("سلام (project-08)");
        Assert.Contains(runs, r => r.Arabic);
        Assert.Contains(runs, r => !r.Arabic && r.Text.Contains("project-08", StringComparison.Ordinal));
        Assert.Equal([new TextRun("Plain text", false)], ReportText.Runs("Plain text"));

        // The Arabic font is embedded and the shaped glyphs come back from the PDF (no missing-glyph boxes).
        var pdf = ReportService.RenderPdf(Many(3), null);
        var text = PdfText.Extract(pdf);
        Assert.Contains("ﻹ", text); // isolated lam-alef with hamza below of الإلكترونية
        Assert.Contains("ﻼ", text); // final lam-alef of للعملاء
        Assert.Contains("Αποθήκη δεδομένων πελατών", text);
        Assert.DoesNotContain("�", text);
    }
}
