// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The plugin store (Administration → Plugin store): one listing per plugin id over the signed catalog and the ContextIndex Cloud store; the
/// grid with search, categories, price, compatibility and favourite filters and paging nine at a time; the cards with their badges and the
/// favourite star; the detail drawer with the gallery (theme-matched), requirements, permissions and the actions of both sources; right to
/// left in Arabic.
/// </summary>
public sealed class PluginStoreUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FeatureUsageCounters usage = new();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public PluginStoreUiTests()
    {
        UseCulture("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(usage);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    [Theory]
    [InlineData("en", "More with Demo", "Catalog overview")]
    [InlineData("ar", "مزايا إضافية مع Demo", "نظرة عامة")]
    public async Task Catalog_teaser_opens_localized_gallery_and_dismisses(string language, string title, string info)
    {
        UseCulture(language);
        context.Services.AddSingleton(new ContextIndexOptions { Commerce = new() { Enabled = true } });
        context.Services.AddSingleton<IPluginOffers>(new TeaserTestOffers());
        var cut = context.Render<ContextIndex.Web.Components.Shared.PluginTeaser>(p => p.Add(c => c.SectionId, "monitoring.tokens"));
        Assert.Contains(title, cut.Markup, StringComparison.Ordinal);
        await cut.Find("[data-ui-id='plugins.teaser.open']").ClickAsync(new());
        Assert.Contains(info, cut.Markup, StringComparison.Ordinal);
        Assert.Equal("https://store.example.org/store/demo", cut.Find("[data-ui-id='plugins.teaser.dialog.store']").GetAttribute("href"));
        await cut.Find("[data-ui-id='plugins.teaser.dialog.close']").ClickAsync(new());
        await cut.Find("[data-ui-id='plugins.teaser.dismiss']").ClickAsync(new());
        Assert.Empty(cut.FindAll("[data-ui-id='plugins.teaser']"));
    }

    private static readonly string Hash = new('a', 64);

    private static PluginCatalogItem Catalog(string id, string name, string version = "1.0.0", IReadOnlyList<string>? capabilities = null, PluginPricing? pricing = null,
        bool compatible = true, string? installed = null, string? category = null, string? description = null, PluginPermissionDeclarations? permissions = null,
        IReadOnlyList<PluginCatalogImage>? screenshots = null, bool firstParty = false)
    {
        var entry = new PluginCatalogEntry(id, name, version, description ?? $"{name} does useful things.", "Acme Ltd", "https://plugins.example.org/" + id,
            "https://plugins.example.org/" + id + ".cipkg", Hash, capabilities ?? [], "1.6", "2.0.0", false)
        {
            Pricing = pricing,
            Category = PluginStoreCategories.Resolve(category, capabilities),
            Requirements = compatible ? new PluginRequirements(["windows", "linux"], ["x64"], null, null, null) : new PluginRequirements(["macos"], null, null, null, null),
            Permissions = permissions,
            Screenshots = screenshots ?? [],
            License = "MIT",
        };
        var platform = compatible ? new PluginPlatformVerdict(true, [], true) : new PluginPlatformVerdict(false, ["Runs on macOS only; this is Windows."], true);
        return new PluginCatalogItem(entry, platform, compatible, compatible ? null : "Runs on macOS only; this is Windows.", installed, null) { FirstParty = firstParty };
    }

    private static CloudStoreItem Cloud(string id, string name, bool forSale = true, int? trialDays = 14, bool personal = false) =>
        new(id, name, "2.0.0", $"{name} from the cloud.", "ContextIndex", null, "https://store.example.org/" + id, "feature", "all", "device", false, personal, personal ? 365 : null,
            trialDays is not null, trialDays, forSale,
            [new CloudStorePrice("Business", "Business", "month", "device", 1, 10, new Dictionary<string, long> { ["chf"] = 900, ["usd"] = 1000 }, null, null)],
            1000, null, null, null, null, false, null) { Downloadable = false, Purchasable = forSale };

    private IReadOnlyList<PluginStoreListing> Many(int count) =>
        PluginStoreListings.Merge(Enumerable.Range(1, count).Select(i => Catalog($"acme.plugin-{i:00}", $"Plugin {i:00}",
            capabilities: i % 2 == 0 ? ["vector-search"] : ["content-analyzer"], pricing: new PluginPricing(i % 3 == 0 ? "paid" : "free", false), compatible: i % 4 != 0)), null);

    private IRenderedComponent<PluginStoreGrid> Grid(IReadOnlyList<PluginStoreListing> listings, IReadOnlySet<string>? favorites = null,
        Action<PluginStoreListing>? toggled = null, Action<PluginStoreListing>? opened = null, bool salesOpen = true) =>
        context.Render<PluginStoreGrid>(p =>
        {
            p.Add(c => c.Listings, listings).Add(c => c.Favorites, favorites ?? new HashSet<string>()).Add(c => c.SalesOpen, salesOpen);
            p.Add(c => c.OnToggleFavorite, (PluginStoreListing l) => toggled?.Invoke(l));
            p.Add(c => c.OnOpen, (PluginStoreListing l) => opened?.Invoke(l));
        });

    private static IReadOnlyList<string> Cards(IRenderedComponent<PluginStoreGrid> cut) =>
        Dom.All(cut, "[data-testid=plugin-store-card]").Select(c => c.GetAttribute("data-plugin")!).ToList();

    [Fact]
    public void Recently_updated_uses_publication_dates_and_places_undated_entries_last()
    {
        var early = Cloud("advanced-calculator", "Calculator") with { PublishedAt = DateTimeOffset.UnixEpoch };
        var recent = Cloud("my-blog", "Journal") with { PublishedAt = DateTimeOffset.UnixEpoch.AddDays(2) };
        var cut = Grid(PluginStoreListings.Merge([Catalog("archive", "Archive")], [early, recent]));
        cut.Find("[data-ui-id='admin.plugins.store.sort']").Change("recent");
        Assert.Equal(["my-blog", "advanced-calculator", "archive"], Cards(cut));
        cut.Find("[data-ui-id='admin.plugins.store.sort']").Change("name");
        Assert.Equal(["archive", "advanced-calculator", "my-blog"], Cards(cut));
    }

    [Theory]
    [InlineData("advanced-calculator", "/admin/plugins/advanced-calculator")]
    [InlineData("Store", "/admin/plugins/details/Store")]
    [InlineData("settings", "/admin/plugins/details/settings")]
    [InlineData("features", "/admin/plugins/details/features")]
    public void Plugin_links_preserve_ids_that_match_a_tab(string id, string expected) =>
        Assert.Equal(expected, PluginStoreLinks.Installed(id));

    [Fact]
    public void Installed_and_update_chips_use_the_installed_version()
    {
        var cut = Grid(PluginStoreListings.Merge([
            Catalog("my-blog", "Blog", installed: "1.0.0"),
            Catalog("advanced-calculator", "Calculator", version: "2.0.0", installed: "1.0.0"),
            Catalog("journal", "Journal")], null));
        cut.Find("[data-ui-id='admin.plugins.store.filter.installed']").Click();
        Assert.Equal(["my-blog", "advanced-calculator"], Cards(cut));
        cut.Find("[data-ui-id='admin.plugins.store.filter.updates']").Click();
        Assert.Equal(["advanced-calculator"], Cards(cut));
        Assert.Equal("update-available", cut.Find("[data-ui-id='admin.plugins.store.card.status']").GetAttribute("data-lifecycle"));
    }

    // ------------------------------------------------------------------------------------------------ listings

    [Fact]
    public void Both_sources_are_merged_into_one_listing_per_plugin_id()
    {
        var listings = PluginStoreListings.Merge(
            [Catalog("contextindex.npu-acceleration", "NPU acceleration", "2.0.0", ["npu-acceleration"], firstParty: true), Catalog("acme.lines", "Lines pack")],
            [Cloud("contextindex.npu-acceleration", "NPU acceleration"), Cloud("contextindex.parallel-indexing", "Parallel indexing")]);
        Assert.Equal(["acme.lines", "contextindex.npu-acceleration", "contextindex.parallel-indexing"], listings.Select(l => l.Id).Order(StringComparer.Ordinal));
        var npu = listings.Single(l => l.Id == "contextindex.npu-acceleration");
        Assert.NotNull(npu.Catalog);
        Assert.NotNull(npu.Cloud);
        Assert.True(npu.FirstParty);
        Assert.Equal(PluginStoreCategories.Acceleration, npu.Category);
        Assert.Equal(PluginStorePrices.Paid, npu.Price);
        Assert.Equal(14, npu.TrialDays);
        Assert.False(listings.Single(l => l.Id == "acme.lines").FirstParty);
    }

    [Fact]
    public void A_first_party_catalog_with_several_versions_shows_the_installable_one_and_an_update()
    {
        var older = Catalog("contextindex.gpu-top-bar", "GPU usage", "1.9.0", installed: "1.8.0") with { Installable = false };
        var current = Catalog("contextindex.gpu-top-bar", "GPU usage", "2.0.0", installed: "1.8.0");
        var listing = Assert.Single(PluginStoreListings.Merge([older, current], null));
        Assert.Equal("2.0.0", listing.Version);
        Assert.True(listing.Installed);
        Assert.True(listing.UpdateAvailable);
    }

    [Theory]
    [InlineData("connectors", "content-analyzer", "connectors")]
    [InlineData(null, "npu-acceleration", "acceleration")]
    [InlineData(null, "vector-search", "search")]
    [InlineData(null, "branding", "appearance")]
    [InlineData(null, "indexing-analytics", "analytics")]
    [InlineData(null, "source-connector", "connectors")]
    [InlineData(null, "indexing-engine", "indexing")]
    [InlineData(null, "content-analyzer", "languages")]
    [InlineData(null, "unknown-capability", "other")]
    [InlineData("feature", "content-analyzer", "languages")]
    [InlineData("SEARCH", "content-analyzer", "search")]
    public void The_category_comes_from_the_catalog_or_falls_back_to_the_capabilities(string? declared, string capability, string expected) =>
        Assert.Equal(expected, PluginStoreCategories.Resolve(declared, [capability]));

    [Fact]
    public void The_price_model_distinguishes_free_and_paid_and_free_plugins_with_terms_are_simply_free()
    {
        Assert.Equal(PluginStorePrices.Free, new PluginStoreListing("a", Catalog("a", "A", pricing: new PluginPricing("free", false)), null).Price);
        Assert.Equal(PluginStorePrices.Free, new PluginStoreListing("a", Catalog("a", "A", pricing: new PluginPricing("free", true)), null).Price);
        Assert.Equal(PluginStorePrices.Paid, new PluginStoreListing("a", Catalog("a", "A", pricing: new PluginPricing("paid", false)), null).Price);
        Assert.Equal(PluginStorePrices.Unknown, new PluginStoreListing("a", Catalog("a", "A"), null).Price);
        Assert.Equal(PluginStorePrices.Free, new PluginStoreListing("b", null, Cloud("b", "B", forSale: false, trialDays: null, personal: true)).Price);
    }

    // ------------------------------------------------------------------------------------------------ grid

    [Fact]
    public void The_grid_shows_nine_cards_and_show_more_adds_nine_more()
    {
        var cut = Grid(Many(20));
        Assert.Equal(9, Cards(cut).Count);
        Assert.Contains("9 of 20 plugins shown", Dom.One(cut, "[data-testid=plugin-store-count]").TextContent, StringComparison.Ordinal);
        Dom.One(cut, "[data-testid=plugin-store-more]").Click();
        Assert.Equal(18, Cards(cut).Count);
        Dom.One(cut, "[data-testid=plugin-store-more]").Click();
        Assert.Equal(20, Cards(cut).Count);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-store-more]"));
        Assert.Equal(2, usage.Snapshot().GetValueOrDefault("feature:plugin-store.more"));
    }

    [Fact]
    public void The_search_filters_by_name_id_description_and_capability_and_is_counted_once()
    {
        var cut = Grid(Many(20));
        cut.Find("[data-ui-id='admin.plugins.store.sort']").Change("name");
        Dom.One(cut, "[data-testid=plugin-store-search]").Input("Plugin 1");
        Assert.Equal(["acme.plugin-10", "acme.plugin-11", "acme.plugin-12", "acme.plugin-13", "acme.plugin-14", "acme.plugin-15", "acme.plugin-16", "acme.plugin-17",
                      "acme.plugin-18"], Cards(cut));
        Dom.One(cut, "[data-testid=plugin-store-search]").Input("plugin-07");
        Assert.Equal(["acme.plugin-07"], Cards(cut));
        Dom.One(cut, "[data-testid=plugin-store-search]").Input("vector-search");
        Assert.All(Cards(cut), id => Assert.Equal(0, int.Parse(id[^2..], CultureInfo.InvariantCulture) % 2));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugin-store.search.used"));
        Dom.One(cut, "[data-testid=plugin-store-search]").Input("nothing like this");
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-store-no-match]"));
        Dom.One(cut, "[data-testid=plugin-store-clear]").Click();
        Assert.Equal(9, Cards(cut).Count);
    }

    [Fact]
    public void Category_price_and_compatibility_chips_filter_the_cards()
    {
        var cut = Grid(Many(12));
        var categories = Dom.All(cut, "[data-testid=plugin-store-category]").Select(c => c.GetAttribute("data-category")).ToList();
        Assert.Equal(["", "search", "languages"], categories);
        Dom.All(cut, "[data-testid=plugin-store-category][data-category=search]").Single().Click();
        Assert.All(Cards(cut), id => Assert.Equal(0, int.Parse(id[^2..], CultureInfo.InvariantCulture) % 2));
        Assert.Equal("true", Dom.One(cut, "[data-testid=plugin-store-category][data-category=search]").GetAttribute("aria-pressed"));
        Dom.One(cut, "[data-testid=plugin-store-category][data-category='']").Click();

        Dom.One(cut, "[data-testid=plugin-store-price-filter][data-price=paid]").Click();
        Assert.Equal(["acme.plugin-03", "acme.plugin-06", "acme.plugin-09", "acme.plugin-12"], Cards(cut));
        Dom.One(cut, "[data-testid=plugin-store-price-filter][data-price=free]").Click();
        Assert.DoesNotContain("acme.plugin-03", Cards(cut));
        Assert.Equal("false", Dom.One(cut, "[data-testid=plugin-store-price-filter][data-price=paid]").GetAttribute("aria-pressed"));

        Dom.One(cut, "[data-testid=plugin-store-compatible-filter]").Click();
        Assert.All(Cards(cut), id => Assert.NotEqual(0, int.Parse(id[^2..], CultureInfo.InvariantCulture) % 4));
        Assert.All(Dom.All(cut, "[data-testid=plugin-store-card]"), c => Assert.Equal("true", c.GetAttribute("data-compatible")));

        var counts = usage.Snapshot();
        Assert.Equal(1, counts.GetValueOrDefault("feature:plugin-store.filter.category"));
        Assert.Equal(1, counts.GetValueOrDefault("feature:plugin-store.filter.price.paid"));
        Assert.Equal(1, counts.GetValueOrDefault("feature:plugin-store.filter.price.free"));
        Assert.Equal(1, counts.GetValueOrDefault("feature:plugin-store.filter.compatible"));
    }

    [Fact]
    public void The_paid_chip_shows_only_while_sales_are_open()
    {
        var closed = Grid(Many(12), salesOpen: false);
        Assert.Empty(Dom.All(closed, "[data-ui-id='admin.plugins.store.price.paid']"));
        Assert.Single(Dom.All(closed, "[data-ui-id='admin.plugins.store.price.free']"));
    }

    [Fact]
    public void Paid_price_models_show_only_while_sales_are_open()
    {
        var pro = Catalog("acme.pro", "Pro pack", pricing: new PluginPricing("paid", false));
        var listings = PluginStoreListings.Merge([pro], [Cloud("contextindex.npu-acceleration", "NPU acceleration", personal: true)]);
        static string? Price(IRenderedComponent<PluginStoreGrid> grid, string id) =>
            Dom.All(grid, $"[data-plugin='{id}'] [data-testid=plugin-store-price]").SingleOrDefault()?.TextContent.Trim();

        var open = Grid(listings);
        Assert.Equal("Paid", Price(open, "acme.pro"));
        Assert.Equal("Paid · 14 days trial", Price(open, "contextindex.npu-acceleration"));

        // Sales closed: no paid price model; a paid plugin with a free Personal licence shows only that.
        var closed = Grid(listings, salesOpen: false);
        Assert.Null(Price(closed, "acme.pro"));
        Assert.Equal("Free for personal use", Price(closed, "contextindex.npu-acceleration"));

        var detail = Detail(new PluginStoreListing("acme.pro", pro, null));
        Assert.Empty(Dom.All(detail, "[data-testid=plugin-store-detail-price]"));
        Assert.Equal("Not stated", Dom.One(detail, "[data-testid=plugin-store-detail-pricing]").TextContent.Trim());
    }

    [Fact]
    public void The_cards_show_the_badges_and_the_favourite_star()
    {
        PluginStoreListing? toggled = null, opened = null;
        var listings = PluginStoreListings.Merge(
            [Catalog("acme.lines", "Lines pack", "1.2.0", ["content-analyzer"], new PluginPricing("free", true), installed: "1.0.0", firstParty: true),
             Catalog("acme.mac", "Mac only", compatible: false)],
            [Cloud("contextindex.npu-acceleration", "NPU acceleration")]);
        var cut = Grid(listings, new HashSet<string> { "acme.lines" }, l => toggled = l, l => opened = l);
        var lines = Dom.One(cut, "[data-testid=plugin-store-card][data-plugin='acme.lines']");
        Assert.Contains("Lines pack", lines.TextContent, StringComparison.Ordinal);
        Assert.Contains("Acme Ltd", lines.QuerySelector("[data-testid=plugin-store-card-publisher]")!.TextContent, StringComparison.Ordinal);
        Assert.NotNull(lines.QuerySelector("[data-testid=plugin-store-first-party]"));
        Assert.Equal("Free", lines.QuerySelector("[data-testid=plugin-store-price]")!.TextContent.Trim());
        Assert.DoesNotContain("become paid", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Languages", lines.QuerySelector("[data-testid=plugin-store-category-badge]")!.TextContent.Trim());
        Assert.Equal("update-available", lines.QuerySelector("[data-ui-id='admin.plugins.store.card.status']")!.GetAttribute("data-lifecycle"));
        Assert.Equal("true", lines.QuerySelector("[data-testid=plugin-catalog-platform]")!.GetAttribute("data-compatible"));
        Assert.Equal("true", lines.QuerySelector("[data-testid=plugin-store-favorite]")!.GetAttribute("aria-pressed"));
        Assert.Equal("false", Dom.One(cut, "[data-plugin='acme.mac'] [data-testid=plugin-catalog-platform]").GetAttribute("data-compatible"));
        Assert.Equal("Paid · 14 days trial", Dom.One(cut, "[data-plugin='contextindex.npu-acceleration'] [data-testid=plugin-store-price]").TextContent.Trim());
        Assert.Equal("false", Dom.One(cut, "[data-plugin='contextindex.npu-acceleration'] [data-testid=plugin-store-favorite]").GetAttribute("aria-pressed"));
        Assert.Equal("Add NPU acceleration to your favourites",
            Dom.One(cut, "[data-plugin='contextindex.npu-acceleration'] [data-testid=plugin-store-favorite]").GetAttribute("aria-label"));

        Dom.One(cut, "[data-plugin='contextindex.npu-acceleration'] [data-testid=plugin-store-favorite]").Click();
        Assert.Equal("contextindex.npu-acceleration", toggled?.Id);
        Dom.One(cut, "[data-plugin='acme.mac'] [data-testid=plugin-store-card-open]").Click();
        Assert.Equal("acme.mac", opened?.Id);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugin-store.card.opened"));

        Dom.One(cut, "[data-testid=plugin-store-favorites-filter]").Click();
        Assert.Equal(["acme.lines"], Cards(cut));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugin-store.filter.favorites"));
    }

    // ------------------------------------------------------------------------------------------------ detail

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Card_and_detail_show_the_test_badge_only_for_test_items(bool test)
    {
        var listing = new PluginStoreListing("advanced-calculator", null, Cloud("advanced-calculator", "Calculator") with { IsTest = test });
        Assert.Equal(test, Grid([listing]).FindAll("[data-ui-id='admin.plugins.store.card.test']").Any());
        Assert.Equal(test, Detail(listing).FindAll("[data-ui-id='admin.plugins.store.detail.test']").Any());
    }

    private IRenderedComponent<PluginStoreDetail> Detail(PluginStoreListing listing, string theme = "light", IReadOnlyDictionary<int, string>? shots = null,
        Action<PluginCatalogItem>? install = null, Action<PluginCompatibilityInfo>? incompatible = null, Action<PluginStoreCloudRequest>? cloud = null, bool salesOpen = false) =>
        context.Render<PluginStoreDetail>(p =>
        {
            p.Add(c => c.Open, true).Add(c => c.Listing, listing).Add(c => c.Theme, theme).Add(c => c.Screenshots, shots).Add(c => c.CatalogEnabled, true).Add(c => c.SalesOpen, salesOpen);
            p.Add(c => c.OnInstall, (PluginCatalogItem i) => install?.Invoke(i));
            p.Add(c => c.OnIncompatible, (PluginCompatibilityInfo v) => incompatible?.Invoke(v));
            p.Add(c => c.OnCloud, (PluginStoreCloudRequest r) => cloud?.Invoke(r));
        });

    [Fact]
    public void Review_stays_in_the_store_drawer_and_requires_confirmation()
    {
        const string id = "advanced-calculator";
        var package = new PluginInfo("calculator/main.dll", Hash, 100, Hash, PluginStatuses.NotApproved, null, id, null,
            "Calculator", "1.0.0", null, null, null, [], [], false, true, false, true, false);
        var listing = new PluginStoreListing(id, Catalog(id, "Calculator", installed: "1.0.0"), null)
        {
            InstalledPlugin = package with { Lifecycle = PluginLifecycle.Describe(package, []) },
        };
        var drawer = Detail(listing);
        drawer.Find("[data-ui-id='admin.plugins.store.detail.next-action']").Click();
        Assert.NotNull(drawer.Find("dialog [data-ui-id='admin.plugins.store.detail.approve']"));
        Assert.True(drawer.Find("[data-testid=plugin-approve-confirm]").HasAttribute("disabled"));
        drawer.Find("[data-testid=plugin-confirm-id]").Input(id);
        Assert.False(drawer.Find("[data-testid=plugin-approve-confirm]").HasAttribute("disabled"));
    }

    private static PluginCatalogImage Shot(int n, string? theme) => new($"https://plugins.example.org/s{n}.png", new string((char)('a' + n), 64), $"Screen {n}",
        new Dictionary<string, string> { ["ar"] = $"الشاشة {n}" }, 1600, 1000, theme);

    [Fact]
    public void The_detail_view_shows_description_requirements_permissions_and_installs_from_the_catalog()
    {
        PluginCatalogItem? installed = null;
        var permissions = new PluginPermissionDeclarations
        {
            Network = [new PluginNetworkPermission { Host = "api.example.org", Purpose = "Downloads definitions." }],
            Credentials = [new PluginCredentialPermission { Name = "example-token", DisplayName = "Example token", Optional = true }],
        };
        var item = Catalog("acme.lines", "Lines pack", capabilities: ["content-analyzer"], pricing: new PluginPricing("free", true), permissions: permissions,
            description: "First paragraph.\n\nSecond paragraph.");
        var cut = Detail(new PluginStoreListing("acme.lines", item, null), install: i => installed = i);
        Assert.Equal(2, Dom.All(cut, "[data-testid=plugin-store-detail-description] p").Count);
        Assert.Contains("Fits this computer", Dom.One(cut, "[data-testid=plugin-store-detail-requirements]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Operating system: Windows, Linux", Dom.One(cut, "[data-testid=plugin-store-detail-requirement-list]").TextContent, StringComparison.Ordinal);
        var granted = Dom.All(cut, "[data-testid=plugin-store-detail-permission-list] li");
        Assert.Equal(2, granted.Count);
        Assert.Contains("api.example.org", granted[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("MIT", Dom.One(cut, "[data-testid=plugin-store-detail-licence]").TextContent, StringComparison.Ordinal);
        Assert.Equal("Free", Dom.One(cut, "[data-testid=plugin-store-detail-pricing]").TextContent.Trim());
        Assert.DoesNotContain("become paid", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Dom.One(cut, "[data-testid=plugin-catalog-install]").Click();
        Assert.Equal("acme.lines", installed?.Entry.Id);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugin-store.action.install"));
    }

    [Theory]
    [InlineData("0.9.0-dev", "0.9.0-dev", false)]
    [InlineData("0.9.0-dev", "0.8.0", true)]
    [InlineData("0.9.0", "1.0.0", false)]
    public void The_detail_view_offers_an_update_only_for_a_newer_version_and_shows_installed_otherwise(string offered, string installed, bool update)
    {
        // The owner's Dark Mode: "Version 0.9.0-dev / Installed version 0.9.0-dev" offered an Update button.
        var item = Catalog("contextindex.dark-mode", "Appearance: Dark Mode", version: offered, installed: installed, pricing: new PluginPricing("free", true));
        var listing = new PluginStoreListing("contextindex.dark-mode", item, null);
        Assert.Equal(update, listing.UpdateAvailable);
        var cut = Detail(listing);

        if (update)
        {
            Assert.Contains("Update", Dom.One(cut, "[data-testid=plugin-catalog-install]").TextContent, StringComparison.Ordinal);
            Assert.Equal("update-available", Dom.One(cut, "[data-ui-id='admin.plugins.store.detail.lifecycle']").GetAttribute("data-lifecycle"));
        }
        else
        {
            Assert.Empty(Dom.All(cut, "[data-testid=plugin-catalog-install]"));
            Assert.Empty(Dom.All(cut, "[data-testid=plugin-catalog-install-incompatible]"));
            Assert.Contains("Installed", Dom.One(cut, "[data-ui-id='admin.plugins.store.detail.lifecycle']").TextContent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_incompatible_plugin_shows_the_reason_and_its_install_opens_the_incompatible_dialog()
    {
        PluginCompatibilityInfo? shown = null;
        var verdict = PluginCompatibility.FirstParty("2.1.0", "2.1.0", null,
            new PluginReleaseInfo("contextindex.lines", null, [new PluginVersionRecord("2.1.0", null, PluginVersionStatuses.Withdrawn)]), hostVersion: "2.0.0");
        var item = Catalog("contextindex.lines", "Lines", "2.1.0") with { Installable = false, Compatibility = verdict, NotInstallable = verdict.Message };
        var cut = Detail(new PluginStoreListing(item.Entry.Id, item, null), incompatible: v => shown = v);
        Assert.Contains("version 2.1.0 of the plugin was withdrawn", Dom.One(cut, "[data-testid=plugin-store-detail-incompatible]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-catalog-install]"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-compatibility-state]"));
        Dom.One(cut, "[data-testid=plugin-catalog-install-incompatible]").Click();
        Assert.Equal("withdrawn", shown?.Code);
    }

    [Theory]
    [InlineData("2.0.0", "tested")]
    [InlineData("1.9.0", "untested")]
    public void A_compatible_first_party_plugin_shows_whether_it_is_tested_with_this_version(string version, string state)
    {
        var verdict = PluginCompatibility.FirstParty(version, version, null, null, hostVersion: "2.0.0");
        var item = Catalog("contextindex.lines", "Lines", version) with { Compatibility = verdict };
        var cut = Detail(new PluginStoreListing(item.Entry.Id, item, null));
        var badge = Dom.One(cut, "[data-ui-id='admin.plugins.store.detail.tested']");
        Assert.Equal(state, badge.GetAttribute("data-state"));
        Assert.Equal(state == "tested" ? "Compatible and tested with this version" : "Compatible, not tested with this version — update recommended", badge.TextContent.Trim());
        Assert.Equal(state == "untested", Dom.All(cut, "[data-ui-id='admin.plugins.store.detail.untested']").Count == 1);
        if (state == "untested")
            Assert.Contains("was not tested with ContextIndex 2.0.0", Dom.One(cut, "[data-testid=plugin-store-detail-untested]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_cloud_actions_go_to_the_cloud_section()
    {
        var requests = new List<PluginStoreCloudRequest>();
        var cut = Detail(new PluginStoreListing("contextindex.npu-acceleration", null, Cloud("contextindex.npu-acceleration", "NPU acceleration", personal: true)),
            cloud: requests.Add);
        Dom.One(cut, "[data-testid=plugin-store-detail-buy]").Click();
        Dom.One(cut, "[data-testid=plugin-store-detail-trial-start]").Click();
        Dom.One(cut, "[data-testid=plugin-store-detail-free]").Click();
        Assert.Equal([PluginStoreCloudActions.Buy, PluginStoreCloudActions.Trial, PluginStoreCloudActions.FreeLicense], requests.Select(r => r.Action));
        Assert.Contains("A trial of 14 days can be started on this server.", Dom.One(cut, "[data-testid=plugin-store-detail-trial]").TextContent, StringComparison.Ordinal);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugin-store.action.buy"));
    }

    [Fact]
    public void A_free_plugin_with_the_automatic_free_licence_is_simply_free_and_offers_no_personal_licence()
    {
        var cloud = Cloud("contextindex.dark-mode", "Dark Mode", forSale: false, trialDays: null) with { FreeLicenseAvailable = true };
        var listing = new PluginStoreListing(cloud.Id, null, cloud);
        Assert.Equal(PluginStorePrices.Free, listing.Price);
        Assert.False(listing.PersonalFree);
        Assert.Equal("Free", Dom.One(Grid([listing]), "[data-testid=plugin-store-price]").TextContent.Trim());
        var detail = Detail(listing);
        Assert.Empty(detail.FindAll("[data-testid=plugin-store-detail-free]"));
        Assert.DoesNotContain("personal use", detail.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("en", "The free licence of Free lines is renewed until 3/1/2027. Licences issued before run until they expire; then the plugin pauses. ContextIndex keeps working.", "Free until 3/1/2027")]
    [InlineData("ar", "يُجدَّد الترخيص المجاني لـ Free lines حتى", "مجاني حتى")]
    public void An_announced_licensing_change_of_a_free_plugin_is_shown_with_its_utc_date_in_neutral_words(string culture, string callout, string badge)
    {
        UseCulture(culture);
        // The catalog date (licensingChangesAt) is a calendar day in UTC: shown without a time and never shifted to local time.
        var date = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var cloud = Cloud("acme.free-lines", "Free lines", forSale: false, trialDays: null) with
        {
            FreeLicenseAvailable = true, LicensingModel = new CloudStoreLicensing("A", "none", "device", 14, date, null, null),
        };
        var listing = new PluginStoreListing(cloud.Id, null, cloud);

        var detail = Detail(listing);
        var text = Dom.One(detail, "[data-ui-id='admin.plugins.store.detail.licensing-change']").TextContent.Trim();
        Assert.StartsWith(callout, text, StringComparison.Ordinal);
        Assert.DoesNotMatch("(?i)price|buy|purchase|offer|discount", text);
        Assert.Empty(Dom.All(detail, "[data-ui-id='admin.plugins.store.detail.licensing-change'] a"));
        Assert.Contains(badge, context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<ContextIndex.Web.SharedResource>>()
            ["CloudFreeUntilBadge", PluginCloudSection.UtcDay(date)].Value, StringComparison.Ordinal);

        // The cloud section's badge and free-licence callout read the same store entry; only a free plugin with a date has one.
        var store = new CloudStore("test", "1", date, null, null, null, [cloud, Cloud("acme.paid", "Paid")]);
        Assert.Equal(("Free lines", date), PluginCloudSection.LicensingChangeOf(store, "acme.free-lines"));
        Assert.Null(PluginCloudSection.LicensingChangeOf(store, "acme.paid"));
        Assert.Null(PluginCloudSection.LicensingChangeOf(null, "acme.free-lines"));

        // Opening its card is counted; without a date (cancelled, or sales closed) nothing is shown.
        Dom.One(Grid([listing]), "[data-plugin='acme.free-lines'] [data-ui-id='admin.plugins.store.card.open']").Click();
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugin-store.card.opened.licensing-change"));
        var none = listing with { Cloud = cloud with { LicensingModel = cloud.LicensingModel! with { LicensingChangesAt = null } } };
        Assert.Empty(Dom.All(Detail(none), "[data-ui-id='admin.plugins.store.detail.licensing-change']"));
    }

    [Fact]
    public void A_plugin_with_a_free_basic_level_says_so_while_sales_are_open_and_shows_the_level_of_the_installed_licence()
    {
        // Licensing settings per plugin (2026-12-11), scenario G: a free basic level and an advanced level, separated by the licence's features.
        var levels = new CloudStoreLicensing("G", "none", "device", 14, null, ["basic-search"], ["advanced-search"]);
        var cloud = Cloud("acme.levels", "Levels", forSale: false, trialDays: null) with
        {
            FreeLicenseAvailable = true, LicensingModel = levels, LicenseState = "valid", LicenseEdition = "Free", LicenseLevel = CloudLicenseLevels.Basic,
        };
        var listing = new PluginStoreListing(cloud.Id, null, cloud);
        Assert.True(listing.HasFreeLevel);
        Assert.False(listing.PersonalFree);
        // While sales are closed nothing hints at a level that needs a licence (no-sales wording): the basic level is just free.
        var closed = Grid([listing], salesOpen: false);
        Assert.Equal("Free", Dom.One(closed, "[data-testid=plugin-store-price]").TextContent.Trim());
        // the ContextIndex Cloud section's table too (N4): "Free" while sales are closed, the level only while they are open
        Assert.Equal("PluginCatalogFree", PluginCloudSection.FreeLabelKey(cloud, salesOpen: false));
        Assert.Equal("PluginStorePriceFreeBasic", PluginCloudSection.FreeLabelKey(cloud, salesOpen: true));
        Assert.Equal("PluginCatalogFree", PluginCloudSection.FreeLabelKey(Cloud("contextindex.npu-acceleration", "NPU acceleration") with { FreeLicenseAvailable = true }, salesOpen: true));
        var closedDetail = Detail(listing);
        Assert.Empty(closedDetail.FindAll("[data-ui-id='admin.plugins.store.detail.levels']"));
        Assert.DoesNotContain("advanced level", closedDetail.Markup, StringComparison.Ordinal);
        var grid = Grid([listing], salesOpen: true);
        Assert.Equal("Free basic level", Dom.One(grid, "[data-testid=plugin-store-price]").TextContent.Trim());
        Dom.One(grid, "[data-plugin='acme.levels'] [data-ui-id='admin.plugins.store.card.open']").Click();
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugin-store.card.opened.levels"));
        var detail = Detail(listing, salesOpen: true);
        Assert.Contains("the advanced level needs a licence", Dom.One(detail, "[data-ui-id='admin.plugins.store.detail.levels']").TextContent, StringComparison.Ordinal);
        var badge = Dom.One(detail, "[data-ui-id='admin.plugins.store.detail.licence-level']");
        Assert.Equal("basic", badge.GetAttribute("data-level"));
        Assert.Equal("Basic level", badge.TextContent.Trim());
        // the level comes from the licence's features
        Assert.Equal(CloudLicenseLevels.Advanced, CloudLicenseLevels.Of(["basic-search", "advanced-search"], levels));
        Assert.Equal(CloudLicenseLevels.Basic, CloudLicenseLevels.Of(["basic-search"], levels));
        Assert.Null(CloudLicenseLevels.Of(["basic-search"], levels with { AdvancedFeatures = null }));
        // a plugin with one level shows neither
        var single = Detail(new PluginStoreListing("contextindex.npu-acceleration", null, Cloud("contextindex.npu-acceleration", "NPU acceleration")));
        Assert.Empty(single.FindAll("[data-ui-id='admin.plugins.store.detail.levels']"));
        Assert.Empty(single.FindAll("[data-ui-id='admin.plugins.store.detail.licence-level']"));
    }

    [Fact]
    public void The_install_dialog_asks_the_free_licence_declaration_for_every_free_plugin()
    {
        Assert.True(PluginStoreBrowse.AsksDeclaration(Catalog("acme.free", "Free", pricing: new PluginPricing(PluginPricingModels.Free, false)).Entry));
        Assert.True(PluginStoreBrowse.AsksDeclaration(Catalog("acme.later", "Later", pricing: new PluginPricing(PluginPricingModels.Free, true)).Entry));
        Assert.False(PluginStoreBrowse.AsksDeclaration(Catalog("acme.paid", "Paid", pricing: new PluginPricing("paid", false)).Entry));
        Assert.False(PluginStoreBrowse.AsksDeclaration(Catalog("acme.none", "None").Entry));
    }

    private sealed class Terms(CloudTerms? terms) : ICloudTermsReader
    {
        public Task<CloudTerms?> FindTermsAsync(AccessScope scope, CancellationToken cancellationToken) => Task.FromResult(terms);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_free_plugin_terms_link_the_published_licence_terms_and_report_their_version(bool published)
    {
        const string url = "https://account.contextindex.ch/documents/licence-terms/2026-12";
        context.Services.AddSingleton<ICloudTermsReader>(new Terms(published ? new CloudTerms("2026-12", "Licence terms", url, null) : null));
        string? reported = "none reported";
        var cut = context.Render<FreePluginTermsNotice>(p => p.Add(c => c.UiId, "admin.plugins.cloud.store.install.licence-terms")
            .Add(c => c.LicenseTermsVersionChanged, (string? v) => reported = v));
        // The terms are looked up off the render thread: wait for the reported version and for the render after it (the version is reported
        // at the end of the lookup, before that render).
        cut.WaitForAssertion(() =>
        {
            Assert.Equal(published ? "2026-12" : null, reported);
            Assert.Equal(published ? 1 : 0, cut.FindAll("[data-ui-id='admin.plugins.cloud.store.install.licence-terms']").Count);
        });
        Assert.Contains("This plugin is free.", cut.Markup, StringComparison.Ordinal);
        var links = cut.FindAll("[data-ui-id='admin.plugins.cloud.store.install.licence-terms']");
        if (published)
        {
            var link = Assert.Single(links);
            Assert.Equal(url, link.GetAttribute("href"));
            Assert.Equal("Licence terms (version 2026-12)", link.TextContent.Trim());
        }
        else
        {
            Assert.Empty(links);
        }
    }

    [Fact]
    public void The_gallery_shows_the_screenshots_of_the_current_theme_and_moves_between_them()
    {
        var item = Catalog("acme.lines", "Lines pack", screenshots: [Shot(1, "light"), Shot(2, "dark"), Shot(3, null), Shot(4, "light")]);
        var listing = new PluginStoreListing("acme.lines", item, null);
        var shots = new Dictionary<int, string> { [0] = "data:image/png;base64,AAAA", [2] = "data:image/png;base64,CCCC" };
        var cut = Detail(listing, "light", shots);
        var thumbs = Dom.All(cut, "[data-testid=plugin-store-gallery-thumb]");
        Assert.Equal(["0", "2", "3"], thumbs.Select(t => t.GetAttribute("data-ui-key")));
        Assert.Equal("Screen 1", Dom.One(cut, "[data-testid=plugin-store-gallery-image]").GetAttribute("alt"));
        Assert.Equal("true", thumbs[0].GetAttribute("aria-pressed"));
        Dom.One(cut, "[data-testid=plugin-store-gallery-next]").Click();
        Assert.Equal("Screen 3", Dom.One(cut, "[data-testid=plugin-store-gallery-image]").GetAttribute("alt"));
        Dom.All(cut, "[data-testid=plugin-store-gallery-thumb]")[2].Click();
        // Not loaded (yet): a placeholder with the alternative text.
        Assert.Equal("Screen 4", Dom.One(cut, "[data-testid=plugin-store-gallery-placeholder]").GetAttribute("aria-label"));
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-store-gallery-next][disabled]"));
        Assert.Equal(2, usage.Snapshot().GetValueOrDefault("feature:plugin-store.screenshot.opened"));

        var dark = Detail(listing, "dark", shots);
        Assert.Equal(["1", "2"], Dom.All(dark, "[data-testid=plugin-store-gallery-thumb]").Select(t => t.GetAttribute("data-ui-key")));
    }

    [Fact]
    public void Right_to_left_in_arabic_with_mirrored_gallery_arrows_and_arabic_alternative_texts()
    {
        UseCulture("ar");
        var item = Catalog("acme.lines", "Lines pack", screenshots: [Shot(1, null), Shot(2, null)], pricing: new PluginPricing("free", false));
        var listing = new PluginStoreListing("acme.lines", item, null);
        var detail = Detail(listing, shots: new Dictionary<int, string> { [0] = "data:image/png;base64,AAAA" });
        Assert.Equal("الشاشة 1", Dom.One(detail, "[data-testid=plugin-store-gallery-image]").GetAttribute("alt"));
        // The chevrons are directional icons: mirrored on right-to-left pages (css/rtl.css), never twice.
        Assert.NotNull(Dom.One(detail, "[data-testid=plugin-store-gallery-next] svg.ci-icon-flip"));
        Assert.Empty(Dom.All(detail, "[data-testid=plugin-store-gallery-next].ci-flip-rtl"));
        // Versions stay left to right (monospace is ltr in right-to-left pages, css/rtl.css).
        Assert.Contains("ci-mono", Dom.One(detail, "[data-testid=plugin-store-detail-version]").GetAttribute("class"), StringComparison.Ordinal);

        var grid = Grid([listing]);
        var search = Dom.One(grid, "[data-testid=plugin-store-search]");
        Assert.DoesNotContain("Search plugins", grid.Markup, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(search.GetAttribute("placeholder")));
        Assert.Equal("ltr", Dom.One(grid, "[data-testid=plugin-store-card] .ci-store-card-title [dir=ltr]").GetAttribute("dir"));
        Assert.Matches(@"\p{IsArabic}", Dom.One(grid, "[data-testid=plugin-store-price]").TextContent);
    }

    // ------------------------------------------------------------------------------------------------ images, favourites, lock

    [Fact]
    public void Catalog_images_need_https_and_a_sha256_and_come_only_from_the_catalog_or_package_host()
    {
        Assert.Null(PluginCatalogImages.Parse(new PluginCatalogImages.CatalogImage("http://plugins.example.org/a.png", Hash)));
        Assert.Null(PluginCatalogImages.Parse(new PluginCatalogImages.CatalogImage("https://plugins.example.org/a.png", null)));
        var image = PluginCatalogImages.Parse(new PluginCatalogImages.CatalogImage("https://plugins.example.org/a.png", Hash.ToUpperInvariant(), "Alt", Theme: "sepia"))!;
        Assert.Equal(Hash, image.Sha256);
        Assert.Null(image.Theme);
        var hosts = PluginCatalogImages.AllowedHosts("https://catalog.example.org/index.json", "https://plugins.example.org/a.cipkg");
        Assert.True(PluginCatalogImages.Allowed(image, hosts));
        Assert.False(PluginCatalogImages.Allowed(image with { Url = "https://tracker.example.net/a.png" }, hosts));
        var eight = Enumerable.Range(0, 10).Select(i => new PluginCatalogImages.CatalogImage($"https://plugins.example.org/{i}.png", Hash)).ToList();
        Assert.Equal(7, PluginCatalogImages.ParseScreenshots(eight, hasLogo: true).Count);
        Assert.Equal(7, PluginCatalogImages.ParseScreenshots(eight, hasLogo: false).Count);
        Assert.Equal("image/png", PluginCatalogImages.TypeOf([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]));
        Assert.Equal("image/jpeg", PluginCatalogImages.TypeOf([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.Null(PluginCatalogImages.TypeOf("<svg xmlns='http://www.w3.org/2000/svg'/>"u8));
    }

    [Fact]
    public void Favourites_merge_as_a_union_where_the_newer_change_wins()
    {
        var t0 = new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
        var merged = PluginStoreFavoritesService.Merge(
            [new("a", true, t0), new("b", true, t0), new("c", false, t0.AddHours(2))],
            [new("b", false, t0.AddHours(1)), new("c", true, t0.AddHours(1)), new("d", true, t0)]);
        Assert.Equal(["a", "d"], merged.Where(m => m.Favorite).Select(m => m.PluginId));
        Assert.Equal(4, merged.Count);
    }

}
