// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

public sealed class GitHubLinkTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public async Task Keyboard_opens_GitHub_in_a_new_tab_and_preserves_the_dashboard(string language, string direction)
    {
        await this.Page.GotoAsync($"/culture/set?culture={language}&returnUrl=%2Frelease-notes");
        await this.WaitForInteractiveAsync();
        await Expect(this.Page.Locator("html")).ToHaveAttributeAsync("lang", language);
        const string address = "https://github.com/context-index/ContextIndex";
        var versionLink = this.Page.Locator("[data-testid=rn-installed] a[data-ui-id='release-notes.installed.github']");
        await Expect(versionLink).ToHaveAttributeAsync("href", address);
        var dashboardUrl = this.Page.Url;
        await this.Page.GetByTestId("user-menu").ClickAsync();
        var report = this.Page.Locator("[data-ui-id='user-menu.performance-report']");
        var github = this.Page.Locator("[data-ui-id='user-menu.github']");
        await Expect(this.Page.GetByRole(AriaRole.Menuitem).First).ToBeFocusedAsync();
        await report.FocusAsync();
        await report.PressAsync("ArrowDown");
        await Expect(github).ToBeFocusedAsync();
        await Expect(github).ToHaveCSSAsync("direction", direction);

        await this.Page.Context.RouteAsync(address, route => route.FulfillAsync(new() { ContentType = "text/html", Body = "<title>GitHub</title>" }));
        var popup = await this.Page.RunAndWaitForPopupAsync(() => github.PressAsync("Enter"));
        await Expect(popup).ToHaveURLAsync(address);
        Assert.True(await popup.EvaluateAsync<bool>("window.opener === null"));
        await popup.CloseAsync();
        await Expect(this.Page).ToHaveURLAsync(dashboardUrl);
    }
}
