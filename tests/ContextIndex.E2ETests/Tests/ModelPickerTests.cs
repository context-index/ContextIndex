// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Chat;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The chat composer's model picker in the browser (two models that occupy memory: <c>mem:alpha</c> the default, <c>mem:beta</c> activated, one
/// chat at a time each): chosen with the keyboard, the state dot turns from "not loaded" to "loaded" once the model has loaded (the page's
/// 5-second refresh, no reload), the tooltips show on hover and focus, the slots say "busy — you would wait (position N)" while other chats
/// fill the model and suggest the free model, and the list works in Arabic (right to left) and as a sheet on a phone. Screenshots (light,
/// dark, Arabic, phone) when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> is set.
/// </summary>
public sealed class ModelPickerTests(ModelRuntimeServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ModelRuntimeServerFixture>(fixture, playwright), IClassFixture<ModelRuntimeServerFixture>
{
    private static readonly LocatorAssertionsToHaveAttributeOptions Live = new() { Timeout = 20_000 };

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private static ILocator Row(IPage page, string model) => page.GetByTestId("chat-model-list").Locator($"[role=option][data-ref='{model}']");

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

    private async Task ShootAsync(IPage page, string name, params string[] themes)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in themes.Length == 0 ? ["light", "dark"] : themes)
        {
            await page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await page.WaitForTimeoutAsync(350);
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"model-picker-{name}-{theme}.png") });
        }
    }

    [Fact]
    public async Task The_picker_is_chosen_with_the_keyboard_follows_the_live_state_and_says_when_an_answer_would_wait()
    {
        await ResetAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/chat");
        var trigger = Page.GetByTestId("chat-model");
        await Expect(trigger).ToHaveAttributeAsync("aria-haspopup", "listbox");
        await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");

        // Keyboard: ↓ opens the list on the selected model, End and Enter choose Beta, the focus returns to the button.
        await trigger.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        var list = Page.GetByTestId("chat-model-list");
        await Expect(list).ToBeFocusedAsync();
        await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(list.GetByRole(AriaRole.Option)).ToHaveCountAsync(2);
        await Page.Keyboard.PressAsync("End");
        // The list opened on the selected model (Alpha), so it already has an active descendant: wait until it is Beta's row (the key is a
        // round trip to the server) instead of reading the attribute right away.
        var beta = await Row(Page, FakeResidentChatBackend.Beta).GetAttributeAsync("id");
        Assert.False(string.IsNullOrEmpty(beta));
        await Expect(list).ToHaveAttributeAsync("aria-activedescendant", beta!);
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.GetByTestId("chat-model-popover")).ToHaveCountAsync(0);
        await Expect(trigger).ToHaveAttributeAsync("data-value", FakeResidentChatBackend.Beta);
        await Expect(trigger).ToBeFocusedAsync();
        // Home and Enter: the default model, the conversation follows the default again.
        await Page.Keyboard.PressAsync("ArrowDown");
        await Expect(list).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Home");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(trigger).ToHaveAttributeAsync("data-value", "");
        await Expect(trigger).ToContainTextAsync("Alpha 4B");

        // Nothing is loaded: grey dots, the default with its badge and "Follows the default model".
        await Expect(Page.GetByTestId("chat-model-trigger-dot")).ToHaveAttributeAsync("data-dot", "not-loaded");
        await trigger.ClickAsync();
        var alpha = Row(Page, FakeResidentChatBackend.Alpha);
        await Expect(alpha).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(alpha.GetByTestId("chat-model-default-badge")).ToHaveTextAsync("Default");
        await Expect(alpha.GetByTestId("chat-model-detail")).ToContainTextAsync("Follows the default model");
        await Expect(alpha).ToHaveAttributeAsync("data-slots", "loads-first");
        // Hover: the dot's tooltip.
        var dot = alpha.GetByTestId("chat-model-dot");
        await dot.HoverAsync();
        var dotTip = alpha.Locator(".ci-mp-tip-start [role=tooltip]");
        await Expect(dotTip).ToBeVisibleAsync();
        await Expect(dotTip).ToHaveTextAsync("Not loaded — loads automatically when you send");
        await ShootAsync(Page, "not-loaded");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(trigger).ToBeFocusedAsync();
        // Keyboard focus on the button shows its summary tooltip.
        var summary = Page.Locator(".ci-mp-trigger-tip > [role=tooltip]");
        await Expect(summary).ToBeVisibleAsync();
        await Expect(summary).ToContainTextAsync("Not loaded — loads automatically when you send");

        // A question loads Alpha and holds its only chat: the dot turns green (live, no reload) and the slots show it busy.
        await AskAsync(Page, "hold: fill the only chat of alpha");
        await Expect(Page.GetByTestId("chat-model-trigger-dot")).ToHaveAttributeAsync("data-dot", "loaded", Live);
        await Expect(trigger).ToHaveAttributeAsync("data-slots", "full", Live);

        // A second chat: Beta answers a short question (it stays loaded and idle), then Alpha is chosen - it would wait.
        var second = await OpenAsync("/chat");
        await ChooseModelAsync(second, FakeResidentChatBackend.Beta);
        await AskAsync(second, "a short question for beta");
        await Expect(second.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", Live);
        await ChooseModelAsync(second, FakeResidentChatBackend.Alpha);
        var secondTrigger = second.GetByTestId("chat-model");
        await Expect(secondTrigger).ToHaveAttributeAsync("data-slots", "full", Live);
        await secondTrigger.ClickAsync();
        var busy = Row(second, FakeResidentChatBackend.Alpha);
        await Expect(busy.GetByTestId("chat-model-detail")).ToContainTextAsync("Busy (1 chat at a time) — you would wait (position 1)");
        await busy.GetByTestId("chat-model-slots").HoverAsync();
        var slotsTip = busy.Locator(".ci-mp-icons [role=tooltip]").Last;
        await Expect(slotsTip).ToBeVisibleAsync();
        await Expect(slotsTip).ToHaveTextAsync("Busy (1 chat at a time) — you would wait (position 1)");
        // Beta is free now: the suggestion switches to it.
        var suggestion = second.GetByTestId("chat-model-suggestion");
        await Expect(suggestion).ToHaveTextAsync("Free now: Beta 3B");
        await Expect(Row(second, FakeResidentChatBackend.Beta).GetByTestId("chat-model-dot")).ToHaveAttributeAsync("data-dot", "loaded");
        await ShootAsync(second, "full");
        if (Screenshots is not null)
        {
            await second.SetViewportSizeAsync(390, 844);
            await ShootAsync(second, "phone", "dark", "light");
            // The sheet does not make the page scroll sideways.
            Assert.True(await second.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the page scrolls sideways at 390 px");
            await second.SetViewportSizeAsync(1280, 900);
        }
        // The second chat asks anyway and waits: a third chat sees the queue and its own position.
        await second.Keyboard.PressAsync("Escape");
        await AskAsync(second, "hold: second question for alpha");
        var third = await OpenAsync("/chat");
        await ChooseModelAsync(third, FakeResidentChatBackend.Alpha);
        await Expect(third.GetByTestId("chat-model")).ToHaveAttributeAsync("data-slots", "full", Live);
        await third.GetByTestId("chat-model").ClickAsync();
        await Expect(Row(third, FakeResidentChatBackend.Alpha).GetByTestId("chat-model-detail"))
            .ToContainTextAsync("Busy (1 chat at a time) — you would wait (1 in queue, position 2)", new() { Timeout = 20_000 });
        await Expect(Row(third, FakeResidentChatBackend.Alpha).GetByTestId("chat-model-slots")).ToContainTextAsync("+1");
        await third.Keyboard.PressAsync("Escape");

        // Done: the slots are free again.
        Fixture.Backend.Release();
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", Live);
        // The waiting question has started (it holds the next release) before it is released.
        await Expect(second.GetByTestId("chat-answer").Last).ToContainTextAsync("it:", new() { Timeout = 20_000 });
        Fixture.Backend.Release();
        await Expect(second.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", Live);
        await Expect(third.GetByTestId("chat-model")).ToHaveAttributeAsync("data-slots", "free", Live);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_picker_works_right_to_left_in_arabic_and_as_a_sheet_on_a_phone()
    {
        await ResetAsync();
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), await Fixture.SettingsAsync(), "admin", null, CancellationToken.None);
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/culture/set?culture=ar&returnUrl=%2Fchat");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await ChooseModelAsync("");
        var trigger = Page.GetByTestId("chat-model");
        await Expect(Page.GetByTestId("chat-model-trigger-dot")).ToHaveAttributeAsync("data-dot", "loaded", Live);
        await trigger.ClickAsync();
        var list = Page.GetByTestId("chat-model-list");
        await Expect(Page.GetByTestId("chat-model-popover")).ToContainTextAsync("اختر نموذجًا");
        await Expect(Row(Page, FakeResidentChatBackend.Alpha).GetByTestId("chat-model-detail")).ToContainTextAsync("محمَّل على ⁦Test GPU 8 GB⁩");
        await Expect(Row(Page, FakeResidentChatBackend.Alpha).GetByTestId("chat-model-default-badge")).ToHaveTextAsync("افتراضي");
        // Right to left: the popup is aligned with the button's end (its left edge in Arabic), inside the viewport.
        var box = await Page.GetByTestId("chat-model-popover").BoundingBoxAsync();
        var button = await trigger.BoundingBoxAsync();
        Assert.NotNull(box);
        Assert.NotNull(button);
        Assert.True(box.X >= 0 && box.X + box.Width <= 1280 + 1, $"the popup leaves the viewport: {box.X} + {box.Width}");
        Assert.True(Math.Abs(box.X - button.X) < 2, $"the popup is not aligned with the button's left edge in RTL: {box.X} vs {button.X}");
        await ShootAsync(Page, "arabic");
        // Closing is a round trip: until the list is gone, the click on the button below would close it instead of opening it.
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.GetByTestId("chat-model-popover")).ToHaveCountAsync(0);

        // Phone: a full-width sheet at the bottom with a close button; no sideways scrolling.
        await Page.SetViewportSizeAsync(390, 844);
        await trigger.ClickAsync();
        var sheet = await Page.GetByTestId("chat-model-popover").BoundingBoxAsync();
        Assert.NotNull(sheet);
        Assert.True(sheet.X <= 1 && sheet.Width >= 388, $"the sheet is not full width: {sheet.X} + {sheet.Width}");
        Assert.True(Math.Abs(sheet.Y + sheet.Height - 844) < 2, $"the sheet is not at the bottom: {sheet.Y} + {sheet.Height}");
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the page scrolls sideways at 390 px");
        await Expect(list).ToBeFocusedAsync();
        await ShootAsync(Page, "arabic-phone");
        await Page.GetByTestId("chat-model-close").ClickAsync();
        await Expect(Page.GetByTestId("chat-model-popover")).ToHaveCountAsync(0);
        await Expect(trigger).ToBeFocusedAsync();

        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fchat");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }
}
