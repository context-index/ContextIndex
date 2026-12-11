// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

public sealed class RefusedPluginCardTests(ModifiedBuildFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ModifiedBuildFixture>(fixture, playwright), IClassFixture<ModifiedBuildFixture>
{
    [Theory]
    [InlineData("en", "ltr", "This plugin runs only on official ContextIndex releases.")]
    [InlineData("ar", "rtl", "يعمل هذا المكوّن الإضافي على إصدارات ContextIndex الرسمية فقط.")]
    public async Task Installed_card_explains_the_refusal(string culture, string direction, string reason)
    {
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fplugins");
        var policy = Page.Locator("[data-ui-id='admin.plugins.assemblies.card.builds']").First;
        await Expect(policy).ToContainTextAsync(reason);
        Assert.Equal(direction, await policy.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
    }
}
