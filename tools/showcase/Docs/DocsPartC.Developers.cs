// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Plugins.Data;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.Security.OAuth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

// Integrations and MCP, API docs, API access, OAuth clients, plugins, updates, anonymous usage statistics.
public sealed partial class DocsPartC
{
    /// <summary>Name of the key created through the page for the "API key created" dialog (revoked right after each capture).</summary>
    private const string ShownSecretKeyName = "Release dashboard";

    /// <summary>The client id of the self-registered (dynamic) OAuth client, for its consent page.</summary>
    private string? dynamicClientId;

    /// <summary>
    /// API keys of the administrator (scoped and used, unscoped and never used, expired), OAuth clients (two registered by the administrator,
    /// one self-registered through dynamic client registration), a trusted plugin publisher key (a real ECDSA P-256 key generated here) and a
    /// plugin's data store entries (<see cref="SeedPluginDataAsync"/>).
    /// No plugin package is installed: none is published, and the page shows exactly that state.
    /// </summary>
    private async Task SeedDevelopersAsync()
    {
        string? usedSecret = null;
        await host.WithScopeAsync(async sp =>
        {
            var keys = sp.GetRequiredService<ApiKeyService>();
            var ci = await keys.CreateAsync(scope, "CI pipeline (read-only)", ["eshop", "spring-petclinic"], 90, null, CancellationToken.None);
            usedSecret = ci.Secret;
            await keys.CreateAsync(scope, "Docs search script", null, null, null, CancellationToken.None);
            var expired = await keys.CreateAsync(scope, "Old deploy check", ["gin"], 30, null, CancellationToken.None);
            // An expired key: the service only accepts future expiry dates, so the date is moved into the past directly.
            var db = sp.GetRequiredService<IIdentityDb>();
            var entity = await db.ApiKeys.FirstAsync(k => k.Id == expired.Key.Id);
            entity.ExpiresAt = DateTimeOffset.UtcNow.AddDays(-3);
            await db.SaveChangesAsync(CancellationToken.None);
        });
        // One real request with the CI key: its "Last used" column shows a time instead of "Never used".
        using (var http = new HttpClient { BaseAddress = host.BaseUri })
        {
            http.DefaultRequestHeaders.Add("X-Api-Key", usedSecret);
            using var response = await http.GetAsync("/api/v1/projects");
            if (!response.IsSuccessStatusCode) log($"  API key request: HTTP {(int)response.StatusCode}");
        }

        await host.WithScopeAsync(async sp =>
        {
            var clients = sp.GetRequiredService<OAuthClientService>();
            await clients.CreateAsync(scope, new OAuthClientRequest("vscode-mcp", "VS Code (MCP)", ["http://127.0.0.1:33418/callback", "https://vscode.dev/redirect"]),
                CancellationToken.None);
            await clients.CreateAsync(scope, new OAuthClientRequest(null, "Team MCP client", ["http://127.0.0.1/callback"]), CancellationToken.None);
            var selfRegistered = await clients.RegisterDynamicAsync(new OAuthClientRequest(null, "Desktop MCP client", ["http://localhost:6274/oauth/callback"]),
                CancellationToken.None);
            dynamicClientId = selfRegistered.ClientId;
        });

        await SeedPluginDataAsync();
    }

    /// <summary>The plugin id whose data store the plugin data section shows (written through the real data store service, as the plugin would).</summary>
    private const string ShownDataPlugin = "acme.agent-memory";

    /// <summary>
    /// Plugin data (plugin API 1.6): a plugin's memory entries for two projects and plugin-wide settings, one collection with a retention,
    /// written through the host's data store service exactly as the plugin would (no plugin package is installed; the data stays after it).
    /// </summary>
    private async Task SeedPluginDataAsync()
    {
        var store = host.Services.GetRequiredService<PluginDataService>().For(ShownDataPlugin);
        await store.PutAsync(PluginDataWrite.Json(new PluginDataKey("settings", "defaults"), new { summaryLength = 400, language = "en" }), CancellationToken.None);
        foreach (var (project, notes) in new[] { ("eshop", 12), ("spring-petclinic", 5) })
            for (var i = 1; i <= notes; i++)
                await store.PutAsync(PluginDataWrite.Json(new PluginDataKey("memory", $"agent/review/{i}", project),
                    new { note = $"Review note {i}", files = new[] { "src/Program.cs" } }) with { Tags = ["review"] }, CancellationToken.None);
        await store.PutAsync(PluginDataWrite.Binary(new PluginDataKey("baselines", "rules-2026-11", "eshop"), new byte[48 * 1024], "application/octet-stream"),
            CancellationToken.None);
        await store.SetCollectionRetentionAsync("memory", TimeSpan.FromDays(90), CancellationToken.None);
    }

