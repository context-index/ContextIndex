// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The link and the downloads of Administration → Plugins → ContextIndex Cloud on a host of its own (fresh data directory
/// <c>data-admin-cloud-commerce</c>, local mode, the release switch on, the local <see cref="FakeCloud"/> of the end-to-end tests; no request
/// leaves the machine). In this order: linking shows the code and the approval page (cancelled), then the server is linked once and every
/// variant captures the downloads dialog of a plugin.
/// </summary>
public sealed partial class DocsPartC
{
    /// <summary>The plugin whose downloads are documented.</summary>
    private static readonly FakeCloud.Plugin DownloadsPlugin = new("contextindex.parallel-indexing", "Parallel Indexing Engine", Personal: false, TrialDays: null,
        Description: "Embeds on every GPU, the NPU and the processor of a computer at once.");

    public async Task CaptureCloudCommerceAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-admin-cloud-commerce");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("ContextIndex Cloud link and downloads with a local fake cloud (fresh data directory data-admin-cloud-commerce)");
        var cloud = new FakeCloud(CloudClient.HostVersion) { AccountEmail = "admin@example.org", InstanceName = InstanceName };
        cloud.Plugins.Add(DownloadsPlugin);
        cloud.Artifacts.Add(new FakeCloud.Artifact("art_parallel_bundle", DownloadsPlugin.Id, "index-bundle", "2026.11", RandomNumberGenerator.GetBytes(48_000), 16_000));
        cloud.Artifacts.Add(new FakeCloud.Artifact("art_parallel_model", DownloadsPlugin.Id, "model", "2026.11", RandomNumberGenerator.GetBytes(24_000), 12_000));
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
                await GotoAsync(page, "/admin/plugins/store");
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
