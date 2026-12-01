// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Opt-in on a machine with a GPU: <c>CONTEXTINDEX_TEST_GPU=1</c> and <c>CONTEXTINDEX_TEST_REASONING_MODELS_DIR</c> (with
/// <c>CONTEXTINDEX_TEST_REASONING_MODEL</c>, default <c>qwen3-1.7b-q8</c>). The real app loads the model through the GPU path; the GPU status on
/// <i>Local AI models</i>, the GPU settings and an answer's metrics ("GPU · …" or "CPU") are checked and, with
/// <c>CONTEXTINDEX_E2E_SCREENSHOTS</c>, captured in light and dark.
/// </summary>
public sealed class GpuStatusFixture : SeededServerFixture
{
    public static string ModelId => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODEL") is { Length: > 0 } id ? id : "qwen3-1.7b-q8";
    public static string? ModelsDirectory => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU") == "1"
                                             && Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODELS_DIR") is { Length: > 0 } path
                                             && ChatModelCatalog.Find(ModelId) is { } model && File.Exists(Path.Combine(path, ModelId, model.FileName)) ? path : null;

    protected override AppServerOptions Options => new()
    {
        Settings = new Dictionary<string, string?> { ["ContextIndex:Chat:ModelsDirectory"] = ModelsDirectory ?? Path.Combine(Path.GetTempPath(), "ci-no-models") },
    };

    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        await app.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings
        {
            Enabled = true, DefaultModel = "local:" + ModelId, GenerationTimeoutSeconds = 600,
        }, "e2e", null);
    }
}

public sealed class GpuStatusScreenshotTests(GpuStatusFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<GpuStatusFixture>(fixture, playwright), IClassFixture<GpuStatusFixture>
{
    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private async Task ShootAsync(string name, Microsoft.Playwright.ILocator? element = null)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(300);
            var path = Path.Combine(directory, $"{name}-{theme}.png");
            if (element is null) await Page.ScreenshotAsync(new() { Path = path });
            else await element.ScreenshotAsync(new() { Path = path });
        }
    }

    [Fact]
    public async Task The_gpu_status_settings_and_answer_metrics_show_where_the_model_runs()
    {
        Assert.SkipWhen(GpuStatusFixture.ModelsDirectory is null, "Set CONTEXTINDEX_TEST_GPU=1 and CONTEXTINDEX_TEST_REASONING_MODELS_DIR.");
        Page.SetDefaultTimeout(600_000);
        await Page.SetViewportSizeAsync(1440, 1000);

        // Planned (before loading): the probe found the GPUs.
        await GotoAsync("/admin/ai-models");
        var status = Page.GetByTestId("gpu-status");
        await Expect(status).ToBeVisibleAsync();
        await Expect(status).ToHaveAttributeAsync("data-effective", "false");
        await ShootAsync("gpu-status-planned", Page.GetByTestId("ai-status"));

        // Load the default model: effective state with the device, layers and video memory.
        await Page.GetByTestId("ai-load").ClickAsync();
        await Expect(status).ToHaveAttributeAsync("data-effective", "true", new() { Timeout = 600_000 });
        var backend = await status.GetAttributeAsync("data-backend");
        Console.WriteLine($"[gpu-e2e] backend {backend}: {await status.InnerTextAsync()}");
        if (backend == "vulkan")
        {
            await Expect(Page.GetByTestId("gpu-layers")).ToContainTextAsync(new Regex(@"\d+ of \d+"));
            await Expect(Page.GetByTestId("gpu-vram")).ToContainTextAsync("used");
        }
        await ShootAsync("gpu-status-loaded", Page.GetByTestId("ai-status"));
        await Page.GetByTestId("ai-gpu-settings").ScrollIntoViewIfNeededAsync();
        await ShootAsync("gpu-settings", Page.GetByTestId("ai-gpu-settings"));

        // An answer says where it was computed.
        await GotoAsync("/chat");
        await Page.GetByTestId("chat-new").ClickAsync();
        await Page.GetByTestId("chat-input").FillAsync("Explain in two sentences what a GPU is.");
        await Page.GetByTestId("chat-send").ClickAsync();
        var answer = Page.GetByTestId("chat-answer").Last;
        await Expect(answer).ToHaveAttributeAsync("data-status", new Regex("complete|error|stopped"), new() { Timeout = 600_000 });
        var metrics = await answer.GetByTestId("chat-metrics").InnerTextAsync();
        Console.WriteLine($"[gpu-e2e] metrics: {metrics}");
        Assert.Matches(backend == "vulkan" ? "GPU · " : "CPU", metrics);
        await ShootAsync("gpu-answer-metrics", answer);
    }
}
