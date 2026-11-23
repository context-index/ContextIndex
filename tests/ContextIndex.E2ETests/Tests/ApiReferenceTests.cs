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
        var testRequest = code == UiLanguages.DefaultCode ? "Test Request" : (string)labels["operation"]!["testRequest"]!;
        var send = code == UiLanguages.DefaultCode ? "Send" : (string)labels["apiClient"]!["addressBar"]!["send"]!;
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
}
