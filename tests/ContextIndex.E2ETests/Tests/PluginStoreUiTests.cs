// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.E2ETests.Accessibility;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The plugin store in the browser: the "Dark Mode is a plugin" dialog has two real buttons of one height on one line (left to right and
/// right to left, desktop and phone), its primary button closes the dialog and lands on the plugin store with the plugin asked for, and the
/// store page renders with its empty state when no catalog is set up.
/// </summary>
public sealed class PluginStoreUiTests(PluginUiServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PluginUiServerFixture>(fixture, playwright), IClassFixture<PluginUiServerFixture>
{
    [Theory]
    [InlineData("en", 1280)]
    [InlineData("en", 390)]
    [InlineData("ar", 1280)]
    [InlineData("ar", 390)]
    public async Task The_dark_mode_dialog_has_two_buttons_on_one_line_and_lands_on_the_plugin_in_the_store(string culture, int width)
    {
        await Page.SetViewportSizeAsync(width, 900);
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fprojects");
        await Page.GetByTestId("theme-toggle").ClickAsync();
        await Page.GetByTestId("theme-dark-mode").ClickAsync();
        var cancel = Page.GetByTestId("dark-mode-dialog-cancel");
        var open = Page.GetByTestId("dark-mode-dialog-open");
        await Expect(open).ToBeVisibleAsync();
        var a = (await cancel.BoundingBoxAsync())!;
        var b = (await open.BoundingBoxAsync())!;
        Assert.True(Math.Abs(a.Height - b.Height) < 1, $"Cancel is {a.Height} px high, the primary button {b.Height} px.");
        Assert.True(Math.Abs(a.Y - b.Y) < 1, $"The buttons are not on one line ({a.Y} / {b.Y}).");
        // The icon sits inline next to the label (not above it), and the label does not wrap.
        var icon = (await open.Locator("svg").BoundingBoxAsync())!;
        var label = (await open.Locator(".ci-btn-label").BoundingBoxAsync())!;
        Assert.True(Math.Abs(icon.Y + icon.Height / 2 - (label.Y + label.Height / 2)) < 3, "The icon is not on the label's line.");
        Assert.True(culture == "ar" ? icon.X > label.X : icon.X < label.X, "The icon is not before the label in the reading direction.");
        Assert.True(b.Height < 48, $"The primary button wraps ({b.Height} px).");
        Assert.Equal("button", await open.EvaluateAsync<string>("e => e.tagName.toLowerCase()"));

        await cancel.FocusAsync();
        await Page.Keyboard.PressAsync("Tab");
        await Expect(open).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.GetByTestId("dark-mode-dialog-text")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/plugins/store\?plugin=contextindex\.dark-mode$"), new() { Timeout = 30_000 });
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("plugin-catalog-filter")).ToHaveAttributeAsync("data-plugin", "contextindex.dark-mode");
    }

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public async Task Features_search_and_the_legacy_link_work_with_a_keyboard_on_a_phone(string culture, string direction)
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fplugins%3Fpoint%3Dui-contributions");
        var linked = Page.Locator("#plugin-extension-point-ui-contributions");
        await Expect(linked).ToBeFocusedAsync();
        Assert.Contains("/admin/plugins/features?point=", Page.Url, StringComparison.Ordinal);
        Assert.Equal(direction, await linked.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        var violations = AxeAudit.NewBlocking(await AxeAudit.RunAsync(Page), "/admin/plugins/features", culture);
        Assert.True(violations.Count == 0, AxeAudit.Describe("/admin/plugins/features", culture, violations));
        await Page.Keyboard.PressAsync("/");
        var search = Page.Locator("#plugin-feature-search");
        await Expect(search).ToBeFocusedAsync();
        await search.FillAsync("mcp-tools");
        await Expect(Page.Locator("[data-ui-id='admin.plugins.features.point']")).ToHaveCountAsync(1);
        await Expect(Page.Locator("#plugin-extension-point-mcp-tools")).ToBeVisibleAsync();
        Assert.True(await Page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
    }

    [Fact]
    public async Task A_pending_package_can_be_reviewed_and_its_licence_opened_without_leaving_Features()
    {
        await GotoAsync("/admin/plugins/features?point=vector-search");
        var card = Page.Locator("#plugin-extension-point-vector-search");
        await Expect(card).ToBeFocusedAsync();
        await card.Locator("[data-ui-id='admin.plugins.features.approve']").PressAsync("Enter");
        await Expect(Page.GetByTestId("plugin-approve-confirm")).ToBeDisabledAsync();
        await Page.GetByTestId("plugin-confirm-id").FillAsync("sample-proto");
        await Expect(Page.GetByTestId("plugin-approve-confirm")).ToBeEnabledAsync();
        await Page.Keyboard.PressAsync("Escape");
        await card.Locator("[data-ui-id='admin.plugins.features.licence']").PressAsync("Enter");
        await Expect(Page.Locator("[data-ui-id='admin.plugins.features.licence-dialog']")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(card.GetByTestId("extension-pending")).ToBeVisibleAsync();
        Assert.Contains("/admin/plugins/features", Page.Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_store_page_renders_its_empty_state_and_links_to_catalog_source()
    {
        await GotoAsync("/admin/plugins/store");
        await Expect(Page.Locator("[data-ui-id='admin.plugins.store']")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("plugin-store-empty")).ToHaveAttributeAsync("data-reason", "catalog-off");
        await Expect(Page.GetByTestId("plugin-catalog-save")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("plugin-store-open-source")).ToHaveAttributeAsync("href", "admin/plugins/settings#plugin-catalog-source");
        await Page.Locator("[data-ui-id='admin.plugins.tabs.link'][data-ui-key='installed']").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/plugins$"), new() { Timeout = 30_000 });
        await Expect(Page.GetByTestId("plugins-open-store")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}
