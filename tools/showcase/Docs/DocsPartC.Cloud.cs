// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Administration → Plugins → ContextIndex Cloud on a host of its own (fresh data directory <c>data-admin-cloud</c>, local mode). The cloud
/// section exists only with the release switch <c>ContextIndex:Commerce:Enabled</c>, which is off in every other documentation host (the
/// Plugins page of the other screenshots shows no cloud). This host switches it on and talks to <see cref="FakeCloud"/> (the local cloud
/// of the end-to-end tests: device flow, signed catalog, free licences) through the cloud's HTTP clients, so no request leaves the
/// machine. The server is linked once (the fake cloud approves the device code), then every variant captures the user menu and the store.
/// </summary>
public sealed partial class DocsPartC
{
    /// <summary>
    /// The plugins of the documented store: the release catalog of this version (0.9.0-beta.1: names, texts, categories, capabilities and
    /// package sizes), all free plugins (free-plugin licence, never the Personal licence; no prices).
    /// </summary>
    private static readonly (FakeCloud.Plugin Plugin, int PackageBytes)[] CloudPlugins =
    [
        (AccelerationPlugin("contextindex.amd-acceleration", "AMD acceleration", "Runs local embedding models on AMD Radeon GPUs with MIGraphX."), 955_320),
        (new("contextindex.dark-mode", "Dark Mode", TrialDays: null, Category: "ui", Description: "", FreePlugin: true, Premium: false, Capabilities: []), 323_183),
        (AccelerationPlugin("contextindex.intel-acceleration", "Intel acceleration", "Runs local embedding models on Intel GPUs with OpenVINO."), 955_573),
        (AccelerationPlugin("contextindex.nvidia-acceleration", "NVIDIA acceleration", "Runs local embedding and chat models on NVIDIA GPUs."), 988_183),
    ];

    /// <summary>The announced date of the licensing-change captures (a calendar day in UTC, as the cloud's catalog carries it).</summary>
    private static readonly DateTimeOffset LicensingChangeDate = new(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);

    private static FakeCloud.Plugin AccelerationPlugin(string id, string name, string description) => new(id, name, TrialDays: null, Description: description,
        FreePlugin: true, Premium: false, StoreCategory: "acceleration", Capabilities: ["execution-providers"]);

