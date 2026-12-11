// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Administration → Plugin store (/admin/plugins/store). On the main documentation host the signed catalog and commerce are off, so the
/// store shows its empty state (with the way to Catalog source); Catalog source is captured on Administration → Plugins; then, with the
/// catalog switched on for an address that cannot resolve (<c>catalog.invalid</c>), the store's notice that this server cannot reach it
/// (reason and Retry); the catalog is switched off again afterwards and the Plugins page is shown again for the following captures. The grid
/// of cards and the detail drawer are captured on the cloud host (<see cref="CaptureCloudStoreAsync"/>), where the fake cloud lists plugins.
/// </summary>
public sealed partial class DocsPartC
{
    private const string StoreSection = "[data-testid=plugin-store]";

    /// <summary>A package of a free plugin with free-plugin terms, built by the cloud host (null on the other hosts).</summary>
    private string? freeTermsPackage;

    private async Task CapturePluginStoreAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/admin/plugins/store");
        await page.Locator($"{StoreSection} [data-testid=plugin-store-empty]").WaitForAsync(new() { Timeout = 30_000 });
        await SettleAsync(page);
        await DetailAsync(page, variant, "plugins/store-empty", StoreSection, new Regions
        {
            { "empty", "[data-testid=plugin-store-empty]" },
            { "source", "[data-testid=plugin-store-open-source]" },
        });

