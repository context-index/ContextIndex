// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Tests.Shared;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// Licensing settings per plugin (2026-12-11, scenarios A-G) against the fake cloud: the store shows only what the catalog entry's
/// <c>licensingModel</c> offers (no Personal UI when Personal is <c>none</c>, a Personal price only when it is <c>paid</c>), the paid Personal
/// edition is bought with the non-commercial confirmation, the levels of a plugin with a free basic level are read, and an older cloud without
/// the model keeps the previous behaviour.
/// </summary>
public sealed class CloudLicensingModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Setup> CatalogAsync(object? model, bool personalPrice = false)
    {
        var setup = await CreateAsync();
        setup.Cloud.SalesOpen = true;
        setup.Cloud.Plugins[0] = setup.Cloud.Plugins[0] with { ForSale = true };
        if (model is not null) setup.Cloud.LicensingModels[PluginId] = model;
        if (personalPrice) setup.Cloud.PersonalPrices.Add(PluginId);
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        return setup;
    }

    private static async Task<CloudStoreItem> ItemAsync(Setup setup) =>
        (await setup.RunAsync(s => s.GetStoreAsync(TestEnvironment.Admin, Ct))).Plugins.Single(p => p.Id == PluginId);

    [Fact]
    public async Task An_older_cloud_without_the_model_keeps_the_free_personal_licence_and_never_shows_a_personal_price()
    {
        await using var setup = await CatalogAsync(null, personalPrice: true);
        var item = await ItemAsync(setup);
        Assert.Null(item.LicensingModel);
        Assert.True(item.PersonalAvailable);
        Assert.DoesNotContain(item.Prices, p => p.Edition == "Personal");
    }

    [Fact]
    public async Task Personal_none_hides_every_personal_offer()
    {
        await using var setup = await CatalogAsync(new { scenario = "B", personal = "none", seatModel = "device", freeLicenseDays = 30 }, personalPrice: true);
        var item = await ItemAsync(setup);
        Assert.Equal(new CloudStoreLicensing("B", "none", "device", 30, null, null, null), item.LicensingModel);
        Assert.False(item.PersonalAvailable);
        Assert.Equal(["Professional", "Business"], item.Prices.Select(p => p.Edition));
        await LinkAsync(setup);
        var refused = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s =>
            s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, new CloudPurchaseRequest("Personal", 1, null, null, Admin, true, NonCommercial: true), Ct)));
        Assert.Contains("edition", refused.Errors.Keys);
    }

    [Fact]
    public async Task A_paid_personal_edition_is_listed_and_bought_with_the_non_commercial_confirmation_for_one_seat()
    {
        await using var setup = await CatalogAsync(new { scenario = "D", personal = "paid", seatModel = "device", trialDays = new { personal = 7, business = 30 } }, personalPrice: true);
        var item = await ItemAsync(setup);
        Assert.False(item.PersonalAvailable);
        var personal = Assert.Single(item.Prices, p => p.Edition == "Personal");
        Assert.Equal((300L, 7), (personal.Amounts["chf"], personal.TrialDays));
        await LinkAsync(setup);
        var unconfirmed = await Assert.ThrowsAsync<ValidationException>(() => setup.RunAsync(s =>
            s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, new CloudPurchaseRequest("Personal", 3, null, null, Admin, true), Ct)));
        Assert.Contains("nonCommercial", unconfirmed.Errors.Keys);
        Assert.DoesNotContain(setup.Cloud.Calls, c => c.Path == "/api/v1/purchases");
        var started = await setup.RunAsync(s => s.StartPurchaseAsync(TestEnvironment.Admin, PluginId, new CloudPurchaseRequest("Personal", 3, null, null, Admin, true, NonCommercial: true), Ct));
        Assert.NotNull(started.Pending);
        var sent = JsonNode.Parse(setup.Cloud.Calls.Last(c => c.Path == "/api/v1/purchases").Text)!;
        Assert.Equal(("price_personal_" + PluginId, 1), (sent["planId"]!.GetValue<string>(), sent["seats"]!.GetValue<int>()));
        // The confirmation is sent to the cloud, which records it with the order (and refuses a Personal purchase without it).
        Assert.True(sent["nonCommercialUse"]!.GetValue<bool>());
        Assert.Contains(await setup.AuditAsync("cloud.purchase.started"), a => a.Details!.Contains("non-commercial use confirmed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Levels_and_the_licensing_change_date_are_read_and_unknown_values_fall_back_safely()
    {
        var date = DateTimeOffset.Parse("2027-03-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        await using var setup = await CatalogAsync(new
        {
            scenario = "G", personal = "maybe", seatModel = "user", freeLicenseDays = 9999, licensingChangesAt = date,
            levels = new { basic = new[] { "basic-search" }, advanced = new[] { "advanced-search", "reports", "" } },
        });
        var model = (await ItemAsync(setup)).LicensingModel!;
        Assert.Equal(("G", "none", "user", (int?)null, (DateTimeOffset?)date), (model.Scenario, model.Personal, model.SeatModel, model.FreeLicenseDays, model.LicensingChangesAt));
        Assert.True(model.HasLevels);
        Assert.Equal(["advanced-search", "reports"], model.AdvancedFeatures);
        Assert.Equal(CloudLicenseLevels.Basic, CloudLicenseLevels.Of(["basic-search"], model));
        Assert.Equal(CloudLicenseLevels.Advanced, CloudLicenseLevels.Of(["basic-search", "advanced-search", "reports"], model));
    }

    [Fact]
    public async Task A_bought_personal_edition_replaces_a_trial_and_counts_as_a_paid_licence()
    {
        const string plugin = "contextindex.dark-mode";
        await using var setup = await CreateAsync();
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
        await LinkAsync(setup);
        await setup.RunAsync(s => s.StartTrialAsync(TestEnvironment.Admin, plugin, new CloudTrialRequest(), Ct));
        Assert.Equal(LicenseEditions.Trial, (await setup.LicenseAsync(plugin)).Details!.Edition);

        // The licence of a bought Personal edition: edition "Personal Plus", a paid licence (an edition "Personal" is the free licence everywhere).
        var bought = setup.Cloud.IssueAccountLicense(plugin, LicenseEditions.PersonalPlus, seats: 1, days: 30);
        var payload = LicenseVerifier.Peek(bought).Payload!;
        Assert.False(payload.IsFreeOfCharge);
        Assert.True(payload.IsPersonalPlus);
        var sync = await setup.RunAsync(s => s.SyncLicensesAsync(TestEnvironment.Admin, Ct));
        Assert.Equal(1, sync.Installed);
        var licence = await setup.LicenseAsync(plugin);
        Assert.Equal((payload.LicenseId, LicenseEditions.PersonalPlus), (licence.LicenseId, licence.Details!.Edition));
        Assert.Equal(PluginLicenseStates.Valid, licence.HostState);
        // It is a subscription of this installation (refund, renewal), unlike a free licence.
        var subscriptions = await setup.RunAsync(s => s.GetSubscriptionsAsync(TestEnvironment.Admin, Ct));
        Assert.Contains(subscriptions.Subscriptions, x => x.PluginId == plugin && x.Edition == LicenseEditions.PersonalPlus);
    }
}
