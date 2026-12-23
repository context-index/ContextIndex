// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Attachments;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// Attachments end to end on both providers: PDF, Word, PowerPoint, Excel and images in a documentation folder are indexed with page, slide and
/// sheet anchors; Markdown references (images, linked files) resolve to them; search results and chat sources carry them; their details list the
/// referencing documents; the original file is downloaded permission-checked and audited; download links expire, are bound to the indexed version
/// and to their user; password-protected, malformed, oversized and hostile files are skipped with their reason; unchanged attachments are not read
/// again; turning a type off removes it.
/// </summary>
public sealed class AttachmentIndexingTests
{
    private const string PdfMarker = "zqxrefundpolicy";
    private const string SlideMarker = "zqxroadmapslide";
    private const string SheetMarker = "zqxrevenuenorth";
    private const string WordMarker = "zqxinstallguide";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string WriteDocs(string root)
    {
        var docs = Directory.CreateDirectory(Path.Combine(root, "sources", "docs")).FullName;
        Directory.CreateDirectory(Path.Combine(docs, "img"));
        Directory.CreateDirectory(Path.Combine(docs, "slides"));
        File.WriteAllText(Path.Combine(docs, "guide.md"), string.Join('\n',
            "# Operations guide", "", "The zqxguideorder process is shown below.", "", "![Order flow diagram](img/flow.png)", "",
            "See the [roadmap slides](slides/roadmap.pptx) and the [handbook](manual.pdf#page=2).", ""));
        File.WriteAllBytes(Path.Combine(docs, "manual.pdf"), AttachmentFixtures.Pdf(["Introduction to operations", $"Refund policy {PdfMarker}\nRefunds take 14 days.", "Glossary"],
            title: "Operations manual"));
        File.WriteAllBytes(Path.Combine(docs, "slides", "roadmap.pptx"), AttachmentFixtures.Pptx([("Vision", "Search everything", null), ("Roadmap", $"Milestones {SlideMarker}", "Speaker note")]));
        File.WriteAllBytes(Path.Combine(docs, "report.xlsx"), AttachmentFixtures.Xlsx([("Revenue", [["Region", "Amount"], [SheetMarker, 1200]])]));
        File.WriteAllBytes(Path.Combine(docs, "setup.docx"), AttachmentFixtures.Docx(["# Installation", $"Run the installer {WordMarker}."]));
        File.WriteAllBytes(Path.Combine(docs, "img", "flow.png"), AttachmentFixtures.Png(320, 200));
        File.WriteAllBytes(Path.Combine(docs, "secret.pdf"), AttachmentFixtures.EncryptedPdf());
        File.WriteAllBytes(Path.Combine(docs, "broken.pdf"), "%PDF-1.7 truncated"u8.ToArray());
        File.WriteAllBytes(Path.Combine(docs, "bomb.docx"), AttachmentFixtures.ZipBomb(64L * 1024 * 1024));
        var big = new byte[2 * 1024 * 1024 + 10];
        "%PDF-1.4\n"u8.CopyTo(big);
        File.WriteAllBytes(Path.Join(docs, "huge.pdf"), big);
        return docs;
    }

