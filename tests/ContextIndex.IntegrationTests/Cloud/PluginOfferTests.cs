// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Cloud.CloudServiceTests;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The offers of store plugins (<see cref="CloudPluginOffers"/>) against the fake cloud: an offer only while the plugin is available - commerce
/// on, the cloud's sales open on a production deployment, the verified catalog of this version lists it live and for sale - and never on
/// staging, for a test item, while sales or commerce are off, or before the catalog was fetched.
/// </summary>
public sealed class PluginOfferTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("active", "artifact", true)]
    [InlineData("live", "artifact", true)]
    [InlineData("active", null, false)]
    [InlineData("draft", "artifact", false)]
    [InlineData("test", "artifact", false)]
    [InlineData("retired", "artifact", false)]
    public void Suggestions_require_a_released_package(string state, string? artifact, bool expected)
    {
        var plugin = new CloudCatalogPlugin { Id = "tool.accelerator", Name = "Tool", State = state, Version = CloudClient.HostVersion,
            Package = new CloudCatalogPackage(artifact, CloudClient.HostVersion, 100, null) };
        Assert.Equal(expected, CloudPluginOffers.IsPublishedAcceleratorCandidate(plugin));
    }

    [Theory]
    [InlineData("amd", "gpu", "linux", true)]
    [InlineData("amd", "npu", "linux", false)]
    [InlineData("nvidia", "gpu", "linux", false)]
    [InlineData("amd", "gpu", "windows", false)]
    public void Suggestions_require_matching_hardware_on_this_platform(string vendor, string kind, string os, bool expected)
    {
        var host = new PluginHostPlatform(os, "x64", 0, [new PluginHostDevice(kind, vendor, "adapter")]);
        var requirements = new PluginRequirements(null, null, null, [new PluginHardwareRequirement("gpu", ["amd"], ["linux"])], null);
        Assert.Equal(expected, CloudPluginOffers.MatchesAccelerator("acceleration", requirements, host));
        Assert.Equal(expected, CloudPluginOffers.MatchesAccelerator("indexing", requirements, host, ["execution-providers"]));
        Assert.False(CloudPluginOffers.MatchesAccelerator("acceleration", null, host));
        Assert.False(CloudPluginOffers.MatchesAccelerator("search", requirements, host));
    }

    private const string PluginId = "example.search-backend";

    private static FakeCloud.Plugin Offered(string state = "active") =>
        new(PluginId, "Example search backend", Personal: false, TrialDays: 14, State: state, ForSale: true, Audience: "business");

    private static async Task<PluginOffer?> OfferAsync(Setup setup, AccessScope? scope = null)
    {
        await using var services = setup.Env.Services.CreateAsyncScope();
        return await services.ServiceProvider.GetRequiredService<IPluginOffers>().FindAsync(scope ?? TestEnvironment.Admin, PluginId, Ct);
    }

    /// <summary>The status and the catalog as the server stores them (the background service does the same).</summary>
    private static async Task RefreshAsync(Setup setup)
    {
        await setup.RunAsync(s => s.GetAsync(TestEnvironment.Admin, refresh: true, Ct));
        await setup.RunAsync(s => s.RefreshCatalogAsync(TestEnvironment.Admin, Ct));
    }

    [Fact]
    public async Task A_plugin_is_offered_only_while_it_is_available()
    {
        await using var setup = await CreateAsync();
        setup.Cloud.Plugins.Add(Offered());

        // Before the catalog was fetched: nothing.
        Assert.Null(await OfferAsync(setup));
        // Sales closed (the cloud's switch): nothing.
        await RefreshAsync(setup);
        Assert.Null(await OfferAsync(setup));

        // Sales open on the production cloud: offered, with the plugin's store entry; administrators only.
        setup.Cloud.SalesOpen = true;
        await RefreshAsync(setup);
        var offer = await OfferAsync(setup);
        Assert.NotNull(offer);
        Assert.Equal(("Example search backend", "/admin/plugins/store?plugin=example.search-backend"), (offer.Name, offer.StoreLink));
        Assert.Null(await OfferAsync(setup, AccessScope.LocalReader("reader")));

        // Staging (test deployment): never.
        setup.Cloud.Deployment = "staging";
        await RefreshAsync(setup);
        Assert.Null(await OfferAsync(setup));
        setup.Cloud.Deployment = null;
        await RefreshAsync(setup);
        Assert.NotNull(await OfferAsync(setup));

        // A test item of the catalog: never.
        setup.Cloud.Plugins.RemoveAll(p => p.Id == PluginId);
        setup.Cloud.Plugins.Add(Offered(state: "test"));
        await RefreshAsync(setup);
        Assert.Null(await OfferAsync(setup));
        setup.Cloud.Plugins.RemoveAll(p => p.Id == PluginId);
        setup.Cloud.Plugins.Add(Offered(state: "retired"));
        await RefreshAsync(setup);
        Assert.Null(await OfferAsync(setup));

        // Not listed at all: nothing.
        setup.Cloud.Plugins.RemoveAll(p => p.Id == PluginId);
        await RefreshAsync(setup);
        Assert.Null(await OfferAsync(setup));
    }

    [Fact]
    public async Task With_commerce_off_nothing_is_offered_and_no_request_is_made()
    {
        await using var setup = await CreateAsync(enabled: false);
        setup.Cloud.Plugins.Add(Offered());
        setup.Cloud.SalesOpen = true;
        Assert.Null(await OfferAsync(setup));
        Assert.Empty(setup.Cloud.Calls);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void A_licensed_installation_suppresses_the_teaser(bool licensed, bool installed, bool hidden) =>
        Assert.Equal(hidden, CloudPluginOffers.HasLicensedInstallation(licensed, () => installed));

    [Theory]
    [InlineData(true, "production", "active", true, true)]
    [InlineData(true, "staging", "active", true, false)]
    [InlineData(true, "production", "test", true, false)]
    [InlineData(true, "production", "active", false, false)]
    [InlineData(false, "production", "active", true, false)]
    public async Task Section_teasers_require_verified_production_sales(bool enabled, string deployment, string state, bool forSale, bool expected)
    {
        await using var setup = await CreateAsync(enabled: enabled);
        var plugin = new FakeCloud.Plugin("demo.search", "Demo search", State: state, ForSale: forSale, Teaser: FakeCloud.DemoTeaser("monitoring.tokens"));
        setup.Cloud.Plugins.Add(plugin);
        setup.Cloud.Packages[plugin.Id] = [1, 2, 3];
        setup.Cloud.Deployment = deployment;
        setup.Cloud.SalesOpen = true;
        if (enabled) await RefreshAsync(setup);
        await using var services = setup.Env.Services.CreateAsyncScope();
        var offers = services.ServiceProvider.GetRequiredService<IPluginOffers>();
        var user = TestEnvironment.Admin with { UserId = "teaser-user" };
        var result = await offers.ForSectionAsync(user, "monitoring.tokens", Ct);
        Assert.Equal(expected, result.Any());
        Assert.Empty(await offers.ForSectionAsync(user, "chat.composer", Ct));
        if (expected)
        {
            Assert.Equal("Explore search results.", Assert.Single(result).Translations["en"].Info);
            await offers.DismissAsync(user, plugin.Id, Ct);
            await offers.DismissAsync(user, plugin.Id, Ct);
            Assert.Single(await setup.AuditAsync("plugins.teaser.dismissed"));
            Assert.Empty(await offers.ForSectionAsync(user, "monitoring.tokens", Ct));
            Assert.Single(await offers.ForSectionAsync(user with { UserId = "second-user" }, "monitoring.tokens", Ct));
        }
    }
}
