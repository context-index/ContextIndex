// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.Playwright;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Themes. ContextIndex has the light theme only, so every documentation screenshot is light; the dark theme is the Dark Mode plugin's
/// (extension point <c>ui-contributions</c>, kind theme; free from the plugin catalog). Three groups of captures:
/// <list type="bullet">
/// <item>the Dark Mode page (<c>dark-mode/*</c>, light and dark variants): the overview and the theme switch with the plugin's stand-in
/// <see cref="DocsDarkModePlugin"/> (the same theme as the plugin), offered to the host only during these captures;</item>
/// <item>the one-time notice of the migration (<c>interface/dark-mode-notice</c>): a browser that had chosen the built-in dark theme of
/// earlier versions, without the plugin;</item>
/// <item>the theme switch without the plugin (<c>interface/theme-switch</c>) and the dialog its dark entry opens
/// (<c>interface/dark-mode-dialog</c>), as administrators see them, with the store switched off; the same dialog while the plugin is
/// installed and approved but not switched on (<c>dark-mode/dialog-ready</c>) and after "Switch on and use it" (<c>dark-mode/dialog-done</c>),
/// and while it is not approved yet (<c>interface/dark-mode-dialog-not-approved</c>).</item>
/// </list>
/// </summary>
public sealed partial class DocsPartC
{
    /// <summary>The open menu of the theme switch.</summary>
    private const string ThemeMenu = "[data-testid=theme-switch] .ci-menu-list";

    /// <summary>
    /// The Dark Mode page in every language, in the light and the dark theme: the overview in the theme and the theme switch with the
    /// plugin's theme. The light variant chose the light theme, the dark one the built-in dark theme of earlier versions, which moves to the
    /// plugin's theme (js/theme-init.js).
    /// </summary>
    private async Task CaptureDarkModeAsync(IBrowser browser, string state, string[]? only)
    {
        // Offered to the light variants too during these captures (the dark variants' browsers always see it in a run with dark variants).
        var wasEnabled = DocsDarkModePlugin.Enabled;
        DocsDarkModePlugin.Enabled = true;
        try
        {
            foreach (var variant in DocsVariant.All.Where(v => only is null || only.Contains(v.ToString())))
            {
                log($"  capturing Dark Mode {variant}");
                try
                {
                    await using var context = await NewContextAsync(browser, variant, state);
                    var page = await context.NewPageAsync();
                    await GotoAsync(page, "/");
                    await page.Locator("[data-testid=theme-switch]").WaitForAsync();
                    await page.Locator($"html[data-theme={variant.Theme}]").WaitForAsync(new() { State = WaitForSelectorState.Attached });
                    await SettleAsync(page);
                    await PageAsync(page, variant, "dark-mode/overview", "/", new Regions
                    {
                        { "theme", "[data-ui-id='layout.top-bar.theme.switch']" },
                    });

                    await page.Locator("[data-testid=theme-toggle]").ClickAsync();
                    await page.Locator(ThemeMenu).WaitForAsync();
                    await SettleAsync(page, 300);
                    await DetailAsync(page, variant, "dark-mode/theme-switch", ThemeMenu, new Regions
                    {
                        { "light", "[data-ui-key=light]" },
                        { "dark", $"[data-ui-key='{DocsDarkModePlugin.PluginId}/{DocsDarkModePlugin.ThemeId}']" },
                    }, pad: 8);
                    await page.Keyboard.PressAsync("Escape");
                }
                catch (Exception ex) when (ex is PlaywrightException or TimeoutException or InvalidOperationException)
                {
                    Fail($"dark mode [{variant}]", ex);
                }
                shots.Save();
            }
        }
        finally
        {
            DocsDarkModePlugin.Enabled = wasEnabled;
        }
    }

    /// <summary>
    /// In every language, without the plugin: the theme switch with the light theme and the dark entry, the dialog that entry opens (the
    /// plugin's catalog entry for administrators), and the one-time notice. For the notice the browser had chosen the built-in dark theme of
    /// earlier versions (stored once, before the first page), so the light theme applies and the notice says so. Light only: these states
    /// exist only while no plugin offers a dark theme (<see cref="ContextIndex.Media.Screenshots.ScreenshotThemes.LightOnly"/>).
    /// </summary>
    private async Task CaptureThemeNoticeAsync(IBrowser browser, string state, string[]? only)
    {
        foreach (var variant in DocsVariant.WithoutDarkTheme.Where(v => only is null || only.Contains(v.ToString())))
        {
            try
            {
                await using (var plain = await NewContextAsync(browser, variant, state))
                    await CaptureThemeSwitchAsync(await plain.NewPageAsync(), variant);
                await using var context = await NewContextAsync(browser, variant, state);
                await context.AddInitScriptAsync(OldDarkChoice);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/");
                await page.Locator("[data-testid=theme-notice]").WaitForAsync();
                await page.Locator("html[data-theme=light]").WaitForAsync(new() { State = WaitForSelectorState.Attached });
                await SettleAsync(page);
                await DetailAsync(page, variant, "interface/dark-mode-notice", "[data-testid=theme-notice]", new Regions
                {
                    { "text", ".ci-theme-notice-text" },
                    { "dismiss", "[data-testid=theme-notice-dismiss]" },
                }, pad: 12);
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException or InvalidOperationException)
            {
                Fail($"theme notice [{variant}]", ex);
            }
            shots.Save();
        }
    }

