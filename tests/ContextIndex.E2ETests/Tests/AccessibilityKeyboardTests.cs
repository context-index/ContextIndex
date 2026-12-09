// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The main flows with the keyboard only, in English and Arabic: navigation through the sidebar (the shell stays, the new page's heading
/// takes the focus), the menu of narrow windows (200 % zoom), and saving a settings page. Discarding is in
/// <c>SettingsConsistencyTests</c>, the dialogs in <c>AccessibilityTests</c>, the plugin store in <c>AccessibilityStoreTests</c>.
/// </summary>
public sealed class AccessibilityKeyboardTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_sidebar_navigates_with_the_keyboard_without_reloading_the_shell(string language)
    {
        await GotoAsync($"/culture/set?culture={language}&returnUrl=%2F");
        var link = Page.Locator("#ci-sidebar a[href='/projects']");
        await link.FocusAsync();
        await link.EvaluateAsync("() => window.__ciShell = document.querySelector('#ci-sidebar')");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await Expect(link).ToHaveAttributeAsync("aria-current", "page");
        Assert.True(await Page.EvaluateAsync<bool>("() => window.__ciShell === document.querySelector('#ci-sidebar')"), "The sidebar was rebuilt.");
        // The focus stays in the menu or goes to the new page's heading; it is never lost on the document.
        Assert.False(await Page.EvaluateAsync<bool>("() => !document.activeElement || document.activeElement === document.body"));
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_menu_of_a_narrow_window_opens_navigates_and_closes_with_the_keyboard(string language)
    {
        // 1280 x 1024 at 200 % zoom.
        await Page.SetViewportSizeAsync(640, 512);
        await GotoAsync($"/culture/set?culture={language}&returnUrl=%2F");
        var opener = Page.Locator(".ci-topbar-drawer");
        var sidebar = Page.Locator("#ci-sidebar");
        // Closed, the sidebar is off screen and the keyboard does not reach into it.
        await Expect(sidebar).ToBeHiddenAsync();
        await opener.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(sidebar).ToBeVisibleAsync();
        await Expect(opener).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(Page.Locator("#ci-sidebar :focus")).ToHaveCountAsync(1);
        // The menu is modal while open: Tab does not leave it for the page behind the scrim.
        for (var i = 0; i < 60; i++)
        {
            await Page.Keyboard.PressAsync("Tab");
            Assert.False(await Page.EvaluateAsync<bool>("() => !!document.activeElement.closest('main, .ci-topbar')"), "The focus left the open menu.");
        }
        await Page.Keyboard.PressAsync("Escape");
        await Expect(sidebar).ToBeHiddenAsync();
        await Expect(opener).ToBeFocusedAsync();

        await Page.Keyboard.PressAsync("Enter");
        // A slow runner may still be opening the menu; a link focused before that loses its Enter.
        await Expect(sidebar).ToBeVisibleAsync();
        var link = Page.Locator("#ci-sidebar a[href='/projects']");
        await link.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await Expect(sidebar).ToBeHiddenAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_setting_is_saved_with_the_keyboard()
    {
        await GotoAsync("/admin/settings?tab=general");
        var field = Page.Locator("#settings-default-interval-minutes");
        await Expect(field).ToBeVisibleAsync();
        var original = await field.InputValueAsync();
        var changed = original == "17" ? "18" : "17";
        var bar = Page.Locator("[data-ui-id='admin.settings.save-bar']");
        foreach (var value in new[] { changed, original })
        {
            await field.FocusAsync();
            await Page.Keyboard.PressAsync("ControlOrMeta+a");
            // At a person's pace: the field sends every keystroke to the server.
            await Page.Keyboard.TypeAsync(value, new KeyboardTypeOptions { Delay = 80 });
            await Expect(field).ToHaveValueAsync(value);
            await Page.Keyboard.PressAsync("Tab");
            await Expect(bar).ToBeVisibleAsync();
            var save = bar.Locator("[data-ui-id$='.save']");
            await save.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(bar).ToHaveCountAsync(0);
            await Expect(field).ToHaveValueAsync(value);
        }
        // The focus is not lost when the bar that held it leaves the page.
        Assert.False(await Page.EvaluateAsync<bool>("() => !document.activeElement || document.activeElement === document.body"),
            "After saving, the focus is on the document.");
    }
}
