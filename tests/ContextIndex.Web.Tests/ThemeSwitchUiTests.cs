// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// ContextIndex has the light theme only; dark is the Dark Mode plugin's theme (extension point ui-contributions, kind theme; free from the
/// plugin catalog). The theme switch lists the light theme and the plugin themes; without a dark theme its "Dark theme" entry opens the
/// dialog about the plugin (the catalog for administrators, also with the store off), and the one-time notice tells a browser that had
/// chosen the built-in dark theme of earlier versions.
/// The design tokens and the scripts have no dark theme of their own; reduced motion and forced colours stay free. Right-to-left in Arabic.
/// </summary>
public sealed partial class ThemeSwitchUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FakeThemes ui = new();
    private readonly FeatureUsageCounters usage = new();
    private readonly ContextIndexOptions options = new();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    public ThemeSwitchUiTests()
    {
        UseCulture("en");
        context.Services.AddSingleton<IUiContributions>(ui);
        context.Services.AddSingleton(usage);
        context.Services.AddSingleton(options);
        context.JSInterop.Setup<string>("ci.theme.get").SetResult("light");
    }

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    private static string Repo(params string[] path) => File.ReadAllText(Path.Combine([TestHost.RepositoryRoot(), .. path]));

    private void SignIn(bool administrator)
    {
        var authorization = context.AddAuthorization();
        authorization.SetAuthorized("alice");
        if (administrator) authorization.SetRoles(Roles.Administrator);
    }

    private void Interactive() => context.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));

    private IRenderedComponent<ThemeToggle> OpenSwitch()
    {
        Interactive();
        var cut = context.Render<ThemeToggle>();
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.plugin"), TestHost.Wait);
        One(cut, "[data-testid=theme-toggle]").Click();
        return cut;
    }

    private static readonly UiThemeView DarkMode = new("contextindex.dark-mode/dark", "Dark Mode", "dark", "plugins.contextindex.dark-mode.dark");

    // ------------------------------------------------------------------ the theme switch

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_dark_theme_the_dark_entry_opens_the_dialog_about_the_free_Dark_Mode_plugin_also_with_the_store_off(bool commerce)
    {
        options.Commerce.Enabled = commerce;
        SignIn(administrator: true);
        var cut = OpenSwitch();

        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        var entry = One(cut, "[data-testid=theme-dark-mode]");
        Assert.Equal("layout.top-bar.theme.switch.dark-mode", entry.GetAttribute("data-ui-id"));
        Assert.Contains("Dark theme", entry.TextContent, StringComparison.Ordinal);
        Assert.Contains("Free plugin from the plugin catalog", entry.TextContent, StringComparison.Ordinal);
        Assert.Single(All(cut, "[data-testid=theme-option]"));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-entry.offered"));

        entry.Click();
        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-text]"), TestHost.Wait);
        var dialog = One(cut, "[data-testid=dark-mode-dialog]");
        Assert.Contains("Get the dark theme", dialog.TextContent, StringComparison.Ordinal);
        Assert.Contains("Dark Mode is a free plugin by ContextIndex.", dialog.TextContent, StringComparison.Ordinal);
        Assert.Equal("none", One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-state"));
        // The three steps, none done yet: Install is the next one.
        Assert.Equal(["install:current", "approve:todo", "switch-on:todo"], Steps(cut));
        Assert.Equal("Install Dark Mode", One(cut, "[data-testid=dark-mode-dialog-open]").TextContent.Trim());
        // No prices, and nothing of the paid store.
        Assert.DoesNotMatch(@"\d+([.,]\d+)?\s*(USD|CHF|\$)", dialog.TextContent);
        // The footer: two real buttons of the same size (one height, one line): a secondary Cancel and the primary button with its icon inline.
        var open = One(cut, "[data-testid=dark-mode-dialog-open]");
        var cancel = One(cut, "[data-testid=dark-mode-dialog-cancel]");
        Assert.Equal(["BUTTON", "BUTTON"], new[] { cancel.TagName, open.TagName });
        Assert.Contains("ci-btn-secondary", cancel.ClassList);
        Assert.Contains("ci-btn-primary", open.ClassList);
        Assert.All(new[] { cancel, open }, b => Assert.Contains("ci-btn-md", b.ClassList));
        Assert.Equal(["svg", "span"], open.Children.Select(c => c.LocalName));
        Assert.Same(open.ParentElement, cancel.ParentElement);
        Assert.Contains("ci-dialog-foot", open.ParentElement!.ClassList);
        Assert.Equal("/admin/plugins/store?plugin=contextindex.dark-mode", DarkModePluginDialog.CatalogLink);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.shown"));
        open.Click();
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.install-clicked"));
        // The dialog closes first, then the plugin store opens on the plugin's detail view (not counted as dismissed).
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-text]")), TestHost.Wait);
        Assert.EndsWith(DarkModePluginDialog.CatalogLink, context.Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.dismissed"));
        // No theme was applied: the dark entry only explains where the dark theme comes from.
        Assert.DoesNotContain(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin");
    }

    [Fact]
    public void Other_users_are_asked_to_turn_to_an_administrator_and_dismissing_is_counted()
    {
        SignIn(administrator: false);
        var cut = OpenSwitch();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        One(cut, "[data-testid=theme-dark-mode]").Click();
        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-text]"), TestHost.Wait);
        Assert.Equal("user", One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-state"));
        Assert.Contains("Dark Mode isn't switched on here", One(cut, "[data-testid=dark-mode-dialog]").TextContent, StringComparison.Ordinal);
        Assert.Contains("An administrator can install it and switch it on under Developers → Plugins.", One(cut, "[data-testid=dark-mode-dialog-text]").TextContent,
            StringComparison.Ordinal);
        // The request names the place an administrator opens (the plugin's entry in the store while it is not installed).
        Assert.Equal("Please switch on Dark Mode: http://localhost/admin/plugins/store?plugin=contextindex.dark-mode",
            One(cut, "[data-testid=dark-mode-dialog-request] input, input[data-testid=dark-mode-dialog-request]").GetAttribute("value"));
        Assert.Equal(["install:current", "approve:todo", "switch-on:todo"], Steps(cut));
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-open]"));
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-switch-on]"));

        One(cut, "[data-testid=dark-mode-dialog-cancel]").Click();
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-text]")), TestHost.Wait);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.dismissed"));
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.install-clicked"));
    }

    [Fact]
    public void With_the_Dark_Mode_plugin_the_switch_offers_its_theme_and_no_dark_entry()
    {
        options.Commerce.Enabled = true;
        SignIn(administrator: true);
        ui.Themes.Add(DarkMode);
        context.JSInterop.Setup<string>("ci.theme.get").SetResult("dark");
        context.JSInterop.Setup<string?>("ci.theme.plugin").SetResult(DarkMode.Id);
        var cut = OpenSwitch();

        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=theme-option]").Count), TestHost.Wait);
        Assert.Empty(All(cut, "[data-testid=theme-dark-mode]"));
        var dark = All(cut, "[data-testid=theme-option]")[1];
        Assert.Equal((DarkMode.Id, DarkMode.UiId), (dark.GetAttribute("data-ui-key"), dark.GetAttribute("data-ui-id")));
        Assert.Contains("Dark Mode (plugin)", dark.TextContent, StringComparison.Ordinal);
        Assert.Contains("ci-menu-item-selected", dark.ClassList);
        Assert.Equal("dark", One(cut, "[data-testid=theme-switch]").GetAttribute("data-theme-current"));

        All(cut, "[data-testid=theme-option]")[0].Click();
        cut.WaitForAssertion(() => Assert.Equal("light", One(cut, "[data-testid=theme-switch]").GetAttribute("data-theme-current")), TestHost.Wait);
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin" && i.Arguments[0] is null && i.Arguments[1] is null);
    }

    [Fact]
    public void A_plugin_theme_that_is_not_offered_now_shows_the_light_theme_and_stays_stored()
    {
        // The trial ended or the plugin was removed: the stored choice comes back with the plugin, the switch shows the light theme meanwhile.
        context.JSInterop.Setup<string>("ci.theme.get").SetResult("dark");
        context.JSInterop.Setup<string?>("ci.theme.plugin").SetResult(DarkMode.Id);
        var cut = OpenSwitch();

        cut.WaitForAssertion(() => Assert.Equal("light", One(cut, "[data-testid=theme-switch]").GetAttribute("data-theme-current")), TestHost.Wait);
        Assert.Null(One(cut, "[data-testid=theme-switch]").GetAttribute("data-theme-plugin"));
        Assert.Contains("ci-menu-item-selected", One(cut, "[data-testid=theme-option]").ClassList);
        Assert.DoesNotContain(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin");
    }

    [Fact]
    public void The_switch_is_in_Arabic_right_to_left()
    {
        UseCulture("ar");
        options.Commerce.Enabled = true;
        SignIn(administrator: true);
        var cut = OpenSwitch();

        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        Assert.Equal("السمة", One(cut, "[data-testid=theme-toggle]").GetAttribute("aria-label"));
        Assert.Contains("السمة الفاتحة", One(cut, "[data-testid=theme-option]").TextContent, StringComparison.Ordinal);
        Assert.Contains("السمة الداكنة", One(cut, "[data-testid=theme-dark-mode]").TextContent, StringComparison.Ordinal);
        One(cut, "[data-testid=theme-dark-mode]").Click();
        cut.WaitForAssertion(() => Assert.Contains("احصل على السمة الداكنة", One(cut, "[data-testid=dark-mode-dialog]").TextContent, StringComparison.Ordinal),
            TestHost.Wait);
        // Mirrored by the logical properties of the menu: no physical left/right in the switch's markup or style sheet.
        Assert.DoesNotMatch(PhysicalSide(), cut.Markup);
        Assert.DoesNotMatch(PhysicalSide(), Repo("src", "ContextIndex.Web", "Components", "UI", "ThemeToggle.razor.css"));
        Assert.DoesNotMatch(PhysicalSide(), Repo("src", "ContextIndex.Web", "Components", "Shared", "ThemeNotice.razor.css"));
        Assert.DoesNotMatch(PhysicalSide(), Repo("src", "ContextIndex.Web", "Components", "Shared", "DarkModePluginDialog.razor"));
    }

    // ------------------------------------------------------------------ a plugin activated while the page is open

    private List<JSRuntimeInvocation> Offers() => context.JSInterop.Invocations.Where(i => i.Identifier == "ci.theme.offer").ToList();

    [Fact]
    public void A_free_theme_plugin_activated_after_the_switch_rendered_is_listed_when_the_menu_opens()
    {
        SignIn(administrator: true);
        Interactive();
        var cut = context.Render<ThemeToggle>();
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.plugin"), TestHost.Wait);
        // The first reading writes what App.razor wrote: no plugin theme.
        var first = Assert.Single(Offers());
        Assert.Equal(new object?[] { null, null, null }, first.Arguments);

        // Dark Mode (free, no licence) is approved and selected now, in another tab or by another administrator; this page is not reloaded.
        ui.Themes.Add(DarkMode);
        One(cut, "[data-testid=theme-toggle]").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=theme-option]").Count), TestHost.Wait);
        Assert.Empty(All(cut, "[data-testid=theme-dark-mode]"));
        Assert.Contains("Dark Mode (plugin)", All(cut, "[data-testid=theme-option]")[1].TextContent, StringComparison.Ordinal);
        // The page gets the offered themes and the themes' style sheet, so the theme applies when it is chosen.
        Assert.Equal(new object?[] { "contextindex.dark-mode/dark=dark", DarkMode.Id, "plugin-themes.css?v=0" }, Offers().Last().Arguments);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.plugin-theme.arrived-live"));

        All(cut, "[data-testid=theme-option]")[1].Click();
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin" && (string?)i.Arguments[0] == DarkMode.Id && (string?)i.Arguments[1] == "dark");
    }

    [Fact]
    public async Task The_switch_reads_the_themes_again_when_the_host_reports_a_change_and_stops_listening_when_disposed()
    {
        SignIn(administrator: false);
        Interactive();
        var cut = context.Render<ThemeToggle>();
        cut.WaitForAssertion(() => Assert.Equal(1, ui.Listeners), TestHost.Wait);
        cut.WaitForAssertion(() => Assert.Single(Offers()), TestHost.Wait);

        ui.Themes.Add(DarkMode);
        await ui.RaiseChangedAsync().WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken);

        // Without opening the menu: the page has the theme (a browser that follows a dark operating system switches to it by itself).
        cut.WaitForAssertion(() => Assert.Equal(2, Offers().Count), TestHost.Wait);
        Assert.Equal(DarkMode.Id, Offers().Last().Arguments[1]);
        One(cut, "[data-testid=theme-toggle]").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=theme-option]").Count), TestHost.Wait);
        // Nothing changed since: the page is not written again.
        Assert.Equal(2, Offers().Count);

        cut.Instance.Dispose();
        Assert.Equal(0, ui.Listeners);
    }

    [Fact]
    public void The_dark_entry_applies_a_dark_theme_offered_by_now_instead_of_opening_the_dialog()
    {
        SignIn(administrator: true);
        var cut = OpenSwitch();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);

        // Approved while the menu was open.
        ui.Themes.Add(DarkMode);
        One(cut, "[data-testid=theme-dark-mode]").Click();

        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin" && (string?)i.Arguments[0] == DarkMode.Id),
            TestHost.Wait);
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-text]"));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-entry.applied-directly"));
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.shown"));
    }

    /// <summary>The steps of the dialog as "id:state".</summary>
    private static List<string> Steps(IRenderedComponent<ThemeToggle> cut) =>
        All(cut, "[data-testid=dark-mode-dialog-steps] li").Select(li => li.GetAttribute("data-step") + ":" + li.GetAttribute("data-state")).ToList();

    private IRenderedComponent<ThemeToggle> OpenDialog()
    {
        var cut = OpenSwitch();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        One(cut, "[data-testid=theme-dark-mode]").Click();
        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-text]"), TestHost.Wait);
        return cut;
    }

    [Theory]
    // Each state: its title, its steps, its primary action, and "Show where this is set" / "Open the plugin" lead to the exact place
    // (PluginStoreLinks; the page scrolls there and highlights it). It never asks to install the installed plugin.
    [InlineData(UiThemeWithheld.NotSelected, "ready", "Dark Mode is ready to switch on", "dark-mode-dialog-switch-on", "dark-mode-dialog-where",
        "/admin/plugins/features?point=ui-contributions#plugin-extension-point-ui-contributions")]
    [InlineData(UiThemeWithheld.Hidden, "hidden", "Dark Mode is hidden", "dark-mode-dialog-show-again", "dark-mode-dialog-where", "/admin/plugins/features?point=ui-contributions#plugin-extension-point-ui-contributions")]
    [InlineData(UiThemeWithheld.Licence, "licence", "Dark Mode is not available right now", "dark-mode-dialog-open-plugin", "dark-mode-dialog-open-plugin",
        "/admin/plugins/contextindex.dark-mode")]
    [InlineData(UiThemeWithheld.Unavailable, "unavailable", "Dark Mode is not available right now", "dark-mode-dialog-open-plugin", "dark-mode-dialog-open-plugin",
        "/admin/plugins/contextindex.dark-mode")]
    public void With_the_plugin_installed_the_dialog_shows_its_steps_and_one_action_and_never_asks_to_install_it(string withheld, string state, string title,
        string primary, string leave, string link)
    {
        SignIn(administrator: true);
        ui.State = new UiThemePluginState(true, withheld, withheld == UiThemeWithheld.Licence ? "The plugin's licence is being checked." : null)
        {
            SelectionKey = "contextindex.dark-mode/appearance", HiddenKeys = withheld == UiThemeWithheld.Hidden ? ["contextindex.dark-mode/appearance/dark"] : [],
        };
        var cut = OpenDialog();

        Assert.Equal([DarkModePluginDialog.PluginId], ui.StateAskedFor);
        var dialog = One(cut, "[data-testid=dark-mode-dialog]");
        Assert.Equal(state, One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-state"));
        Assert.Equal(withheld, One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-installed"));
        Assert.Contains(title, dialog.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("install it", dialog.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-open]"));
        Assert.Contains("ci-btn-primary", One(cut, $"[data-testid={primary}]").ClassList);
        switch (state)
        {
            case "ready":
                Assert.Equal(["install:done", "approve:done", "switch-on:current"], Steps(cut));
                Assert.Contains("available to everyone on this server", One(cut, "[data-testid=dark-mode-dialog-who]").TextContent, StringComparison.Ordinal);
                Assert.Equal("Switch on and use it", One(cut, "[data-testid=dark-mode-dialog-switch-on]").TextContent.Trim());
                break;
            case "hidden":
                Assert.Equal(["install:done", "approve:done", "switch-on:done", "hidden:blocked"], Steps(cut));
                break;
            default:
                Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-steps]"));
                Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-switch-on]"));
                break;
        }
        if (withheld == UiThemeWithheld.Licence)
            Assert.Equal("The plugin's licence is being checked.", One(cut, "[data-testid=dark-mode-dialog-reason]").TextContent);
        else
            Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-reason]"));
        Assert.Equal(link, DarkModePluginDialog.SettingsLink(withheld));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.installed-shown." + withheld));

        One(cut, $"[data-testid={leave}]").Click();
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.settings-opened"));
        // The dialog closes, then the place opens; nothing was changed.
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-text]")), TestHost.Wait);
        Assert.EndsWith(link, context.Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.install-clicked"));
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.dismissed"));
        Assert.Empty(ui.ShownAgain);
    }

    [Fact]
    public void Installed_but_not_approved_the_dialog_leads_administrators_to_the_plugins_row_to_approve_it_first()
    {
        SignIn(administrator: true);
        ui.State = UiThemePluginState.InstalledNotActive;
        var cut = OpenDialog();

        Assert.Equal(UiThemeWithheld.NotApproved, One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-installed"));
        Assert.Contains("Approve Dark Mode", One(cut, "[data-testid=dark-mode-dialog]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Dark Mode is installed but not approved yet, so it does not run.", One(cut, "[data-testid=dark-mode-dialog-text]").TextContent,
            StringComparison.Ordinal);
        Assert.Equal(["install:done", "approve:current", "switch-on:todo"], Steps(cut));
        // Not the store (it is installed) and no switch-on before the approval.
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-open]"));
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-switch-on]"));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.installed-shown.not-approved"));

        var approve = One(cut, "[data-testid=dark-mode-dialog-approve]");
        Assert.Equal("Review and approve", approve.TextContent.Trim());
        approve.Click();
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-text]")), TestHost.Wait);
        Assert.EndsWith("/admin/plugins/contextindex.dark-mode",
            context.Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.approve-opened"));
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.dismissed"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Other_users_see_the_plugins_state_but_no_action_and_copy_a_request_with_the_exact_place(bool notApproved)
    {
        SignIn(administrator: false);
        ui.State = notApproved
            ? UiThemePluginState.InstalledNotActive
            : new UiThemePluginState(true, UiThemeWithheld.NotSelected, "The plugin's licence is being checked.") { SelectionKey = "contextindex.dark-mode/appearance" };
        context.JSInterop.Setup<bool>("ci.copyText", _ => true).SetResult(true);
        var cut = OpenDialog();

        Assert.Equal("user", One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-state"));
        Assert.Equal(notApproved ? ["install:done", "approve:current", "switch-on:todo"] : ["install:done", "approve:done", "switch-on:current"], Steps(cut));
        foreach (var action in new[] { "approve", "open", "switch-on", "where", "show-again", "open-plugin", "reason" })
            Assert.Empty(All(cut, $"[data-testid=dark-mode-dialog-{action}]"));
        var request = One(cut, "[data-testid=dark-mode-dialog-request] input, input[data-testid=dark-mode-dialog-request]").GetAttribute("value");
        Assert.Equal("Please switch on Dark Mode: http://localhost" + (notApproved
            ? "/admin/plugins/contextindex.dark-mode"
            : "/admin/plugins/features?point=ui-contributions#plugin-extension-point-ui-contributions"), request);

        await cut.InvokeAsync(() => One(cut, "[data-testid=dark-mode-dialog-copy-request]").Click());
        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-copied]"), TestHost.Wait);
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.copyText" && (string?)i.Arguments[0] == request);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.copy-request"));
    }

    [Fact]
    public void A_hidden_theme_names_who_hid_it_and_Show_it_again_shows_it_and_applies_Dark_for_this_administrator()
    {
        SignIn(administrator: true);
        UseHost();
        context.JSInterop.Setup<string?>("ci.theme.setPlugin", DarkMode.Id, "dark").SetResult(DarkMode.Id);
        ui.State = new UiThemePluginState(true, UiThemeWithheld.Hidden, null)
        {
            SelectionKey = "contextindex.dark-mode/appearance", HiddenKeys = ["contextindex.dark-mode/appearance/dark"], HiddenBy = "Alice",
            HiddenAt = new DateTimeOffset(2026, 11, 26, 14, 2, 0, TimeSpan.Zero),
        };
        var cut = OpenDialog();
        Assert.StartsWith("Hidden by Alice on ", One(cut, "[data-testid=dark-mode-dialog-hidden-by]").TextContent, StringComparison.Ordinal);

        One(cut, "[data-testid=dark-mode-dialog-show-again]").Click();
        cut.WaitForAssertion(() => Assert.Equal("done", One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-state")), TestHost.Wait);
        Assert.Equal(["contextindex.dark-mode/appearance/dark"], ui.ShownAgain);
        Assert.Contains("Dark Mode is on", One(cut, "[data-testid=dark-mode-dialog]").TextContent, StringComparison.Ordinal);
        // Nothing to undo there (the selection did not change); Dark applies for this administrator.
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-undo]"));
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin" && (string?)i.Arguments[0] == DarkMode.Id),
            TestHost.Wait);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.show-again"));
        One(cut, "[data-testid=dark-mode-dialog-done]").Click();
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-text]")), TestHost.Wait);
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.dismissed"));
    }

    [Fact]
    public async Task Switch_on_adds_exactly_one_key_keeps_other_selections_writes_one_audit_entry_applies_Dark_and_Undo_restores_it()
    {
        SignIn(administrator: true);
        var host = UseHost();
        context.JSInterop.Setup<string?>("ci.theme.setPlugin", DarkMode.Id, "dark").SetResult(DarkMode.Id);
        const string key = "contextindex.dark-mode/appearance";
        const string other = "acme.cards/ui";
        // Another plugin's UI is switched on already: the dialog adds its key, it never replaces the selection.
        await host.SelectAsync(AccessScope.LocalAdministrator("bob"), PluginExtensionPoints.UiContributions, new ExtensionSelectionRequest([other], null),
            Xunit.TestContext.Current.CancellationToken);
        audit.Clear();
        ui.State = new UiThemePluginState(true, UiThemeWithheld.NotSelected, null) { SelectionKey = key };
        context.JSInterop.Setup<string?>("ci.theme.plugin").SetResult(null);
        var cut = OpenDialog();

        await cut.InvokeAsync(() => One(cut, "[data-testid=dark-mode-dialog-switch-on]").Click());
        cut.WaitForAssertion(() => Assert.Equal("done", One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-state")), TestHost.Wait);
        Assert.Equal([other, key], await SelectionAsync(host));
        var entry = Assert.Single(audit.Events);
        Assert.Equal("extension-point.selection-changed", entry.Action);
        Assert.Equal(PluginExtensionPoints.UiContributions, entry.Target);
        Assert.Contains("via: theme-dialog", entry.Details, StringComparison.Ordinal);
        Assert.Contains(other + ", " + key, entry.Details, StringComparison.Ordinal);
        Assert.Equal(["install:done", "approve:done", "switch-on:done"], Steps(cut));
        Assert.Contains("Your theme is now Dark", One(cut, "[data-testid=dark-mode-dialog-text]").TextContent, StringComparison.Ordinal);
        // Dark applies for this administrator (the theme arrived with the selection).
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin" && (string?)i.Arguments[0] == DarkMode.Id),
            TestHost.Wait);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.switch-on"));

        await cut.InvokeAsync(() => One(cut, "[data-testid=dark-mode-dialog-undo]").Click());
        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-undone]"), TestHost.Wait);
        Assert.Equal([other], await SelectionAsync(host));
        Assert.Equal(2, audit.Events.Count);
        Assert.Contains("via: theme-dialog", audit.Events[1].Details, StringComparison.Ordinal);
        // Back to the theme this administrator had (light).
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin" && i.Arguments[0] is null), TestHost.Wait);
        Assert.Equal("ready", One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-state"));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.undo"));
    }

    [Fact]
    public async Task A_selection_that_fails_is_shown_in_the_dialog_and_nothing_is_applied()
    {
        SignIn(administrator: true);
        UseHost();
        // Not a contribution key: the host refuses it (validation), the dialog says so and stays in its state.
        ui.State = new UiThemePluginState(true, UiThemeWithheld.NotSelected, null) { SelectionKey = "no-slash" };
        var cut = OpenDialog();
        await cut.InvokeAsync(() => One(cut, "[data-testid=dark-mode-dialog-switch-on]").Click());
        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-error]"), TestHost.Wait);
        Assert.Equal("ready", One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-state"));
        Assert.Empty(audit.Events);
        Assert.DoesNotContain(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin");
    }

    [Fact]
    public void The_installed_plugin_dialog_is_in_Arabic_right_to_left()
    {
        UseCulture("ar");
        SignIn(administrator: true);
        ui.State = new UiThemePluginState(true, UiThemeWithheld.NotSelected, null) { SelectionKey = "contextindex.dark-mode/appearance" };
        var cut = OpenDialog();

        var dialog = One(cut, "[data-testid=dark-mode-dialog]").TextContent;
        Assert.Contains("الوضع الداكن جاهز للتشغيل", dialog, StringComparison.Ordinal);
        Assert.Contains("الوضع الداكن مثبَّت ومعتمَد", dialog, StringComparison.Ordinal);
        Assert.Equal(["مثبَّت", "معتمَد", "التشغيل"], All(cut, "[data-testid=dark-mode-dialog-steps] .ci-lifecycle-label").Select(l => l.TextContent.Trim()));
        Assert.Equal("التشغيل والاستخدام", One(cut, "[data-testid=dark-mode-dialog-switch-on]").TextContent.Trim());
        Assert.Equal("عرض مكان هذا الإعداد", One(cut, "[data-testid=dark-mode-dialog-where]").TextContent.Trim());
        Assert.DoesNotContain("Switch on", dialog, StringComparison.Ordinal);
        // Mirrored by logical properties only: no physical left/right in the markup or the style sheets of the dialog and its steps.
        Assert.DoesNotMatch(PhysicalSide(), cut.Markup);
        foreach (var file in new[] { "DarkModePluginDialog.razor", "DarkModePluginDialog.razor.css", "PluginLifecycleSteps.razor", "PluginLifecycleSteps.razor.css",
                     "PluginOfferDialog.razor" })
            Assert.DoesNotMatch(PhysicalSide(), Repo("src", "ContextIndex.Web", "Components", "Shared", file));
    }

    [Fact]
    public void The_dialog_footer_is_keyboard_reachable_in_its_order_and_the_current_step_is_marked_for_screen_readers()
    {
        SignIn(administrator: true);
        ui.State = new UiThemePluginState(true, UiThemeWithheld.NotSelected, null) { SelectionKey = "contextindex.dark-mode/appearance" };
        var cut = OpenDialog();
        // Real buttons in the reading order (Tab order): Show where this is set, Cancel, then the primary action last.
        var buttons = All(cut, ".ci-dialog-foot button").Select(b => b.GetAttribute("data-testid")).ToList();
        Assert.Equal(["dark-mode-dialog-where", "dark-mode-dialog-cancel", "dark-mode-dialog-switch-on"], buttons);
        Assert.All(All(cut, ".ci-dialog-foot button"), b => Assert.Null(b.GetAttribute("tabindex")));
        var current = One(cut, "[data-testid=dark-mode-dialog-steps] [aria-current=step]");
        Assert.Equal("switch-on", current.GetAttribute("data-step"));
        Assert.Equal("Steps", One(cut, "[data-testid=dark-mode-dialog-steps]").GetAttribute("aria-label"));
        Assert.Equal(2, All(cut, "[data-testid=dark-mode-dialog-steps] .visually-hidden").Count(s => s.TextContent.Contains("completed", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void The_page_script_writes_the_offered_themes_and_the_style_sheet_link_while_the_page_is_open()
    {
        var ci = Repo("src", "ContextIndex.Web", "wwwroot", "js", "ci.js");
        Assert.Contains("offer(list, dark, href) {", ci, StringComparison.Ordinal);
        Assert.Contains("root.setAttribute(\"data-ci-themes\", list);", ci, StringComparison.Ordinal);
        Assert.Contains("root.setAttribute(\"data-ci-dark-theme\", dark);", ci, StringComparison.Ordinal);
        Assert.Contains("link[data-ci-plugin-themes]", ci, StringComparison.Ordinal);
        // Only the host's own style sheet can be written into the page.
        Assert.Contains(@"/^plugin-themes\.css(\?v=[A-Za-z0-9]+)?$/", ci, StringComparison.Ordinal);
        var app = Repo("src", "ContextIndex.Web", "Components", "App.razor");
        Assert.Contains("rel=\"stylesheet\" data-ci-plugin-themes />", app, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ the one-time notice

    [Fact]
    public void The_notice_tells_once_that_Dark_Mode_is_a_plugin_now_with_the_catalog_for_administrators()
    {
        SignIn(administrator: true);
        context.JSInterop.Setup<string?>("ci.theme.takeNotice").SetResult("dark-mode");
        Interactive();
        var cut = context.Render<ThemeNotice>();

        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-notice]"), TestHost.Wait);
        var notice = One(cut, "[data-testid=theme-notice]");
        Assert.Equal("layout.theme-notice", notice.GetAttribute("data-ui-id"));
        Assert.Equal("status", notice.GetAttribute("role"));
        Assert.Contains("Dark Mode is now a plugin", notice.TextContent, StringComparison.Ordinal);
        Assert.Contains("ContextIndex shows its light theme. The dark theme is now the Dark Mode plugin, free from the plugin catalog.", notice.TextContent,
            StringComparison.Ordinal);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-notice.shown"));

        // The store is switched off (the default): the free plugin comes from the plugin catalog.
        var catalog = One(cut, "[data-testid=theme-notice-catalog]");
        Assert.Equal(DarkModePluginDialog.CatalogLink, catalog.GetAttribute("href"));
        catalog.Click();
        Assert.Empty(All(cut, "[data-testid=theme-notice]"));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-notice.catalog-opened"));
    }

    [Fact]
    public void The_notice_has_no_catalog_link_for_other_users_and_is_dismissed()
    {
        SignIn(administrator: false);
        context.JSInterop.Setup<string?>("ci.theme.takeNotice").SetResult("dark-mode");
        Interactive();
        var cut = context.Render<ThemeNotice>();

        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-notice]"), TestHost.Wait);
        Assert.Empty(All(cut, "[data-testid=theme-notice-catalog]"));
        One(cut, "[data-testid=theme-notice-dismiss]").Click();
        Assert.Empty(All(cut, "[data-testid=theme-notice]"));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-notice.dismissed"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("migrated")]
    public void Without_a_pending_notice_nothing_shows(string? notice)
    {
        context.JSInterop.Setup<string?>("ci.theme.takeNotice").SetResult(notice);
        Interactive();
        var cut = context.Render<ThemeNotice>();

        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.takeNotice"), TestHost.Wait);
        Assert.Empty(All(cut, "[data-testid=theme-notice]"));
        // A dark choice that moved to the dark theme of an installed plugin is only counted.
        cut.WaitForAssertion(() => Assert.Equal(notice == "migrated" ? 1 : 0, usage.Snapshot().GetValueOrDefault("feature:theme.legacy-dark.to-plugin")), TestHost.Wait);
    }

    // ------------------------------------------------------------------ tokens and scripts

    [Fact]
    public void The_design_tokens_have_the_light_theme_only_and_every_themed_colour_is_a_colour_token()
    {
        var tokens = Repo("src", "ContextIndex.Web", "wwwroot", "css", "tokens.css");
        Assert.DoesNotContain("[data-theme=\"dark\"]", tokens, StringComparison.Ordinal);
        Assert.DoesNotContain("prefers-color-scheme", tokens, StringComparison.Ordinal);
        Assert.Contains(":root,\n[data-theme=\"light\"] {\n    color-scheme: light;", tokens.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        // The composites follow a plugin theme's colours: a theme sets --ci-glow-1, --ci-glow-2 and --ci-shadow-color (colour values only).
        Assert.Contains("--ci-glow: radial-gradient(circle, var(--ci-glow-1), var(--ci-glow-2) 40%, transparent 68%);", tokens, StringComparison.Ordinal);
        Assert.Contains("--ci-shadow-overlay: 0 16px 48px var(--ci-shadow-color), 0 0 0 1px var(--ci-border-strong);", tokens, StringComparison.Ordinal);
        // No dark theme in any style sheet of the product (the colour scheme stays light without a dark plugin theme).
        var web = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web");
        foreach (var sheet in Directory.EnumerateFiles(Path.Combine(web, "Components"), "*.css", SearchOption.AllDirectories)
                     .Concat(Directory.EnumerateFiles(Path.Combine(web, "wwwroot", "css"), "*.css")))
            Assert.False(Regex.IsMatch(File.ReadAllText(sheet), @"data-theme=""dark""|prefers-color-scheme:\s*dark"), sheet);
    }

    [Fact]
    public void Reduced_motion_and_forced_colours_stay_free()
    {
        var init = Repo("src", "ContextIndex.Web", "wwwroot", "js", "theme-init.js");
        Assert.Contains("prefers-reduced-motion: reduce", init, StringComparison.Ordinal);
        Assert.Contains("classList.add(\"ci-rm\")", init, StringComparison.Ordinal);
        var motion = Repo("src", "ContextIndex.Web", "wwwroot", "css", "motion.css");
        Assert.Contains("@media (forced-colors: active)", motion, StringComparison.Ordinal);
        Assert.Contains("prefers-reduced-motion", motion, StringComparison.Ordinal);
    }

    [Fact]
    public void The_scripts_apply_the_light_theme_unless_a_plugin_theme_is_offered_and_migrate_the_old_dark_choice()
    {
        var init = Repo("src", "ContextIndex.Web", "wwwroot", "js", "theme-init.js");
        Assert.Contains("data-ci-themes", init, StringComparison.Ordinal);
        Assert.Contains("data-ci-dark-theme", init, StringComparison.Ordinal);
        Assert.Contains("root.setAttribute(\"data-theme\", theme);", init, StringComparison.Ordinal);
        Assert.Contains("var theme = plugin ? themes[plugin] : \"light\";", init, StringComparison.Ordinal);
        Assert.Contains("write(\"ci-theme-notice\", \"pending\")", init, StringComparison.Ordinal);
        Assert.DoesNotContain("prefers-color-scheme: light", init, StringComparison.Ordinal);
        var ci = Repo("src", "ContextIndex.Web", "wwwroot", "js", "ci.js");
        Assert.Contains("takeNotice()", ci, StringComparison.Ordinal);
        Assert.DoesNotContain("prefers-color-scheme: light", ci, StringComparison.Ordinal);
        // The host writes the offered themes on <html> and keeps the light colour scheme without a dark plugin theme.
        var app = Repo("src", "ContextIndex.Web", "Components", "App.razor");
        Assert.Contains("data-ci-themes=\"@themeList\" data-ci-dark-theme=\"@darkTheme\"", app, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"color-scheme\" content=\"@ColorScheme\" />", app, StringComparison.Ordinal);
        Assert.Contains("private string ColorScheme => darkTheme is null ? LightScheme : LightAndDarkScheme;", app, StringComparison.Ordinal);
        // The sign-in pages' button exists only while a plugin offers a dark theme.
        var staticToggle = Repo("src", "ContextIndex.Web", "Components", "UI", "StaticThemeToggle.razor.css");
        Assert.Contains(":root[data-ci-dark-theme] .ci-static-theme { display: inline-grid; }", staticToggle, StringComparison.Ordinal);
    }

    [Fact]
    public void The_dark_theme_of_the_switch_is_the_first_one_with_a_dark_base()
    {
        UiThemeView light = new("example.insights/paper", "Paper", "light", "plugins.example.insights.paper");
        UiThemeView contrast = new("example.insights/high-contrast", "High contrast", "dark", "plugins.example.insights.high-contrast");
        Assert.Null(UiThemeView.DarkOf([]));
        Assert.Null(UiThemeView.DarkOf([light]));
        Assert.Equal(DarkMode, UiThemeView.DarkOf([light, DarkMode, contrast]));
    }

    [GeneratedRegex(@"\b(margin|padding|border)-(left|right)\b|\btext-align:\s*(left|right)\b|\b(left|right):\s*\d")]
    private static partial Regex PhysicalSide();

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
        DisposeHost();
    }

    /// <summary>The themes only (the other members are not used by the theme switch).</summary>
    private sealed class FakeThemes : IUiContributions
    {
        public List<UiThemeView> Themes { get; } = [];

        public Task<IReadOnlyList<UiThemeView>> ThemesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UiThemeView>>(Themes.ToList());

        public Task<(string Css, string ETag)> ThemeStylesheetAsync(CancellationToken cancellationToken) => Task.FromResult(("", "\"0\""));

        public void CountThemeChosen(bool pluginTheme)
        {
        }

        public Task<IReadOnlyList<UiContributionView>> ListAsync(AccessScope scope, bool all, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<UiContributionView>> VisibleAsync(AccessScope scope, string kind, string? slot, string? projectId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<UiRenderedContribution> RenderAsync(AccessScope scope, string key, string? projectId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<UiActionOutcome> InvokeAsync(AccessScope scope, UiActionRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<TopBarSettingsView> GetSettingsAsync(AccessScope scope, string key, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<TopBarSettingsView> SaveSettingsAsync(AccessScope scope, TopBarSettingsRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <summary>The keys "Show it again" showed (the hidden themes come back: Dark Mode's theme is offered again).</summary>
        public List<string> ShownAgain { get; } = [];

        public Task<UiContributionView> SetHiddenAsync(AccessScope scope, UiVisibilityRequest request, CancellationToken cancellationToken)
        {
            if (!request.Hidden)
            {
                ShownAgain.Add(request.Key);
                if (!Themes.Contains(DarkMode)) Themes.Add(DarkMode);
            }
            return Task.FromResult(new UiContributionView(request.Key, PluginExtensionPoints.UiContributions, DarkModePluginDialog.PluginId, "Dark Mode", "dark",
                UiContributionKinds.Theme, "Dark Mode", null, null, UiAudiences.Everyone, null, DarkMode.UiId, null, 0, request.Hidden, true, null));
        }

        public IReadOnlySet<string> HiddenKeys() => new HashSet<string>();

        public Task<UiDownloadFile> OpenDownloadAsync(AccessScope scope, string? token, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <summary>The state of the Dark Mode plugin the dialog reads (default: not installed).</summary>
        public UiThemePluginState State { get; set; } = UiThemePluginState.NotActive;

        public List<string> StateAskedFor { get; } = [];

        public Task<UiThemePluginState> ThemePluginStateAsync(string pluginId, CancellationToken cancellationToken)
        {
            StateAskedFor.Add(pluginId);
            return Task.FromResult(State);
        }

        public int Listeners => changed?.GetInvocationList().Length ?? 0;

        private Action? changed;

        public event Action? Changed
        {
            add => changed += value;
            remove => changed -= value;
        }

        /// <summary>A plugin was activated or selected (the host raises it on a background thread).</summary>
        public Task RaiseChangedAsync() => Task.Run(() => changed?.Invoke());
    }
}
