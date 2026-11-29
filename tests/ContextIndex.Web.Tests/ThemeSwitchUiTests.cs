using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Core.Extensions;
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
        Assert.Contains("Dark Mode is a plugin", dialog.TextContent, StringComparison.Ordinal);
        Assert.Contains("Install it from the plugin catalog (free).", dialog.TextContent, StringComparison.Ordinal);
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
        Assert.Contains("Ask an administrator to install it from the plugin catalog (free).", One(cut, "[data-testid=dark-mode-dialog-text]").TextContent,
            StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-open]"));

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
        cut.WaitForAssertion(() => Assert.Contains("الوضع الداكن مكوّن إضافي", One(cut, "[data-testid=dark-mode-dialog]").TextContent, StringComparison.Ordinal),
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

    [Theory]
    // Each state leads to the exact place (PluginStoreLinks; the page scrolls there and highlights it): the ui-contributions selector under
    // Extension points, the hide list under UI contributions, or the plugin's row under Plugin assemblies.
    [InlineData(UiThemeWithheld.NotSelected, "its theme is not switched on yet", "/admin/plugins?point=ui-contributions#plugin-extension-point-ui-contributions")]
    [InlineData(UiThemeWithheld.Hidden, "its theme is hidden for everyone", "/admin/plugins#plugin-ui-contributions")]
    [InlineData(UiThemeWithheld.Licence, "it does not offer its theme right now", "/admin/plugins?installed=contextindex.dark-mode#plugin-row-contextindex-dark-mode")]
    [InlineData(UiThemeWithheld.Unavailable, "it does not offer its theme right now", "/admin/plugins?installed=contextindex.dark-mode#plugin-row-contextindex-dark-mode")]
    public void With_the_plugin_installed_the_dialog_says_why_its_theme_is_missing_and_never_asks_to_install_it(string withheld, string text, string link)
    {
        SignIn(administrator: true);
        ui.State = new UiThemePluginState(true, withheld, withheld == UiThemeWithheld.Licence ? "The plugin's licence is being checked." : null);
        var cut = OpenSwitch();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        One(cut, "[data-testid=theme-dark-mode]").Click();

        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-text]"), TestHost.Wait);
        Assert.Equal([DarkModePluginDialog.PluginId], ui.StateAskedFor);
        var dialog = One(cut, "[data-testid=dark-mode-dialog]");
        Assert.Equal(withheld, One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-installed"));
        Assert.Contains("Dark Mode is installed, but " + text, dialog.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("install it", dialog.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-open]"));
        if (withheld == UiThemeWithheld.Licence)
            Assert.Equal("The plugin's licence is being checked.", One(cut, "[data-testid=dark-mode-dialog-reason]").TextContent);
        else
            Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-reason]"));

        var settings = One(cut, "[data-testid=dark-mode-dialog-settings]");
        Assert.Equal(link, DarkModePluginDialog.SettingsLink(withheld));
        Assert.Contains("Open Developers → Plugins", settings.TextContent, StringComparison.Ordinal);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.installed-shown." + withheld));
        settings.Click();
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.settings-opened"));
        // The dialog closes, then the place to change it opens.
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-text]")), TestHost.Wait);
        Assert.EndsWith(DarkModePluginDialog.SettingsLink(withheld), context.Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.install-clicked"));
    }

    [Fact]
    public void Installed_but_not_approved_the_dialog_leads_administrators_to_the_plugins_row_to_approve_it_first()
    {
        SignIn(administrator: true);
        ui.State = UiThemePluginState.InstalledNotActive;
        var cut = OpenSwitch();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        One(cut, "[data-testid=theme-dark-mode]").Click();

        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-text]"), TestHost.Wait);
        Assert.Equal(UiThemeWithheld.NotApproved, One(cut, "[data-testid=dark-mode-dialog-text]").GetAttribute("data-installed"));
        Assert.Equal("Dark Mode is installed, but not approved yet. Approve it under Plugin assemblies to use it.",
            One(cut, "[data-testid=dark-mode-dialog-text]").TextContent.Trim());
        // Not the store (it is installed) and not the settings (nothing to switch on before the approval).
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-open]"));
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-settings]"));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.installed-shown.not-approved"));

        var approve = One(cut, "[data-testid=dark-mode-dialog-approve]");
        Assert.Equal("Approve it first", approve.TextContent.Trim());
        approve.Click();
        // The dialog closes first, then the row opens (scrolled to and highlighted by the page).
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-text]")), TestHost.Wait);
        Assert.EndsWith("/admin/plugins?installed=contextindex.dark-mode#plugin-row-contextindex-dark-mode",
            context.Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.approve-opened"));
        Assert.Equal(0, usage.Snapshot().GetValueOrDefault("feature:theme.dark-mode-dialog.dismissed"));
    }

    [Fact]
    public void Installed_but_not_approved_other_users_are_asked_to_turn_to_an_administrator()
    {
        SignIn(administrator: false);
        ui.State = UiThemePluginState.InstalledNotActive;
        var cut = OpenSwitch();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        One(cut, "[data-testid=theme-dark-mode]").Click();

        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-text]"), TestHost.Wait);
        Assert.Contains("Ask an administrator", One(cut, "[data-testid=dark-mode-dialog-text]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-approve]"));
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-open]"));
    }

    [Fact]
    public void With_the_plugin_installed_other_users_are_asked_to_turn_to_an_administrator_without_the_reason()
    {
        SignIn(administrator: false);
        ui.State = new UiThemePluginState(true, UiThemeWithheld.Licence, "The plugin's licence is being checked.");
        var cut = OpenSwitch();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        One(cut, "[data-testid=theme-dark-mode]").Click();

        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-text]"), TestHost.Wait);
        Assert.Equal("Dark Mode is installed, but its theme is not available right now. Ask an administrator to check it under Developers → Plugins.",
            One(cut, "[data-testid=dark-mode-dialog-text]").TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-reason]"));
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-settings]"));
        Assert.Empty(All(cut, "[data-testid=dark-mode-dialog-open]"));
    }

    [Fact]
    public void The_installed_plugin_dialog_is_in_Arabic_right_to_left()
    {
        UseCulture("ar");
        SignIn(administrator: true);
        ui.State = new UiThemePluginState(true, UiThemeWithheld.NotSelected, null);
        var cut = OpenSwitch();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-dark-mode]"), TestHost.Wait);
        One(cut, "[data-testid=theme-dark-mode]").Click();

        cut.WaitForAssertion(() => One(cut, "[data-testid=dark-mode-dialog-text]"), TestHost.Wait);
        var text = One(cut, "[data-testid=dark-mode-dialog-text]").TextContent;
        Assert.Contains("الوضع الداكن مثبّت", text, StringComparison.Ordinal);
        Assert.Contains("نقاط التوسعة", text, StringComparison.Ordinal);
        Assert.Contains("فتح «المطورون ← المكوّنات الإضافية»", One(cut, "[data-testid=dark-mode-dialog-settings]").TextContent, StringComparison.Ordinal);
        Assert.Contains("المطورون ← المكوّنات الإضافية ← نقاط التوسعة", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(PhysicalSide(), cut.Markup);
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

        public Task<UiContributionView> SetHiddenAsync(AccessScope scope, UiVisibilityRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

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
