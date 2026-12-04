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
/// The paid side of Administration → Plugins → ContextIndex Cloud on a host of its own (fresh data directory <c>data-admin-cloud-commerce</c>,
/// local mode, the release switch on, the local <see cref="FakeCloud"/> of the end-to-end tests with its sales open; no request leaves the
/// machine). In this order: the licence-key recovery dialog (not linked yet), then the server is linked once; the purchase dialog (Business by
/// default, seats, currency, the prefilled licence e-mail; not confirmed); a purchase waiting for its payment; the paid purchase with the
/// licence key, the subscriptions with grace, free device moves and the refund window, the refund dialog (not sent); the download manager
/// with a finished download and the quota, and the downloads dialog of a plugin.
/// </summary>
public sealed partial class DocsPartC
{
    /// <summary>The plugin for sale in the documented store.</summary>
    private static readonly FakeCloud.Plugin CommercePlugin = new("contextindex.parallel-indexing", "Parallel Indexing Engine", Personal: false, TrialDays: 14,
        ForSale: true, Description: "Embeds on every GPU, the NPU and the processor of a computer at once.");

    public async Task CaptureCloudCommerceAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-admin-cloud-commerce");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("ContextIndex Cloud purchase, subscriptions and downloads with a local fake cloud (fresh data directory data-admin-cloud-commerce)");
        // Like the deployed cloud (2026-11-28): Stripe Managed Payments (Link is the seller of record) and prices that exclude tax ("+ tax"); billing
        // periods of 3 and 6 months next to monthly (2026-11-29), named in the licence list too.
        var cloud = new FakeCloud(CloudClient.HostVersion)
        {
            AccountEmail = "admin@example.org", InstanceName = InstanceName, SalesOpen = true, ManagedPayments = true, PricesExcludeTax = true, TaxExclusive = true,
            BillingPeriods = true,
        };
        cloud.Plugins.Add(CommercePlugin);
        cloud.Artifacts.Add(new FakeCloud.Artifact("art_parallel_bundle", CommercePlugin.Id, "index-bundle", "2026.11", RandomNumberGenerator.GetBytes(48_000), 16_000));
        cloud.Artifacts.Add(new FakeCloud.Artifact("art_parallel_model", CommercePlugin.Id, "model", "2026.11", RandomNumberGenerator.GetBytes(24_000), 12_000));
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