    private async Task CaptureDevelopersAsync(IPage page, DocsVariant variant)
    {
        await CaptureIntegrationsAsync(page, variant);
        await CaptureApiDocsAsync(page, variant);
        await CaptureApiAccessAsync(page, variant);
        await CaptureOAuthClientsAsync(page, variant);
        await CapturePluginsAsync(page, variant);
        await CaptureAiModelsAsync(page, variant);
        await CaptureUpdatesAsync(page, variant);
        await CaptureUsageStatisticsAsync(page, variant);
        await CapturePluginUiAsync(page, variant);
        await CaptureLicenseAsync(page, variant);
    }

    // ------------------------------------------------------------------ License (/license)

    /// <summary>The licence page: the summary card with the version, the note that English is binding, and the licence text below.</summary>
    private async Task CaptureLicenseAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/license");
        await page.Locator("[data-testid=lic-summary]").WaitForAsync();
        await SettleAsync(page);
        var regions = new Regions { { "summary", "[data-testid=lic-summary]" } };
        // The note that only the English text is binding exists in the other languages only.
        if (await page.Locator("[data-testid=lic-english-note]").CountAsync() > 0) regions.Add("english", "[data-testid=lic-english-note]");
        regions.Add("text", "[data-testid=lic-text-section]");
        await PageAsync(page, variant, "license/page", "/license", regions, until: "[data-testid=lic-text-section]", below: 0, fade: true);
    }

    // ------------------------------------------------------------------ Integrations & MCP (/developers)

    private async Task CaptureIntegrationsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/developers?tab=local");
        await page.Locator("[data-testid=tool-directory]").WaitForAsync();
        await PageAsync(page, variant, "developers/page", "/developers", new Regions
        {
            { "read-only", "[data-testid=tools-read-only]" },
            { "transport", ".ci-connect-card" },
            { "tools", "[data-testid=tool-directory]" },
        }, until: "[data-testid=tool-directory]", below: 40, fade: true);

        // Local (stdio): the client choice and the three steps.
        // The transport switch is now a sibling of the card. Frame both at the published portrait width.
        await using var frame = await page.Locator(".ci-connect-card").EvaluateHandleAsync("""
            card => {
                const tabs = card.closest('.ci-page').querySelector('[role=tablist]');
                const frame = card.cloneNode(true);
                frame.dataset.docsLocal = '';
                frame.style.width = '452px';
                const switcher = tabs.cloneNode(true);
                switcher.style.marginBlockEnd = '18px';
                frame.prepend(switcher);
                frame.querySelector('.ci-steps').style.marginBlock = '18px';
                tabs.before(frame);
                return frame;
            }
            """);
        await DetailAsync(page, variant, "developers/local", "[data-docs-local]", new Regions
        {
            { "client", ".ci-cluster:has(> .ci-segmented)" },
            { "cli", ".ci-steps > li:nth-child(1)" },
            { "register", ".ci-steps > li:nth-child(2)" },
            { "verify", ".ci-steps > li:nth-child(3)" },
            { "data-dir", ":scope > .ci-help" },
        });

        await frame.EvaluateAsync("e => e.remove()");

        // Remote (HTTP): the endpoint, the client choice and the steps.
        await page.Locator("[role=tablist] [role=tab]").Nth(1).ClickAsync();
        await page.Locator("[data-testid=mcp-endpoint]").WaitForAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "developers/remote", ".ci-connect-card", new Regions
        {
            { "endpoint", ".ci-endpoint" },
            { "client", ".ci-cluster:has(.ci-segmented)" },
            { "key", ".ci-steps > li:nth-child(1)" },
            { "register", ".ci-steps > li:nth-child(2)" },
        });

        await DetailAsync(page, variant, "developers/credentials", "[data-testid=mcp-credentials]", new Regions
        {
            { "keys", ".ci-creds" },
            { "links", ".ci-section-foot" },
        });
        await page.Locator("[data-ui-id='developers.tab.api']").ClickAsync();
        await DetailAsync(page, variant, "developers/http-api", "[data-testid=http-api]", new Regions
        {
            { "base-url", ".ci-endpoint:has([data-testid=api-endpoint])" },
            { "docs-url", ".ci-endpoint:has([data-testid=api-docs-url])" },
            { "key-hint", "[data-testid=api-key-hint]" },
            { "buttons", ".ci-section-body > .ci-cluster" },
        });
        await page.Locator("[data-ui-id='developers.tab.local']").ClickAsync();
        await DetailAsync(page, variant, "developers/tab-local", "[role=tabpanel][aria-labelledby='developers-local']");
        await page.Locator("[data-ui-id='developers.tab.remote']").ClickAsync();
        await DetailAsync(page, variant, "developers/tab-remote", "[role=tabpanel][aria-labelledby='developers-remote']");
        await page.Locator("[data-ui-id='developers.tab.cli']").ClickAsync();
        await DetailAsync(page, variant, "developers/tab-cli", "[role=tabpanel][aria-labelledby='developers-cli']");
        await page.Locator("[data-ui-id='developers.tab.api']").ClickAsync();
        await DetailAsync(page, variant, "developers/tab-api", "[role=tabpanel][aria-labelledby='developers-api']");
    }

    // ------------------------------------------------------------------ API docs (/api/docs: Scalar, not a Blazor page)

    private async Task CaptureApiDocsAsync(IPage page, DocsVariant variant)
    {
        await page.GotoAsync("/api/docs");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.GetByText("ContextIndex API").First.WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page, 1500);
        await PageAsync(page, variant, "api-docs/page", "/api/docs", until: "text=ContextIndex API", below: 760, fade: true);
    }

    // ------------------------------------------------------------------ API access (/account/api-keys)

    private async Task CaptureApiAccessAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/account/api-keys");
        await page.Locator("[data-testid=api-key-list] tbody tr").First.WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "api-access/page", "/account/api-keys", new Regions
        {
            { "create", "[data-testid=create-api-key]" },
            { "list", "[data-testid=api-key-list]" },
        });
        await DetailAsync(page, variant, "api-access/list", "[data-testid=api-key-list]", new Regions
        {
            { "toggles", ".ci-section-actions" },
            { "prefix", "tbody tr:first-child td:first-child .ci-merge-md" },
            { "projects", "tbody tr:first-child td:nth-child(3)" },
            { "status", "tbody tr:first-child td:nth-last-child(2)" },
            { "revoke", "tbody tr:first-child td.ci-actions .ci-row-actions-inline button" },
        });

        // The form filled in, then the one-time secret of the new key.
        await page.Locator("#key-name").FillAsync(ShownSecretKeyName);
        await page.Locator("#key-project-ids input[type=checkbox]").First.CheckAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "api-access/create", "[data-testid=create-api-key]", new Regions
        {
            { "name", ".ci-field:has(#key-name)" },
            { "projects", "#key-project-ids" },
            { "expiry", ".ci-field:has(#key-expires-in-days)" },
            { "create", "button.ci-btn-primary" },
        });
        await page.Locator("[data-testid=create-api-key] button.ci-btn-primary").ClickAsync();
        var dialog = page.Locator("dialog[data-testid=api-key-secret]");
        await dialog.Locator("[data-testid=api-key-secret-value]").WaitForAsync();
        await SettleAsync(page, 400);
        await DetailAsync(page, variant, "api-access/secret", "dialog[data-testid=api-key-secret]", new Regions
        {
            { "warning", ".ci-callout" },
            { "secret", "[data-testid=api-key-secret-value]" },
            { "copy", ".ci-dialog-foot > :first-child" },
            { "stored", ".ci-dialog-foot button.ci-btn-primary" },
        });
        await dialog.Locator(".ci-dialog-foot button.ci-btn-primary").ClickAsync();
        // Revoke it again, so the lists of the next language and theme look the same (revoked keys are hidden by default).
        await host.WithScopeAsync(async sp =>
        {
            var keys = sp.GetRequiredService<ApiKeyService>();
            foreach (var key in (await keys.ListAsync(scope, false, CancellationToken.None)).Where(k => k.Name == ShownSecretKeyName && k.RevokedAt is null))
                await keys.RevokeAsync(scope, key.Id, CancellationToken.None);
        });
    }

    // ------------------------------------------------------------------ OAuth clients (/admin/oauth-clients) and the consent page

    private async Task CaptureOAuthClientsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/oauth-clients");
        await page.Locator(".ci-oauth-grid tbody tr").First.WaitForAsync();
        await SettleAsync(page);
        const string clients = ".ci-oauth-grid > section";
        const string connection = ".ci-oauth-grid > .ci-stack > section:nth-child(2)";
        await PageAsync(page, variant, "oauth-clients/page", "/admin/oauth-clients", new Regions
        {
            { "form", "[data-testid=oauth-client-form]" },
            { "connection", connection },
            { "clients", clients },
        });
        await DetailAsync(page, variant, "oauth-clients/form", "[data-testid=oauth-client-form]", new Regions
        {
            { "display-name", ".ci-field:has(#oauth-display-name)" },
            { "client-id", ".ci-field:has(#oauth-client-id)" },
            { "redirect-uris", ".ci-field:has(#oauth-redirect-uris)" },
            { "save", "button.ci-btn-primary" },
        });
        await DetailAsync(page, variant, "oauth-clients/connection", connection, new Regions
        {
            { "mcp-url", ".ci-codeblock >> nth=0" },
            { "metadata", ".ci-codeblock >> nth=1" },
            { "dcr", ".ci-callout" },
        });
        await DetailAsync(page, variant, "oauth-clients/list", clients, new Regions
        {
            { "dynamic", "tbody .ci-badge" },
            { "client-id", "tbody tr:first-child td:first-child .ci-cell-sub" },
            { "redirect-uris", "tbody tr:first-child td:nth-child(2)" },
            { "actions", "tbody tr:first-child td.ci-actions .ci-cluster" },
        });

        // The consent page a user sees when a client signs in (a static page): a registered client, then the self-registered one.
        await page.GotoAsync("/account/consent?client_id=vscode-mcp&redirect_uri=" + Uri.EscapeDataString("http://127.0.0.1:33418/callback") +
                             "&response_type=code&scope=" + Uri.EscapeDataString("contextindex.read openid profile offline_access"));
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettleAsync(page);
        await DetailAsync(page, variant, "oauth-clients/consent", ".ci-auth-card", new Regions
        {
            { "client", "p.ci-break" },
            { "scopes", ".ci-consent-scopes" },
            { "read-only", ".ci-callout-success" },
            { "decision", ".ci-consent-actions" },
        });
        if (dynamicClientId is { } id)
        {
            await page.GotoAsync("/account/consent?client_id=" + Uri.EscapeDataString(id) + "&redirect_uri=" +
                                 Uri.EscapeDataString("http://localhost:6274/oauth/callback") + "&response_type=code&scope=" + Uri.EscapeDataString("contextindex.read"));
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await SettleAsync(page);
            await DetailAsync(page, variant, "oauth-clients/consent-dynamic", ".ci-auth-card", new Regions
            {
                { "warning", ".ci-callout-warning" },
            });
        }
    }

    // ------------------------------------------------------------------ Plugins (/admin/plugins)

    private async Task CapturePluginsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/plugins");
        await page.Locator("[data-ui-id='admin.plugins.tabs']").WaitForAsync();
        await PageAsync(page, variant, "plugins/page", "/admin/plugins", new Regions
        {
            { "tabs", "[data-ui-id='admin.plugins.tabs']" },
            { "assemblies", "[data-testid=plugin-list]" },
        });
        await DetailAsync(page, variant, "plugins/tabs", "[data-ui-id='admin.plugins.tabs']");
        await page.GetByTestId("plugin-upload-open").ClickAsync();
        await DetailAsync(page, variant, "plugins/install-unavailable", "[data-testid=plugin-install]");
        await page.Keyboard.PressAsync("Escape");
        await CapturePluginStoreAsync(page, variant);
        await GotoAsync(page, "/admin/plugins/settings");
        await DetailAsync(page, variant, "plugins/approval-records", "[data-ui-id='admin.plugins.approvals']");
        await DetailAsync(page, variant, "plugins/approval-help", "[data-ui-id='admin.plugins.settings.approval-help']");
        var days = page.Locator("#plugin-license-warning-days");
        await days.FillAsync(await days.InputValueAsync() == "12" ? "13" : "12");
        await DetailAsync(page, variant, "plugins/license-settings-save-bar", "[data-ui-id='admin.plugins.licenses.settings.save-bar']");
        await page.Locator("[data-ui-id='admin.plugins.licenses.settings.save-bar.discard']").ClickAsync();
        await page.Locator("[data-ui-id='admin.plugins.licenses.settings.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await GuardAsync($"plugins/license-settings-account [{variant}]", async () =>
        {
            await page.Locator("[data-ui-id='admin.plugins.licenses.settings.email-rule']").SelectOptionAsync("specific-user");
            await page.Locator("[data-ui-id='admin.plugins.licenses.settings.user']").WaitForAsync();
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "plugins/license-settings-account", ".ci-section:has([data-ui-id='admin.plugins.licenses.settings.user'])", pad: PanelPad);
            await page.Locator("[data-ui-id='admin.plugins.licenses.settings.save-bar.discard']").ClickAsync();
            await page.Locator("[data-ui-id='admin.plugins.licenses.settings.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        });
        await DetailAsync(page, variant, "plugins/settings", "[data-ui-id='admin.plugins.settings']");
        await DetailAsync(page, variant, "plugins/loading", "[data-testid=plugin-loading]", new Regions
        {
            { "state", ".ci-status" },
            { "how-to", "[data-testid=plugin-loading-disabled]" },
            { "variable", ".ci-codeblock" },
            { "approved-hashes", ".ci-section-body > p.ci-small" },
            { "directory", ".ci-section-body > .ci-stack" },
        });
        await GotoAsync(page, "/admin/settings#code-extensions");
        await DetailAsync(page, variant, "settings/code-extensions", "[data-ui-id='admin.settings.code-extensions']");
        await DetailAsync(page, variant, "plugins/analyzers", "[data-testid=analyzer-registry]");

        if (shots.Wanted("ai-models/device-pool") || shots.Wanted("ai-models/device-pool-selection") || shots.Wanted("ai-models/device-pool-save-bar"))
        {
            // The device selection exists only with a device-pool scheduler: the example one, chosen as the embedding scheduler meanwhile.
            var scheduler = await UseEmbeddingSchedulerAsync(DocsDevicePool.SchedulerId);
            DocsDevicePool.Enabled = true;
            try
            {
                await GotoAsync(page, "/admin/ai-models#hardware");
                await page.Locator("[data-testid=device-pool-all]").WaitForAsync(new() { Timeout = 60_000 });
                await SettleAsync(page);
                await DetailAsync(page, variant, "ai-models/device-pool", "[data-ui-id='admin.ai-models.hardware.device-pool']");
                await page.GetByTestId("device-pool-all").ClickAsync();
                // "Use all suitable devices" off: every device has its own check box.
                await page.Locator("[data-ui-id='admin.ai-models.hardware.device-pool.save-bar']").WaitForAsync();
                await DetailAsync(page, variant, "ai-models/device-pool-selection", "[data-ui-id='admin.ai-models.hardware.device-pool']", new Regions
                {
                    { "all", "label:has([data-ui-id='admin.ai-models.hardware.device-pool.all-devices'])" },
                    { "devices", "[data-testid=device-pool-devices]" },
                });
                await DetailAsync(page, variant, "ai-models/device-pool-save-bar", "[data-ui-id='admin.ai-models.hardware.device-pool.save-bar']");
                await page.Locator("[data-ui-id='admin.ai-models.hardware.device-pool.save-bar.discard']").ClickAsync();
            }
            finally
            {
                DocsDevicePool.Enabled = false;
                await UseEmbeddingSchedulerAsync(scheduler);
            }
        }
        await GotoAsync(page, "/admin/ai-models#hardware");
        // GPU acceleration without an acceleration pack: the hint where to get one, and every GPU of this machine on the built-in provider.
        await page.Locator("[data-testid=plugin-acceleration] [data-testid=plugin-acceleration-effective]").First.WaitForAsync();
        // No focus outline of the navigation on the card's heading.
        await page.EvaluateAsync("() => document.activeElement?.blur()");
        await DetailAsync(page, variant, "plugins/acceleration", "[data-testid=plugin-acceleration]", new Regions
        {
            { "refresh", "[data-testid=plugin-acceleration-refresh]" },
            { "none", "[data-testid=plugin-acceleration-none]" },
            { "provider", "[data-testid=plugin-acceleration-select]" },
            { "effective", "[data-testid=plugin-acceleration-effective]" },
        });
        await CapturePluginDataAsync(page, variant);
        await CapturePluginVersionLockstepAsync(page, variant);
        await CapturePluginCatalogLockedAsync(page, variant);
    }

    /// <summary>The plugin stand-ins of the compatibility and catalog screenshots (<see cref="DocsPluginStandIns"/>), on the main host.</summary>
    private DocsPluginStandIns PluginStandIns => pluginStandIns ??= new(host.Services);
    private DocsPluginStandIns? pluginStandIns;

    /// <summary>
    /// The plugin catalog settings locked by the configuration (ContextIndex:Plugins:Catalog:Url / :Enabled): the read-only switch and address
    /// with the note why. The configuration is a stand-in's, set only around this capture (the page is loaded again without it).
    /// </summary>
    private async Task CapturePluginCatalogLockedAsync(IPage page, DocsVariant variant)
    {
        const string name = "plugins/catalog-locked";
        if (!shots.Wanted(name) || !variant.Takes(name)) return;
        await GuardAsync($"{name} [{variant}]", () => PluginStandIns.WithLockedCatalogAsync(async () =>
        {
            await GotoAsync(page, "/admin/plugins/settings");
            const string locked = "[data-testid=plugin-catalog-locked]";
            await page.Locator(locked).WaitForAsync();
            await page.Locator("[data-testid=plugin-catalog]").ScrollIntoViewIfNeededAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, name, "[data-testid=plugin-catalog-settings]", new Regions
            {
                { "enabled", "label:has([data-testid=plugin-catalog-enabled])" },
                { "url", ".ci-field:has([data-testid=plugin-catalog-url])" },
                { "note", locked },
            });
        }));
        await GotoAsync(page, "/admin/plugins/settings");
    }

    /// <summary>Administration → Plugins → Plugin data: the usage per plugin, the details per project and collection, the quota dialog.</summary>
    private async Task CapturePluginDataAsync(IPage page, DocsVariant variant)
    {
        const string section = "section[data-testid=plugin-data]";
        await GotoAsync(page, "/admin/plugins/settings");
        await page.Locator("[data-testid=plugin-data-row]").First.WaitForAsync(new() { Timeout = 60_000 });
        await DetailAsync(page, variant, "plugins/data", section, new Regions
        {
            { "usage", "td:has([data-testid=plugin-data-usage])" },
            { "state", "[data-testid=plugin-data-state]" },
            { "actions", "td.ci-actions" },
        });
        await page.Locator($"[data-ui-id='admin.plugins.data.plugin.projects'][data-ui-key='{ShownDataPlugin}']").ClickAsync();
        await page.Locator("[data-testid=plugin-data-details]").WaitForAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "plugins/data-details", "[data-testid=plugin-data-details]", new Regions
        {
            { "projects", "[data-testid=plugin-data-project]" },
            { "collections", "[data-testid=plugin-data-collections]" },
        });
        await page.Locator($"[data-ui-id='admin.plugins.data.plugin.quota'][data-ui-key='{ShownDataPlugin}']").ClickAsync();
        await page.Locator("[data-testid=plugin-data-quota-dialog]").WaitForAsync();
        await SettleAsync(page, 300);
        const string dialog = "dialog[data-testid=plugin-data-quota-dialog]";
        await DetailAsync(page, variant, "plugins/data-quota-dialog", dialog, new Regions
        {
            { "defaults", "[data-testid=plugin-data-quota-defaults]" },
            { "use-defaults", "label:has([data-testid=plugin-data-quota-default])" },
            { "save", "[data-testid=plugin-data-quota-save]" },
        });
        await page.Locator($"{dialog} .ci-dialog-foot button.ci-btn-secondary").ClickAsync();
    }

    /// <summary>
    /// The real compatibility of first-party plugins: the section "Plugins for this ContextIndex version" (tested, untested or not compatible
    /// after an update, the offered versions, keep running untested and the consented download), the untested note of the store detail and the
    /// "not compatible" dialog that Install of an incompatible catalog plugin opens. Each state is a stand-in (<see cref="DocsPluginStandIns"/>)
    /// on only around its own capture; a state that does not appear fails the capture (recorded), the others go on.
    /// </summary>
    private async Task CapturePluginVersionLockstepAsync(IPage page, DocsVariant variant)
    {
        bool Takes(string name) => shots.Wanted(name) && variant.Takes(name);

        // An installed first-party plugin built for an older ContextIndex: compatible and untested.
        if (Takes("plugins/host-version"))
        {
            await GuardAsync($"plugins/host-version [{variant}]", () => PluginStandIns.WithUntestedPluginAsync(async () =>
            {
                await GotoAsync(page, "/admin/plugins");
                var section = page.Locator("[data-testid=plugin-host-version]");
                await section.WaitForAsync();
                await section.ScrollIntoViewIfNeededAsync();
                await SettleAsync(page);
                await DetailAsync(page, variant, "plugins/host-version", "[data-testid=plugin-host-version]", new Regions
                {
                    { "hint", ".ci-help" },
                    { "update", "[data-testid=plugin-host-version-update]" },
                    { "acknowledge", "[data-ui-id='admin.plugins.host-version.acknowledge']" },
                    { "state", "[data-ui-id='admin.plugins.host-version.entry.state']" },
                });
            }));
            await GotoAsync(page, "/admin/plugins");
        }

        // A compatible plugin not tested with this version: its store detail explains that it runs and that an update is recommended.
        if (Takes("plugins/store-untested"))
        {
            await GuardAsync($"plugins/store-untested [{variant}]", () => PluginStandIns.WithCatalogAsync(async () =>
            {
                await GotoAsync(page, "/admin/plugins/store");
                await page.Locator("[data-testid=plugin-store-card]:has([data-ui-id='admin.plugins.store.card.tested'][data-state=untested]) [data-testid=plugin-store-card-open]")
                    .First.ClickAsync();
                await page.Locator("[data-ui-id='admin.plugins.store.detail.untested']").WaitForAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/store-untested", "[data-testid=plugin-store-detail-requirements]", new Regions
                {
                    { "untested", "[data-ui-id='admin.plugins.store.detail.untested']" },
                });
            }));
            await GotoAsync(page, "/admin/plugins/store");
        }

        // An incompatible catalog plugin (it needs a newer plugin API) is installed from its detail view: Install opens the dialog.
        if (Takes("plugins/incompatible-dialog"))
        {
            await GuardAsync($"plugins/incompatible-dialog [{variant}]", () => PluginStandIns.WithCatalogAsync(async () =>
            {
                await GotoAsync(page, "/admin/plugins/store");
                await page.Locator("[data-testid=plugin-store-card][data-compatible=false] [data-testid=plugin-store-card-open]").First.ClickAsync();
                await page.Locator("[data-testid=plugin-catalog-install-incompatible]").ClickAsync();
                const string dialog = "dialog[data-testid=plugin-incompatible-dialog]";
                await page.Locator(dialog).WaitForAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/incompatible-dialog", dialog, new Regions
                {
                    { "message", "[data-testid=plugin-incompatible-message]" },
                    { "versions", "[data-testid=plugin-incompatible-versions]" },
                });
                await page.Locator("[data-testid=plugin-incompatible-close]").ClickAsync();
            }));
            await GotoAsync(page, "/admin/plugins/store");
        }
    }

    // ------------------------------------------------------------------ Updates (/admin/updates): no check is run (no network)

    private async Task CaptureUpdatesAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/updates?tab=current");
        await page.Locator("[data-ui-id='admin.updates.tab.current'][aria-selected=true]").WaitForAsync();
        await PageAsync(page, variant, "updates/tab-current", "/admin/updates?tab=current");
        await GotoAsync(page, "/admin/updates?tab=available");
        await page.Locator("[data-ui-id='admin.updates.tab.available'][aria-selected=true]").WaitForAsync();
        await PageAsync(page, variant, "updates/tab-available", "/admin/updates?tab=available");
        await GotoAsync(page, "/admin/updates?tab=history");
        await page.Locator("[data-ui-id='admin.updates.tab.history'][aria-selected=true]").WaitForAsync();
        await PageAsync(page, variant, "updates/tab-history", "/admin/updates?tab=history");
        await GotoAsync(page, "/admin/updates?tab=current");
        await page.Locator("[data-testid=update-installed]").WaitForAsync();
        await SettleAsync(page);
        await PageAsync(page, variant, "updates/page", "/admin/updates", new Regions
        {
            // The tab row as a whole: beside a single tab (between the others, under the subtitle) a longer translation leaves no free place.
            { "tabs", ".ci-tabset > [role=tablist]" },
            { "installed", "section:has([data-testid=update-installed])" },
            { "settings", "section:has([data-testid=update-enabled])" },
        });
        await page.Locator("[data-ui-id='admin.updates.settings.notify']").ClickAsync();
        await DetailAsync(page, variant, "updates/save-bar", "[data-ui-id='admin.updates.settings.save-bar']");
        await page.Locator("[data-ui-id='admin.updates.settings.save-bar.discard']").ClickAsync();
        await page.Locator("[data-ui-id='admin.updates.settings.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await DetailAsync(page, variant, "updates/settings", "section:has([data-testid=update-enabled])", new Regions
        {
            { "enable", "label:has([data-testid=update-enabled])" },
            { "notify", ".ci-form-grid > label:nth-child(2)" },
            { "channel", ".ci-field:has([data-testid=update-channel])" },
            { "interval", ".ci-form-grid > :nth-child(4)" },
        });
    }

    // ------------------------------------------------------------------ Anonymous usage statistics (/admin/usage-statistics)

    /// <summary>Chooses the embedding scheduler of the documentation host; returns the one chosen before.</summary>
    private Task<string> UseEmbeddingSchedulerAsync(string id) => host.WithScopeAsync(async sp =>
    {
        var store = sp.GetRequiredService<ContextIndex.Core.Settings.ISettingsStore>();
        var settings = await store.GetAsync();
        var before = settings.EmbeddingScheduler;
        settings.EmbeddingScheduler = id;
        await store.SaveAsync(settings, "showcase");
        return before;
    });

    private async Task CaptureUsageStatisticsAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/usage-statistics");
        if (await page.Locator("[data-testid=usage-statistics-page]").CountAsync() == 0)
        {
            log("    usage statistics: this build has no /admin/usage-statistics page; skipped");
            return;
        }
        await page.Locator("[data-testid=usage-preview]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page);
        const string settings = "section:has([data-testid=usage-statistics-explanation])";
        const string status = "section:has([data-testid=usage-status])";
        await PageAsync(page, variant, "usage-statistics/page", "/admin/usage-statistics", new Regions
        {
            { "explanation", "[data-testid=usage-statistics-explanation]" },
            { "switch", "label:has([data-testid=usage-enabled])" },
            { "status", status },
            { "preview", "section:has([data-testid=usage-preview])" },
        }, until: "[data-testid=usage-preview]", below: 40, fade: true);
        await DetailAsync(page, variant, "usage-statistics/settings", settings, new Regions
        {
            { "what", "[data-testid=usage-statistics-explanation] > div:nth-of-type(1)" },
            { "never", "[data-testid=usage-statistics-never]" },
            { "honesty", "[data-testid=usage-statistics-honesty]" },
            { "switch", "label:has([data-testid=usage-enabled])" },
        });
        await DetailAsync(page, variant, "usage-statistics/status", status, new Regions
        {
            { "receiver", "div:has(> [data-testid=usage-receiver])" },
            { "pending", "div:has(> [data-testid=usage-pending])" },
            { "chain", "div:has(> [data-testid=usage-chain])" },
            { "actions", ".ci-cluster" },
            { "hint", "[data-testid=usage-send-now-hint]" },
        });
        // "Last sent report": the newest send with its answer and exact payload, and the history of the last sends (seeded in
        // SeedSentUsageReportsAsync).
        const string lastSent = "[data-testid=usage-last-sent]";
        if (await page.Locator("[data-testid=usage-last-sent-payload]").CountAsync() == 0)
        {
            log("    usage statistics: no sent report in the history; usage-statistics/last-sent skipped");
            return;
        }
        await DetailAsync(page, variant, "usage-statistics/last-sent", lastSent, new Regions
        {
            { "answer", "div:has(> dd[data-testid=usage-last-sent-answer])" },
            { "payload", "[data-testid=usage-last-sent-payload]" },
            { "history", "[data-testid=usage-sent-history]" },
        });
    }
}
