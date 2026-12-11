// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server without any user, for the usage statistics step of the first-run setup.</summary>
public sealed class UsageSetupServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { SeedAdministrator = false };
}

/// <summary>First-run setup: the usage statistics option is pre-selected, explained, and links the real preview of the next report.</summary>
public sealed class UsageStatisticsSetupTests(UsageSetupServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<UsageSetupServerFixture>(fixture, playwright), IClassFixture<UsageSetupServerFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    [Fact]
    public async Task The_setup_page_preselects_usage_statistics_and_links_the_preview()
    {
        // The usage statistics step of the setup page (after the setup token and the database step).
        await Page.GotoAsync("/account/setup");
        await AcceptSetupTokenAsync(Server.IssueSetupToken());
        await Page.GetByTestId("setup-database-continue").ClickAsync();
        var section = Page.Locator("[data-testid=setup-usage-statistics]");
        await Expect(section).ToBeVisibleAsync();
        await Expect(section.GetByRole(AriaRole.Checkbox, new() { Name = "Share anonymous usage statistics" })).ToBeCheckedAsync();
        // The explanation and the preview link are under "More help".
        await Page.GetByTestId("setup-usage-help-summary").ClickAsync();
        await Expect(section.Locator("[data-testid=usage-statistics-never]")).ToContainTextAsync("no file contents");
        var link = section.GetByRole(AriaRole.Link, new() { Name = "Preview the next report" });
        await Expect(link).ToHaveAttributeAsync("href", "/account/setup/usage-statistics");

        // The preview opens in a new tab and shows the real JSON (installation classes, no buckets yet).
        var popup = await Context.RunAndWaitForPageAsync(() => link.ClickAsync());
        AttachListeners(popup);
        await popup.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await Expect(popup.GetByRole(AriaRole.Heading, new() { Name = "Next report (preview)" })).ToBeVisibleAsync();
        var json = popup.Locator("[data-testid=setup-usage-preview-json] code");
        await Expect(section.GetByRole(AriaRole.Checkbox, new() { Name = "Include feature usage" })).ToBeCheckedAsync();
        await Expect(json).ToContainTextAsync("\"schema\": 2");
        await Expect(json).ToContainTextAsync("\"features\"");
        await Expect(json).ToContainTextAsync("\"installation\"");
        await Expect(json).Not.ToContainTextAsync(Server.DataDirectory);
        await popup.CloseAsync();
        await AssertHealthyAsync();
    }
}

/// <summary>Administration → Usage statistics (linked from Settings): switch, status, "Send now" without a receiver, preview, delete.</summary>
public sealed class UsageStatisticsTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    [Fact]
    public async Task Settings_link_the_page_that_shows_the_preview_and_switches_statistics_off_and_on()
    {
        await GotoAsync("/admin/settings?tab=privacy-retention");
        await Page.Locator("[data-testid=settings-usage-statistics-link]").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/admin/usage-statistics$"));
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Anonymous usage statistics", Level = 1 })).ToBeVisibleAsync();

        // Browser tests turn sending off (ContextIndex:UsageStatistics:Endpoint is empty): "Send now" is disabled with the reason.
        await Expect(Page.Locator("[data-testid=usage-receiver]")).ToContainTextAsync("ContextIndex:UsageStatistics:Endpoint is empty");
        await Expect(Page.Locator("[data-testid=usage-send-now]")).ToBeDisabledAsync();
        await Expect(Page.Locator("[data-testid=usage-send-now-hint]")).ToContainTextAsync("needs a receiver");
        await Expect(Page.Locator("[data-testid=usage-preview] code")).ToContainTextAsync("\"schema\": 2");
        await Expect(Page.Locator("[data-testid=usage-preview] code")).ToContainTextAsync("\"page:/admin/settings\"");
        // The placement setting of the installed chat models, as counts per class (no model names).
        await Expect(Page.Locator("[data-testid=usage-preview] code")).ToContainTextAsync("\"chatModelPlacements\"");
        await Expect(Page.Locator("[data-testid=usage-preview] code")).ToContainTextAsync("\"pinned-gpu\": 0");
        // The hardware of the local embedding models, as counts per class (no profile, model or GPU names).
        await Expect(Page.Locator("[data-testid=usage-preview] code")).ToContainTextAsync("\"embeddingDeviceChoices\"");
        await Expect(Page.Locator("[data-testid=usage-preview] code")).ToContainTextAsync("\"embeddingFallbacks\"");
        await Expect(Page.Locator("[data-testid=usage-feature-usage]")).ToBeCheckedAsync();
        await Expect(Page.Locator("[data-testid=usage-chain]")).ToHaveAttributeAsync("data-verified", "true");

        var toggle = Page.Locator("[data-testid=usage-enabled]");
        await Expect(toggle).ToBeCheckedAsync();
        await toggle.ClickAsync();
        await Expect(Page.Locator("[data-testid=usage-disabled-note]")).ToBeVisibleAsync();
        await Expect(toggle).Not.ToBeCheckedAsync();
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("[data-testid=usage-enabled]")).Not.ToBeCheckedAsync();
        await Page.Locator("[data-testid=usage-enabled]").ClickAsync();
        await Expect(Page.Locator("[data-testid=usage-disabled-note]")).ToHaveCountAsync(0);

        await Page.Locator("[data-testid=usage-delete]").ClickAsync();
        await ConfirmDialogAsync("Delete");
        await Expect(Page.Locator("[data-testid=usage-pending]")).ToHaveTextAsync("0");
        await AssertHealthyAsync();
    }
}
