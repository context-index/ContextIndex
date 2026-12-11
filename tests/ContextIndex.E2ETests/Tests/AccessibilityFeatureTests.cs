// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.E2ETests.Accessibility;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Tests.Shared;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>The deterministic chat assistant of the chat tests, with the Dark Mode theme offered.</summary>
public sealed class AccessibilityChatFixture : AssistantServerFixture
{
    protected override AppServerOptions Options
    {
        get
        {
            var chat = base.Options;
            return new AppServerOptions { ConfigureServices = services => { chat.ConfigureServices!(services); PageAudit.OfferPluginUi(services); } };
        }
    }
}

/// <summary>Accessibility audit of a conversation with an answer (its activity, evidence and message actions).</summary>
public sealed class AccessibilityChatTests(AccessibilityChatFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<AccessibilityChatFixture>(fixture, playwright), IClassFixture<AccessibilityChatFixture>
{
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task An_answered_conversation_has_no_accessibility_problems(string language)
    {
        await GotoAsync($"/culture/set?culture={language}&returnUrl=%2Fchat");
        await Page.GetByTestId("chat-input").FillAsync("How many tables are in the Shop system project?");
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-input").PressAsync("Enter");
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        var problems = new List<string>();
        await PageAudit.CheckAsync(Page, "/chat/{conversation}", language, problems);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }
}

/// <summary>A plugin store with plugins (a local fake ContextIndex Cloud), with the Dark Mode theme offered.</summary>
public sealed class AccessibilityStoreFixture : CloudServerFixtureBase
{
    protected override AppServerOptions Options
    {
        get
        {
            var cloud = base.Options;
            return new AppServerOptions
            {
                Settings = cloud.Settings,
                ConfigureServices = services => { cloud.ConfigureServices!(services); PageAudit.OfferPluginUi(services); },
            };
        }
    }

    protected override void Configure(FakeCloud cloud)
    {
        cloud.SalesOpen = true;
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.npu-acceleration", "NPU acceleration", Personal: true, TrialDays: 3, ForSale: true));
    }
}

/// <summary>
/// Accessibility audit of the plugin store with plugins in it: the cards and the detail sheet, and the keyboard flow (a card opens with Enter,
/// the focus moves into the sheet, Escape closes it and the focus returns to the card).
/// </summary>
public sealed class AccessibilityStoreTests(AccessibilityStoreFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<AccessibilityStoreFixture>(fixture, playwright), IClassFixture<AccessibilityStoreFixture>
{
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_store_with_plugins_and_its_detail_sheet_work_with_the_keyboard(string language)
    {
        await GotoAsync("/admin/plugins/store");
        await Page.Locator("[data-ui-id='admin.plugins.cloud.store.refresh']").ClickAsync();
        var open = Page.Locator("[data-testid=plugin-store] [data-testid=plugin-store-card-open]").First;
        await Expect(open).ToBeVisibleAsync();
        await GotoAsync($"/culture/set?culture={language}&returnUrl=%2Fadmin%2Fplugins%2Fstore");
        await Expect(open).ToBeVisibleAsync();
        await WaitForLoadedAsync();
        var problems = new List<string>();
        await PageAudit.CheckAsync(Page, "/admin/plugins/store#plugins", language, problems);

        await open.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        var detail = Page.Locator("dialog[data-testid=plugin-store-detail]");
        await Expect(detail).ToBeVisibleAsync();
        Assert.True(await detail.EvaluateAsync<bool>("e => e.contains(document.activeElement)"), "The focus moves into the detail sheet.");
        await WaitForLoadedAsync();
        await PageAudit.CheckAsync(Page, "drawer:plugin-store-detail", language, problems, reflow: false);
        await Page.SetViewportSizeAsync(320, 640);
        Assert.True(await detail.EvaluateAsync<bool>("e => [...e.querySelectorAll('.ci-drawer-body')].every(b => b.scrollWidth - b.clientWidth <= 1)"),
            "The detail sheet scrolls sideways at 400 % zoom.");
        await Page.SetViewportSizeAsync(1440, 1000);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(detail).ToBeHiddenAsync();
        await Expect(open).ToBeFocusedAsync();
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }
}
