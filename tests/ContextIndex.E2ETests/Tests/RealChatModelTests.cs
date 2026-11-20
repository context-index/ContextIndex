using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Chat.Models;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Opt-in: <c>CONTEXTINDEX_TEST_CHAT_MODEL</c> points to a GGUF file of the catalog (e.g. qwen2.5-0.5b-instruct-q4_k_m.gguf). A local mirror
/// serves it, so the browser flow downloads it through the Local AI models page (license, SHA-256), makes it the default, enables the chat
/// and asks a real question that the model answers on the CPU with citations.
/// </summary>
public sealed class RealChatModelFixture : SeededServerFixture
{
    public static string? ModelFile => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CHAT_MODEL") is { Length: > 0 } path && File.Exists(path) ? path : null;
    public static ChatCatalogModel? Catalog => ModelFile is { } file
        ? ChatModelCatalog.Models.FirstOrDefault(m => string.Equals(m.FileName, Path.GetFileName(file), StringComparison.OrdinalIgnoreCase)) : null;

    public ChatModelMirror? Mirror { get; private set; }

    protected override AppServerOptions Options => new()
    {
        Settings = new Dictionary<string, string?> { ["ContextIndex:Chat:DownloadBaseUrl"] = Mirror?.BaseUrl ?? "http://127.0.0.1:9" },
    };

    public override async ValueTask InitializeAsync()
    {
        if (Catalog is { } model)
            Mirror = await ChatModelMirror.StartAsync(new Dictionary<string, string> { [$"/{model.RepositoryId}/resolve/{model.Revision}/{model.FileName}"] = ModelFile! }, 0);
        await base.InitializeAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Mirror is not null) await Mirror.DisposeAsync();
    }
}

public sealed class RealChatModelTests(RealChatModelFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<RealChatModelFixture>(fixture, playwright), IClassFixture<RealChatModelFixture>
{
    [Fact]
    public async Task A_real_local_model_is_downloaded_through_the_ui_and_answers_with_citations()
    {
        Assert.SkipWhen(RealChatModelFixture.Catalog is null, "Set CONTEXTINDEX_TEST_CHAT_MODEL to a catalog GGUF file (e.g. qwen2.5-0.5b-instruct-q4_k_m.gguf).");
        var model = RealChatModelFixture.Catalog!;
        Page.SetDefaultTimeout(60_000);

        await GotoAsync("/admin/ai-models");
        var entry = Page.GetByTestId("ai-catalog-entry").And(Page.Locator($"[data-model='{model.Id}']"));
        await entry.GetByTestId("ai-download").ClickAsync();
        var dialog = Page.GetByTestId("ai-license-dialog");
        await Expect(dialog.GetByTestId("ai-license-sha")).ToHaveTextAsync(model.Sha256);
        await dialog.GetByTestId("ai-license-accept").CheckAsync();
        await dialog.GetByTestId("ai-license-download").ClickAsync();
        await Expect(entry.GetByTestId("ai-installed-badge")).ToBeVisibleAsync(new() { Timeout = 180_000 });
        await entry.GetByTestId("ai-set-default").ClickAsync();
        await Expect(Page.GetByTestId("ai-default-model")).ToHaveTextAsync(model.Ref);
        await Page.GetByTestId("ai-enable").CheckAsync();
        await Expect(Page.GetByText("The AI chat is enabled.")).ToBeVisibleAsync();

        await Page.SetViewportSizeAsync(1600, 1100);
        await GotoAsync("/chat");
        await Page.GetByTestId("chat-input").FillAsync("Which stored procedure closes an order, and what does it check? Cite the sources.");
        await Page.GetByTestId("chat-send").ClickAsync();
        var answer = Page.GetByTestId("chat-answer").Last;
        await Expect(answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 240_000 });
        var text = await answer.GetByTestId("chat-answer-body").InnerTextAsync();
        Assert.False(string.IsNullOrWhiteSpace(text));
        var metrics = await answer.GetByTestId("chat-metrics").InnerTextAsync();
        Console.WriteLine($"Real model answer ({model.Id}): {metrics}\n{text}");
        await Expect(answer.GetByTestId("chat-sources")).ToBeVisibleAsync();
        if (await answer.GetByTestId("chat-source").CountAsync() > 0)
            await answer.GetByTestId("chat-source").First.Locator("button").ClickAsync();

        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(400);
                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"chat-real-{theme}.png") });
            }
        }
        // The runtime status (loaded model) is shown on the administration page.
        await GotoAsync("/admin/ai-models");
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } modelsDirectory)
        {
            await Page.SetViewportSizeAsync(1600, 1800);
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(400);
                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(modelsDirectory, $"models-installed-{theme}.png") });
            }
        }
        await Expect(Page.GetByTestId("ai-loaded-model")).ToHaveTextAsync(new Regex(Regex.Escape(model.Id)));
        await AssertHealthyAsync();
    }
}
