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
        Assert.Equal(("Qdrant vector search for ContextIndex", "/admin/plugins/store?plugin=contextindex.qdrant-vector-search#plugin-cloud"), (offer.Name, offer.StoreLink));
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
}
