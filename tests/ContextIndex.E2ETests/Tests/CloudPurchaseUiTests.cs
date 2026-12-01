// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Tests.Shared;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server with the release switch on and a cloud whose sales are open (one plugin for sale).</summary>
public sealed class CloudSalesServerFixture : CloudServerFixtureBase
{
    protected override void Configure(FakeCloud cloud)
    {
        cloud.SalesOpen = true;
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.npu-acceleration", "NPU acceleration", Personal: false, TrialDays: 3, ForSale: true));
    }
}

/// <summary>
/// Buying in the browser: the purchase dialog asks for the link first (accounts mode), offers Business by default with device seats and
/// Professional, the CHF/USD total, the prefilled licence e-mail that must be confirmed; the checkout opens from the page, the page notices the
/// payment and shows the licence key until it is dismissed. The section also renders right to left (Arabic).
/// </summary>
public sealed class CloudPurchaseUiTests(CloudSalesServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<CloudSalesServerFixture>(fixture, playwright), IClassFixture<CloudSalesServerFixture>
{
    [Fact]
    public async Task An_administrator_buys_a_plugin_and_sees_the_licence_key()
    {
        await GotoAsync("/admin/plugins/store");
        var cloud = Page.Locator("[data-ui-id='admin.plugins.cloud']");
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.store.refresh']").ClickAsync();
        var buy = cloud.Locator("[data-ui-id='admin.plugins.cloud.store.buy'][data-ui-key='contextindex.npu-acceleration']");
        await buy.ClickAsync();
        var dialog = Page.GetByTestId("plugin-cloud-buy-dialog");
        await Expect(dialog.GetByTestId("plugin-cloud-buy-needs-link")).ToBeVisibleAsync();
        await Expect(dialog.GetByTestId("plugin-cloud-buy-email")).ToHaveValueAsync("admin@example.org");
        await Expect(dialog.GetByTestId("plugin-cloud-buy-total")).ToContainTextAsync("CHF 19.00 · USD 21.00 per month");

        // Link from the dialog, approve, then buy three Business seats.
        await dialog.Locator("[data-ui-id='admin.plugins.cloud.purchase.link']").ClickAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-user-code")).ToHaveTextAsync("BCDF-GHJK");
        Fixture.Cloud.ApproveLink();
        await Expect(cloud.GetByTestId("plugin-cloud-link-state")).ToContainTextAsync("Linked to", new() { Timeout = 15_000 });
        await buy.ClickAsync();
        await Expect(dialog.GetByTestId("plugin-cloud-buy-needs-link")).ToHaveCountAsync(0);
        await dialog.Locator("input[data-ui-id='admin.plugins.cloud.purchase.seats']").FillAsync("3");
        await dialog.Locator("input[data-ui-id='admin.plugins.cloud.purchase.seats']").BlurAsync();
        await Expect(dialog.GetByTestId("plugin-cloud-buy-total")).ToContainTextAsync("CHF 57.00 · USD 63.00 per month");
        var confirm = Page.Locator("[data-ui-id='admin.plugins.cloud.purchase.confirm']");
        await Expect(confirm).ToBeDisabledAsync();
        await Page.Locator("input[data-ui-id='admin.plugins.cloud.purchase.email-confirm']").CheckAsync();
        await confirm.ClickAsync();

        var pending = cloud.Locator("[data-ui-id='admin.plugins.cloud.purchase-pending']");
        await Expect(pending).ToContainTextAsync("Waiting for the payment of NPU acceleration (Business, 3 device seat(s))");
        await Expect(pending.Locator("[data-ui-id='admin.plugins.cloud.purchase-pending.checkout']")).ToHaveAttributeAsync("href",
            "https://checkout.example.test/c/" + Fixture.Cloud.Purchases[^1].Id);
        var key = Fixture.Cloud.CompletePurchase();
        var completed = cloud.Locator("[data-ui-id='admin.plugins.cloud.purchase-completed']");
        await Expect(completed.GetByTestId("plugin-cloud-licence-key")).ToHaveTextAsync(key, new() { Timeout = 15_000 });
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.store.entry'][data-ui-key='contextindex.npu-acceleration']").Locator("xpath=..")
            .GetByTestId("plugin-cloud-licence")).ToContainTextAsync("Business");

        // Right to left: the section in Arabic keeps the key readable and does not scroll sideways.
        await SwitchLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(cloud.GetByTestId("plugin-cloud-licence-key")).ToHaveTextAsync(key);
        var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 1, $"The page scrolls sideways by {overflow} px in Arabic.");
        await SwitchLanguageAsync("en");
        await completed.Locator("[data-ui-id='admin.plugins.cloud.purchase-completed.dismiss']").ClickAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-licence-key")).ToHaveCountAsync(0);
    }
}
