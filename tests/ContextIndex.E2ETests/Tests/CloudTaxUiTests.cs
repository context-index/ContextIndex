// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Tests.Shared;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A server with the release switch on and a cloud like the deployed one (2026-11-28): sales open, Stripe Managed Payments and prices that
/// exclude tax (<c>managedPayments</c>, <c>pricesExcludeTax</c>, <c>taxExclusive</c>).
/// </summary>
public sealed class CloudTaxServerFixture : CloudServerFixtureBase
{
    protected override void Configure(FakeCloud cloud)
    {
        cloud.SalesOpen = true;
        cloud.ManagedPayments = true;
        cloud.PricesExcludeTax = true;
        cloud.TaxExclusive = true;
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.npu-acceleration", "NPU acceleration", Personal: false, TrialDays: 3, ForSale: true));
    }
}

/// <summary>
/// Tax-exclusive cloud prices in the browser: the store's table, the store's detail view and the purchase total say "+ tax"; next to Buy the
/// note says that Link (Stripe) is the seller and the receipts and tax invoices come from Link; the Business edition does not mention a tax ID.
/// Right to left in Arabic: the prices and the note in Arabic, the interval translated, no sideways scrolling.
/// </summary>
public sealed class CloudTaxUiTests(CloudTaxServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<CloudTaxServerFixture>(fixture, playwright), IClassFixture<CloudTaxServerFixture>
{
    [Fact]
    public async Task Prices_say_plus_tax_and_the_purchase_says_that_receipts_and_tax_invoices_come_from_link()
    {
        await GotoAsync("/admin/plugins/store");
        var cloud = Page.Locator("[data-ui-id='admin.plugins.cloud']");
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.store.refresh']").ClickAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-prices").First).ToContainTextAsync("CHF 9.00 · USD 10.00 per month + tax");

        // The store's detail view: the editions with "+ tax" and the note next to Buy.
        await Page.Locator("[data-testid=plugin-store] [data-testid=plugin-store-card-open]").First.ClickAsync();
        var detail = Page.Locator("dialog[data-testid=plugin-store-detail]");
        await Expect(detail.GetByTestId("plugin-store-detail-prices")).ToContainTextAsync("Business: CHF 19.00 · USD 21.00 per month + tax");
        await Expect(detail.GetByTestId("plugin-store-detail-tax-note")).ToContainTextAsync("your receipts and tax invoices come from Link");
        await Expect(detail.GetByTestId("plugin-store-detail-buy")).ToBeVisibleAsync();
        await detail.GetByTestId("plugin-store-detail-close").ClickAsync();

        // The purchase dialog: the total with "+ tax", the note, and Business without the tax ID.
        var buy = cloud.Locator("[data-ui-id='admin.plugins.cloud.store.buy'][data-ui-key='contextindex.npu-acceleration']");
        await buy.ClickAsync();
        var dialog = Page.GetByTestId("plugin-cloud-buy-dialog");
        await Expect(dialog.GetByTestId("plugin-cloud-buy-total")).ToContainTextAsync("CHF 19.00 · USD 21.00 per month + tax");
        await Expect(dialog.Locator("[data-ui-id='admin.plugins.cloud.purchase.tax-note']")).ToContainTextAsync("Link (Stripe) is the seller");
        await Expect(dialog).ToContainTextAsync("Business: for companies, with several device seats.");
        await Expect(dialog).Not.ToContainTextAsync("tax ID");
        await Page.Locator("[data-ui-id='admin.plugins.cloud.purchase.cancel']").ClickAsync();

        // Right to left: Arabic prices and note, the interval translated, no sideways scrolling.
        await SwitchLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(cloud.GetByTestId("plugin-cloud-prices").First).ToContainTextAsync("لكل شهر + الضريبة");
        await buy.ClickAsync();
        await Expect(dialog.GetByTestId("plugin-cloud-buy-total")).ToContainTextAsync("+ الضريبة");
        await Expect(dialog.Locator("[data-ui-id='admin.plugins.cloud.purchase.tax-note']")).ToContainTextAsync("Link (Stripe)");
        await Expect(dialog.Locator("[data-ui-id='admin.plugins.cloud.purchase.tax-note']")).Not.ToContainTextAsync("receipts");
        var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 1, $"The page scrolls sideways by {overflow} px in Arabic.");
        await Page.Locator("[data-ui-id='admin.plugins.cloud.purchase.cancel']").ClickAsync();
        await SwitchLanguageAsync("en");
    }
}
