// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.Playwright;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The plugin UI contribution points (extension point <c>ui-contributions</c>, plugin API 1.6) with the documentation stand-in
/// <see cref="DocsUiPlugin"/> ("Example insights"): its card and section on the overview, its item in the top bar, its page with the sidebar
/// entry, the error card of a failing contribution, its settings section on the Profile page, the theme switch with its theme and the
/// administrators' list of contributions, a generated download, the number and text fields of the settings and the plugin's notification
/// type in the notification settings. The stand-in is offered to the host only during these captures.
/// </summary>
public sealed partial class DocsPartC
{
    private const string PluginPage = $"/plugins/{DocsUiPlugin.PluginId}/{DocsUiPlugin.PageId}";

    private async Task CapturePluginUiAsync(IPage page, DocsVariant variant)
    {
        DocsUiPlugin.Enabled = true;
        try
        {
            // The overview: the plugin's card below the key figures and its section at the end; its figure in the top bar.
            await GotoAsync(page, "/");
            await page.Locator("[data-ui-id='home.plugin-cards'] [data-testid=plugin-content]").First.WaitForAsync();
            await page.Locator("[data-ui-id='home.plugin-sections'] [data-testid=plugin-content]").First.WaitForAsync();
            await page.Locator("[data-testid=plugin-top-bar-item]").First.WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "plugin-ui/home-card", "[data-ui-id='home.plugin-cards']", new Regions
            {
                { "title", ".ci-plugin-card-head" },
                { "figures", "[data-ui-id$='.token-savings.figures']" },
                { "link", "[data-ui-id$='.token-savings.open']" },
                { "origin", ".ci-plugin-origin" },
            });
            await DetailAsync(page, variant, "plugin-ui/home-section", "[data-ui-id='home.plugin-sections']", new Regions
            {
                { "bars", "[data-ui-id$='.usage.agents']" },
            });
            await DetailAsync(page, variant, "plugin-ui/top-bar", ".ci-topbar", new Regions
            {
                { "item", "[data-testid=plugin-top-bar-item]" },
                { "theme", "[data-ui-id='layout.top-bar.theme.switch']" },
            });

            // The plugin's page with its entry under "Plugin pages" in the sidebar.
            await GotoAsync(page, PluginPage);
            await page.Locator("[data-testid=plugin-contribution] [data-testid=plugin-content]").WaitForAsync();
            await SettleAsync(page);
            await PageAsync(page, variant, "plugin-ui/page", PluginPage, new Regions
            {
                { "nav", "[data-testid=nav-plugin-pages]" },
                { "header", ".ci-page-header" },
                { "figures", "[data-ui-id$='.insights.figures']" },
                { "table", "[data-ui-id$='.insights.projects']" },
                { "actions", "[data-ui-id$='.insights.actions']" },
                { "top-bar", "[data-testid=plugin-top-bar-item]" },
            // Down to the entry under "Plugin pages" at the end of the sidebar (the sidebar grew below the plugin's short page).
            }, until: "[data-testid=nav-plugin-pages]", below: 24);

            // A button that generates a file: the download starts at once, the link stays below the content for five minutes.
            await page.Locator("[data-testid=plugin-action][data-ui-key=export-csv]").ClickAsync();
            await page.Locator("[data-testid=plugin-download]").WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "plugin-ui/download", "[data-testid=plugin-contribution]", new Regions
            {
                { "button", "[data-testid=plugin-action][data-ui-key=export-csv]" },
                { "link", "[data-testid=plugin-download]" },
            });

            // A contribution whose plugin fails: the error card, the rest of the page works.
            await GotoAsync(page, "/operations");
            await page.Locator("[data-ui-id='operations.plugin-cards'] [data-testid=plugin-contribution-failed]").WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "plugin-ui/error-card", "[data-ui-id='operations.plugin-cards']", new Regions
            {
                { "message", "[data-testid=plugin-contribution-failed]" },
                { "retry", "[data-testid=plugin-contribution-failed] button" },
            }, pad: 8);

            // The plugin's settings section on the Profile page.
            await GotoAsync(page, "/account/profile");
            await page.Locator("[data-ui-id='account.profile.plugin-settings'] [data-testid=plugin-settings-field]").First.WaitForAsync();
            await SettleAsync(page);
            await page.GetByTestId("plugin-settings-text").First.FillAsync("Weekly report draft");
            await page.GetByTestId("plugin-settings-text").First.BlurAsync();
            await DetailAsync(page, variant, "plugin-ui/settings", "[data-ui-id='account.profile.plugin-settings']", new Regions
            {
                { "fields", "[data-testid=plugin-settings-field]" },
                { "number", "[data-testid=plugin-settings-field][data-kind=number]" },
                { "text", "[data-testid=plugin-settings-field][data-kind=text]" },
                { "save", "[data-testid=plugin-settings-save]" },
            });

            await page.Locator("[data-testid=plugin-settings-section] .ci-savebar .ci-push").ClickAsync();

            // The plugin's notification type in the user's notification settings and in the administrators' event type matrix.
            await GotoAsync(page, "/account/notifications");
            const string pluginRow = "[data-testid=myntf-row][data-type='plugins.example.insights.weekly-savings']";
            await page.Locator(pluginRow).WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "plugin-ui/notification-type", pluginRow, pad: 8);
            await GotoAsync(page, "/admin/notifications");
            await page.Locator("[data-testid=ntf-email]").WaitForAsync();
            await page.Locator("[role=tab]").Nth(1).ClickAsync();
            const string adminRow = "[data-testid=ntf-type-row][data-type='plugins.example.insights.weekly-savings']";
            await page.Locator(adminRow).WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "plugin-ui/notification-type-admin", adminRow, pad: 8);

            // The theme switch with the plugin's theme.
            await page.Locator("[data-testid=theme-toggle]").ClickAsync();
            const string themes = "[data-testid=theme-switch] .ci-menu-list";
            await page.Locator(themes).WaitForAsync();
            await page.WaitForTimeoutAsync(300);
            await DetailAsync(page, variant, "plugin-ui/theme-switch", themes);
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(200);

            // The administrators' list of contributions with Hide / Show.
            await GotoAsync(page, "/admin/plugins/features?point=ui-contributions");
            await page.Locator("[data-testid=plugin-ui-contributions] [data-testid=ui-contribution-toggle]").First.WaitForAsync();
            await SettleAsync(page);
            await DetailAsync(page, variant, "plugin-ui/admin-list", "[data-testid=plugin-ui-contributions]", new Regions
            {
                { "item", "[data-ui-id='admin.plugins.features.item']" },
                { "status", "[data-testid=ui-contribution-status]" },
                { "toggle", "[data-testid=ui-contribution-toggle]" },
            });
        }
        finally
        {
            DocsUiPlugin.Enabled = false;
        }
    }
}
