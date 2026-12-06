// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
/// machine. The server is linked once (the fake cloud approves the device code), then every variant captures the user menu, the store
/// and the free Personal licence dialog (not confirmed).
/// </summary>
public sealed partial class DocsPartC
{
    /// <summary>The plugins of the documented store, with the texts of their documentation pages.</summary>
    private static readonly FakeCloud.Plugin[] CloudPlugins =
    [
        new("contextindex.npu-acceleration", "NPU acceleration", Personal: true,
            Description: "Runs local embedding models on the NPU of AMD Ryzen AI, Intel Core Ultra, Qualcomm Snapdragon X and Apple Silicon computers."),
        new("contextindex.parallel-indexing", "Parallel Indexing Engine", Personal: true,
            Description: "Embeds on every GPU, the NPU and the processor of a computer at once."),
        new("contextindex.gpu-top-bar", "GPU usage in the top bar", Personal: true,
            Description: "Shows how busy your GPUs are in the top bar, next to the processor and the memory."),
        // A free plugin, like in the production catalog: Personal-available and free-plugin-licensed, offered with its free-plugin licence only.
        new("contextindex.dark-mode", "Dark Mode", Personal: true, TrialDays: null, FreePlugin: true,
            Description: "Adds the dark theme to ContextIndex."),
    ];

    public async Task CaptureCloudAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-admin-cloud");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("ContextIndex Cloud with a local fake cloud (fresh data directory data-admin-cloud)");
        var cloud = new FakeCloud(CloudClient.HostVersion) { AccountEmail = "admin@example.org", InstanceName = InstanceName, Deployment = "staging", Tester = true, TrialsOpen = false };
        cloud.Plugins.AddRange(CloudPlugins);
        cloud.Packages["contextindex.dark-mode"] = [1, 2, 3];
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
            await GotoAsync(page, "/admin/plugins/store");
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
                await GotoAsync(page, "/admin/plugins/store");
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
                await page.Locator("#plugin-cloud-license-email").FillAsync("docs@example.org");
                await DetailAsync(page, variant, "plugins/cloud-settings-save-bar", "[data-ui-id='admin.plugins.cloud.save-bar']");
                await page.Locator("[data-ui-id='admin.plugins.cloud.save-bar.discard']").ClickAsync();
                await page.Locator("[data-ui-id='admin.plugins.cloud.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
                await CaptureCloudStoreAsync(page, variant);

                // The free Personal licence: the terms, the internet note and the non-commercial confirmation (not confirmed).
                await page.Locator($"{section} [data-testid=plugin-cloud-free]").First.ClickAsync();
                const string free = "dialog[data-testid=plugin-cloud-free-dialog]";
                await page.Locator($"{free} [data-testid=plugin-cloud-terms]").WaitForAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/cloud-free-license", free, new Regions
                {
                    { "internet", "[data-testid=plugin-cloud-free-internet]" },
                    { "terms", "[data-testid=plugin-cloud-terms]" },
                    { "non-commercial", "label:has([data-testid=plugin-cloud-non-commercial])" },
                    { "confirm", "[data-testid=plugin-cloud-free-confirm]" },
                });
                await page.Locator("[data-ui-id='admin.plugins.cloud.free-license.cancel']").ClickAsync();
                await page.Locator(free).WaitForAsync(new() { State = WaitForSelectorState.Hidden });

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
            });
            shots.Save();
        }
    }
}
