// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

public sealed class PluginBuiltInInventoryTests(PluginUiServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PluginUiServerFixture>(fixture, playwright), IClassFixture<PluginUiServerFixture>
{
    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public async Task Installed_anchor_opens_the_inventory_and_keyboard_reaches_component_settings(string culture, string direction)
    {
        await Page.SetViewportSizeAsync(320, 800);
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fplugins%3Ftab%3Dinstalled%23plugin-assemblies");
        await Expect(Page.Locator("[data-ui-id='admin.plugins.tabs.link'][aria-current=page]")).ToHaveAttributeAsync("data-ui-key", "installed");
        await Expect(Page.Locator("[data-ui-id='admin.plugins.assemblies.card.builds'][data-ui-key='sample-proto']")).ToBeVisibleAsync();
        Assert.True(await Page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= window.innerWidth"));
        // The link's #plugin-assemblies is revealed once the plugins are loaded: scrolled to and focused (ci.reveal, a moment after the
        // render). Pressing a key before that let the reveal take the focus between the chip's focus and the key, and the key was lost.
        await Expect(Page.Locator("#plugin-assemblies")).ToBeFocusedAsync();
        var chip = Page.Locator("[data-testid=plugin-filter][data-ui-key=built-in]");
        await chip.PressAsync("Space");
        await Expect(chip).ToHaveAttributeAsync("aria-pressed", "true");
        await Page.GetByTestId("plugin-installed-search").FillAsync("DirectML");
        var row = Page.Locator("[data-ui-id='admin.plugins.installed.built-in']");
        await Expect(row).ToHaveCountAsync(1);
        Assert.Equal(direction, await row.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        Assert.True(await Page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
        await row.Locator("a").PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/models\?tab=hardware$"));
        await Expect(Page.GetByTestId("embedding-hardware")).ToBeVisibleAsync();
    }
}
