// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Identity;
using ContextIndex.Tests.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server with the release switch on, talking to a local fake ContextIndex Cloud (no network); subclasses choose the cloud's plugins.</summary>
public abstract class CloudServerFixtureBase : ServerFixture
{
    public FakeCloud Cloud { get; } = new(CloudClient.HostVersion);

    protected override AppServerOptions Options => new()
    {
        Settings = new Dictionary<string, string?>
        {
            ["ContextIndex:Commerce:Enabled"] = "true",
            ["ContextIndex:Commerce:CloudUrl"] = FakeCloud.Origin,
            ["ContextIndex:Commerce:LicenseKeys:0"] = Cloud.Key.PublicKey,
            ["ContextIndex:Plugins:Licensing:ServiceAttempts"] = "1",
        },
        ConfigureServices = services =>
        {
            services.AddHttpClient(CloudClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Cloud);
            services.AddHttpClient(CloudDownloadManager.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Cloud);
            services.AddHttpClient(LicenseServiceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Cloud);
        },
    };

    /// <summary>The cloud's plugins and switches.</summary>
    protected abstract void Configure(FakeCloud cloud);

    protected override async Task SeedAsync(AppServer app)
    {
        Configure(Cloud);
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByNameAsync(AppServer.AdminUser);
        await users.SetEmailAsync(admin!, "admin@example.org");
    }
}

/// <summary>A cloud with a plugin that has a free Personal licence and a retired plugin.</summary>
public sealed class CloudServerFixture : CloudServerFixtureBase
{
    protected override void Configure(FakeCloud cloud)
    {
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.npu-acceleration", "NPU acceleration", Personal: true, TrialDays: 3));
        cloud.Deployment = "staging";
        cloud.Tester = true;
        cloud.Plugins.Add(new FakeCloud.Plugin("advanced-calculator", "Calculator", State: "test"));
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.old-plugin", "Old plugin", State: "retired"));
    }
}

/// <summary>A new installation: no catalog was ever fetched, nobody clicked anything. One plugin in the cloud.</summary>
public sealed class FreshCloudStoreFixture : CloudServerFixtureBase
{
    /// <summary>While set and not completed, the catalog index is not answered (a slow first download).</summary>
    public Task? CatalogHold { get; set; }

    protected override AppServerOptions Options
    {
        get
        {
            var cloud = base.Options;
            return new AppServerOptions
            {
                Settings = cloud.Settings,
                ConfigureServices = services =>
                {
                    cloud.ConfigureServices!(services);
                    services.AddHttpClient(CloudClient.HttpClientName).AddHttpMessageHandler(() => new HoldCatalog(this));
                },
            };
        }
    }

    private sealed class HoldCatalog(FreshCloudStoreFixture fixture) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (fixture.CatalogHold is { } hold && request.RequestUri!.AbsolutePath.EndsWith("/index.json", StringComparison.Ordinal))
                await hold.WaitAsync(cancellationToken);
            return await base.SendAsync(request, cancellationToken);
        }
    }

    protected override void Configure(FakeCloud cloud) =>
        cloud.Plugins.Add(new FakeCloud.Plugin("contextindex.npu-acceleration", "NPU acceleration", Personal: true, TrialDays: 3));
}

