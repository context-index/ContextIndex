// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

public sealed class PageTabNavigationTests(PageTabServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PageTabServerFixture>(fixture, playwright), IClassFixture<PageTabServerFixture>
{
    [Theory]
    [InlineData("/reports", "reports", "search", "indexing", "api-mcp", "per-project")]
    [InlineData("/monitoring/system", "monitoring.system", "overview", "processor", "disk", "cpu")]
    [InlineData("/developers", "developers", "local", "remote", "api", "remote-client")]
    public async Task Keyboard_links_and_remembered_tabs_work_in_arabic(string route, string pageId,
        string first, string second, string last, string anchor)
    {
        await Page.SetViewportSizeAsync(320, 800);
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=" + Uri.EscapeDataString(route));
        await WaitForInteractiveAsync();
        var selected = Page.Locator("[role=tab][aria-selected=true]");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", pageId + ".tab." + first);
        await selected.PressAsync("ArrowLeft");
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", pageId + ".tab." + second);
        await selected.PressAsync("Home");
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", pageId + ".tab." + first);
        await selected.PressAsync("End");
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", pageId + ".tab." + last);
        await GotoAsync(route);
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", pageId + ".tab." + last);
        await GotoAsync(route + "#" + anchor);
        await Expect(selected).ToHaveAttributeAsync("data-ui-id", pageId + ".tab." + second);
        await Expect(Page.Locator("#" + anchor)).ToBeInViewportAsync();
    }
}