    /// <summary>The theme switch without a dark theme (the light theme and the dark entry) and the dialog the dark entry opens.</summary>
    private async Task CaptureThemeSwitchAsync(IPage page, DocsVariant variant)
    {
        await GotoAsync(page, "/");
        await page.Locator("[data-testid=theme-toggle]").ClickAsync();
        await page.Locator($"{ThemeMenu} [data-testid=theme-dark-mode]").WaitForAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "interface/theme-switch", ThemeMenu, new Regions
        {
            { "light", "[data-ui-key=light]" },
            { "dark", "[data-testid=theme-dark-mode]" },
        }, pad: 8);
        await page.Locator("[data-testid=theme-dark-mode]").ClickAsync();
        const string dialog = "dialog:has([data-testid=dark-mode-dialog-text])";
        await page.Locator($"{dialog} [data-testid=dark-mode-dialog-open]").WaitForAsync();
        await SettleAsync(page, 300);
        await DetailAsync(page, variant, "interface/dark-mode-dialog", dialog, new Regions
        {
            { "text", "[data-testid=dark-mode-dialog-text]" },
            { "open", "[data-testid=dark-mode-dialog-open]" },
        });
        await page.Locator("[data-testid=dark-mode-dialog-cancel]").ClickAsync();
        await page.Locator(dialog).WaitForAsync(new() { State = WaitForSelectorState.Hidden });

        // Installed and approved but not switched on (the owner's case): the steps, who is affected and "Switch on and use it"
        // (dark-mode/dialog-ready); after a click the dialog says it is on, with Undo (dark-mode/dialog-done). Undo puts the selection back.
        DocsUiContributions.DarkModeInstalledNotSelected = true;
        try
        {
            await page.Locator("[data-testid=theme-toggle]").ClickAsync();
            await page.Locator($"{ThemeMenu} [data-testid=theme-dark-mode]").ClickAsync();
            await page.Locator($"{dialog} [data-testid=dark-mode-dialog-switch-on]").WaitForAsync();
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "dark-mode/dialog-ready", dialog, new Regions
            {
                { "steps", "[data-ui-id='layout.top-bar.theme.switch.dark-mode-dialog.steps']" },
                { "who", "[data-testid=dark-mode-dialog-who]" },
                { "where", "[data-ui-id='layout.top-bar.theme.switch.dark-mode-dialog.where']" },
                { "switch-on", "[data-ui-id='layout.top-bar.theme.switch.dark-mode-dialog.switch-on']" },
            });
            await page.Locator($"{dialog} [data-testid=dark-mode-dialog-switch-on]").ClickAsync();
            await page.Locator($"{dialog} [data-testid=dark-mode-dialog-undo]").WaitForAsync();
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "dark-mode/dialog-done", dialog, new Regions
            {
                { "steps", "[data-ui-id='layout.top-bar.theme.switch.dark-mode-dialog.steps']" },
                { "undo", "[data-ui-id='layout.top-bar.theme.switch.dark-mode-dialog.undo']" },
                { "done", "[data-ui-id='layout.top-bar.theme.switch.dark-mode-dialog.done']" },
            });
            await page.Locator($"{dialog} [data-testid=dark-mode-dialog-undo]").ClickAsync();
            await page.Locator($"{dialog} [data-testid=dark-mode-dialog-undone]").WaitForAsync();
            await page.Locator("[data-testid=dark-mode-dialog-cancel]").ClickAsync();
        }
        finally
        {
            DocsUiContributions.DarkModeInstalledNotSelected = false;
        }

        // Installed but not approved yet: the dialog leads to the plugin's row under Plugin assemblies ("Review and approve").
        DocsUiContributions.DarkModeInstalledNotApproved = true;
        try
        {
            await page.Locator("[data-testid=theme-toggle]").ClickAsync();
            await page.Locator($"{ThemeMenu} [data-testid=theme-dark-mode]").ClickAsync();
            await page.Locator($"{dialog} [data-testid=dark-mode-dialog-approve]").WaitForAsync();
            await SettleAsync(page, 300);
            await DetailAsync(page, variant, "interface/dark-mode-dialog-not-approved", dialog, new Regions
            {
                { "text", "[data-testid=dark-mode-dialog-text]" },
                { "approve", "[data-testid=dark-mode-dialog-approve]" },
            });
            await page.Locator("[data-testid=dark-mode-dialog-cancel]").ClickAsync();
        }
        finally
        {
            DocsUiContributions.DarkModeInstalledNotApproved = false;
        }
    }

    /// <summary>
    /// Stores the built-in dark theme of earlier versions once per tab, after the context's own script stored the variant's theme: the
    /// migration of js/theme-init.js runs on the first page.
    /// </summary>
    private const string OldDarkChoice =
        "try { if (!sessionStorage.getItem('ci-docs-old-dark')) { sessionStorage.setItem('ci-docs-old-dark', '1'); localStorage.setItem('ci-theme', 'dark');"
        + " localStorage.removeItem('ci-theme-plugin'); localStorage.removeItem('ci-theme-notice'); } } catch (e) {}";
}
