// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Tests.Shared;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A documentation folder with a Markdown guide that shows an image and links a PDF manual.</summary>
public sealed class AttachmentServerFixture : SeededServerFixture
{
    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        var docs = Path.Combine(app.Root, "sources", "manuals");
        Directory.CreateDirectory(Path.Combine(docs, "img"));
        await File.WriteAllTextAsync(Path.Combine(docs, "guide.md"),
            "# Guide\n\nThe zqxorderflow process:\n\n![Order flow diagram](img/flow.png)\n\nDetails in the [manual](manual.pdf#page=2).\n");
        await File.WriteAllBytesAsync(Path.Combine(docs, "img", "flow.png"), AttachmentFixtures.Png(240, 120));
        await File.WriteAllBytesAsync(Path.Combine(docs, "manual.pdf"), AttachmentFixtures.Pdf(["Cover", "Refunds zqxrefundpage are paid in 14 days."], "Manual"));
        await app.CreateProjectAsync("manuals", "Manuals", ("manuals", docs, SourceKind.Documentation));
        await app.IndexAndWaitAsync("manuals");
    }
}

/// <summary>Attachments in the browser: referenced images load in search results, PDF results open at their page, the document page of an attachment issues a download link that works without signing in.</summary>
public sealed class AttachmentTests(AttachmentServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<AttachmentServerFixture>(fixture, playwright), IClassFixture<AttachmentServerFixture>
{
    [Fact]
    public async Task Search_shows_referenced_images_and_pdf_pages_and_the_document_page_issues_a_download_link()
    {
        await GotoAsync("/search?q=zqxorderflow&mode=keyword");
        var references = Page.GetByTestId("attachment-references").First;
        await Expect(references).ToBeVisibleAsync();
        var image = references.Locator("[data-testid=attachment-preview] img");
        await Expect(image).ToHaveAttributeAsync("alt", "Order flow diagram");
        // The image is served with the viewer's session.
        await Page.WaitForFunctionAsync("() => { const i = document.querySelector('[data-testid=attachment-preview] img'); return i && i.complete && i.naturalWidth === 240; }");
        await Expect(references.Locator("[data-attachment-type=pdf] [data-testid=attachment-anchor]")).ToHaveTextAsync("Page 2");

        await GotoAsync("/search?q=zqxrefundpage&mode=keyword");
        var card = Page.Locator(".ci-result [data-testid=attachment-card]").First;
        await Expect(card.GetByTestId("attachment-anchor")).ToHaveTextAsync("Page 2");
        await Expect(card.GetByTestId("attachment-open")).ToHaveAttributeAsync("href", new Regex(@"/api/v1/documents/\d+/file\?inline=true#page=2$"));
        await card.GetByTestId("attachment-name").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex(@"/documents/\d+$"));
        await Expect(Page.GetByTestId("document-attachment")).ToBeVisibleAsync();
        await Page.GetByTestId("attachment-issue-link").ClickAsync();
        await Expect(Page.GetByTestId("attachment-link-expiry")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}
