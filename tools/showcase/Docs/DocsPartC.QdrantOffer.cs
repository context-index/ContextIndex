// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The offer of the paid Qdrant vector search plugin on Administration → Plugins, on a host of its own (fresh data directory
/// <c>data-admin-qdrant-offer</c>, local mode, the release switch on, the local <see cref="FakeCloud"/> with its sales open on a production
/// deployment and the plugin listed live and for sale; no request leaves the machine): the measured comparison of the vector search backends
/// in the vector spaces section and the dialog that opens when "external vector store (plugin)" is chosen as the vector search backend.
/// </summary>
public sealed partial class DocsPartC
{
    private static readonly FakeCloud.Plugin QdrantOfferPlugin = new(CloudPluginOffers.QdrantPluginId, "Qdrant vector search for ContextIndex", Personal: false,
        TrialDays: 14, ForSale: true, Audience: "business", Description: "Answers the semantic part of searches from a Qdrant server you run.");

    public async Task CaptureQdrantOfferAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-admin-qdrant-offer");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("Qdrant plugin offer and the vector search comparison with a local fake cloud (fresh data directory data-admin-qdrant-offer)");
        var cloud = new FakeCloud(CloudClient.HostVersion) { AccountEmail = "admin@example.org", InstanceName = InstanceName, SalesOpen = true };
        cloud.Plugins.Add(QdrantOfferPlugin);
        var screenshots = new List<object>();
        foreach (var theme in new[] { "light", "dark" })
        {
            var file = Path.Combine(options.RepositoryRoot, "docs", "images", "showcase", $"highlight-{theme}.png");
            screenshots.Add(cloud.AddScreenshot(theme, await File.ReadAllBytesAsync(file)));
        }
        var teaser = new FakeCloud.Plugin("demo.search", "Search Explorer", ForSale: true,
            Teaser: FakeCloud.DemoTeaser("monitoring.tokens"), Screenshots: screenshots);
        cloud.Plugins.Add(teaser);
        cloud.Packages[teaser.Id] = [1, 2, 3];
        await using var target = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, services =>
        {
            DocsResourceProbe.Register(services);
            services.AddHttpClient(PluginCatalogService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(CloudClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(CloudDownloadManager.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(LicenseServiceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
        }, new Dictionary<string, string>
        {
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:Commerce:Enabled"] = "true",
            ["ContextIndex:Commerce:CloudUrl"] = FakeCloud.Origin,
            ["ContextIndex:Commerce:LicenseKeys:0"] = cloud.Key.PublicKey,
        });
        await target.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, "admin@example.org");
        // Among the example clones, outside the data directory (which is never indexed); shown as E:\src\my-blog.
        var blog = Path.Combine(reposRoot ?? Path.Combine(options.WorkDirectory, "repos"), "my-blog");
        Directory.CreateDirectory(blog);
        await target.CreateProjectAsync(new ContextIndex.Core.Projects.Project
        {
            Id = "my-blog", Name = "My blog", IndexingMode = ContextIndex.Core.Projects.IndexingMode.Manual,
            Folders = [new ContextIndex.Core.Projects.SourceFolder { Name = "docs", Path = blog, Kind = ContextIndex.Core.Projects.SourceKind.Documentation }],
        });
        var state = await AdminCentralSignInAsync(browser, target);
        const string section = "[data-testid=plugin-cloud]";

        // The cloud status and the store once (the offer answers from the stored status and catalog).
        await using (var context = await AdminCentralContextAsync(browser, target, DocsVariant.English, state))
        {
            var page = await context.NewPageAsync();
            await GotoAsync(page, "/admin/plugins/store");
            await page.Locator($"{section} [data-testid=plugin-cloud-store-refresh]").ClickAsync();
            await page.Locator($"{section} [data-testid=plugin-cloud-store-entry]").First.WaitForAsync(new() { Timeout = 30_000 });
        }

        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("Qdrant offer", variant, async () =>
            {
                await using var context = await AdminCentralContextAsync(browser, target, variant, state);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/projects/my-blog#vector-spaces");
                const string comparison = "[data-ui-id='projects.id.vector-spaces.comparison']";
                await DetailAsync(page, variant, "projects/vector-spaces", "[data-ui-id='projects.id.vector-spaces']");
                await DetailAsync(page, variant, "projects/compositions", "[data-ui-id='projects.id.compositions']");
                await page.Locator(comparison).WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/vector-search-comparison", comparison, new Regions
                {
                    { "table", "[data-ui-id='projects.id.vector-spaces.comparison.table']" },
                    { "note", "[data-testid=vector-backend-comparison-note]" },
                });

                await GotoAsync(page, "/admin/plugins/features?point=vector-search");
                await page.Locator("[data-ui-id='admin.plugins.features.view-offer']").ClickAsync();
                const string dialog = "dialog[data-testid=vector-search-offer-dialog]";
                await page.Locator($"{dialog} [data-testid=vector-search-offer-gains]").WaitForAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/vector-search-offer", dialog, new Regions
                {
                    { "gains", "[data-ui-id='admin.plugins.features.offer.gains']" },
                    { "who", "[data-ui-id='admin.plugins.features.offer.who']" },
                    { "store", "[data-ui-id='admin.plugins.features.offer.store']" },
                });
                await page.Locator("[data-ui-id='admin.plugins.features.offer.cancel']").ClickAsync();
                await GotoAsync(page, "/monitoring/tokens");
                await DetailAsync(page, variant, "plugins/section-teaser", "[data-ui-id='plugins.teaser']");
                await page.Locator("[data-ui-id='plugins.teaser.open']").ClickAsync();
                await page.Locator("[data-ui-id='plugins.teaser.dialog'] img:visible").First.WaitForAsync();
                await DetailAsync(page, variant, "plugins/section-teaser-gallery", "[data-ui-id='plugins.teaser.dialog']");
            });
            shots.Save();
        }
    }
}
