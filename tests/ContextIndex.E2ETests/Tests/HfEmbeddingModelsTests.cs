// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.IntegrationTests.Embeddings.HuggingFace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server whose Hugging Face connections go to a simulated Hub with a real tiny ONNX embedding model (no internet).</summary>
public sealed class HfEmbeddingServerFixture : ServerFixture
{
    public FakeEmbeddingHub Hub { get; } = new();

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services =>
        {
            services.AddHttpClient(HuggingFaceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Hub);
            services.Configure<HttpClientFactoryOptions>(HuggingFaceClient.HttpClientName, o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = Hub));
        },
    };
}

/// <summary>
/// Administration → Embedding models → Hugging Face: search, the repository's facts and compatibility check (an incompatible file cannot be
/// downloaded and says why), download with progress, the installed model with its facts, "Use this model" (a profile), removal.
/// </summary>
public sealed class HfEmbeddingModelsTests(HfEmbeddingServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<HfEmbeddingServerFixture>(fixture, playwright), IClassFixture<HfEmbeddingServerFixture>
{
    private ILocator Section => Page.GetByTestId("hf-emb");
    private ILocator SearchDialog => Page.GetByTestId("hf-emb-dialog");

    [Fact]
    public async Task A_model_is_found_checked_downloaded_used_and_removed()
    {
        await GotoAsync("/admin/models");
        await Expect(Section).ToContainTextAsync("Embedding models from Hugging Face");
        await Expect(Section.GetByTestId("hf-emb-none")).ToBeVisibleAsync();
        // Nothing is contacted before the administrator searches.
        Assert.Empty(Fixture.Hub.Requests);

        await Section.GetByTestId("hf-emb-open").ClickAsync();
        await SearchDialog.GetByTestId("hf-emb-query").FillAsync("tiny");
        await SearchDialog.GetByTestId("hf-emb-search").ClickAsync();
        var hit = SearchDialog.GetByTestId("hf-emb-hit").And(Page.Locator($"[data-repo='{FakeEmbeddingHub.Repository}']"));
        await Expect(hit).ToBeVisibleAsync();
        await Expect(hit).ToContainTextAsync("Permissive · mit");
        await Expect(hit).ToContainTextAsync("sentence-transformers");
        // The expected indexing speed of a search result: one line, a rough estimate from its size (never shown as measured).
        await Expect(hit.Locator("[data-testid=hf-emb-hit-speed] [data-testid=model-speed-device]")).ToHaveAttributeAsync("data-confidence", "rough");
        await Expect(hit.GetByTestId("hf-emb-hit-speed")).ToContainTextAsync("Rough estimate");
        await ScreenshotAsync(SearchDialog, "embedding-hf-search");
        await SearchDialog.Locator("[data-testid=hf-emb-filters] > summary").ClickAsync();
        var includeUnusable = SearchDialog.Locator("[data-ui-id$='show-unusable']");
        var decoder = SearchDialog.Locator("[data-repo='acme/tiny-decoder']");
        await Expect(decoder).ToHaveCountAsync(0);
        await includeUnusable.CheckAsync();
        await Expect(decoder.Locator("[data-ui-id$='unusable-reason']")).ToHaveTextAsync("Encoder/decoder export");
        await Expect(decoder.GetByTestId("hf-emb-check-button")).ToHaveCountAsync(0);
        var request = new Uri((await decoder.Locator("[data-ui-id$='support-request']").GetAttributeAsync("href"))!);
        var fields = System.Web.HttpUtility.ParseQueryString(request.Query);
        Assert.Equal(FakeEmbeddingHub.Commit, fields["revision"]);
        Assert.Equal("onnx/decoder_model.onnx", fields["file"]);
        Assert.Equal("encoder-decoder", fields["checks"]);
        await includeUnusable.UncheckAsync();
        await Expect(decoder).ToHaveCountAsync(0);
        await hit.GetByTestId("hf-emb-check-button").ClickAsync();

        // The repository's facts and the recommended file's check.
        var details = SearchDialog.GetByTestId("hf-emb-details");
        await Expect(details.GetByTestId("hf-emb-facts")).ToContainTextAsync("WordPiece");
        await Expect(details.GetByTestId("hf-emb-facts")).ToContainTextAsync("mean");
        await Expect(details.GetByTestId("hf-emb-facts")).ToContainTextAsync("query: ");
        await Expect(details.GetByTestId("hf-emb-verdict")).ToHaveAttributeAsync("data-compatible", "true");
        await Expect(details.Locator("[data-testid=hf-emb-check][data-code=outputs]")).ToContainTextAsync("last_hidden_state");

        // An incompatible file: the reason, no download.
        await details.GetByTestId("hf-emb-file").SelectOptionAsync("onnx/model_logits.onnx");
        await Expect(details.GetByTestId("hf-emb-verdict")).ToHaveAttributeAsync("data-compatible", "false");
        await Expect(details.Locator("[data-testid=hf-emb-check][data-level=Blocked]")).ToContainTextAsync("logits");
        await Expect(SearchDialog.GetByTestId("hf-emb-download-button")).ToBeDisabledAsync();
        await Expect(details.Locator("[data-ui-id$='support-request']")).ToBeVisibleAsync();
        await ScreenshotAsync(SearchDialog, "embedding-hf-incompatible");

        await details.GetByTestId("hf-emb-file").SelectOptionAsync("onnx/model.onnx");
        await Expect(details.GetByTestId("hf-emb-verdict")).ToHaveAttributeAsync("data-compatible", "true");
        // The chosen file's expected speed on every device before the download: rough estimates.
        var checkSpeed = details.GetByTestId("hf-emb-check-speed");
        await Expect(checkSpeed.Locator("[data-testid=model-speed-device][data-device=cpu]")).ToHaveAttributeAsync("data-confidence", "rough");
        await Expect(checkSpeed).ToContainTextAsync("Expected indexing speed");
        await ScreenshotAsync(SearchDialog, "embedding-hf-check");
        await SearchDialog.GetByTestId("hf-emb-download-button").ClickAsync();
        await Expect(SearchDialog).ToBeHiddenAsync();

        // Installed like a catalog model: facts, trial inference, "Use this model".
        var installed = Section.GetByTestId("hf-emb-installed-model");
        await Expect(installed).ToHaveCountAsync(1, new() { Timeout = 30_000 });
        await Expect(installed.GetByTestId("hf-emb-installed-facts")).ToContainTextAsync("8 dimensions");
        await Expect(installed).ToContainTextAsync("Trial inference passed · CPU");
        await Expect(installed.Locator("[data-testid=hf-emb-installed-speed] [data-testid=model-speed-device][data-device=cpu]"))
            .ToHaveAttributeAsync("data-confidence", "rough");
        await Expect(installed).ToContainTextAsync(FakeEmbeddingHub.Repository);
        await ScreenshotAsync(Section, "embedding-hf-installed");
        await installed.GetByTestId("hf-emb-use").ClickAsync();
        var use = Page.GetByTestId("use-model-dialog");
        await Expect(use).ToBeVisibleAsync();
        await use.GetByRole(AriaRole.Button, new() { Name = "Apply" }).ClickAsync();
        await Expect(Page.GetByTestId("profile-table")).ToContainTextAsync(FakeEmbeddingHub.Commit[..12]);

        await installed.GetByTestId("hf-emb-delete").ClickAsync();
        await ConfirmDialogAsync("Delete files");
        await Expect(Section.GetByTestId("hf-emb-installed-model")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Before the first search the dialog explains what it finds and offers suggested searches (nothing is contacted until one is chosen);
    /// a suggestion runs the search; Escape and a click on the dimmed page around the dialog close it. Screenshots (en/ar, light/dark,
    /// 1280 and 390 px) with CONTEXTINDEX_E2E_SCREENSHOTS.
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_search_dialog_starts_with_suggestions_and_closes_on_escape_or_a_click_outside(string culture)
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fmodels");
        var requests = Fixture.Hub.Requests.Count;
        await Section.GetByTestId("hf-emb-open").ClickAsync();
        var start = SearchDialog.GetByTestId("hf-emb-start");
        await Expect(start).ToBeVisibleAsync();
        await Expect(start.GetByTestId("hf-emb-start-suggestion")).ToHaveCountAsync(6);
        await Expect(start.GetByTestId("hf-emb-start-popular")).ToBeVisibleAsync();
        if (culture == "en") await Expect(start).ToContainTextAsync("Search Hugging Face for embedding models");
        Assert.Equal(requests, Fixture.Hub.Requests.Count);
        // The start block sits in the middle of the dialog's free space, not at the top.
        var dialogBox = (await SearchDialog.BoundingBoxAsync())!;
        var startBox = (await start.Locator(".ci-empty").BoundingBoxAsync())!;
        Assert.True(startBox.Y > dialogBox.Y + dialogBox.Height * 0.25, $"The start block is at {startBox.Y - dialogBox.Y:0} px of a {dialogBox.Height:0} px dialog.");
        await ShootStartAsync(culture, 1280);

        // A click on the dimmed page closes the dialog; so does Escape.
        await Page.Mouse.ClickAsync(6, 6);
        await Expect(SearchDialog).ToBeHiddenAsync();
        await Section.GetByTestId("hf-emb-open").ClickAsync();
        await Expect(start).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(SearchDialog).ToBeHiddenAsync();

        // A suggestion fills the search field and searches.
        await Section.GetByTestId("hf-emb-open").ClickAsync();
        await start.Locator("[data-testid=hf-emb-start-suggestion][data-ui-key=bge-small]").ClickAsync();
        await Expect(SearchDialog.GetByTestId("hf-emb-count")).ToBeVisibleAsync();
        await Expect(SearchDialog.GetByTestId("hf-emb-start")).ToHaveCountAsync(0);
        await Expect(SearchDialog.GetByTestId("hf-emb-query")).ToHaveValueAsync("bge-small");
        Assert.True(Fixture.Hub.Requests.Count > requests, "The suggestion did not search.");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(SearchDialog).ToBeHiddenAsync();

        // Phone width: the dialog is full screen; the start block fits without sideways scrolling.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Page.SetViewportSizeAsync(390, 844);
        await Section.GetByTestId("hf-emb-open").ClickAsync();
        await Expect(start).ToBeVisibleAsync();
        var overflow = await SearchDialog.EvaluateAsync<double>("d => d.scrollWidth - d.clientWidth");
        Assert.True(overflow <= 1, $"The search dialog scrolls sideways by {overflow} px at 390 px ({culture}).");
        await ShootStartAsync(culture, 390);
        await Page.Keyboard.PressAsync("Escape");
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fmodels");
        await AssertHealthyAsync();
        // The other tests of the class check that nothing was contacted before their own search.
        Fixture.Hub.Requests.Clear();
    }

    private async Task ShootStartAsync(string culture, int width)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, $"hf-embedding-start-{culture}-{width}-{theme}.png") });
        }
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
    }

    /// <summary>Documentation screenshots (light and dark) when CONTEXTINDEX_E2E_SCREENSHOTS names a folder.</summary>
    private async Task ScreenshotAsync(ILocator target, string name)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is not { Length: > 0 } directory) return;
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(300);
            await target.ScreenshotAsync(new() { Path = Path.Combine(directory, $"{name}-{theme}.png") });
        }
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
    }
}
