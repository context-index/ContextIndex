// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Web;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The API reference (<c>/api/docs</c>, Scalar) in the browser: it follows the UI language (Arabic right-to-left with Arabic
/// Scalar labels and Arabic operation summaries) and "Test Request" → "Send" calls the API with the browser session.
/// </summary>
public sealed class ApiReferenceE2ETests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private const string ProjectsSummary = "Accessible projects with statistics.";
    // Scalar's anchors use the tag names, which stay English in every language.
    private const string ProjectsAnchor = "tag/knowledge/GET/api/v1/projects";

    private static readonly ResourceManager ApiDocs = new("ContextIndex.Web.Resources.ApiDocs", typeof(ApiDocsLocalizer).Assembly);

    private static string Doc(string english, string code) =>
        code == UiLanguages.DefaultCode ? english : ApiDocs.GetString(ApiDocsLocalizer.KeyOf(english), CultureInfo.GetCultureInfo(code))!;

    private ILocator ProjectsOperation => Page.Locator($"section[id$='{ProjectsAnchor}']");

    /// <summary>Chooses the UI language, opens the reference at the projects operation and checks the document it loads.</summary>
    private async Task OpenReferenceAsync(string code)
    {
        await GotoAsync($"/culture/set?culture={code}&returnUrl=%2Fprojects");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", code);
        var document = Page.WaitForResponseAsync(r => r.Url.Contains("/openapi/v1.json", StringComparison.Ordinal));
        await Page.GotoAsync("/api/docs/#" + ProjectsAnchor);
        var response = await document;
        Assert.Equal(200, response.Status);
        Assert.EndsWith(code == UiLanguages.DefaultCode ? "/openapi/v1.json" : "/openapi/v1.json?lang=" + code, response.Url, StringComparison.Ordinal);
        await Expect(ProjectsOperation.Locator("h3").First).ToHaveTextAsync(Doc(ProjectsSummary, code), new() { Timeout = 30_000 });
    }

    [Fact]
    public async Task Arabic_shows_scalar_and_the_operations_in_arabic_right_to_left()
    {
        // The Arabic texts this test expects; a pending one is shown in English (the test then waits for its translation).
        PendingTranslations.SkipIfPending("ar: ApiDocs", PendingTranslations.PendingKeys("ApiDocs", "ar",
            new[] { ProjectsSummary, "Knowledge", OpenApiDocumentation.Introduction }.Select(t => ApiDocsLocalizer.KeyOf(t.ReplaceLineEndings("\n")))));
        await OpenReferenceAsync("ar");
        // Scalar's own Arabic interface, laid out right-to-left.
        var shell = Page.Locator(".scalar-app[dir]").First;
        await Expect(shell).ToHaveAttributeAsync("dir", "rtl");
        Assert.Equal("rtl", await shell.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        await Expect(Page.GetByText("المقدمة").First).ToBeVisibleAsync();
        await Expect(ProjectsOperation.GetByText("اختبار الطلب").First).ToBeVisibleAsync();
        // The content comes from the Arabic document: the sidebar entry and tag, the operation and the introduction.
        await Expect(Page.Locator($"a[href='#{ProjectsAnchor}']").First).ToContainTextAsync(Doc(ProjectsSummary, "ar").TrimEnd('.'));
        await Expect(Page.GetByText(Doc("Knowledge", "ar"), new() { Exact = true }).First).ToBeVisibleAsync();
        var introductionHeading = Doc(OpenApiDocumentation.Introduction.ReplaceLineEndings("\n"), "ar").Split('\n')
            .First(l => l.StartsWith("## ", StringComparison.Ordinal))[3..].Trim();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = introductionHeading }).First).ToBeAttachedAsync();
        await Expect(Page.GetByText(ProjectsSummary)).ToHaveCountAsync(0);
        // The sidebar sits on the right of the content.
        var sidebar = await Page.Locator($"a[href='#{ProjectsAnchor}']").First.BoundingBoxAsync();
        var operation = await ProjectsOperation.Locator("h3").First.BoundingBoxAsync();
        Assert.True(sidebar!.X > operation!.X, $"sidebar at {sidebar.X}, content at {operation.X}");
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("it")]
    public async Task Test_request_send_calls_the_api_with_the_session(string code)
    {
        await OpenReferenceAsync(code);
        var labels = ApiReferenceLocalization.TranslationsFor(code);
        // A pending interface text is not in the overrides: Scalar shows its English text.
        var testRequest = code == UiLanguages.DefaultCode ? "Test Request" : (string?)labels["operation"]?["testRequest"] ?? "Test Request";
        var send = code == UiLanguages.DefaultCode ? "Send" : (string?)labels["apiClient"]?["addressBar"]?["send"] ?? "Send";
        await ProjectsOperation.GetByRole(AriaRole.Button, new() { NameRegex = new Regex(Regex.Escape(testRequest)) }).First.ClickAsync();
        var call = Page.WaitForResponseAsync(r => new Uri(r.Url).AbsolutePath == "/api/v1/projects" && r.Request.Method == "GET");
        await Page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^" + Regex.Escape(send)) }).First.ClickAsync();
        var response = await call;
        Assert.Equal(200, response.Status);
        Assert.Contains(SeededServerFixture.ShopProject, await response.TextAsync(), StringComparison.Ordinal);
        // No API key was involved: the browser session cookie authenticated the request.
        var headers = await response.Request.AllHeadersAsync();
        Assert.False(headers.ContainsKey("x-api-key"));
        Assert.False(headers.TryGetValue("authorization", out var authorization) && authorization.Contains("cix_", StringComparison.Ordinal));
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Scalar's developer toolbar (on localhost by default) offers Scalar's own services; ContextIndex hides it, the reference
    /// itself still works.
    /// </summary>
    [Fact]
    public async Task The_developer_toolbar_of_scalar_is_hidden()
    {
        await OpenReferenceAsync(UiLanguages.DefaultCode);
        foreach (var text in new[] { "Generate SDK", "Deploy", "Developer Tools" })
            await Expect(Page.GetByText(text)).ToHaveCountAsync(0);
        await Expect(ProjectsOperation.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("Test Request") }).First).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Per cell of the table: its column, width, lines of text and words (a word split across lines makes more lines than words),
    /// the text alignment of the header cells, and whether the page scrolls sideways.
    /// </summary>
    private const string MeasureTable = """
        t => {
            const lines = c => { const r = document.createRange(); r.selectNodeContents(c); return new Set([...r.getClientRects()].filter(x => x.width > 0).map(x => Math.round(x.top))).size; };
            const cells = [...t.rows].flatMap(row => [...row.cells].map((c, column) => ({
                column, header: c.tagName === 'TH', text: c.textContent.trim(), width: c.getBoundingClientRect().width, left: c.getBoundingClientRect().left,
                lines: lines(c), words: c.textContent.trim().split(/\s+/).length, align: getComputedStyle(c).textAlign,
            })));
            return { cells, overflow: document.documentElement.scrollWidth - window.innerWidth };
        }
        """;

    /// <summary>
    /// The authentication table of the introduction (a markdown table): Scalar lays such tables out with fixed column widths taken
    /// from the header row and lets words break anywhere, so the first column ("Method", Arabic "الطريقة") wrapped one letter per
    /// line. css/api-docs.css sizes the columns by their content; in Arabic the table also reads from the right. Checked on a
    /// desktop and on a phone (no sideways scrolling); <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> captures the table.
    /// </summary>
    [Theory]
    [InlineData("ar", 1440)]
    [InlineData("en", 1440)]
    [InlineData("ar", 390)]
    [InlineData("en", 390)]
    public async Task The_authentication_table_keeps_its_words_whole(string code, int width)
    {
        await Page.SetViewportSizeAsync(width, 1000);
        await GotoAsync($"/culture/set?culture={code}&returnUrl=%2Fprojects");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", code);
        await Page.GotoAsync("/api/docs/");
        var table = Page.Locator(".introduction-section .markdown table").First;
        await Expect(table).ToContainTextAsync("Authorization: Bearer", new() { Timeout = 30_000 });
        // The correction is a style sheet of this origin (no inline style, the Content-Security-Policy stays strict).
        await Expect(Page.Locator("link[rel=stylesheet][href$='/css/api-docs.css']")).ToHaveCountAsync(1);
        await table.ScrollIntoViewIfNeededAsync();
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            await table.ScreenshotAsync(new() { Path = Path.Combine(directory, $"api-docs-authentication-{code}-{width}.png") });
        }

        var measured = await table.EvaluateAsync<System.Text.Json.JsonElement>(MeasureTable);
        var cells = measured.GetProperty("cells").EnumerateArray().Select(c => (
            Column: c.GetProperty("column").GetInt32(), Header: c.GetProperty("header").GetBoolean(), Text: c.GetProperty("text").GetString()!,
            Width: c.GetProperty("width").GetDouble(), Left: c.GetProperty("left").GetDouble(), Lines: c.GetProperty("lines").GetInt32(),
            Words: c.GetProperty("words").GetInt32(), Align: c.GetProperty("align").GetString())).ToList();
        Assert.Equal(12, cells.Count);
        // The method column (the header and the three ways to authenticate): no word is split across lines, the column is not a sliver.
        Assert.All(cells.Where(c => c.Column == 0), c =>
        {
            Assert.True(c.Lines <= c.Words, $"'{c.Text}' takes {c.Lines} lines for {c.Words} words ({c.Width:0} px wide)");
            Assert.True(c.Width >= 64, $"'{c.Text}' is {c.Width:0} px wide");
        });
        Assert.All(cells, c => Assert.True(c.Width >= 64, $"'{c.Text}' is {c.Width:0} px wide"));
        if (width >= 1024) Assert.All(cells.Where(c => c.Header), c => Assert.True(c.Lines == 1, $"header '{c.Text}' takes {c.Lines} lines"));
        Assert.True(measured.GetProperty("overflow").GetDouble() <= 0, $"the page scrolls sideways by {measured.GetProperty("overflow").GetDouble()} px");

        // Right-to-left: the first column is on the right and the headers start there.
        var headers = cells.Where(c => c.Header).OrderBy(c => c.Column).ToList();
        if (code == "ar")
        {
            Assert.True(headers[0].Left > headers[1].Left && headers[1].Left > headers[2].Left, "the columns run from right to left");
            Assert.All(headers, h => Assert.Equal("right", h.Align));
        }
        else
        {
            Assert.True(headers[0].Left < headers[1].Left && headers[1].Left < headers[2].Left, "the columns run from left to right");
            Assert.All(headers, h => Assert.Equal("left", h.Align));
        }
        await AssertHealthyAsync();
    }
}
