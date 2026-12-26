// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Tests.Shared;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server with the release switch on for the ContextIndex Cloud step of the first-run setup.</summary>
public sealed class SetupCloudServerFixture : CloudServerFixtureBase
{
    protected override void Configure(FakeCloud cloud)
    {
    }
}

/// <summary>
/// The ContextIndex Cloud step of the first-run setup in the browser: link, the code to approve, and the page noticing the approval by itself
/// (js/ci.js submits the check form, without a page load).
/// </summary>
public sealed class SetupCloudStepUiTests(SetupCloudServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SetupCloudServerFixture>(fixture, playwright), IClassFixture<SetupCloudServerFixture>
{
    [Fact]
    public async Task The_step_links_the_server_and_notices_the_approval_by_itself()
    {
        await Page.GotoAsync("/account/setup/cloud");
        await Page.GetByTestId("setup-cloud-link").ClickAsync();
        await Expect(Page.GetByTestId("setup-cloud-user-code")).ToHaveTextAsync("BCDF-GHJK");
        await Page.EvaluateAsync("() => { window.ciNotReloaded = true; }");

        Fixture.Cloud.ApproveLink();

        await Expect(Page.GetByTestId("setup-cloud-linked")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        Assert.True(await Page.EvaluateAsync<bool>("() => window.ciNotReloaded === true"), "The page was loaded again.");
        await Page.GetByTestId("setup-cloud-continue").ClickAsync();
    }
}