    public async Task CaptureCloudAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-admin-cloud");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("ContextIndex Cloud with a local fake cloud (fresh data directory data-admin-cloud)");
        var cloud = new FakeCloud(CloudClient.HostVersion) { AccountEmail = "admin@example.org", InstanceName = InstanceName, Deployment = "staging", Tester = true, TrialsOpen = false };
        foreach (var (plugin, size) in CloudPlugins)
        {
            cloud.Plugins.Add(plugin);
            cloud.Packages[plugin.Id] = new byte[size];
        }
        cloud.Plugins.Add(new FakeCloud.Plugin("sample-proto", "Protocol Buffers (sample plugin)", State: "test"));
        cloud.Artifacts.Add(new FakeCloud.Artifact("sample-index", "sample-proto", "index-bundle", "1", [1, 2, 3], 3, "test"));
        await using var target = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, services =>
        {
            DocsResourceProbe.Register(services);
            services.AddHttpClient(CloudClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
            services.AddHttpClient(LicenseServiceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => cloud);
        }, new Dictionary<string, string>
        {
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:Commerce:Enabled"] = "true",
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = cloud.Key.Fingerprint,
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = cloud.Key.PublicKey,
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:Name"] = "Sample publisher",
            ["ContextIndex:Commerce:CloudUrl"] = FakeCloud.Origin,
            ["ContextIndex:Commerce:LicenseKeys:0"] = cloud.Key.PublicKey,
            ["ContextIndex:Plugins:Licensing:ServiceAttempts"] = "1",
        }, environment: "Development");
        await target.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, "admin@example.org");
        var state = await AdminCentralSignInAsync(browser, target);
        const string section = "[data-testid=plugin-cloud]";

        // Link the server once: the device code is shown, the fake cloud approves it, the section notices without a reload.
        await using (var context = await AdminCentralContextAsync(browser, target, DocsVariant.English, state))
        {
            var page = await context.NewPageAsync();
            // Heavier than most pages (the cloud section calls the fake cloud): the default wait can time out under CI load.
            await GotoAsync(page, "/admin/plugins/store", interactiveTimeoutMs: 60_000);
            await page.Locator($"{section} [data-testid=plugin-cloud-link]").ClickAsync();
            await page.Locator($"{section} [data-testid=plugin-cloud-user-code]").WaitForAsync();
            cloud.ApproveLink();
            await page.Locator($"{section} [data-testid=plugin-cloud-account]").WaitForAsync(new() { Timeout = 30_000 });
        }

        var sample = Path.Combine(options.RepositoryRoot, "samples", "ContextIndex.Samples.ProtoAnalyzer");
        var sampleDll = Path.Combine(AppContext.BaseDirectory, "ContextIndex.Samples.ProtoAnalyzer.dll");
        var input = Directory.CreateDirectory(Path.Combine(data, "sample-package")).FullName;
        File.Copy(sampleDll, Path.Combine(input, Path.GetFileName(sampleDll)));
        var manifest = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(sample, "contextindex-plugin.json")))!;
        manifest["version"] = CloudClient.HostVersion;
        manifest["hostVersion"] = CloudClient.HostVersion;
        await File.WriteAllTextAsync(Path.Combine(input, "contextindex-plugin.json"), manifest.ToJsonString());
        using var package = new MemoryStream();
        ContextIndex.Plugins.Signing.PluginPackageBuilder.Create(input, package, new(cloud.Key.PrivateKeyPem, "Sample publisher"));
        package.Position = 0;
        await target.WithScopeAsync(sp => sp.GetRequiredService<PluginPackageInstaller>().InstallAsync(DemoHost.AdminScope,
            package, "sample-proto.cipkg", CancellationToken.None, source: "cloud",
            testPackage: new("sample-proto", CloudClient.HostVersion, "art_sample-proto")));

        // A second package of the sample: a free plugin with free-plugin terms, uploaded (and refused until accepted) in the captures.
        manifest["pricing"] = new System.Text.Json.Nodes.JsonObject { ["model"] = "free", ["mayBecomePaid"] = true };
        await File.WriteAllTextAsync(Path.Combine(input, "contextindex-plugin.json"), manifest.ToJsonString());
        freeTermsPackage = Path.Combine(data, "sample-free.cipkg");
        await using (var file = File.Create(freeTermsPackage))
            ContextIndex.Plugins.Signing.PluginPackageBuilder.Create(input, file, new(cloud.Key.PrivateKeyPem, "Sample publisher"));

        foreach (var variant in DocsVariant.All)
        {
            await SignInTryAsync("ContextIndex Cloud", variant, async () =>
            {
                await using var context = await AdminCentralContextAsync(browser, target, variant, state);
                var page = await context.NewPageAsync();
                // Heavier than most pages (the cloud section calls the fake cloud): the default wait can time out under CI load.
                await GotoAsync(page, "/admin/plugins/store", interactiveTimeoutMs: 60_000);
                await page.GetByTestId("user-menu").ClickAsync();
                var cloudLink = page.Locator("[data-ui-id='user-menu.cloud']");
                await cloudLink.WaitForAsync();
                await DetailAsync(page, variant, "interface/user-menu-cloud", "[role=menu]:has([data-ui-id='user-menu.cloud'])",
                    new Regions { { "cloud", "[data-ui-id='user-menu.cloud']" } });
                await page.Keyboard.PressAsync("Escape");
                await DetailAsync(page, variant, "plugins/store-cloud-link", "[data-ui-id='admin.plugins.store'] .ci-page-header",
                    new Regions { { "cloud", "[data-ui-id='admin.plugins.store.cloud-link']" } });
                await page.Locator($"{section} [data-testid=plugin-cloud-account]").WaitForAsync(new() { Timeout = 30_000 });
                if (await page.Locator($"{section} [data-testid=plugin-cloud-store-entry]").CountAsync() == 0)
                    await page.Locator($"{section} [data-testid=plugin-cloud-store-refresh]").ClickAsync();
                await page.Locator($"{section} [data-testid=plugin-cloud-store-entry]").First.WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page);
                await DetailAsync(page, variant, "plugins/cloud-catalog-auto-check", $"{section} .ci-cloud-email",
                    new Regions { { "switch", "[data-ui-id='admin.plugins.cloud.catalog-auto-check']" } });
                await page.Locator("#plugin-cloud-license-email").FillAsync("docs@example.org");
                await DetailAsync(page, variant, "plugins/cloud-settings-save-bar", "[data-ui-id='admin.plugins.cloud.save-bar']");
                await page.Locator("[data-ui-id='admin.plugins.cloud.save-bar.discard']").ClickAsync();
                await page.Locator("[data-ui-id='admin.plugins.cloud.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
                await CaptureCloudStoreAsync(page, variant);

                // A free plugin's download: the free-plugin terms with the link to the licence terms the cloud has published (nothing is installed).
                await GuardAsync($"plugins/cloud-install-free-terms [{variant}]", async () =>
                {
                    await page.Locator("[data-ui-id='admin.plugins.cloud.store.install'][data-ui-key='contextindex.dark-mode']").ClickAsync();
                    const string install = "dialog[data-testid=plugin-cloud-install-dialog]";
                    await page.Locator($"{install} [data-ui-id='admin.plugins.cloud.store.install.licence-terms']").WaitForAsync(new() { Timeout = 30_000 });
                    await SettleAsync(page, 300);
                    await DetailAsync(page, variant, "plugins/cloud-install-free-terms", install, new Regions
                    {
                        { "terms", ".ci-callout:has([data-ui-id='admin.plugins.cloud.store.install.licence-terms'])" },
                        { "accept", "label:has([data-testid=plugin-cloud-install-free-terms])" },
                    });
                    await page.Locator("[data-ui-id='admin.plugins.cloud.store.install.cancel']").ClickAsync();
                    await page.Locator(install).WaitForAsync(new() { State = WaitForSelectorState.Hidden });
                });

                // An announced licensing change of a free plugin (catalog licensingChangesAt): the store entry's badge and the store detail's
                // notice. The date is set for these captures only and cleared again, so the other store screenshots show no date.
                await GuardAsync($"plugins/cloud-licensing-change [{variant}]", async () =>
                {
                    cloud.LicensingModels["contextindex.dark-mode"] = new { scenario = "A", personal = "none", seatModel = "device", licensingChangesAt = LicensingChangeDate };
                    try
                    {
                        await page.Locator($"{section} [data-testid=plugin-cloud-store-refresh]").ClickAsync();
                        const string badge = "[data-ui-id='admin.plugins.cloud.store.licensing-change'][data-ui-key='contextindex.dark-mode']";
                        await page.Locator(badge).WaitForAsync(new() { Timeout = 30_000 });
                        await SettleAsync(page, 300);
                        await DetailAsync(page, variant, "plugins/cloud-licensing-change",
                            "tr:has([data-ui-id='admin.plugins.cloud.store.entry'][data-ui-key='contextindex.dark-mode'])", new Regions { { "badge", badge } });
                        await page.Locator($"{StoreSection} [data-ui-id='admin.plugins.store.card'][data-ui-key='contextindex.dark-mode'] [data-testid=plugin-store-card-open]").ClickAsync();
                        const string detail = "dialog[data-testid=plugin-store-detail]";
                        await page.Locator($"{detail} [data-ui-id='admin.plugins.store.detail.licensing-change']").WaitForAsync(new() { Timeout = 30_000 });
                        await SettleAsync(page, 300);
                        await DetailAsync(page, variant, "plugins/store-detail-licensing-change", detail, new Regions
                        {
                            { "notice", "[data-ui-id='admin.plugins.store.detail.licensing-change']" },
                        });
                        await page.GetByTestId("plugin-store-detail-close").ClickAsync();
                    }
                    finally
                    {
                        cloud.LicensingModels.Remove("contextindex.dark-mode");
                        await page.Locator($"{section} [data-testid=plugin-cloud-store-refresh]").ClickAsync();
                        await page.Locator("[data-ui-id='admin.plugins.cloud.store.licensing-change']").WaitForAsync(new() { State = WaitForSelectorState.Detached, Timeout = 30_000 });
                    }
                });
            });
            shots.Save();
        }
    }
}
