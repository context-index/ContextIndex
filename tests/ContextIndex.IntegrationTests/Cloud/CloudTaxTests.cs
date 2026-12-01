// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Tests.Shared;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// Stripe Managed Payments and tax-exclusive prices (contract §2, §3 and §11, 2026-11-28) against the fake cloud: the status's
/// <c>managedPayments</c> and <c>pricesExcludeTax</c>, the <c>taxExclusive</c> of the catalog prices and the download-credit packs. An older cloud
/// that sends none of them keeps working: no "+ tax", no Managed Payments; a price without <c>taxExclusive</c> follows the status.
/// </summary>
public sealed class CloudTaxTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, true, false)]
    [InlineData(null, null, false)]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    public async Task Catalog_prices_carry_taxExclusive_and_fall_back_to_the_status(bool? taxExclusive, bool? pricesExcludeTax, bool expected)
    {
        await using var setup = await CreateAsync();
        setup.Cloud.TaxExclusive = taxExclusive;
        setup.Cloud.PricesExcludeTax = pricesExcludeTax;
        setup.Cloud.ManagedPayments = pricesExcludeTax;
        await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, refresh: true, Ct));
        var store = await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        Assert.Null(store.Error);
        var npu = store.Plugins.Single(p => p.Id == PluginId);
        Assert.NotEmpty(npu.Prices);
        Assert.All(npu.Prices, p => Assert.Equal(expected, p.TaxExclusive));
        // The amounts stay as they were.
        Assert.Equal(new Dictionary<string, long> { ["chf"] = 900, ["usd"] = 1000 }, npu.Prices[0].Amounts);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task The_status_carries_managed_payments_and_prices_without_tax(bool managed, bool excludeTax)
    {
        await using var setup = await CreateAsync();
        setup.Cloud.ManagedPayments = managed;
        setup.Cloud.PricesExcludeTax = excludeTax;
        var overview = await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, refresh: true, Ct));
        Assert.Equal(managed, overview.Status?.ManagedPayments);
        Assert.Equal(excludeTax, overview.Status?.PricesExcludeTax);
    }

    [Fact]
    public async Task An_older_cloud_without_the_fields_keeps_working_without_tax_or_managed_payments()
    {
        await using var setup = await CreateAsync();
        var overview = await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, refresh: true, Ct));
        Assert.NotNull(overview.Status);
        Assert.False(overview.Status!.ManagedPayments);
        Assert.False(overview.Status.PricesExcludeTax);
        var store = await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        Assert.All(store.Plugins.SelectMany(p => p.Prices), p => Assert.False(p.TaxExclusive));
    }

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, true, false)]
    [InlineData(null, null, false)]
    [InlineData(null, true, true)]
    public async Task Download_credit_packs_carry_taxExclusive(bool? taxExclusive, bool? pricesExcludeTax, bool expected)
    {
        await using var setup = await CreateAsync();
        setup.Cloud.TaxExclusive = taxExclusive;
        setup.Cloud.PricesExcludeTax = pricesExcludeTax;
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await LinkAsync(setup);
        await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, refresh: true, Ct));
        var quota = await setup.RunAsync(s => s.GetQuotaAsync(TestEnvironment.Admin, Ct));
        var pack = Assert.Single(quota.TopUps);
        Assert.Equal(expected, pack.TaxExclusive);
        Assert.Equal(550, pack.Amounts["usd"]);
    }
}