        await GotoAsync(page, "/admin/plugins/settings");
        const string source = "[data-testid=plugin-catalog]";
        await page.Locator(source).ScrollIntoViewIfNeededAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "plugins/catalog-source", source, new Regions
        {
            { "enable", "label:has([data-testid=plugin-catalog-enabled])" },
            { "url", ".ci-field:has(#plugin-catalog-url)" },
        });

        // The server cannot reach the catalog: switch it on for an address that never resolves (Save loads it and fails), capture the store's
        // notice, switch it off again.
        await page.Locator("label:has([data-testid=plugin-catalog-enabled])").ClickAsync();
        await page.Locator("#plugin-catalog-url").FillAsync("https://catalog.invalid/index.json");
        await DetailAsync(page, variant, "plugins/catalog-save-bar", "[data-ui-id='admin.plugins.catalog.save-bar']");
        await page.Locator("[data-testid=plugin-catalog-save]").ClickAsync();
        await page.Locator($"{source} [data-testid=plugin-catalog-error]").WaitForAsync(new() { Timeout = 60_000 });
        await GotoAsync(page, "/admin/plugins/store");
        await page.Locator($"{StoreSection} [data-testid=plugin-store-offline]").WaitForAsync(new() { Timeout = 60_000 });
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "plugins/store-offline", StoreSection, new Regions
        {
            { "notice", "[data-testid=plugin-store-offline] .ci-callout-text > strong" },
            { "reasons", "[data-testid=plugin-store-offline-reasons]" },
            { "retry", "[data-testid=plugin-store-retry]" },
        });
        await GotoAsync(page, "/admin/plugins/settings");
        await page.Locator("label:has([data-testid=plugin-catalog-enabled])").ClickAsync();
        await page.Locator("[data-testid=plugin-catalog-save]").ClickAsync();
        await SettleAsync(page, 500);
    }

    /// <summary>The store's cards (the plugins of the fake cloud) and the detail drawer of NVIDIA acceleration (nothing is installed).</summary>
    private async Task CaptureCloudStoreAsync(IPage page, DocsVariant variant)
    {
        await page.Locator($"{StoreSection} [data-testid=plugin-store-card]").First.WaitForAsync(new() { Timeout = 30_000 });
        const string testCard = "[data-ui-id='admin.plugins.store.card'][data-ui-key='sample-proto']";
        await page.Locator($"{testCard} [data-lifecycle]:not([data-lifecycle=not-installed])").WaitForAsync();
        await page.Locator(StoreSection).ScrollIntoViewIfNeededAsync();
        await SettleAsync(page);
        await DetailAsync(page, variant, "plugin-store/card-states", "[data-ui-id='admin.plugins.store.grid']", new Regions
        {
            { "build", "[data-ui-id='admin.plugins.store.card.builds']" },
            { "status", "[data-ui-id='admin.plugins.store.card.status']" },
            { "action", "[data-ui-id='admin.plugins.store.card.next-action']" },
        });
        await DetailAsync(page, variant, "plugins/store", StoreSection, new Regions
        {
            { "search", "[data-testid=plugin-store-search]" },
            { "filters", "[data-ui-id='admin.plugins.store.price']" },
            { "count", "[data-testid=plugin-store-count]" },
            { "card", "[data-testid=plugin-store-card]" },
            { "favorite", "[data-testid=plugin-store-favorite]" },
            { "badges", "[data-testid=plugin-store-card-badges]" },
        });

        await DetailAsync(page, variant, "plugins/store-test-card", testCard, new Regions
        {
            { "badge", "[data-ui-id='admin.plugins.store.card.test']" },
        });
        await page.Locator(testCard).GetByTestId("plugin-store-card-open").ClickAsync();
        await DetailAsync(page, variant, "plugins/store-test-detail", "[data-ui-id='admin.plugins.store.detail']", new Regions
        {
            { "badge", "[data-ui-id='admin.plugins.store.detail.test']" },
        });
        await page.GetByTestId("plugin-store-detail-close").ClickAsync();
        await page.Locator("[data-ui-id='admin.plugins.cloud.store.downloads'][data-ui-key='sample-proto']").ClickAsync();
        await page.Locator("[data-ui-id='admin.plugins.cloud.artifacts.entry.test']").WaitForAsync();
        await DetailAsync(page, variant, "plugins/test-index-download", "[data-ui-id='admin.plugins.cloud.artifacts.dialog']");
        await page.Locator("[data-ui-id='admin.plugins.cloud.artifacts.close']").ClickAsync();

        await GotoAsync(page, "/admin/plugins");
        await page.GetByTestId("plugin-installed-search").FillAsync("sample-proto");
        await page.Locator("[data-ui-id='admin.plugins.assemblies.card.test']").WaitForAsync();
        await DetailAsync(page, variant, "plugins/installed-test-package", "[data-ui-id='admin.plugins.assemblies.card'][data-ui-key='sample-proto']");
        await GotoAsync(page, "/admin/plugins/sample-proto");
        await DetailAsync(page, variant, "plugins/installed-test-detail", "[data-ui-id='admin.plugins.detail']", new Regions
        {
            { "badge", "[data-ui-id='admin.plugins.detail.test']" },
        });
        // A package with a trusted publisher signature is approved by confirming the review (not approved here).
        await GuardAsync($"plugins/approve-verified [{variant}]", async () =>
        {
            await GotoAsync(page, "/admin/plugins/sample-proto");
            await page.Locator("[data-testid=plugin-approve]").First.ClickAsync();
            await page.Locator("[data-testid=plugin-reviewed]").WaitForAsync();
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "plugins/approve-verified", "dialog:has([data-testid=plugin-approve-dialog])");
            await page.Keyboard.PressAsync("Escape");
        });
        // The upload of a free plugin with free-plugin terms: refused until the terms are accepted (they are not accepted, nothing is installed).
        if (freeTermsPackage is { } freePackage)
            await GuardAsync($"plugins/upload-free-terms [{variant}]", async () =>
            {
                await GotoAsync(page, "/admin/plugins");
                await page.GetByTestId("plugin-upload-open").ClickAsync();
                await page.Locator("[data-testid=plugin-upload-input]").SetInputFilesAsync(freePackage);
                await page.Locator("[data-testid=plugin-upload-free-terms]").WaitForAsync(new() { Timeout = 30_000 });
                await SettleAsync(page, 300);
                await DetailAsync(page, variant, "plugins/upload-free-terms", "[data-testid=plugin-upload-free-terms]", pad: PanelPad);
                await page.Keyboard.PressAsync("Escape");
            });
        await GotoAsync(page, "/admin/plugins/store");
        await page.Locator($"{StoreSection} [data-ui-id='admin.plugins.store.card'][data-ui-key='contextindex.nvidia-acceleration'] [data-testid=plugin-store-card-open]").ClickAsync();
        const string detail = "dialog[data-testid=plugin-store-detail]";
        await page.Locator($"{detail} [data-testid=plugin-store-detail-facts]").WaitForAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "plugins/store-detail", detail, new Regions
        {
            { "description", "[data-testid=plugin-store-detail-description]" },
            { "facts", "[data-testid=plugin-store-detail-facts]" },
            { "requirements", "[data-testid=plugin-store-detail-requirements]" },
            { "permissions", "[data-testid=plugin-store-detail-permissions]" },
            { "actions", "[data-ui-id='admin.plugins.store.detail.actions']" },
        });
        await page.Locator("[data-testid=plugin-store-detail-close]").ClickAsync();
        await page.Locator(detail).WaitForAsync(new() { State = WaitForSelectorState.Hidden });
    }
}
