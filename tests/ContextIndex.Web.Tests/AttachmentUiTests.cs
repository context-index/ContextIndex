// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.Shared.Chat;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Attachments in the user interface: the card (image preview or type icon, page/slide/sheet badge, size and dimensions, open for previewable
/// formats and download, catalog ids), the list of a passage's references (indexed ones as cards, others by path) and the strip of the cited
/// sources' attachments under a chat answer.
/// </summary>
public sealed class AttachmentUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public AttachmentUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static AttachmentInfo Pdf(int page) => new()
    {
        DocumentId = 42, ProjectId = "shop", Source = "docs", Path = "manuals/handbook.pdf", FileName = "handbook.pdf", Format = "pdf", Type = "pdf",
        MediaType = "application/pdf", SizeBytes = 2_400_000, Parts = 12, PartKind = "page", Previewable = true,
        Anchor = new AttachmentAnchorInfo("page", page, null, $"Page {page}", $"page={page}"),
    };

    private static AttachmentInfo Image() => new()
    {
        DocumentId = 7, ProjectId = "shop", Source = "docs", Path = "img/flow.png", FileName = "flow.png", Format = "png", Type = "image",
        MediaType = "image/png", SizeBytes = 3_100, Width = 320, Height = 200, Previewable = true,
    };

    private static AttachmentInfo Slides() => new()
    {
        DocumentId = 9, ProjectId = "shop", Source = "docs", Path = "slides/roadmap.pptx", FileName = "roadmap.pptx", Format = "pptx", Type = "powerpoint",
        MediaType = "application/vnd.openxmlformats-officedocument.presentationml.presentation", SizeBytes = 900_000, Parts = 20, PartKind = "slide", Previewable = false,
    };

    [Fact]
    public void A_pdf_card_shows_its_page_opens_at_the_page_and_downloads()
    {
        var cut = context.Render<AttachmentCard>(p => p.Add(c => c.Attachment, Pdf(3)).Add(c => c.UiId, "search.results.card.attachment"));
        var card = One(cut, "[data-testid=attachment-card]");
        Assert.Equal("search.results.card.attachment", card.GetAttribute("data-ui-id"));
        Assert.Equal("42", card.GetAttribute("data-ui-key"));
        Assert.Equal("Page 3", One(cut, "[data-testid=attachment-anchor]").TextContent.Trim());
        Assert.Contains("PDF · 2.3 MB · 12 pages", One(cut, "[data-testid=attachment-meta]").TextContent, StringComparison.Ordinal);
        var open = One(cut, "[data-testid=attachment-open]");
        Assert.Equal("/api/v1/documents/42/file?inline=true#page=3", open.GetAttribute("href"));
        Assert.Equal("_blank", open.GetAttribute("target"));
        Assert.Equal("search.results.card.attachment.open", open.GetAttribute("data-ui-id"));
        var download = One(cut, "[data-testid=attachment-download]");
        Assert.Equal("/api/v1/documents/42/file", download.GetAttribute("href"));
        Assert.Equal("handbook.pdf", download.GetAttribute("download"));
        Assert.Equal("/documents/42", One(cut, "[data-testid=attachment-name]").GetAttribute("href"));
        Assert.Empty(All(cut, "[data-testid=attachment-preview]"));
    }

    [Fact]
    public void An_image_card_previews_the_image_with_its_alt_text_and_office_files_only_download()
    {
        var image = context.Render<AttachmentCard>(p => p.Add(c => c.Attachment, Image()).Add(c => c.Caption, "Order flow diagram").Add(c => c.UiId, "x"));
        var preview = One(image, "[data-testid=attachment-preview] img");
        Assert.Equal("/api/v1/documents/7/file?inline=true", preview.GetAttribute("src"));
        Assert.Equal("Order flow diagram", preview.GetAttribute("alt"));
        Assert.Equal("lazy", preview.GetAttribute("loading"));
        Assert.Contains("320 × 200 px", One(image, "[data-testid=attachment-meta]").TextContent, StringComparison.Ordinal);
        Assert.Equal("Order flow diagram", One(image, "[data-testid=attachment-caption]").TextContent.Trim());

        var slides = context.Render<AttachmentCard>(p => p.Add(c => c.Attachment, Slides()).Add(c => c.UiId, "x"));
        Assert.Empty(All(slides, "[data-testid=attachment-open]"));
        Assert.Single(All(slides, "[data-testid=attachment-download]"));
        Assert.Equal("powerpoint", One(slides, "[data-testid=attachment-card]").GetAttribute("data-attachment-type"));
        Assert.Contains("20 slides", One(slides, "[data-testid=attachment-meta]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void References_show_indexed_files_as_cards_and_others_by_path()
    {
        IReadOnlyList<AttachmentReference> references =
        [
            new AttachmentReference { Kind = "embeds", Path = "img/flow.png", Text = "Order flow", Line = 5, Attachment = Image() },
            new AttachmentReference { Kind = "links_to", Path = "missing/spec.docx", Text = "spec", Line = 6 },
        ];
        var cut = context.Render<AttachmentList>(p => p.Add(c => c.References, references).Add(c => c.UiId, "search.results.card.references"));
        Assert.Equal("search.results.card.references", One(cut, "[data-testid=attachment-references]").GetAttribute("data-ui-id"));
        Assert.Contains("(2)", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("search.results.card.references.card", One(cut, "[data-testid=attachment-card]").GetAttribute("data-ui-id"));
        Assert.Contains("missing/spec.docx · not indexed", One(cut, "[data-testid=attachment-not-indexed]").TextContent, StringComparison.Ordinal);

        var empty = context.Render<AttachmentList>(p => p.Add(c => c.References, Array.Empty<AttachmentReference>()).Add(c => c.UiId, "x"));
        Assert.Empty(All(empty, "[data-testid=attachment-references]"));
    }

    [Fact]
    public void An_answer_lists_the_attachments_of_its_cited_sources_once()
    {
        var message = new ChatMessageView
        {
            Id = 5, Role = ChatRoles.Assistant, Content = "The refund policy is on page 3 [P1]; see the diagram [P2].", Status = ChatMessageStatus.Complete,
            Model = "local:qwen3-4b-q4km",
            Evidence =
            [
                new ChatEvidence { Id = "P1", ProjectId = "shop", DocumentId = 42, Source = "docs", Path = "manuals/handbook.pdf", StartLine = 10, EndLine = 20, Text = "a",
                    MatchedBy = "hybrid", HeadingPath = "Page 3", Attachment = Pdf(3) },
                new ChatEvidence { Id = "P2", ProjectId = "shop", DocumentId = 11, Source = "docs", Path = "guide.md", StartLine = 1, EndLine = 9, Text = "b", MatchedBy = "keyword",
                    Attachments = [new AttachmentReference { Kind = "embeds", Path = "img/flow.png", Text = "Order flow", Line = 4, Attachment = Image() },
                                   new AttachmentReference { Kind = "embeds", Path = "img/flow.png", Text = "Order flow", Line = 8, Attachment = Image() }] },
                new ChatEvidence { Id = "P3", ProjectId = "shop", DocumentId = 9, Source = "docs", Path = "slides/roadmap.pptx", StartLine = 1, EndLine = 3, Text = "c",
                    MatchedBy = "keyword", Attachment = Slides() },
            ],
            Citations = [new ChatCitation("P1", "shop", 42, "docs", "manuals/handbook.pdf", 10, 20, 1), new ChatCitation("P2", "shop", 11, "docs", "guide.md", 1, 9, 1)],
            InvalidCitations = [],
        };
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, message));
        var strip = One(cut, "[data-testid=chat-answer-attachments]");
        Assert.Equal("chat.log.answer.attachments", strip.GetAttribute("data-ui-id"));
        // Only cited sources (the uncited slides are left out), the image once.
        Assert.Equal(["42", "7"], All(cut, "[data-testid=chat-answer-attachments] [data-testid=attachment-card]").Select(c => c.GetAttribute("data-ui-key")));
        Assert.Contains("handbook.pdf · Page 3", cut.Markup, StringComparison.Ordinal);
    }
}