    /// <summary>A PDF that draws Arabic in visual order and presentation forms (as browsers print it) is found by the words a reader types.</summary>
    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Arabic_text_of_a_pdf_is_found_by_its_words(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var docs = Directory.CreateDirectory(Path.Join(env.Root, "sources", "arabic")).FullName;
        const string visual = ".ﺔﯾﻣوﯾﻟا تﺎﺑﻠطﻟا لﺟﺳ مدﺎﺧﻟا ظﻔﺣﯾ";
        await File.WriteAllBytesAsync(Path.Join(docs, "orders.pdf"), AttachmentFixtures.GlyphPdf([visual.Select(c => c.ToString()).ToArray()]), Ct);
        await env.CreateProjectAsync("orders", ("docs", docs, SourceKind.Documentation));
        var run = await env.IndexAsync("orders");
        Assert.True(run.Status is IndexRunStatus.Succeeded, run.Summary + " " + run.Error);

        await env.WithScopeAsync(async sp =>
        {
            var response = await sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = "الطلبات اليومية", Mode = SearchModes.Keyword, Projects = ["orders"] }, Ct);
            var result = Assert.Single(response.Results);
            Assert.Equal("Page 1", result.HeadingPath);
            Assert.Contains("يحفظ الخادم سجل الطلبات اليومية.", result.Excerpt, StringComparison.Ordinal);
            return true;
        });
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Attachments_are_indexed_found_with_anchors_downloaded_and_skipped_with_reasons(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var docs = WriteDocs(env.Root);
        await env.CreateProjectAsync("handbook", ("docs", docs, SourceKind.Documentation));
        await env.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<ISettingsStore>();
            var settings = await store.GetAsync();
            settings.AttachmentPdfMaxMb = 1;
            await store.SaveAsync(settings, "test");
            return true;
        });

        var run = await env.IndexAsync("handbook");
        Assert.True(run.Status is IndexRunStatus.Succeeded, run.Summary + " " + run.Error);
        Assert.Contains("5 attachment(s) indexed", run.Summary, StringComparison.Ordinal);
        Assert.Equal(4, run.FilesSkipped);

        await env.WithScopeAsync(async sp =>
        {
            // Every skipped attachment is a diagnostic with its reason (never silent).
            var diagnostics = await sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id && d.Reason != null).ToListAsync(Ct);
            Assert.Contains(diagnostics, d => d.Path == "secret.pdf" && d.Reason == FileLimitReasons.Encrypted);
            Assert.Contains(diagnostics, d => d.Path == "broken.pdf" && d.Reason == FileLimitReasons.Unreadable);
            Assert.Contains(diagnostics, d => d.Path == "bomb.docx" && d.Reason == FileLimitReasons.Unreadable && d.Message.Contains("zip bomb", StringComparison.Ordinal));
            Assert.Contains(diagnostics, d => d.Path == "huge.pdf" && d.Reason == FileLimitReasons.AttachmentSize);

            var search = sp.GetRequiredService<SearchService>();
            async Task<SearchResultItem> FindAsync(string query)
            {
                var response = await search.SearchAsync(TestEnvironment.Admin, new SearchRequest { Query = query, Mode = SearchModes.Keyword, Projects = ["handbook"] }, Ct);
                return Assert.Single(response.Results);
            }

            // A PDF passage: its page anchor, previewable at that page.
            var pdf = await FindAsync(PdfMarker);
            Assert.Equal("pdf", pdf.Kind);
            Assert.Equal("Page 2", pdf.HeadingPath);
            var pdfAttachment = Assert.IsType<AttachmentInfo>(pdf.Attachment);
            Assert.Equal("pdf", pdfAttachment.Format);
            Assert.Equal(2, pdfAttachment.Anchor!.Number);
            Assert.Equal(3, pdfAttachment.Parts);
            Assert.EndsWith("?inline=true#page=2", pdfAttachment.PreviewUrl, StringComparison.Ordinal);
            Assert.Equal($"/api/v1/documents/{pdf.DocumentId}/file", pdfAttachment.DownloadUrl);

            var slide = await FindAsync(SlideMarker);
            Assert.Equal(("slide", 2, "Roadmap"), (slide.Attachment!.Anchor!.Kind, slide.Attachment.Anchor.Number, slide.Attachment.Anchor.Name));
            Assert.Equal("sheet", (await FindAsync(SheetMarker)).Attachment!.Anchor!.Kind);
            Assert.Null((await FindAsync(WordMarker)).Attachment!.Anchor);

            // The Markdown passage lists the image it shows (with its alt text and dimensions) and the files it links.
            var guide = await FindAsync("zqxguideorder");
            Assert.Equal("markdown", guide.Kind);
            var image = Assert.Single(guide.Attachments, a => a.Kind == RelationKinds.Embeds);
            Assert.Equal("Order flow diagram", image.Text);
            Assert.Equal((320, 200), (image.Attachment!.Width, image.Attachment.Height));
            Assert.Equal("image", image.Attachment.Type);
            var handbook = Assert.Single(guide.Attachments, a => a.Path == "manual.pdf");
            Assert.Equal(2, handbook.Attachment!.Anchor!.Number);
            Assert.Contains(guide.Attachments, a => a.Path == "slides/roadmap.pptx" && a.Attachment is not null);

            // get_document of an attachment: its extracted text and what it is.
            var document = await sp.GetRequiredService<DocumentService>().GetAsync(TestEnvironment.Admin, pdf.DocumentId, null, null, null, null, null, true, Ct);
            Assert.Equal("pdf", document.Attachment!.Format);
            Assert.StartsWith("Page 1", document.Content, StringComparison.Ordinal);
            Assert.Equal(["Page 1", "Page 2", "Page 3"], document.Outline!.Select(o => o.Title));

            // Details: the parts and the documents that reference the image.
            var attachments = sp.GetRequiredService<AttachmentService>();
            var details = await attachments.GetAsync(TestEnvironment.Admin, image.Attachment.DocumentId, Ct);
            var referrer = Assert.Single(details.ReferencedBy);
            Assert.Equal(("guide.md", 5, "Order flow diagram"), (referrer.Path, referrer.Line, referrer.Text));
            Assert.Equal(3, (await attachments.GetAsync(TestEnvironment.Admin, pdf.DocumentId, Ct)).Parts.Count);

            // The original bytes, downloaded with permission and audited; an inline preview is not audited.
            await using (var file = await attachments.OpenAsync(TestEnvironment.Admin with { Channel = "api" }, pdf.DocumentId, inline: false, Ct))
            {
                using var copy = new MemoryStream();
                await file.Content.CopyToAsync(copy, Ct);
                Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(docs, "manual.pdf"), Ct), copy.ToArray());
                Assert.Equal("application/pdf", file.MediaType);
                Assert.False(file.Inline);
            }
            await (await attachments.OpenAsync(TestEnvironment.Admin, image.Attachment.DocumentId, inline: true, Ct)).Content.DisposeAsync();
            var audit = sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking();
            Assert.Equal(1, await audit.CountAsync(a => a.Action == "attachment.downloaded", Ct));

            // A reader of another project cannot see, open or link it.
            var stranger = new AccessScope { IsAuthenticated = true, UserId = "stranger", DisplayName = "stranger", ReadableProjects = new HashSet<string> { "other" } };
            await Assert.ThrowsAsync<NotFoundException>(() => attachments.OpenAsync(stranger, pdf.DocumentId, false, Ct));
            await Assert.ThrowsAsync<NotFoundException>(() => attachments.IssueLinkAsync(stranger, pdf.DocumentId, false, null, Ct));

            // Download links: valid until they expire, audited, bound to the indexed version; forged or expired tokens fail.
            var link = await attachments.IssueLinkAsync(TestEnvironment.Admin, pdf.DocumentId, inline: false, "https://ci.example", Ct);
            Assert.StartsWith("https://ci.example/api/v1/attachments/download?token=", link.AbsoluteUrl, StringComparison.Ordinal);
            Assert.InRange(link.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(9), DateTimeOffset.UtcNow.AddMinutes(11));
            var token = Uri.UnescapeDataString(link.Url[(link.Url.IndexOf("token=", StringComparison.Ordinal) + 6)..]);
            await (await attachments.OpenWithTokenAsync(token, Ct)).Content.DisposeAsync();
            Assert.Equal(1, await audit.CountAsync(a => a.Action == "attachment.download-link-issued" && a.Target == "handbook/docs/manual.pdf", Ct));
            Assert.Equal(2, await audit.CountAsync(a => a.Action == "attachment.downloaded", Ct));
            await Assert.ThrowsAsync<AccessDeniedException>(() => attachments.OpenWithTokenAsync(token[..^4] + "AAAA", Ct));
            var protector = sp.GetRequiredService<IAttachmentLinkProtector>();
            var record = (await sp.GetRequiredService<IKnowledgeIndexReader>().GetDocumentAsync(pdf.DocumentId, false, Ct))!;
            var expired = protector.Protect(new AttachmentLinkClaims("handbook", pdf.DocumentId, record.ContentHash, null, "test", false), DateTimeOffset.UtcNow.AddSeconds(-1));
            await Assert.ThrowsAsync<AccessDeniedException>(() => attachments.OpenWithTokenAsync(expired, Ct));
            var otherVersion = protector.Protect(new AttachmentLinkClaims("handbook", pdf.DocumentId, "0000", null, "test", false), DateTimeOffset.UtcNow.AddMinutes(5));
            await Assert.ThrowsAsync<NotFoundException>(() => attachments.OpenWithTokenAsync(otherVersion, Ct));

            // Chat sources carry the attachments of their passages.
            var retrieval = await sp.GetRequiredService<EvidenceRetriever>().RetrieveAsync(TestEnvironment.Admin, "refund policy " + PdfMarker,
                QuestionAnalyzer.Analyze("refund policy " + PdfMarker), ["handbook"], new RetrievalLimits(6, 3000, false), Ct);
            Assert.Contains(retrieval.Evidence, e => e.Path == "manual.pdf" && e.Attachment?.Anchor?.Number == 2 && e.Attachment.Format == "pdf");
            return true;
        });

        // Unchanged attachments are not analyzed again.
        var second = await env.IndexAsync("handbook");
        Assert.Equal(0, second.FilesAdded + second.FilesChanged);

        // Turning a type off removes its documents in the next run.
        await env.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<ISettingsStore>();
            var settings = await store.GetAsync();
            settings.AttachmentPowerPointEnabled = false;
            await store.SaveAsync(settings, "test");
            return true;
        });
        var third = await env.IndexAsync("handbook");
        Assert.Equal(1, third.FilesDeleted);
        await env.WithScopeAsync(async sp =>
        {
            Assert.Null(await sp.GetRequiredService<IKnowledgeIndexReader>().FindDocumentByPathAsync("handbook", "docs/slides/roadmap.pptx", false, Ct));
            Assert.NotNull(await sp.GetRequiredService<IKnowledgeIndexReader>().FindDocumentByPathAsync("handbook", "docs/manual.pdf", false, Ct));
            return true;
        });
    }

    [Fact]
    public async Task Code_folders_index_attachments_only_when_turned_on()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var code = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "app")).FullName;
        File.WriteAllBytes(Path.Combine(code, "icon.png"), AttachmentFixtures.Png(16, 16));
        File.WriteAllText(Path.Combine(code, "Program.cs"), "class Program { }\n");
        await env.CreateProjectAsync("app", ("app", code, SourceKind.Code));
        var run = await env.IndexAsync("app");
        Assert.Equal(1, run.FilesAdded);

        await env.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<ISettingsStore>();
            var settings = await store.GetAsync();
            settings.AttachmentsInCodeFolders = true;
            await store.SaveAsync(settings, "test");
            return true;
        });
        var again = await env.IndexAsync("app");
        Assert.Equal(1, again.FilesAdded);
        Assert.Contains("1 attachment(s) indexed", again.Summary, StringComparison.Ordinal);
    }


    [Fact]
    public async Task The_engine_pdf_reader_is_the_default_refuses_hostile_files_and_is_switchable_audited_but_not_for_chat_uploads()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var docs = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "docs")).FullName;
        File.WriteAllBytes(Path.Combine(docs, "manual.pdf"), AttachmentFixtures.Pdf(["Introduction", $"Refund policy {PdfMarker}"]));
        // A page tree deeper than the engine reads: the previous in-process reader would end this process, the engine's reader refuses the file.
        var nested = AttachmentFixtures.NestedPageTreePdf(5_000);
        File.WriteAllBytes(Path.Combine(docs, "nested.pdf"), nested);
        await env.CreateProjectAsync("pdfs", ("docs", docs, SourceKind.Documentation));

        // Default: the engine's reader, also for settings stored without the value.
        Assert.True((await env.Services.GetRequiredService<ISettingsStore>().GetAsync(Ct)).AttachmentPdfEngineReader);
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<SystemSettings>("{}")!.AttachmentPdfEngineReader);
        var first = await env.IndexAsync("pdfs");
        Assert.True(first.Status is IndexRunStatus.Succeeded, first.Summary + " " + first.Error);
        Assert.Equal(1, first.FilesAdded);
        Assert.Equal(1, first.FilesSkipped);
        Assert.True(env.Services.GetRequiredService<PdfReaderSelection>().UseEngineReader);
        await env.WithScopeAsync(async sp =>
        {
            var diagnostics = await sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == first.Id && d.Reason != null).ToListAsync(Ct);
            Assert.Contains(diagnostics, d => d.Path == "nested.pdf" && d.Reason == FileLimitReasons.Unreadable && d.Message.Contains("PageTreeDepth", StringComparison.Ordinal));
            return true;
        });
        Assert.Equal(0, (await env.IndexAsync("pdfs")).FilesChanged);
        var hits = await env.WithScopeAsync(async sp => (await sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = PdfMarker, Mode = SearchModes.Keyword, Projects = ["pdfs"] }, Ct)).Results);
        Assert.Equal("Page 2", Assert.Single(hits).HeadingPath);

        // Turned off: audited with its old and new value, and the analyzer version follows it, so the PDF files are read again.
        File.Delete(Path.Combine(docs, "nested.pdf"));
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(Ct);
        settings.AttachmentPdfEngineReader = false;
        await store.SaveAsync(settings, "Alice Admin", Ct);
        Assert.False(env.Services.GetRequiredService<PdfReaderSelection>().UseEngineReader);
        var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == "settings.updated").ToListAsync(Ct));
        Assert.Contains(audit, a => a.Actor == "Alice Admin" && a.Details!.Contains("AttachmentPdfEngineReader: true → false", StringComparison.Ordinal));
        Assert.Equal(1, (await env.IndexAsync("pdfs")).FilesChanged);

        // A chat upload is read by the engine's reader even now: the hostile file is refused (no text) and this process goes on.
        var extractor = env.Services.GetRequiredService<ContextIndex.Modules.Chat.Attachments.IChatAttachmentTextExtractor>();
        Assert.Null(await extractor.ExtractAsync("application/pdf", nested, Ct));
        Assert.Contains("Refund policy", (await extractor.ExtractAsync("application/pdf", AttachmentFixtures.Pdf([$"Refund policy {PdfMarker}"]), Ct))!, StringComparison.Ordinal);

        settings.AttachmentPdfEngineReader = true;
        await store.SaveAsync(settings, "Alice Admin", Ct);
        Assert.Equal(1, (await env.IndexAsync("pdfs")).FilesChanged);
    }

    [Fact]
    public async Task The_engine_office_reader_is_the_default_refuses_hostile_files_and_is_switchable_audited_but_not_for_chat_uploads()
    {
        const string docxType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        await using var env = await TestEnvironment.CreateAsync();
        var docs = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "docs")).FullName;
        var contract = AttachmentFixtures.RichDocx();
        var nested = AttachmentFixtures.NestedDocx(5_000);
        File.WriteAllBytes(Path.Combine(docs, "contract.docx"), contract);
        File.WriteAllBytes(Path.Combine(docs, "deck.pptx"), AttachmentFixtures.Pptx([("Roadmap", $"Milestones {SlideMarker}", null)]));
        File.WriteAllBytes(Path.Combine(docs, "report.xlsx"), AttachmentFixtures.Xlsx([("Revenue", [["Region", "Amount"], [SheetMarker, 1200]])]));
        File.WriteAllBytes(Path.Combine(docs, "nested.docx"), nested);
        await env.CreateProjectAsync("office", ("docs", docs, SourceKind.Documentation));

        // Default: the engine's reader, also for settings stored without the value.
        var store = env.Services.GetRequiredService<ISettingsStore>();
        Assert.True((await store.GetAsync(Ct)).AttachmentOfficeEngineReader);
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<SystemSettings>("{}")!.AttachmentOfficeEngineReader);
        var first = await env.IndexAsync("office");
        Assert.True(first.Status is IndexRunStatus.Succeeded, first.Summary + " " + first.Error);
        Assert.Equal(3, first.FilesAdded);
        Assert.Equal(1, first.FilesSkipped);
        await env.WithScopeAsync(async sp =>
        {
            var diagnostics = await sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == first.Id && d.Reason != null).ToListAsync(Ct);
            Assert.Contains(diagnostics, d => d.Path == "nested.docx" && d.Reason == FileLimitReasons.Unreadable && d.Message.Contains("Depth", StringComparison.Ordinal));
            return true;
        });
        Assert.Equal(0, (await env.IndexAsync("office")).FilesChanged);
        // The text of a footnote is found, under the heading of its paragraph.
        async Task<IReadOnlyList<SearchResultItem>> FindFootnoteAsync() => await env.WithScopeAsync(async sp => (await sp.GetRequiredService<SearchService>()
            .SearchAsync(TestEnvironment.Admin, new SearchRequest { Query = "zqxfootnote", Mode = SearchModes.Keyword, Projects = ["office"] }, Ct)).Results);
        Assert.Equal("Contract", Assert.Single(await FindFootnoteAsync()).HeadingPath);

        // Turned off: audited with its old and new value, and the three files are read again.
        File.Delete(Path.Combine(docs, "nested.docx"));
        var settings = await store.GetAsync(Ct);
        settings.AttachmentOfficeEngineReader = false;
        await store.SaveAsync(settings, "Alice Admin", Ct);
        Assert.False(env.Services.GetRequiredService<OfficeReaderSelection>().UseEngineReader);
        Assert.True(env.Services.GetRequiredService<PdfReaderSelection>().UseEngineReader);
        var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == "settings.updated").ToListAsync(Ct));
        Assert.Contains(audit, a => a.Actor == "Alice Admin" && a.Details!.Contains("AttachmentOfficeEngineReader: true → false", StringComparison.Ordinal));
        Assert.Equal(3, (await env.IndexAsync("office")).FilesChanged);
        Assert.Empty(await FindFootnoteAsync());

        // A chat upload is read by the engine's reader even now.
        var extractor = env.Services.GetRequiredService<ContextIndex.Modules.Chat.Attachments.IChatAttachmentTextExtractor>();
        Assert.Null(await extractor.ExtractAsync(docxType, nested, Ct));
        Assert.Contains("Valid until the end of 2027 (zqxfootnote).", (await extractor.ExtractAsync(docxType, contract, Ct))!, StringComparison.Ordinal);

        settings.AttachmentOfficeEngineReader = true;
        await store.SaveAsync(settings, "Alice Admin", Ct);
        Assert.Equal(3, (await env.IndexAsync("office")).FilesChanged);
    }
}
