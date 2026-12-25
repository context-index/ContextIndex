// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.Playwright;

namespace ContextIndex.Showcase.Docs;

// Plugins: declared permissions (plugin API 1.6) on a host of their own.
public sealed partial class DocsPartC
{
    /// <summary>
    /// The manifest of the stand-in plugin: a connector to a self-hosted search service (a network endpoint whose address the administrator
    /// enters) that checks for updates on a fixed host, takes an optional API key and may start a local search service.
    /// </summary>
    private const string PermissionsStandInManifest = """
        {
          "schemaVersion": 1, "id": "example.search-connector", "name": "Search service connector (example)", "version": "1.0.0",
          "description": "Sends the indexed projects to a search service and queries it.",
          "publisher": { "name": "Example Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.9.0" }, "capabilities": [ "content-analyzer", "vector-search" ],
          "pricing": { "model": "paid" },
          "activation": { "requiresRestart": false },
          "permissions": {
            "network": [
              { "endpoint": "search", "displayName": "Search service", "exampleAddress": "http://localhost:8080", "schemes": [ "http", "https" ],
                "purpose": "Sends the indexed content and queries it." },
              { "host": "api.github.com", "purpose": "Checks for new releases of the plugin.", "optional": true }
            ],
            "credentials": [ { "name": "search-api-key", "displayName": "Search service API key", "purpose": "Sent as the api-key header.", "optional": true } ],
            "capabilities": [ { "name": "process.start", "purpose": "Starts a local search service when none is running.", "optional": true } ]
          }
        }
        """;

