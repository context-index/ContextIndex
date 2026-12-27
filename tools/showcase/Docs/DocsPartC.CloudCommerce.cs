// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Notifications;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The link and the downloads of Administration → Plugins → ContextIndex Cloud on a host of its own (fresh data directory
/// <c>data-admin-cloud-commerce</c>, local mode, the release switch on, the local <see cref="FakeCloud"/> of the end-to-end tests; no request
/// leaves the machine). In this order: linking shows the code and the approval page (cancelled), then the server is linked once and every
/// variant captures the free-licence declaration (notice and dialog) and the downloads dialog of a plugin.
/// </summary>
public sealed partial class DocsPartC
{
    /// <summary>The plugin whose downloads are documented (a plugin of the release catalog: its plugin package).</summary>
    private static (FakeCloud.Plugin Plugin, int PackageBytes) DownloadsPlugin => CloudPlugins.Single(p => p.Plugin.Id == "contextindex.nvidia-acceleration");

    public async Task CaptureCloudCommerceAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-admin-cloud-commerce");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("ContextIndex Cloud link and downloads with a local fake cloud (fresh data directory data-admin-cloud-commerce)");
        var cloud = new FakeCloud(CloudClient.HostVersion) { AccountEmail = "admin@example.org", InstanceName = InstanceName };
        cloud.Plugins.Add(DownloadsPlugin.Plugin);
        cloud.Packages[DownloadsPlugin.Plugin.Id] = new byte[DownloadsPlugin.PackageBytes];
        await using var target = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, services =>
        {
            DocsResourceProbe.Register(services);
            services.AddHttpClient(CloudClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(CloudDownloadManager.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(LicenseServiceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
        }, new Dictionary<string, string>
        {
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:Commerce:Enabled"] = "true",
            ["ContextIndex:Commerce:CloudUrl"] = FakeCloud.Origin,
            ["ContextIndex:Commerce:LicenseKeys:0"] = cloud.Key.PublicKey,
            ["ContextIndex:Plugins:Licensing:ServiceAttempts"] = "1",
        });
        await target.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, "admin@example.org");
        var state = await AdminCentralSignInAsync(browser, target);
        const string section = "[data-testid=plugin-cloud]";

        // Not linked yet: linking shows the code and the approval page (cancelled).
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud not linked", variant, async () =>
            {
                await using var context = await AdminCentralContextAsync(browser, target, variant, state);
                var page = await context.NewPageAsync();

                // The optional ContextIndex Cloud step of the first-run setup, not linked yet (opening it makes no request to the cloud).
                await GuardAsync($"setup/cloud [{variant}]", async () =>
                {
                    // Static server-rendered setup page (no interactive marker to wait for).
                    await page.GotoAsync("/account/setup/cloud");
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                    await SettleAsync(page);
                    await DetailAsync(page, variant, "setup/cloud", "[data-testid=setup-cloud]", new Regions
                    {
                        { "link", "[data-testid=setup-cloud-link]" },
                        { "skip", "[data-testid=setup-cloud-skip]" },
                    }, pad: PanelPad);
                });

                await GotoAsync(page, "/admin/plugins/store");

                // Not linked: the store entries show no download; the hint above the cloud store list and in the detail view says that
                // downloads need the account link and offers it (owner order 2026-12-21).
                await GuardAsync($"plugins/cloud-store-needs-link [{variant}]", async () =>
                {
                    const string hint = "[data-ui-id='admin.plugins.cloud.store.needs-link']";
                    if (await page.Locator($"{section} [data-testid=plugin-cloud-store-entry]").CountAsync() == 0)
                        await page.Locator($"{section} [data-testid=plugin-cloud-store-refresh]").ClickAsync();
                    await page.Locator($"{section} {hint}").WaitForAsync(new() { Timeout = 30_000 });
                    await SettleAsync(page, 300);
                    await DetailAsync(page, variant, "plugins/cloud-store-needs-link", $"{section} {hint}", new Regions
                    {
                        { "link", "[data-ui-id='admin.plugins.cloud.store.needs-link.link']" },
                    }, pad: PanelPad);
                    await page.Locator($"{StoreSection} [data-ui-id='admin.plugins.store.card'][data-ui-key='{DownloadsPlugin.Plugin.Id}'] [data-testid=plugin-store-card-open]").ClickAsync();
                    const string detail = "dialog[data-testid=plugin-store-detail]";
                    await page.Locator($"{detail} [data-ui-id='admin.plugins.store.detail.needs-link']").WaitForAsync(new() { Timeout = 30_000 });
                    await SettleAsync(page, 300);
                    await DetailAsync(page, variant, "plugins/store-detail-needs-link", detail, new Regions
                    {
                        { "hint", "[data-ui-id='admin.plugins.store.detail.needs-link']" },
                    });
                    await page.GetByTestId("plugin-store-detail-close").ClickAsync();
                    await page.Locator(detail).WaitForAsync(new() { State = WaitForSelectorState.Hidden });
                });

                await page.Locator($"{section} [data-testid=plugin-cloud-link]").ClickAsync();
                await page.Locator($"{section} [data-testid=plugin-cloud-pending]").WaitForAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/cloud-pending", $"{section} [data-testid=plugin-cloud-pending]", pad: PanelPad);
                await page.Locator("[data-ui-id='admin.plugins.cloud.pending.cancel']").ClickAsync();
                await page.Locator($"{section} [data-testid=plugin-cloud-link]").WaitForAsync();
            });
            shots.Save();
        }

        // Link the server once and fetch the store.
        await using (var context = await AdminCentralContextAsync(browser, target, DocsVariant.English, state))
        {
            var page = await context.NewPageAsync();
            await GotoAsync(page, "/admin/plugins/store");
            await page.Locator($"{section} [data-testid=plugin-cloud-link]").ClickAsync();
            await page.Locator($"{section} [data-testid=plugin-cloud-user-code]").WaitForAsync();
            cloud.ApproveLink();
            await page.Locator($"{section} [data-testid=plugin-cloud-account]").WaitForAsync(new() { Timeout = 30_000 });
            await page.Locator($"{section} [data-testid=plugin-cloud-store-refresh]").ClickAsync();
            await page.Locator($"{section} [data-testid=plugin-cloud-store-entry]").First.WaitForAsync(new() { Timeout = 30_000 });
        }

        // The free-licence declaration (owner decisions 2026-12-12): the notice above the free licences while it is not made, and its dialog with
        // the two questions (a private person for a project chosen, so both groups show).
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud free-licence declaration", variant, async () =>
            {
                var page = await CloudPageAsync(browser, target, variant, state, section);
                var notice = page.Locator($"{section} [data-testid=plugin-cloud-declaration]");
                await notice.WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/cloud-free-licence-declaration", $"{section} [data-testid=plugin-cloud-declaration]", pad: PanelPad);
                await page.Locator("[data-ui-id='admin.plugins.cloud.declaration.change']").ClickAsync();
                const string dialog = "dialog[data-testid=plugin-cloud-declaration-dialog]";
                await page.Locator($"{dialog} [data-ui-id='admin.plugins.cloud.declaration.fields.who'][data-ui-key='person']").CheckAsync();
                await page.Locator($"{dialog} [data-ui-id='admin.plugins.cloud.declaration.fields.purpose'][data-ui-key='project']").CheckAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/cloud-free-licence-declaration-dialog", dialog, new Regions
                {
                    { "who", "[data-ui-id='admin.plugins.cloud.declaration.fields']" },
                    { "save", "[data-ui-id='admin.plugins.cloud.declaration.save']" },
                });
                await page.Locator("[data-ui-id='admin.plugins.cloud.declaration.cancel']").ClickAsync();
                await page.Context.CloseAsync();
            });
            shots.Save();
        }

        // The notification "State who uses ContextIndex" in the bell (owner answer 23): raised once per licence-terms version for an installation
        // updated from 0.9.0-beta.5 that holds free licences without the declaration. A fresh host has no free licences from before the
        // declaration, so the event the cloud service raises then (CloudService.NotifyStatementMissingAsync) is published as a stand-in; the
        // bell renders it from its type and arguments. Captured when the host shows it; otherwise the previous capture is kept.
        await PublishFreeLicenceStatementStandInAsync(target, cloud.TermsVersion);
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("Free-licence declaration notification", variant, async () =>
            {
                var page = await CloudPageAsync(browser, target, variant, state, section);
                await page.Locator("[data-testid=notification-bell]").ClickAsync();
                const string item = "[data-testid=notification-item][data-ui-id='layout.top-bar.notifications.panel.free-licence-declaration']";
                try
                {
                    await page.Locator(item).First.WaitForAsync(new() { Timeout = 10_000 });
                    await SettleAsync(page, 300);
                    await DetailAsync(page, variant, "plugins/free-licence-declaration-notification", item, pad: PanelPad);
                }
                catch (TimeoutException)
                {
                    log($"    plugins/free-licence-declaration-notification [{variant}]: no such notification in the bell; the previous capture is kept");
                }
                await page.Context.CloseAsync();
            });
            shots.Save();
        }

        // The downloads dialog of a plugin: its files with kind, version and size, and Download.
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud downloads", variant, async () =>
            {
                var page = await CloudPageAsync(browser, target, variant, state, section);
                await page.Locator($"{section} [data-testid=plugin-cloud-artifacts]").First.ClickAsync();
                const string artifacts = "dialog[data-testid=plugin-cloud-artifacts-dialog]";
                await page.Locator($"{artifacts} [data-testid=plugin-cloud-artifact]").First.WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/cloud-artifacts", artifacts, new Regions
                {
                    { "files", "[data-ui-id='admin.plugins.cloud.artifacts.dialog']" },
                    { "download", "[data-testid=plugin-cloud-artifact-download]" },
                });
                await page.Locator("[data-ui-id='admin.plugins.cloud.artifacts.close']").ClickAsync();
                await page.Context.CloseAsync();
            });
            shots.Save();
        }
    }

    /// <summary>
    /// The notification "State who uses ContextIndex" as <c>CloudService.NotifyStatementMissingAsync</c> raises it for one free licence
    /// held without a declaration for <paramref name="terms"/> (same type, arguments, link and deduplication key).
    /// </summary>
    private static Task PublishFreeLicenceStatementStandInAsync(DemoHost target, string terms) => target.WithScopeAsync(sp =>
        sp.GetRequiredService<INotificationPublisher>().PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.FreeLicenseStatementMissing,
            Severity = NotificationSeverity.Warning,
            Title = "State who uses ContextIndex",
            Body = "This installation holds 1 free licence(s) but no free-licence declaration for the current licence terms yet. State whether a " +
                   "private person or an organisation uses ContextIndex; it is only recorded and changes nothing the free licences allow.",
            Arguments = ["1", terms],
            Link = CloudService.StatementLink,
            DedupKey = $"{NotificationEventTypes.FreeLicenseStatementMissing}|{terms}",
            DedupWindow = TimeSpan.FromDays(400),
        }));

    /// <summary>The plugins page of the linked server in the variant's language and theme, with the store loaded.</summary>
    private async Task<IPage> CloudPageAsync(IBrowser browser, DemoHost target, DocsVariant variant, string state, string section)
    {
        var context = await AdminCentralContextAsync(browser, target, variant, state);
        var page = await context.NewPageAsync();
        await GotoAsync(page, "/admin/plugins/store");
        await page.Locator($"{section} [data-testid=plugin-cloud-account]").WaitForAsync(new() { Timeout = 30_000 });
        if (await page.Locator($"{section} [data-testid=plugin-cloud-store-entry]").CountAsync() == 0)
            await page.Locator($"{section} [data-testid=plugin-cloud-store-refresh]").ClickAsync();
        await page.Locator($"{section} [data-testid=plugin-cloud-store-entry]").First.WaitForAsync(new() { Timeout = 30_000 });
        return page;
    }
}