        // 1. Not linked yet: the licence-key recovery of a reinstalled server (not sent).
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud recovery", variant, async () =>
            {
                await using var context = await AdminCentralContextAsync(browser, target, variant, state);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/admin/plugins/store");
                await page.Locator($"{section} [data-testid=plugin-cloud-recover]").ClickAsync();
                const string recover = "dialog[data-testid=plugin-cloud-recover-dialog]";
                await page.Locator($"{recover} [data-testid=plugin-cloud-recover-key]").FillAsync("CIK-0123-4567-89AB");
                await page.Locator($"{recover} [data-testid=plugin-cloud-recover-email]").FillAsync("admin@example.org");
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/cloud-recover", recover, new Regions
                {
                    { "text", "[data-ui-id='admin.plugins.cloud.recover.dialog'] p" },
                    { "key", "[data-testid=plugin-cloud-recover-key]" },
                    { "confirm", "[data-testid=plugin-cloud-recover-confirm]" },
                });
                await page.Locator("[data-ui-id='admin.plugins.cloud.recover.cancel']").ClickAsync();
            });
            shots.Save();
        }

        // Still not linked: a trial asks for the e-mail it belongs to (not started), and linking shows the code and the approval page (cancelled).
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud not linked", variant, async () =>
            {
                await using var context = await AdminCentralContextAsync(browser, target, variant, state);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/admin/plugins/store");
                await GuardAsync($"plugins/cloud-trial-email [{variant}]", async () =>
                {
                    if (await page.Locator($"{section} [data-testid=plugin-cloud-trial]").CountAsync() == 0)
                        await page.Locator($"{section} [data-testid=plugin-cloud-store-refresh]").ClickAsync();
                    await page.Locator($"{section} [data-testid=plugin-cloud-trial]").First.ClickAsync();
                    const string trial = "dialog[data-testid=plugin-cloud-trial-dialog]";
                    await page.Locator($"{trial} [data-testid=plugin-cloud-trial-email]").WaitForAsync();
                    await SettleAsync(page, 300);
                    await DetailAsync(page, variant, "plugins/cloud-trial-email", trial);
                    await page.Keyboard.PressAsync("Escape");
                    await page.Locator(trial).WaitForAsync(new() { State = WaitForSelectorState.Hidden });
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
            await page.Locator($"{section} [data-testid=plugin-cloud-buy]").First.WaitForAsync(new() { Timeout = 30_000 });
        }

        // 2a. The store's detail view of a plugin for sale: the editions' prices with "+ tax" and the Managed Payments note next to Buy.
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud store prices", variant, async () =>
            {
                var page = await CloudPageAsync(browser, target, variant, state, section);
                await page.Locator($"{StoreSection} [data-testid=plugin-store-card-open]").First.ClickAsync();
                const string detail = "dialog[data-testid=plugin-store-detail]";
                await page.Locator($"{detail} [data-testid=plugin-store-detail-prices]").WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/store-detail-prices", detail, new Regions
                {
                    { "prices", "[data-testid=plugin-store-detail-prices]" },
                    { "tax-note", "[data-testid=plugin-store-detail-tax-note]" },
                    { "buy", "[data-testid=plugin-store-detail-buy]" },
                });
                await page.Context.CloseAsync();
            });
            shots.Save();
        }

        // 2. The purchase dialog: Business by default with device seats, the CHF/USD total ("+ tax") with the Managed Payments note and the
        // prefilled licence e-mail (not confirmed).
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud purchase", variant, async () =>
            {
                var page = await CloudPageAsync(browser, target, variant, state, section);
                await page.Locator($"{section} [data-testid=plugin-cloud-buy]").First.ClickAsync();
                const string buy = "dialog[data-testid=plugin-cloud-buy-dialog]";
                await page.Locator($"{buy} [data-testid=plugin-cloud-buy-total]").WaitForAsync();
                await page.Locator($"{buy} input[data-ui-id='admin.plugins.cloud.purchase.seats']").FillAsync("3");
                await page.Locator($"{buy} input[data-ui-id='admin.plugins.cloud.purchase.seats']").BlurAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/cloud-buy", buy, new Regions
                {
                    { "edition", "[data-ui-id='admin.plugins.cloud.purchase.edition']" },
                    { "period", "[data-ui-id='admin.plugins.cloud.purchase.period']" },
                    { "seats", "[data-testid=plugin-cloud-buy-seats]" },
                    { "total", "[data-testid=plugin-cloud-buy-total]" },
                    { "tax-note", "[data-ui-id='admin.plugins.cloud.purchase.tax-note']" },
                    { "email", "[data-testid=plugin-cloud-buy-email]" },
                    { "checkout", "[data-testid=plugin-cloud-buy-confirm]" },
                });
                await page.Locator("[data-ui-id='admin.plugins.cloud.purchase.cancel']").ClickAsync();
                await page.Context.CloseAsync();
            });
            shots.Save();
        }

        // Start one purchase (three Business seats); the checkout itself is the cloud's.
        await using (var context = await AdminCentralContextAsync(browser, target, DocsVariant.English, state))
        {
            var page = await context.NewPageAsync();
            await GotoAsync(page, "/admin/plugins/store");
            await page.Locator($"{section} [data-testid=plugin-cloud-buy]").First.ClickAsync();
            const string buy = "dialog[data-testid=plugin-cloud-buy-dialog]";
            await page.Locator($"{buy} input[data-ui-id='admin.plugins.cloud.purchase.seats']").FillAsync("3");
            await page.Locator($"{buy} input[data-ui-id='admin.plugins.cloud.purchase.seats']").BlurAsync();
            await page.Locator($"{buy} input[data-ui-id='admin.plugins.cloud.purchase.email-confirm']").CheckAsync();
            await page.Locator("[data-ui-id='admin.plugins.cloud.purchase.confirm']").ClickAsync();
            await page.Locator($"{section} [data-testid=plugin-cloud-purchase-pending]").WaitForAsync(new() { Timeout = 30_000 });
        }

        // 3. Waiting for the payment.
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud payment", variant, async () =>
            {
                var page = await CloudPageAsync(browser, target, variant, state, section);
                await page.Locator($"{section} [data-testid=plugin-cloud-purchase-pending]").WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page);
                await DetailAsync(page, variant, "plugins/cloud-purchase-pending", "[data-testid=plugin-cloud-purchase-pending]", new Regions
                {
                    { "checkout", "[data-testid=plugin-cloud-open-checkout]" },
                });
                await page.Context.CloseAsync();
            });
            shots.Save();
        }

        // The payment arrives: the licences are installed and the licence key is shown; one download is started and finishes.
        cloud.CompletePurchase();
        await using (var context = await AdminCentralContextAsync(browser, target, DocsVariant.English, state))
        {
            var page = await context.NewPageAsync();
            await GotoAsync(page, "/admin/plugins/store");
            await page.Locator($"{section} [data-testid=plugin-cloud-licence-key]").WaitForAsync(new() { Timeout = 30_000 });
            await page.Locator($"{section} [data-testid=plugin-cloud-artifacts]").First.ClickAsync();
            await page.Locator("[data-ui-id='admin.plugins.cloud.artifacts.download'][data-ui-key='art_parallel_bundle']").ClickAsync();
            await page.Locator($"{section} [data-testid=plugin-cloud-download-status]:has-text('Completed')").WaitForAsync(new() { Timeout = 60_000 });
            await page.Locator($"{section} [data-testid=plugin-cloud-quota-refresh]").ClickAsync();
            await page.Locator($"{section} [data-testid=plugin-cloud-quota]").First.WaitForAsync(new() { Timeout = 30_000 });
        }

        // 4. The paid purchase with the licence key, the subscriptions and the refund dialog (not sent), the downloads and a plugin's downloads.
        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud subscriptions and downloads", variant, async () =>
            {
                var page = await CloudPageAsync(browser, target, variant, state, section);
                await page.Locator($"{section} [data-testid=plugin-cloud-licence-key]").WaitForAsync(new() { Timeout = 30_000 });
                await page.Locator($"{section} [data-testid=plugin-cloud-subscription]").First.WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page);
                await DetailAsync(page, variant, "plugins/cloud-purchase-completed", "[data-testid=plugin-cloud-purchase-completed]", new Regions
                {
                    { "key", "[data-testid=plugin-cloud-licence-key]" },
                });
                await DetailAsync(page, variant, "plugins/cloud-subscriptions", "[data-testid=plugin-cloud-subscriptions]", new Regions
                {
                    { "until", "[data-testid=plugin-cloud-subscription-until]" },
                    { "renewal", "[data-testid=plugin-cloud-subscription-renewal]" },
                    { "moves", "[data-testid=plugin-cloud-subscription-moves]" },
                    { "refund", "[data-testid=plugin-cloud-refund]" },
                });

                await page.Locator($"{section} [data-testid=plugin-cloud-refund]").First.ClickAsync();
                const string refund = "dialog[data-testid=plugin-cloud-refund-dialog]";
                await page.Locator($"{refund} [data-testid=plugin-cloud-refund-reason]").WaitForAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/cloud-refund", refund, new Regions
                {
                    { "text", "[data-ui-id='admin.plugins.cloud.refund.dialog'] p" },
                    { "request", "[data-testid=plugin-cloud-refund-confirm]" },
                });
                await page.Locator("[data-ui-id='admin.plugins.cloud.refund.cancel']").ClickAsync();
                await page.Locator(refund).WaitForAsync(new() { State = WaitForSelectorState.Hidden });

                await page.Locator($"{section} [data-testid=plugin-cloud-quota-refresh]").ClickAsync();
                await page.Locator($"{section} [data-testid=plugin-cloud-quota]").First.WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page);
                await DetailAsync(page, variant, "plugins/cloud-downloads", "[data-testid=plugin-cloud-downloads]", new Regions
                {
                    { "quota", "[data-testid=plugin-cloud-quota]" },
                    { "credit", "[data-testid=plugin-cloud-topups]" },
                    { "credit-tax-note", "[data-ui-id='admin.plugins.cloud.downloads.top-ups.tax-note']" },
                    { "download", "[data-testid=plugin-cloud-download]" },
                });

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
