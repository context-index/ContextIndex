// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Chat;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The progress of a model load in the browser, with the fake backend loading slowly and reporting llama.cpp-like progress: the waiting answer
/// shows a bar with a moving percentage, the phase and the remaining time, then the answer; the live "Loaded models" panel shows the same on
/// the model's card, and the model picker shows the amber dot with the percent on its button and in the row. Screenshots (light, dark, the
/// panel, the picker, a phone, Arabic) when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> is set.
/// </summary>
public sealed partial class ModelLoadProgressTests(ModelRuntimeServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ModelRuntimeServerFixture>(fixture, playwright), IClassFixture<ModelRuntimeServerFixture>
{
    private static ILocator Card(IPage page, string model) => page.GetByTestId("runtime-model").And(page.Locator($"[data-model='{model}']"));

    private static async Task<int> PercentAsync(ILocator bar) =>
        int.Parse(await bar.GetAttributeAsync("data-percent") ?? "-1", CultureInfo.InvariantCulture);

    private static async Task AskAsync(IPage page, string question)
    {
        await page.GetByTestId("chat-input").FillAsync(question);
        await Expect(page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await page.GetByTestId("chat-send").ClickAsync();
    }

    private async Task<IPage> OpenAsync(string path)
    {
        var page = await Context.NewPageAsync();
        AttachListeners(page);
        await page.GotoAsync(path);
        await WaitForInteractiveAsync(page);
        return page;
    }

    private async Task ResetAsync()
    {
        Fixture.Backend.Release();
        await Fixture.Runtime.UnloadAllAsync();
        await EventuallyAsync(() => Task.FromResult(Fixture.Runtime.Load.Active), active => active == 0, "no running answers");
        await Fixture.ConfigureAsync();
    }

    [Fact]
    public async Task A_slow_load_shows_a_moving_percentage_in_the_chat_the_panel_and_the_picker_and_then_the_answer()
    {
        var shots = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (!string.IsNullOrEmpty(shots)) Directory.CreateDirectory(shots);
        await ResetAsync();
        // Long enough to look at it (and to take the screenshots).
        Fixture.Backend.LoadDuration = TimeSpan.FromSeconds(string.IsNullOrEmpty(shots) ? 10 : 24);
        Fixture.Backend.ReportProgress = true;
        try
        {
            var admin = await OpenAsync("/admin/ai-models");
            await GotoAsync("/chat");
            await ChooseModelAsync(FakeResidentChatBackend.Alpha);
            await AskAsync(Page, "hello");

            var bar = Page.GetByTestId("chat-load-progress");
            await Expect(bar).ToBeVisibleAsync(new() { Timeout = 20_000 });
            await Expect(Page.GetByTestId("chat-phase")).ToContainTextAsync("Loading the model");
            await Expect(bar.GetByTestId("chat-load-progress-phase")).ToHaveTextAsync("Loading the weights onto the GPU", new() { Timeout = 15_000 });
            var first = await PercentAsync(bar);
            var later = await EventuallyAsync(() => PercentAsync(bar), p => p >= first + 5, "the percentage moves");
            Assert.InRange(later, 1, 99);
            await Expect(bar.GetByTestId("chat-load-progress-percent")).ToHaveTextAsync(PercentText());
            await Expect(bar.Locator("[role=progressbar]")).ToHaveAttributeAsync("aria-valuenow", new Regex(@"^\d{1,2}$"));
            await Expect(bar.GetByTestId("chat-load-progress-remaining")).ToContainTextAsync("left");
            // Measured (the fake reports like llama.cpp), not estimated.
            await Expect(bar).ToHaveAttributeAsync("data-estimated", "false");
            // The warm-up meter (B7) with the load's real placement: 28 layers, 24 on the GPU, the first 4 kept on the CPU; it fills as the weights load.
            var meter = bar.GetByTestId("chat-load-progress-bar");
            await Expect(meter).ToHaveAttributeAsync("data-motion", "warmup");
            await Expect(meter).ToHaveAttributeAsync("data-layers", "28");
            await Expect(meter).ToHaveAttributeAsync("data-gpu-layers", "24");
            await Expect(meter.Locator(".ci-warmup-cell")).ToHaveCountAsync(28);
            await Expect(meter.Locator(".ci-warmup-cell.is-cpu")).ToHaveCountAsync(4);
            await Expect(meter.GetByTestId("chat-load-progress-bar-gpu")).ToHaveTextAsync("GPU · 24 layers");
            await Expect(meter.Locator("[data-testid=chat-load-progress-bar-steps] li[data-state=current]")).ToContainTextAsync("Load the layers onto the GPU");
            var filled = await meter.GetAttributeAsync("data-filled");
            await EventuallyAsync(() => meter.GetAttributeAsync("data-filled"), f => int.Parse(f!, CultureInfo.InvariantCulture) > int.Parse(filled!, CultureInfo.InvariantCulture), "the layers fill");
            // The picker's button shows the same load (the answer stream updates it at once).
            await Expect(Page.GetByTestId("chat-model").GetByTestId("chat-model-load-percent")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("chat-model-trigger-dot")).ToHaveAttributeAsync("data-dot", "loading");

            // The live panel, open before the question.
            var card = Card(admin, FakeResidentChatBackend.Alpha);
            var panelBar = card.GetByTestId("runtime-load-progress");
            await Expect(panelBar).ToBeVisibleAsync(new() { Timeout = 20_000 });
            await Expect(card).ToHaveAttributeAsync("data-state", "loading");
            // In the card's fixed-height row: the logo progress (B8) and a thin row of the layers.
            await Expect(panelBar.GetByTestId("runtime-load-progress-bar")).ToHaveAttributeAsync("data-motion", "logo-progress");
            await Expect(panelBar.GetByTestId("runtime-load-progress-layers")).ToHaveAttributeAsync("data-layers", "28");
            var panelFirst = await PercentAsync(panelBar);
            await EventuallyAsync(() => PercentAsync(panelBar), p => p > panelFirst, "the panel's percentage moves");

            // Another chat page: the picker row (its own refresh) shows the amber dot with the percent.
            var other = await OpenAsync("/chat");
            await other.GetByTestId("chat-model").ClickAsync();
            var row = other.Locator($"[role=option][data-ref='{FakeResidentChatBackend.Alpha}']");
            await Expect(row.GetByTestId("chat-model-dot")).ToHaveAttributeAsync("data-dot", "loading", new() { Timeout = 15_000 });
            await Expect(row.GetByTestId("chat-model-load-percent")).ToHaveTextAsync(PercentText());

            if (!string.IsNullOrEmpty(shots))
            {
                await Page.SetViewportSizeAsync(1280, 860);
                foreach (var theme in new[] { "light", "dark" })
                {
                    await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    await Page.WaitForTimeoutAsync(600);
                    await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(shots, $"chat-loading-{theme}.png") });
                    await Page.GetByTestId("chat-answer").Last.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(shots, $"chat-loading-answer-{theme}.png") });
                }
                await admin.SetViewportSizeAsync(1440, 1600);
                foreach (var theme in new[] { "light", "dark" })
                {
                    await admin.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    await admin.WaitForTimeoutAsync(600);
                    await card.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(shots, $"panel-loading-{theme}.png") });
                }
                await other.WaitForTimeoutAsync(400);
                await other.GetByTestId("chat-model-popover").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(shots, "picker-loading-light.png") });
                await Page.SetViewportSizeAsync(390, 844);
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", "dark");
                await Page.WaitForTimeoutAsync(600);
                Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the chat scrolls sideways at 390 px");
                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(shots, "chat-loading-phone-dark.png") });
                await Page.SetViewportSizeAsync(1280, 860);
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
            }

            // Then the answer; the bars go away.
            await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 60_000 });
            await Expect(Page.GetByTestId("chat-answer").Last).ToContainTextAsync("an answer from alpha");
            await Expect(bar).ToHaveCountAsync(0);
            await Expect(panelBar).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(card).ToHaveAttributeAsync("data-state", "ready", new() { Timeout = 15_000 });

            if (!string.IsNullOrEmpty(shots))
            {
                // Arabic: right to left, numbers kept left to right.
                await Fixture.Runtime.EjectAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), false, "admin", null);
                await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fchat");
                await WaitForInteractiveAsync();
                await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
                await AskAsync(Page, "مرحبا");
                var arabic = Page.GetByTestId("chat-load-progress");
                await EventuallyAsync(() => PercentAsync(arabic), p => p >= 10, "the Arabic bar moves", timeoutMs: 40_000);
                await Page.WaitForTimeoutAsync(400);
                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(shots, "chat-loading-ar.png") });
                await Page.GetByTestId("chat-answer").Last.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(shots, "chat-loading-answer-ar.png") });
                await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 60_000 });
                await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2Fchat");
                await WaitForInteractiveAsync();
            }
            await AssertHealthyAsync();
        }
        finally
        {
            Fixture.Backend.LoadDuration = TimeSpan.FromMilliseconds(150);
            Fixture.Backend.ReportProgress = false;
        }
    }

    [Fact]
    public async Task An_administrator_cancels_a_slow_load_on_the_card_and_the_waiting_question_says_so()
    {
        await ResetAsync();
        Fixture.Backend.LoadDuration = TimeSpan.FromSeconds(40);
        Fixture.Backend.ReportProgress = true;
        try
        {
            var admin = await OpenAsync("/admin/ai-models");
            await GotoAsync("/chat");
            await ChooseModelAsync(FakeResidentChatBackend.Alpha);
            await AskAsync(Page, "hello");

            // The loading card offers Cancel loading instead of Eject.
            var card = Card(admin, FakeResidentChatBackend.Alpha);
            await Expect(card).ToHaveAttributeAsync("data-state", "loading", new() { Timeout = 20_000 });
            var cancel = card.GetByTestId("runtime-cancel-load");
            await Expect(cancel).ToHaveTextAsync("Cancel loading");
            await Expect(cancel).ToHaveAttributeAsync("data-ui-id", "admin.ai-models.loaded-card.cancel-load");
            await Expect(card.GetByTestId("runtime-eject")).ToHaveCountAsync(0);
            await EventuallyAsync(() => PercentAsync(card.GetByTestId("runtime-load-progress")), p => p >= 5, "the load moves");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await cancel.ClickAsync();

            // Stopped within a moment: not loaded, the event, the toast; the waiting question says why it has no answer.
            await Expect(card).ToHaveAttributeAsync("data-state", "not-loaded", new() { Timeout = 10_000 });
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"the cancel took {watch.Elapsed}");
            await Expect(card.GetByTestId("runtime-cancel-load")).ToHaveCountAsync(0);
            await Expect(card.GetByTestId("runtime-load-progress")).ToHaveCountAsync(0);
            await Expect(card.Locator("[data-testid=runtime-event][data-kind=load-cancelled]")).ToHaveCountAsync(1);
            await Expect(admin.Locator(".ci-toast-region").Filter(new() { HasText = "was cancelled" })).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await Expect(Page.GetByTestId("chat-answer").Last).ToContainTextAsync("was cancelled by an administrator", new() { Timeout = 15_000 });
            Assert.False(Fixture.Runtime.IsLoaded(ChatModelRef.Parse(FakeResidentChatBackend.Alpha)));
            await AssertHealthyAsync();
        }
        finally
        {
            Fixture.Backend.LoadDuration = TimeSpan.FromMilliseconds(150);
            Fixture.Backend.ReportProgress = false;
        }
    }

    private static Regex PercentText() => PercentPattern();

    [GeneratedRegex(@"^\d{1,3} %$")]
    private static partial Regex PercentPattern();
}