    /// <summary>
    /// The permission panel of a plugin card, the address dialog of a network endpoint and the permissions of the approval dialog, on a
    /// short-lived host with plugin loading enabled and a stand-in plugin folder (a compiled empty plugin with the manifest above; the
    /// plugin is never approved or loaded). Call it after the part's own host has stopped, like <see cref="CaptureCentralAsync"/>.
    /// </summary>
    private static byte[] StandInAssembly(string assemblyName, string id, string displayName)
    {
        // An entry point of its own: a plugin that is not approved is named by the constants of its assembly, not by its manifest.
        var source = $$"""
            using ContextIndex.Core.Plugins;
            public sealed class StandInPlugin : IContextIndexPlugin
            {
                public string Id => "{{id}}";
                public string DisplayName => "{{displayName}}";
                public string Version => "1.0.0";
                public void Register(IPluginRegistration registration) { }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Append(typeof(ContextIndex.Core.Plugins.IContextIndexPlugin).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(p));
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(assemblyName,
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source)], references,
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary, deterministic: true));
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        if (!result.Success) throw new InvalidOperationException("The stand-in plugin did not compile: " + string.Join("; ", result.Diagnostics));
        return output.ToArray();
    }

    public async Task CapturePluginPermissionsAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-plugin-permissions");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        var folder = Path.Combine(data, "plugins", "search-connector");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "Example.SearchConnector.dll"), StandInAssembly("Example.SearchConnector", "example.search-connector", "Search service connector (example)"));
        await File.WriteAllTextAsync(Path.Combine(folder, "contextindex-plugin.json"), PermissionsStandInManifest);
        log("Plugin permissions (fresh data directory data-plugin-permissions, stand-in plugin folder)");
        // A development host: a production one refuses the unsigned stand-in, and the approval dialog would only say so.
        await using var target = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, DocsResourceProbe.Register, new Dictionary<string, string>
        {
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:RateLimiting:AuthPermitLimit"] = "1000",
        }, "Development");
        await target.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, null);
        var state = await AdminCentralSignInAsync(browser, target);
        const string endpoint = "[data-testid=plugin-permission][data-permission-id='network:@search']";
        const string endpointDialog = "dialog:has([data-ui-id='admin.plugins.assemblies.card.permissions.endpoint-dialog'])";
        const string approveDialog = "dialog:has([data-testid=plugin-approve-dialog])";
        foreach (var variant in DocsVariant.All)
        {
            await using var context = await AdminCentralContextAsync(browser, target, variant, state);
            var page = await context.NewPageAsync();
            await GotoAsync(page, "/admin/plugins");
            await page.Locator("[data-ui-id='admin.plugins.installed.filter'][data-ui-key='all']").WaitForAsync(new() { Timeout = 60_000 });
            await SettleAsync(page);

            await GotoAsync(page, "/admin/plugins/example.search-connector");
            await DetailAsync(page, variant, "plugins/detail", "[data-ui-id='admin.plugins.detail']", new Regions
            {
                { "status", "[data-ui-id='admin.plugins.detail.status']" },
                { "tabs", "[data-ui-id='admin.plugins.detail.tabs']" },
            }, pad: PanelPad);
            await DetailAsync(page, variant, "plugins/detail-where", "[data-ui-id='admin.plugins.detail.where']", new Regions(), pad: PanelPad);
            // "Usage statistics per plugin" (the table needs an installed plugin): the switch of every plugin and whether the next report
            // includes it.
            if (shots.Wanted("usage-statistics/plugin-sharing"))
            {
                await GotoAsync(page, "/admin/usage-statistics");
                await page.Locator("[data-testid=usage-plugin-sharing-table]").WaitForAsync(new() { Timeout = 60_000 });
                await SettleAsync(page);
                await DetailAsync(page, variant, "usage-statistics/plugin-sharing", "[data-testid=usage-plugin-sharing]", new Regions
                {
                    { "table", "[data-testid=usage-plugin-sharing-table]" },
                    { "state", "[data-testid=usage-plugin-sharing-state]" },
                });
                await GotoAsync(page, "/admin/plugins/example.search-connector");
            }
            // "Share this plugin's usage statistics" on the plugin's own page.
            await DetailAsync(page, variant, "plugins/detail-usage-sharing", "[data-ui-id='admin.plugins.detail.usage']", new Regions
            {
                { "switch", "[data-ui-id='admin.plugins.detail.usage-sharing.switch']" },
            }, pad: PanelPad);
            await GotoAsync(page, "/admin/plugins");

            // Plugin assemblies: the compact row of the installed, not yet approved plugin, the hint above the list, its details and the
            // greyed-out entry under Extension points (the stand-in declares vector-search).
            await page.GetByTestId("plugin-installed-search").FillAsync("example.search-connector");
            await DetailAsync(page, variant, "plugins/installed-list", "[data-testid=plugin-list]", new Regions
            {
                { "toolbar", "[data-ui-id='admin.plugins.assemblies.toolbar']" },
                { "build", "[data-ui-id='admin.plugins.assemblies.card.builds']" },
                { "row", "[data-testid=plugin-card]" },
                { "status", "[data-ui-id='admin.plugins.assemblies.card.status']" },
                { "approve", "[data-testid=plugin-card] [data-testid=plugin-approve]" },
                { "menu", "[data-testid=plugin-card] [data-testid=plugin-actions]" },
                { "usage-sharing", "[data-testid=plugin-card] [data-ui-id='admin.plugins.assemblies.card.usage-sharing.switch']" },
            }, pad: PanelPad);
            await GuardAsync($"plugins/installed-menu [{variant}]", async () =>
            {
                await page.Locator("[data-testid=plugin-card] [data-testid=plugin-actions]").ClickAsync();
                await page.Locator("[data-ui-id='admin.plugins.assemblies.card.actions.details']").WaitForAsync();
                await DetailAsync(page, variant, "plugins/installed-menu", "[role=menu]:has([data-ui-id='admin.plugins.assemblies.card.actions.details'])");
                await page.Keyboard.PressAsync("Escape");
            });
            // Removing a plugin: the dialog that lists the data it keeps (nothing selected; cancelled, the plugin stays for the next captures).
            await GuardAsync($"plugins/uninstall-dialog [{variant}]", async () =>
            {
                await page.Locator("[data-testid=plugin-card] [data-testid=plugin-actions]").ClickAsync();
                await page.Locator("[data-testid=plugin-uninstall]").ClickAsync();
                await page.Locator("[data-ui-id='admin.plugins.uninstall-dialog']").WaitForAsync();
                await page.Locator("[data-testid=plugin-uninstall-submit]:not([disabled])").WaitForAsync();
                await DetailAsync(page, variant, "plugins/uninstall-dialog", "[data-testid=plugin-uninstall-dialog]");
                await page.Keyboard.PressAsync("Escape");
            });
            await page.Locator("[data-ui-id='admin.plugins.installed.filter'][data-ui-key='built-in']").ClickAsync();
            await page.GetByTestId("plugin-installed-search").FillAsync("ML");
            await DetailAsync(page, variant, "plugins/installed-built-in", "[data-testid=plugin-list]", new Regions
            {
                { "filter", "[data-ui-id='admin.plugins.installed.filter'][data-ui-key='built-in']" },
                { "component", "[data-ui-id='admin.plugins.installed.built-in']" },
                { "settings", "[data-ui-id='admin.plugins.installed.built-in.open']" },
            }, pad: PanelPad);
            await page.Locator("[data-ui-id='admin.plugins.installed.filter'][data-ui-key='all']").ClickAsync();
            await page.GetByTestId("plugin-installed-search").FillAsync("example.search-connector");
            await DetailAsync(page, variant, "plugins/approve-pending", "[data-testid=plugin-approve-pending]", new Regions
            {
                { "open", "[data-ui-id='admin.plugins.attention.action']" },
            }, pad: PanelPad);
            var previousViewport = page.ViewportSize!;
            await page.SetViewportSizeAsync(390, 844);
            await SettleAsync(page);
            await DetailAsync(page, variant, "plugins/overview", "[data-ui-id='admin.plugins.installed']", new Regions(), pad: PanelPad);
            await DetailAsync(page, variant, "plugins/attention", "[data-ui-id='admin.plugins.attention']", new Regions(), pad: PanelPad);
            await page.SetViewportSizeAsync(previousViewport.Width, previousViewport.Height);
            await GotoAsync(page, "/admin/plugins/example.search-connector?tab=technical");
            await page.Locator("[data-testid=plugin-details]").WaitForAsync();
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "plugins/installed-details", "[data-testid=plugin-details]", new Regions
            {
                { "hash", "[data-testid=plugin-sha256]" },
                { "path", ".ci-facts > div:has(> dd > span[dir=ltr])" },
            }, pad: PanelPad);
            await GotoAsync(page, "/admin/plugins/example.search-connector?tab=permissions");
            await DetailAsync(page, variant, "plugins/permissions", "[data-testid=plugin-permissions]", new Regions
            {
                { "summary", "[data-testid=plugin-permissions-summary]" },
                { "endpoint", endpoint },
                { "host", "[data-testid=plugin-permission][data-permission-id='network:api.github.com']" },
                { "credential", "[data-testid=plugin-permission][data-permission-id='credential:search-api-key']" },
                { "capability", "[data-testid=plugin-permission][data-permission-id='capability:process.start']" },
            }, pad: PanelPad);

            // Granting the endpoint asks for the address of the search service.
            await page.Locator($"{endpoint} [data-testid=plugin-permission-grant]").ClickAsync();
            await page.Locator("[data-testid=plugin-endpoint-address-input]").FillAsync("http://search.internal:8080");
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "plugins/permission-endpoint", endpointDialog, new Regions
            {
                { "hint", ".ci-dialog-body p.ci-small" },
                { "address", ".ci-field:has([data-testid=plugin-endpoint-address-input])" },
                { "grant", "[data-testid=plugin-endpoint-save]" },
            });
            await page.Locator($"{endpointDialog} .ci-dialog-foot button.ci-btn-secondary").ClickAsync();

            // A stored credential can be removed again, after a confirmation (the value is entered and removed, so the next variant starts without one).
            await GuardAsync($"plugins/credential-remove [{variant}]", async () =>
            {
                await page.Locator("[data-testid=plugin-credential-set]").First.ClickAsync();
                await page.Locator("[data-testid=plugin-credential-value]").FillAsync("documentation-key");
                await page.Locator("[data-testid=plugin-credential-save]").ClickAsync();
                await page.Locator("[data-testid=plugin-credential-remove]").First.ClickAsync();
                var confirm = page.Locator("dialog[open]").Last;
                await confirm.WaitForAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/credential-remove", "dialog[open] >> nth=-1");
                await confirm.Locator(".ci-dialog-foot button").Last.ClickAsync();
                await page.Locator("[data-testid=plugin-credential-remove]").WaitForAsync(new() { State = WaitForSelectorState.Detached });
            });

            // The approval dialog lists what the plugin asks for, with the endpoint's address.
            await page.Locator("[data-testid=plugin-approve]").First.ClickAsync();
            await page.Locator("[data-testid=plugin-approve-permissions]").WaitForAsync();
            await page.Locator("[data-testid=plugin-approve-endpoint-address]").FillAsync("http://search.internal:8080");
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "plugins/approve-permissions", approveDialog, new Regions
            {
                { "permissions", "[data-testid=plugin-approve-permissions]" },
                { "endpoint", ".ci-field:has([data-testid=plugin-approve-endpoint-address])" },
                { "confirm", "[data-testid=plugin-approve-confirm]" },
            });
            await DetailAsync(page, variant, "plugins/approval-review", "[data-ui-id='admin.plugins.approve-dialog']", new Regions
            {
                { "permissions", "[data-testid=plugin-approve-permissions]" },
                { "technical", "[data-ui-id='admin.plugins.approve-dialog.technical']" },
            });
            await page.Keyboard.PressAsync("Escape");
            await CapturePluginFeaturesAsync(page, variant);
        }

        // The licence panel of a free plugin (the state of its free licence), with a second stand-in added after the captures above.
        var free = Path.Combine(data, "plugins", "free");
        Directory.CreateDirectory(free);
        await File.WriteAllBytesAsync(Path.Combine(free, "Example.Free.dll"), StandInAssembly("Example.Free", "example.free", "Free plugin (example)"));
        await File.WriteAllTextAsync(Path.Combine(free, "contextindex-plugin.json"), FreeStandInManifest);
        foreach (var variant in DocsVariant.All)
        {
            await using var context = await AdminCentralContextAsync(browser, target, variant, state);
            var page = await context.NewPageAsync();
            await GotoAsync(page, "/admin/plugins/example.free?tab=licence");
            const string panel = "[data-ui-id='admin.plugins.assemblies.card.license']";
            await page.Locator($"{panel} [data-testid=plugin-license-free]:not([data-state=loading])").WaitForAsync(new() { Timeout = 60_000 });
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "plugins/free-licence", panel, new Regions
            {
                { "state", "[data-ui-id='admin.plugins.assemblies.card.license.free']" },
            }, pad: PanelPad);
        }
    }

    /// <summary>The manifest of the free stand-in plugin of <c>plugins/free-licence</c>.</summary>
    private const string FreeStandInManifest = """
        {
          "schemaVersion": 1, "id": "example.free", "name": "Free plugin (example)", "version": "1.0.0",
          "description": "A free plugin.",
          "publisher": { "name": "Example Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.9.0" }, "capabilities": [ "content-analyzer" ],
          "pricing": { "model": "free" },
          "activation": { "requiresRestart": false }
        }
        """;
}
