// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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

        await GotoAsync("/admin/ai-models?tab=find");
        var entry = Page.GetByTestId("ai-catalog-entry").And(Page.Locator($"[data-model='{model.Id}']"));
        await entry.GetByTestId("ai-download").ClickAsync();
        var dialog = Page.GetByTestId("ai-license-dialog");
        await Expect(dialog.GetByTestId("ai-license-sha")).ToHaveTextAsync(model.Sha256);
        await dialog.GetByTestId("ai-license-accept").CheckAsync();
        await dialog.GetByTestId("ai-license-download").ClickAsync();
        await Expect(entry.GetByTestId("ai-installed-badge")).ToBeVisibleAsync(new() { Timeout = 180_000 });
        await entry.GetByTestId("ai-set-default").ClickAsync();
        await Page.Locator("[data-ui-id='admin.ai-models.tab.loaded']").ClickAsync();
        await Expect(Page.GetByTestId("ai-default-model")).ToHaveTextAsync(model.Ref);
        await Page.GetByTestId("ai-enable").CheckAsync();
        await Expect(Page.GetByText("The AI chat is enabled.")).ToBeVisibleAsync();

        await Page.SetViewportSizeAsync(1600, 1100);
        await GotoAsync("/chat");
        await Page.GetByTestId("chat-toggle-projects").ClickAsync();
        await Expect(Page.GetByTestId("chat-toggle-projects")).ToHaveAttributeAsync("aria-pressed", "true");
        await Page.GetByTestId("chat-input").FillAsync("Which stored procedure closes an order, and what does it check? Cite the sources.");
        await Page.GetByTestId("chat-send").ClickAsync();
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } shots) await CaptureRealLoadAsync(shots, model.Id);
        var answer = Page.GetByTestId("chat-answer").Last;
        await Expect(answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 240_000 });
        var text = await answer.GetByTestId("chat-answer-body").InnerTextAsync();
        Assert.False(string.IsNullOrWhiteSpace(text));
        var metrics = await answer.GetByTestId("chat-metrics").InnerTextAsync();
        Console.WriteLine($"Real model answer ({model.Id}): {metrics}\n{text}");
        // The summary says where the answer comes from (paragraph labels when origins are mixed); the sources open as cards and in the side sheet.
        await Expect(answer.GetByTestId("chat-attribution-summary")).ToBeVisibleAsync();
        var origins = await answer.GetByTestId("chat-origin").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.origin)");
        Console.WriteLine($"Real model project answer origins: {string.Join(", ", origins)}; {await answer.GetByTestId("chat-attribution-summary").InnerTextAsync()}");
        await Expect(answer.GetByTestId("chat-sources-button")).ToBeVisibleAsync();
        await answer.GetByTestId("chat-sources-button").ClickAsync();
        await answer.GetByTestId("chat-source-card").First.ClickAsync();
        await Expect(Page.GetByTestId("chat-evidence").GetByTestId("chat-evidence-item").First).ToBeVisibleAsync();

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
        await Page.Keyboard.PressAsync("Escape");

        // General chat (the default of a new chat): a normal question and a follow-up that needs the earlier turn.
        await Page.GetByTestId("chat-new").ClickAsync();
        await Expect(Page.GetByTestId("chat-mode-general")).ToHaveAttributeAsync("aria-pressed", "true");
        await Page.GetByTestId("chat-input").FillAsync("Hello! In one sentence: what is async/await in C#?");
        await Page.GetByTestId("chat-send").ClickAsync();
        var general = Page.GetByTestId("chat-answer").Last;
        await Expect(general).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 240_000 });
        var generalText = await general.GetByTestId("chat-answer-body").InnerTextAsync();
        Assert.False(string.IsNullOrWhiteSpace(generalText));
        await Expect(general.GetByTestId("chat-attribution-summary")).ToContainTextAsync("Model knowledge");
        Console.WriteLine($"Real model general answer ({model.Id}): {await general.GetByTestId("chat-metrics").InnerTextAsync()}" + Environment.NewLine + generalText);
        await Page.GetByTestId("chat-input").FillAsync("And give me a short code example of it.");
        await Page.GetByTestId("chat-send").ClickAsync();
        await Expect(Page.GetByTestId("chat-answer")).ToHaveCountAsync(2, new() { Timeout = 240_000 });
        var followUp = Page.GetByTestId("chat-answer").Last;
        await Expect(followUp).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 240_000 });
        Console.WriteLine("Real model follow-up:" + Environment.NewLine + $"{await followUp.GetByTestId("chat-answer-body").InnerTextAsync()}");
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } generalDirectory)
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(400);
                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(generalDirectory, $"chat-real-general-{theme}.png") });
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
        // The model's card in the Loaded models panel (the runtime panel) shows it loaded.
        var card = Page.GetByTestId("runtime-model").And(Page.Locator($"[data-model='{model.Ref}']"));
        await Expect(card).ToHaveAttributeAsync("data-state", new Regex("^(ready|generating)$"));
        await AssertHealthyAsync();
    }

    /// <summary>
    /// The first question loads the real model: screenshots of its progress bar (llama.cpp's callback) while the weights load and, on a
    /// first GPU load, during the self-test; the phases and percents seen are written to the output. Best effort: a load too fast to catch
    /// is only reported.
    /// </summary>
    private async Task CaptureRealLoadAsync(string directory, string model)
    {
        Directory.CreateDirectory(directory);
        var bar = Page.GetByTestId("chat-load-progress");
        var seen = new List<string>();
        var shot = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await Expect(bar).ToBeVisibleAsync(new() { Timeout = 120_000 });
            string? lastPhase = null;
            while (await bar.CountAsync() > 0 && watch.Elapsed < TimeSpan.FromMinutes(3))
            {
                var phase = await bar.GetAttributeAsync("data-phase", new() { Timeout = 2_000 });
                var percent = await bar.GetAttributeAsync("data-percent", new() { Timeout = 2_000 });
                var estimated = await bar.GetAttributeAsync("data-estimated", new() { Timeout = 2_000 });
                var entry = $"{watch.ElapsedMilliseconds} ms {percent}% {phase}{(estimated == "true" ? " (estimated)" : "")}";
                if (seen.Count == 0 || !seen[^1].EndsWith(entry[entry.IndexOf(' ', StringComparison.Ordinal)..], StringComparison.Ordinal)) seen.Add(entry);
                if (phase != lastPhase && int.TryParse(percent, out var value) && value > 0)
                {
                    await Page.GetByTestId("chat-answer").Last.ScreenshotAsync(new LocatorScreenshotOptions
                    {
                        Path = Path.Combine(directory, $"real-{model}-{++shot}-{phase}.png"),
                    });
                    lastPhase = phase;
                }
                await Page.WaitForTimeoutAsync(100);
            }
        }
        catch (PlaywrightException ex)
        {
            seen.Add("stopped: " + ex.Message.Split('\n')[0]);
        }
        Console.WriteLine($"Real load progress ({model}): {string.Join(" | ", seen)}");
    }
}