/// <summary>
/// Administration → Plugin store on a new installation: the first visit lists the plugins without a click on Check the catalog, and while the
/// catalog is still downloading it shows as loading, not as an empty store.
/// </summary>
public sealed class CloudStoreFreshInstallTests(FreshCloudStoreFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<FreshCloudStoreFixture>(fixture, playwright), IClassFixture<FreshCloudStoreFixture>
{
    [Fact]
    public async Task The_first_visit_lists_the_catalog_without_a_click()
    {
        Assert.DoesNotContain(Fixture.Cloud.Calls, c => c.Path.EndsWith("/index.json", StringComparison.Ordinal));
        var download = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Fixture.CatalogHold = download.Task;
        var listing = Page.Locator("[data-ui-id='admin.plugins.store.listing']");
        try
        {
            // In-app navigation, as from the menu: the page is interactive while the catalog downloads.
            await GotoAsync("/admin/plugins");
            await Page.Locator("[data-ui-id='admin.plugins.tabs.link'][data-ui-key='store']").ClickAsync();
            await Expect(listing).ToBeVisibleAsync();
            // The store's own (local) data is loaded well within this time; only the download is left. A negative check without the wait
            // passes before the store has decided what to show.
            await Page.WaitForTimeoutAsync(3000);
            await Expect(listing.GetByTestId("loading")).ToBeVisibleAsync();
            await Expect(listing.GetByTestId("plugin-store-empty")).ToHaveCountAsync(0);
            await Expect(listing.GetByTestId("plugin-store-card")).ToHaveCountAsync(0);
        }
        finally
        {
            download.SetResult();
        }
        await Expect(listing.Locator("[data-testid='plugin-store-card'][data-plugin='contextindex.npu-acceleration']")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(listing.GetByTestId("plugin-store-empty")).ToHaveCountAsync(0);
        Assert.Contains(Fixture.Cloud.Calls, c => c.Path.EndsWith("/index.json", StringComparison.Ordinal));
        await AssertHealthyAsync();
    }
}

/// <summary>
/// Administration → Plugins → ContextIndex Cloud in the browser: link the server with the device code (the page notices the approval), check the
/// signed catalog of this version, get a free Personal licence with the non-commercial confirmation (the licence is installed and its seat
/// activated; the section says that it renews while online and needs the internet now and then), and the store shows retired plugins.
/// </summary>
public sealed class CloudStoreTests(CloudServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<CloudServerFixture>(fixture, playwright), IClassFixture<CloudServerFixture>
{
    [Fact]
    public async Task An_administrator_links_the_server_and_gets_a_free_personal_licence()
    {
        await GotoAsync("/");
        await Page.GetByTestId("user-menu").ClickAsync();
        var menuLink = Page.Locator("[data-ui-id='user-menu.cloud']");
        await Expect(menuLink).ToContainTextAsync("Not linked");
        await menuLink.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/admin/plugins/store#plugin-cloud$"));
        await Expect(Page.Locator("#plugin-cloud [data-ui-id='admin.plugins.cloud.link']")).ToBeInViewportAsync();
        var cloud = Page.Locator("[data-ui-id='admin.plugins.cloud']");
        await Expect(cloud).ToBeVisibleAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-link-state")).ToContainTextAsync("Not linked");

        var email = cloud.GetByTestId("plugin-cloud-license-email");
        var originalEmail = await email.InputValueAsync();
        await email.FillAsync("draft@example.test");
        var saveBar = cloud.Locator("[data-ui-id='admin.plugins.cloud.save-bar']");
        await Expect(saveBar).ToBeVisibleAsync();
        await saveBar.Locator("[data-ui-id$='.discard']").ClickAsync();
        await Expect(saveBar).ToHaveCountAsync(0);
        await Expect(email).ToHaveValueAsync(originalEmail);

        // Bookmarks from before the store moved still reach the same account controls.
        await GotoAsync("/admin/plugins#plugin-cloud");
        await Expect(Page).ToHaveURLAsync(new Regex(@"/admin/plugins/store#plugin-cloud$"));
        await Expect(cloud.GetByTestId("plugin-cloud-link")).ToBeInViewportAsync();

        var badge = Page.Locator("[data-ui-id='admin.plugins.store.card.test']");
        await Expect(badge).ToHaveCountAsync(0);
        // Not linked: the store entries show no download; one hint above the list says why and offers the same device-flow link.
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.store.refresh']").ClickAsync();
        var linkHint = cloud.Locator("[data-ui-id='admin.plugins.cloud.store.needs-link']");
        await Expect(linkHint).ToContainTextAsync("Downloading plugins from the store needs a ContextIndex Cloud account");
        // Link from the hint: the code is shown (scrolled into view); approving it in the cloud links the server without a reload.
        await linkHint.Locator("[data-ui-id='admin.plugins.cloud.store.needs-link.link']").ClickAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-user-code")).ToHaveTextAsync("BCDF-GHJK");
        await Expect(cloud.GetByTestId("plugin-cloud-pending")).ToBeInViewportAsync();
        await Expect(linkHint).ToHaveAttributeAsync("data-state", "pending");
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.pending.approve']")).ToHaveAttributeAsync("href", FakeCloud.Origin + "/device?code=BCDF-GHJK");
        Fixture.Cloud.ApproveLink();
        await Expect(cloud.GetByTestId("plugin-cloud-link-state")).ToContainTextAsync("Linked to owner@example.org", new() { Timeout = 15_000 });
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.sync']")).ToBeVisibleAsync();
        await Expect(linkHint).ToHaveCountAsync(0);
        // An open switch shows its badge; a closed one shows none (sales are closed here).
        await Expect(cloud.GetByTestId("plugin-cloud-trials-open")).ToHaveTextAsync("Trials open");
        await Expect(cloud.GetByTestId("plugin-cloud-sales-open")).ToHaveCountAsync(0);

        // The signed catalog of this version: editions with CHF and USD, the retired plugin says so.
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.store.refresh']").ClickAsync();
        var npu = cloud.Locator("[data-ui-id='admin.plugins.cloud.store.entry'][data-ui-key='contextindex.npu-acceleration']");
        await Expect(npu).ToBeVisibleAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-prices").First).ToContainTextAsync("CHF 9.00 · USD 10.00 per month");
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.store.entry'][data-ui-key='contextindex.old-plugin']")).ToContainTextAsync("No longer sold");

        await Expect(badge).ToHaveTextAsync("Test");
        // The free Personal licence needs the non-commercial confirmation with the shown terms.
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.store.free-license'][data-ui-key='contextindex.npu-acceleration']").ClickAsync();
        var dialog = Page.GetByTestId("plugin-cloud-free-dialog");
        await Expect(dialog.GetByTestId("plugin-cloud-terms")).ToContainTextAsync("version 2026-11");
        await Expect(dialog.GetByTestId("plugin-cloud-free-internet")).ToContainTextAsync("needs an internet connection now and then");
        var confirm = Page.Locator("[data-ui-id='admin.plugins.cloud.free-license.confirm']");
        await Expect(confirm).ToBeDisabledAsync();
        await Page.Locator("input[data-ui-id='admin.plugins.cloud.free-license.non-commercial']").CheckAsync();
        // The free-licence declaration (who uses ContextIndex) is required before the first free licence; it is only recorded.
        await Expect(confirm).ToBeDisabledAsync();
        await Page.Locator("input[data-ui-id='admin.plugins.cloud.free-license.declaration.who'][data-ui-key='person']").CheckAsync();
        await Page.Locator("input[data-ui-id='admin.plugins.cloud.free-license.declaration.purpose'][data-ui-key='private']").CheckAsync();
        await confirm.ClickAsync();
        var free = cloud.Locator("[data-ui-id='admin.plugins.cloud.free-license'][data-ui-key='contextindex.npu-acceleration']");
        await Expect(free).ToContainTextAsync("renews automatically", new() { Timeout = 15_000 });
        await Expect(free).ToContainTextAsync("stops new work in 30 days; its data stays");
        await Expect(npu.Locator("xpath=..").GetByTestId("plugin-cloud-licence")).ToContainTextAsync("Personal");
        Assert.Contains(Fixture.Cloud.Calls, c => c.Path == "/license/v1/activations");

        await cloud.GetByTestId("plugin-cloud-unlink").ClickAsync();
        await Expect(badge).ToHaveCountAsync(0);
        await Expect(Page.Locator("[data-ui-id='admin.plugins.store.card'][data-ui-key='advanced-calculator']")).ToHaveCountAsync(0);
        // No sideways scrolling at phone width.
        await Page.SetViewportSizeAsync(390, 1200);
        var overflow = await Page.EvaluateAsync<double>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 1, $"The page scrolls sideways by {overflow} px at 390 px.");
    }
}

/// <summary>A production cloud: section teasers only show for the production catalog (the store fixture above is a staging cloud).</summary>
public sealed class CloudTeaserServerFixture : CloudServerFixtureBase
{
    protected override void Configure(FakeCloud cloud)
    {
    }
}

/// <summary>A section teaser of the signed production catalog opens its gallery and stays dismissed after navigation.</summary>
public sealed class CloudTeaserTests(CloudTeaserServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<CloudTeaserServerFixture>(fixture, playwright), IClassFixture<CloudTeaserServerFixture>
{
    [Fact]
    public async Task Catalog_teaser_opens_and_stays_dismissed_after_navigation()
    {
        var cloud = Fixture.Cloud;
        var previous = cloud.SalesOpen;
        var plugin = new FakeCloud.Plugin("demo.section-teaser", "Demo search", ForSale: true, Teaser: FakeCloud.DemoTeaser("monitoring.tokens"));
        cloud.Plugins.Add(plugin);
        cloud.Packages[plugin.Id] = [1, 2, 3];
        cloud.SalesOpen = true;
        try
        {
            await GotoAsync("/admin/plugins/store");
            await Page.GetByTestId("plugin-cloud-store-refresh").ClickAsync();
            await Expect(Page.Locator("[data-ui-id='admin.plugins.cloud.store.entry'][data-ui-key='demo.section-teaser']")).ToBeVisibleAsync();
            await GotoAsync("/monitoring/tokens");
            var hint = Page.Locator("[data-ui-id='plugins.teaser'][data-ui-key='demo.section-teaser']");
            await hint.Locator("[data-ui-id='plugins.teaser.open']").ClickAsync();
            await Expect(Page.Locator("[data-ui-id='plugins.teaser.dialog']")).ToContainTextAsync("Compare matches");
            await Expect(Page.Locator("[data-ui-id='plugins.teaser.dialog.store']")).ToHaveAttributeAsync("href", FakeCloud.Origin + "/store/" + plugin.Id);
            await Page.Locator("[data-ui-id='plugins.teaser.dialog.close']").ClickAsync();
            await hint.Locator("[data-ui-id='plugins.teaser.dismiss']").ClickAsync();
            await Expect(hint).ToHaveCountAsync(0);
            await GotoAsync("/monitoring/system");
            await GotoAsync("/monitoring/tokens");
            await Expect(hint).ToHaveCountAsync(0);
        }
        finally
        {
            cloud.SalesOpen = previous;
            cloud.Plugins.Remove(plugin);
            cloud.Packages.Remove(plugin.Id);
        }
    }
}

/// <summary>A production cloud with a free plugin: its catalog entry offers the Personal licence and the free-plugin licence, like the real cloud.</summary>
public sealed class FreePluginCloudServerFixture : CloudServerFixtureBase
{
    public const string PluginId = "contextindex.dark-mode";

    protected override void Configure(FakeCloud cloud)
    {
        cloud.Plugins.Add(new FakeCloud.Plugin(PluginId, "Dark Mode", Personal: true, TrialDays: null, FreePlugin: true));
        cloud.Packages[PluginId] = [1, 2, 3];
    }
}

/// <summary>
/// A free plugin in the store gets the automatic free-plugin licence only: the card, the detail and the cloud table show it as free and offer no
/// Personal licence; its install dialog links the licence terms the cloud has published now, and shows the text alone when none are published.
/// </summary>
public sealed class FreePluginStoreTests(FreePluginCloudServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<FreePluginCloudServerFixture>(fixture, playwright), IClassFixture<FreePluginCloudServerFixture>
{
    [Fact]
    public async Task A_free_plugin_offers_no_personal_licence_and_its_install_dialog_links_the_published_licence_terms()
    {
        const string id = FreePluginCloudServerFixture.PluginId;
        await GotoAsync("/admin/plugins/store");
        var cloud = Page.Locator("[data-ui-id='admin.plugins.cloud']");
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.link']").ClickAsync();
        await Expect(cloud.GetByTestId("plugin-cloud-user-code")).ToBeVisibleAsync();
        Fixture.Cloud.ApproveLink();
        await Expect(cloud.GetByTestId("plugin-cloud-link-state")).ToContainTextAsync("Linked to", new() { Timeout = 15_000 });
        await cloud.Locator("[data-ui-id='admin.plugins.cloud.store.refresh']").ClickAsync();

        var row = cloud.Locator("[data-ui-id='admin.plugins.cloud.store.entry'][data-ui-key='" + id + "']").Locator("xpath=..");
        await Expect(row.GetByTestId("plugin-cloud-free-plugin")).ToHaveTextAsync("Free");
        await Expect(cloud.Locator("[data-ui-id='admin.plugins.cloud.store.free-license']")).ToHaveCountAsync(0);
        var card = Page.Locator("[data-testid=plugin-store-card][data-plugin='" + id + "']");
        await Expect(card.GetByTestId("plugin-store-price")).ToHaveTextAsync("Free");
        await card.GetByTestId("plugin-store-card-open").ClickAsync();
        var detail = Page.Locator("dialog[data-testid=plugin-store-detail]");
        await Expect(detail).ToBeVisibleAsync();
        await Expect(detail.GetByTestId("plugin-store-detail-free")).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(detail).ToBeHiddenAsync();

        var install = cloud.Locator("[data-ui-id='admin.plugins.cloud.store.install'][data-ui-key='" + id + "']");
        var dialog = Page.Locator("[data-ui-id='admin.plugins.cloud.store.install.dialog']");
        var terms = Page.Locator("[data-ui-id='admin.plugins.cloud.store.install.licence-terms']");
        await install.ClickAsync();
        await Expect(dialog).ToContainTextAsync("This plugin is free.");
        await Expect(terms).ToHaveTextAsync("Licence terms (version 2026-11)");
        await Expect(terms).ToHaveAttributeAsync("href", FakeCloud.Origin + "/documents/licence-terms/2026-11");
        await Page.Locator("[data-ui-id='admin.plugins.cloud.store.install.cancel']").ClickAsync();

        // Nothing published: the same text without the link, and no error.
        Fixture.Cloud.TermsPublished = false;
        try
        {
            await install.ClickAsync();
            await Expect(dialog).ToContainTextAsync("This plugin is free.");
            await Expect(terms).ToHaveCountAsync(0);
            await Expect(Page.GetByTestId("plugin-cloud-install-error")).ToHaveCountAsync(0);
            await Page.Locator("[data-ui-id='admin.plugins.cloud.store.install.cancel']").ClickAsync();
        }
        finally
        {
            Fixture.Cloud.TermsPublished = true;
        }
    }
}
