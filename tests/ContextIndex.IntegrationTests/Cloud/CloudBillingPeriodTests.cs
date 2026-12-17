// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Tests.Shared;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// Billing periods of 3 and 6 months (owner decision 2026-11-29: Stripe <c>interval_count</c>) against the fake cloud: the catalog's
/// <c>intervalCount</c> (missing = 1, an older cloud), the purchase of a chosen period (the shortest by default, a period the edition is not sold
/// for is refused), the audit and the period sent to the cloud, and the billing period and renewal date the licence list reports for the
/// subscriptions list.
/// </summary>
public sealed class CloudBillingPeriodTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Setup> ForSaleAsync(bool billingPeriods = true)
    {
        var setup = await CreateAsync();
        setup.Cloud.SalesOpen = true;
        setup.Cloud.BillingPeriods = billingPeriods;
        setup.Cloud.Plugins[0] = setup.Cloud.Plugins[0] with { ForSale = true };
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        return setup;
    }

    [Fact]
    public void Billing_period_helpers_count_missing_as_one_and_order_by_length()
    {
        Assert.Equal(1, CloudBillingPeriod.Count(null));
        Assert.Equal(1, CloudBillingPeriod.Count(0));
        Assert.Equal(1, CloudBillingPeriod.Count(-2));
        Assert.Equal(3, CloudBillingPeriod.Count(3));
        Assert.Equal("month", CloudBillingPeriod.Interval(" Month "));
        Assert.Null(CloudBillingPeriod.Interval(" "));
        Assert.True(CloudBillingPeriod.ApproxDays("month", 1) < CloudBillingPeriod.ApproxDays("month", 3));
        Assert.True(CloudBillingPeriod.ApproxDays("month", 6) < CloudBillingPeriod.ApproxDays("year", 1));
        Assert.Equal(["monthly", "quarterly", "halfyearly", "yearly", "other"],
            new[] { ("month", 1), ("month", 3), ("month", 6), ("year", 1), ("week", 2) }.Select(p => CloudBillingPeriod.Bucket(p.Item1, p.Item2)));
        Assert.Equal(["month", "3 months", "one-time"], new[] { CloudBillingPeriod.Describe("month", null), CloudBillingPeriod.Describe("month", 3), CloudBillingPeriod.Describe(null, 3) });
        Assert.True(CloudBillingPeriod.Same("Month", null, "month", 1));
        Assert.False(CloudBillingPeriod.Same("month", 3, "month", 6));
    }

    [Fact]
    public async Task Opening_the_store_on_a_new_installation_loads_the_catalog_once()
    {
        await using var setup = await CreateAsync();
        Assert.Empty((await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins);

        var opened = await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.NotEmpty(opened.Plugins);

        // A second visit shortly afterwards shows the stored catalog without asking the cloud again.
        setup.Cloud.Offline = true;
        var again = await setup.RunAsync(s => s.OpenStoreAsync(TestEnvironment.Admin, Ct));
        Assert.Null(again.Error);
        Assert.Equal(opened.FetchedAt, again.FetchedAt);
    }

    [Fact]
    public async Task The_store_reads_intervalCount_and_an_older_cloud_without_it_means_one()
    {
        await using var older = await ForSaleAsync(billingPeriods: false);
        var old = (await older.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins.Single(p => p.Id == PluginId);
        Assert.All(old.Prices, p => Assert.Equal(("month", 1), (p.Interval, p.IntervalCount)));

        await using var setup = await ForSaleAsync();
        var item = (await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins.Single(p => p.Id == PluginId);
        Assert.Equal([("Professional", 1), ("Business", 1), ("Professional", 3), ("Business", 3), ("Business", 6)], item.Prices.Select(p => (p.Edition, p.IntervalCount)));
        var half = item.Prices.Single(p => p.PlanId == "price_biz6_" + PluginId);
        Assert.Equal(("month", 6, 9000L), (half.Interval, half.IntervalCount, half.Amounts["chf"]));
    }

    [Fact]
    public async Task A_purchase_takes_the_chosen_period_the_shortest_by_default_and_refuses_a_period_not_for_sale()
    {
        await using var setup = await ForSaleAsync();
        await LinkAsync(setup);
        var business = new CloudPurchaseRequest("Business", 2, null, null, Admin, true);

        // No period: the shortest one (monthly), as before.
        await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, business, Ct));
        Assert.Equal("price_biz_" + PluginId, LastPlan(setup));

        // Every 6 months (interval and count), every 3 months (the count alone: the interval of the edition's shortest price).
        var half = await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, business with { Interval = "month", IntervalCount = 6 }, Ct));
        Assert.NotNull(half.Pending);
        Assert.Equal("price_biz6_" + PluginId, LastPlan(setup));
        Assert.Contains(await setup.AuditAsync("cloud.purchase.started"), a => a.Details!.Contains($"plan price_biz6_{PluginId} (billed every 6 months)", StringComparison.Ordinal));
        await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, business with { IntervalCount = 3 }, Ct));
        Assert.Equal("price_biz3_" + PluginId, LastPlan(setup));
        await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, new CloudPurchaseRequest("Professional", 1, null, null, Admin, true, "MONTH", 3), Ct));
        Assert.Equal("price_pro3_" + PluginId, LastPlan(setup));

        // Professional is not sold every 6 months: refused before anything is sent.
        var calls = setup.Cloud.Calls.Count(c => c.Path == "/api/v1/purchases");
        var refused = await Assert.ThrowsAsync<ValidationException>(() =>
            setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, new CloudPurchaseRequest("Professional", 1, null, null, Admin, true, "month", 6), Ct)));
        Assert.Contains("not sold for this billing period", refused.Errors["interval"][0], StringComparison.Ordinal);
        Assert.Equal(calls, setup.Cloud.Calls.Count(c => c.Path == "/api/v1/purchases"));
    }

    [Fact]
    public async Task The_subscriptions_list_shows_the_billing_period_and_the_renewal_date_the_cloud_reports()
    {
        await using var setup = await ForSaleAsync();
        await LinkAsync(setup);
        await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, new CloudPurchaseRequest("Business", 2, null, null, Admin, true, "month", 6), Ct));
        setup.Cloud.CompletePurchase(days: 182);
        setup.Time.Now += TimeSpan.FromSeconds(2);
        Assert.True((await setup.RunAsync(s => s.PollPurchaseAsync(TestEnvironment.Admin, Ct))).Completed);

        var sub = (await setup.RunAsync(s => s.GetSubscriptionsAsync(TestEnvironment.Admin, Ct))).Subscriptions.Single(s => s.PluginId == PluginId);
        Assert.Equal(("month", 6, (bool?)true), (sub.Interval, sub.IntervalCount, sub.Renews));
        Assert.Equal(sub.ExpiresAt, sub.RenewsAt);

        // Cancelled at the period end: no renewal date any more after the next licence sync.
        var id = setup.Cloud.Billing.Keys.Single();
        setup.Cloud.Billing[id] = ("month", 6, false);
        await setup.RunAsync(s => s.SyncLicensesAsync(TestEnvironment.Admin, Ct));
        sub = (await setup.RunAsync(s => s.GetSubscriptionsAsync(TestEnvironment.Admin, Ct))).Subscriptions.Single(s => s.PluginId == PluginId);
        Assert.Equal(("month", 6, (bool?)false, (DateTimeOffset?)null), (sub.Interval, sub.IntervalCount, sub.Renews, sub.RenewsAt));
    }

    [Fact]
    public async Task An_older_cloud_reports_no_billing_period_so_the_subscription_has_none()
    {
        await using var setup = await CreateAsync();
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await LinkAsync(setup);
        setup.Cloud.IssueAccountLicense(PluginId, LicenseEditions.Business, seats: 1, days: 30);
        await setup.RunAsync(s => s.SyncLicensesAsync(TestEnvironment.Admin, Ct));
        var sub = (await setup.RunAsync(s => s.GetSubscriptionsAsync(TestEnvironment.Admin, Ct))).Subscriptions.Single(s => s.PluginId == PluginId);
        Assert.Equal((null, 1, (bool?)null, (DateTimeOffset?)null), (sub.Interval, sub.IntervalCount, sub.Renews, sub.RenewsAt));
    }

    private static string LastPlan(Setup setup) => JsonNode.Parse(setup.Cloud.Calls.Last(c => c.Path == "/api/v1/purchases").Text)!["planId"]!.GetValue<string>();
}
