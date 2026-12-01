// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Tests.Shared;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A server with the release switch on and a cloud that sells billing periods of 3 and 6 months next to monthly (owner decision 2026-11-29:
/// Stripe <c>interval_count</c>), with tax-exclusive prices.
/// </summary>
public sealed class CloudBillingPeriodServerFixture : CloudServerFixtureBase
{
    protected override void Configure(FakeCloud cloud)
    {
        cloud.SalesOpen = true;
        cloud.ManagedPayments = true;
        cloud.PricesExcludeTax = true;
        cloud.TaxExclusive = true;
        cloud.BillingPeriods = true;
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.npu-acceleration", "NPU acceleration", Personal: false, TrialDays: 3, ForSale: true));
    }
}

/// <summary>
/// Billing periods in the browser: the store's table names "every 3 months" / "every 6 months", the purchase dialog offers the periods of the
/// chosen edition and its total follows the chosen period; right to left in Arabic with the Arabic plural forms and no sideways scrolling.
/// </summary>
public sealed class CloudBillingPeriodUiTests(CloudBillingPeriodServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<CloudBillingPeriodServerFixture>(fixture, playwright), IClassFixture<CloudBillingPeriodServerFixture>
{
    [Fact]
    public async Task The_store_and_the_purchase_dialog_offer_every_billing_period()
    {
        await GotoAsync("/admin/plugins/store");
        var cloud = Page.Locator("[data-ui-id='admin.plugins.cloud']");
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.store.refresh']").ClickAsync();
        var prices = cloud.GetByTestId("plugin-cloud-prices").First;
        await Expect(prices).ToContainTextAsync("CHF 19.00 · USD 21.00 per month + tax");
        await Expect(prices).ToContainTextAsync("CHF 51.00 · USD 56.00 every 3 months + tax");
        await Expect(prices).ToContainTextAsync("CHF 90.00 · USD 99.00 every 6 months + tax");

        var buy = cloud.Locator("[data-ui-id='admin.plugins.cloud.store.buy'][data-ui-key='contextindex.npu-acceleration']");
        await buy.ClickAsync();
        var dialog = Page.GetByTestId("plugin-cloud-buy-dialog");
        var period = dialog.Locator("[data-ui-id='admin.plugins.cloud.purchase.period']");
        await Expect(period).ToContainTextAsync("Monthly");
        await Expect(period).ToContainTextAsync("Every 3 months");
        await Expect(period).ToContainTextAsync("Every 6 months");
        await Expect(dialog.GetByTestId("plugin-cloud-buy-total")).ToContainTextAsync("CHF 19.00 · USD 21.00 per month + tax");
        await period.GetByText("Every 6 months").ClickAsync();
        await Expect(dialog.GetByTestId("plugin-cloud-buy-total")).ToContainTextAsync("CHF 90.00 · USD 99.00 every 6 months + tax");
        await Page.Locator("[data-ui-id='admin.plugins.cloud.purchase.cancel']").ClickAsync();

        // Right to left: the Arabic plural forms, the amounts in their own direction, no sideways scrolling.
        await SwitchLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(prices).ToContainTextAsync("كل 3 أشهر + الضريبة");
        await Expect(prices).ToContainTextAsync("كل 6 أشهر + الضريبة");
        await buy.ClickAsync();
        await Expect(period).ToContainTextAsync("شهريًا");
        await Expect(period).ToContainTextAsync("كل 3 أشهر");
        await period.GetByText("كل 3 أشهر").ClickAsync();
        await Expect(dialog.GetByTestId("plugin-cloud-buy-total")).ToContainTextAsync("كل 3 أشهر + الضريبة");
        var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 1, $"The page scrolls sideways by {overflow} px in Arabic.");
        await Page.Locator("[data-ui-id='admin.plugins.cloud.purchase.cancel']").ClickAsync();
        await SwitchLanguageAsync("en");
    }
}
