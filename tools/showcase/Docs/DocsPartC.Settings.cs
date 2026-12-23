// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

// The settings page (Administration → Settings): the whole form, each section, and a validation error.
public sealed partial class DocsPartC
{
    private Task SeedSettingsAsync() => Task.CompletedTask;

    private async Task CaptureSettingsAsync(IPage page, DocsVariant variant)
    {
        // The usage seeding records query texts for Search quality; the settings screenshots show the default (off), and the
        // switch is turned on again for the next variant's Search quality capture.
        await SetRecordQueryTextAsync(false);
        try
        {
            await GotoAsync(page, "/admin/settings?tab=general");
            await page.Locator("[data-ui-id='admin.settings.tab.general'][aria-selected=true]").WaitForAsync();
            await PageAsync(page, variant, "settings/tab-general", "/admin/settings?tab=general");
            await GotoAsync(page, "/admin/settings?tab=indexing-search");
            await page.Locator("[data-ui-id='admin.settings.tab.indexing-search'][aria-selected=true]").WaitForAsync();
            await PageAsync(page, variant, "settings/tab-indexing-search", "/admin/settings?tab=indexing-search", hidePciAddresses: true);
            await GotoAsync(page, "/admin/settings?tab=privacy-retention");
            await page.Locator("[data-ui-id='admin.settings.tab.privacy-retention'][aria-selected=true]").WaitForAsync();
            await PageAsync(page, variant, "settings/tab-privacy-retention", "/admin/settings?tab=privacy-retention");
            await GotoAsync(page, "/admin/settings?tab=code-extensions");
            await page.Locator("[data-ui-id='admin.settings.tab.code-extensions'][aria-selected=true]").WaitForAsync();
            await PageAsync(page, variant, "settings/tab-code-extensions", "/admin/settings?tab=code-extensions");
            await GotoAsync(page, "/admin/settings?tab=general");
            await page.Locator("#settings-default-indexing-mode").WaitForAsync();
            await SettleAsync(page);
            await PageAsync(page, variant, "settings/page", "/admin/settings", new Regions
            {
                { "actions", ".ci-page-header-actions" },
                { "indexing", "section.ci-section:has(#settings-default-indexing-mode)" },
                // The tab row as a whole: beside a single tab (between the others, under the subtitle) a longer translation leaves no free place.
                { "tabs", ".ci-tabset > [role=tablist]" },
            });

            await DetailAsync(page, variant, "settings/indexing", "section.ci-section:has(#settings-default-indexing-mode)", new Regions
            {
                { "mode", ".ci-field:has(#settings-default-indexing-mode)" },
                { "interval", ".ci-field:has([data-ui-id='admin.settings.indexing-defaults.interval'])" },
                { "debounce", ".ci-field:has(#settings-watch-debounce-seconds)" },
                { "retries", ".ci-field:has(#settings-max-retry-attempts)" },
                { "file-size", ".ci-field:has(#settings-max-file-size-kb)" },
                { "cpu", ".ci-field:has(#indexing-max-cpu)" },
                { "startup", "label:has(#settings-index-on-startup)" },
                { "after-download", "label:has(#settings-auto-index-after-model-download)" },
                { "worktrees", ".ci-field:has(#settings-worktree-mixing)" },
            });
            // Attachments (docs: user-guide/attachments): the types, the PDF and Office reader switches (engine adoption, slices 1 and 2) and the limits.
            await DetailAsync(page, variant, "settings/attachments", "section.ci-section:has(#settings-attachments-pdf)", new Regions
            {
                { "pdf", "div.ci-stack-sm:has(#settings-attachments-pdf)" },
                { "pdf-engine-reader", "label:has(#settings-attachments-pdf-engine-reader)" },
                { "office-engine-reader", "label:has(#settings-attachments-office-engine-reader)" },
                { "timeout", ".ci-field:has(#settings-attachments-timeout)" },
            });
            await page.Locator("[data-ui-id='admin.settings.tab.indexing-search']").ClickAsync();
            await DetailAsync(page, variant, "settings/search", "section.ci-section:has(#settings-default-search-mode)", new Regions
            {
                { "mode", ".ci-field:has(#settings-default-search-mode)" },
                { "page-size", ".ci-field:has(#settings-search-default-page-size)" },
                { "max-page-size", ".ci-field:has(#settings-search-max-page-size)" },
                { "chunk-target", ".ci-field:has(#settings-chunk-target-characters)" },
                { "chunk-max", ".ci-field:has(#settings-chunk-max-characters)" },
            });
            await page.Locator("[data-ui-id='admin.settings.tab.code-extensions']").ClickAsync();
            await DetailAsync(page, variant, "settings/file-types", "section.ci-section:has(#settings-documentation-extensions)", new Regions
            {
                { "documentation", ".ci-field:has(#settings-documentation-extensions)" },
                { "code", ".ci-field:has(#settings-code-extensions)" },
                { "exclude", ".ci-field:has(#settings-global-exclude-patterns)" },
            });
            await page.Locator("[data-ui-id='admin.settings.tab.indexing-search']").ClickAsync();
            await DetailAsync(page, variant, "settings/graph", "section.ci-section:has(#settings-graph-default-depth)", new Regions
            {
                { "depth", ".ci-field:has(#settings-graph-default-depth)" },
                { "max-depth", ".ci-field:has(#settings-graph-max-depth)" },
                { "nodes", ".ci-field:has(#settings-graph-default-node-limit)" },
                { "max-nodes", ".ci-field:has(#settings-graph-max-node-limit)" },
            });
            await page.Locator("[data-ui-id='admin.settings.tab.privacy-retention']").ClickAsync();
            await DetailAsync(page, variant, "settings/privacy", "section.ci-section:has(#settings-record-query-text)", new Regions
            {
                { "scope", "[data-testid=settings-privacy-scope]" },
                { "query-text", "label:has(#settings-record-query-text)" },
                { "usage", ".ci-field:has(#settings-usage-retention-days)" },
                { "audit", ".ci-field:has(#settings-audit-retention-days)" },
                { "diagnostics", ".ci-field:has(#settings-diagnostics-retention-days)" },
                { "statistics", "[data-testid=settings-usage-statistics]" },
            });
            // The scope note at the top of Privacy & retention (what this server keeps locally vs. the anonymous usage statistics).
            await DetailAsync(page, variant, "settings/privacy-scope", "[data-testid=settings-privacy-scope]", new Regions
            {
                { "local", "[data-testid=settings-privacy-scope-local]" },
                { "who", "[data-testid=settings-privacy-scope-who]" },
                { "shared", "[data-testid=settings-privacy-scope-shared]" },
                { "usage-statistics", "[data-testid=settings-privacy-scope-usage-statistics]" },
            }, pad: PanelPad);
            await DetailAsync(page, variant, "settings/token-analytics", "[data-testid=settings-token-analytics]", new Regions
            {
                { "switch", "label:has(#settings-token-analytics-enabled)" },
                { "retention", ".ci-field:has(#settings-token-analytics-retention)" },
                { "open", "[data-testid=settings-token-analytics-link]" },
            });

            await page.Locator("[data-ui-id='admin.settings.tab.indexing-search']").ClickAsync();
            await DetailAsync(page, variant, "settings/resource-limits", "[data-ui-id='admin.settings.resource-limits']");
            // "Huge projects: no vectors for test and generated folders" switched on shows its threshold and folder list (discarded).
            await GuardAsync($"settings/embedding-scope [{variant}]", async () =>
            {
                await page.Locator("#settings-embedding-skip-tests").ClickAsync();
                await page.Locator("#settings-embedding-skip-folders").WaitForAsync();
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "settings/embedding-scope", "[data-ui-id='admin.settings.indexing-performance']", pad: PanelPad);
                await page.Locator("[data-ui-id='admin.settings.discard-changes']").ClickAsync();
                await SettleAsync(page);
            });

            // Search reranking (extension point search-reranker): without a reranker plugin the info callout and the defaults.
            await page.Locator("[data-ui-id='admin.settings.tab.indexing-search']").ClickAsync();
            await DetailAsync(page, variant, "settings/search-reranking", "[data-ui-id='admin.settings.search-reranking']", new Regions
            {
                { "no-plugins", "[data-ui-id='admin.settings.search-reranking.no-plugins']" },
                { "reranker", ".ci-field:has(#settings-search-reranker)" },
                { "top-k", ".ci-field:has(#settings-search-rerank-top-k)" },
                { "time-limit", ".ci-field:has(#settings-search-rerank-timeout)" },
                { "explanation", "[data-ui-id='admin.settings.search-reranking.explanation']" },
            });

            // A rule between two values: a default page size above the maximum is refused at Save, on the default page size.
            await page.Locator("#settings-search-max-page-size").FillAsync("10");
            await page.Locator("#settings-search-max-page-size").BlurAsync();
            await page.Locator("#settings-search-default-page-size").FillAsync("20");
            await page.Locator("#settings-search-default-page-size").BlurAsync();
            await page.Locator("[data-ui-id='admin.settings.save']").ClickAsync();
            await page.Locator(".ci-validation-summary").WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "settings/validation", "section.ci-section:has(#settings-default-search-mode)", new Regions
            {
                { "invalid", ".ci-section-title" },
                { "field", ".ci-field:has(#settings-search-default-page-size)" },
            });
            await DetailAsync(page, variant, "settings/validation-summary", ".ci-validation-summary", pad: PanelPad);
            // Discard changes: the form is read again from the server.
            await DetailAsync(page, variant, "settings/save-bar", "[data-ui-id='admin.settings.save-bar']", new Regions
            {
                { "errors", "[data-ui-id='admin.settings.save-bar.errors']" },
                { "save", "[data-ui-id='admin.settings.save']" },
                { "discard", "[data-ui-id='admin.settings.discard-changes']" },
            });
            await page.Locator("[data-ui-id='admin.settings.discard-changes']").ClickAsync();
            await SettleAsync(page);
        }
        finally
        {
            await SetRecordQueryTextAsync(true);
        }
    }

    private Task SetRecordQueryTextAsync(bool on) => host.WithScopeAsync(async sp =>
    {
        var store = sp.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(CancellationToken.None);
        if (settings.RecordQueryText == on) return;
        settings.RecordQueryText = on;
        await store.SaveAsync(settings, DocsScenario.AdminDisplayName, CancellationToken.None);
    });
}
