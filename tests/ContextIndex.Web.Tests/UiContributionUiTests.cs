// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Web.Components.Pages;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The host's rendering of plugin UI contributions (extension point ui-contributions) with a fake plugin: a slot renders nothing without a
/// contribution and the plugin's declarative content (with its UI ids) with one; a failing plugin shows an error card and the rest of the page
/// stays; a contribution that is gone disappears; buttons call the plugin's action; the plugin page, the sidebar entry, the settings section,
/// the top-bar item, the theme switch and the administrators' hide list; right-to-left in Arabic.
/// </summary>
public sealed class UiContributionUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FakeUi ui = new();

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    private static UiContributionView View(string id, string kind, string title, string? slot = null) =>
        new("example.insights/ui/" + id, PluginExtensionPoints.UiContributions, "example.insights", "Example insights", id, kind, title, "What it shows.", slot,
            UiAudiences.Everyone, "chart", "plugins.example.insights." + id, kind == UiContributionKinds.Page ? "/plugins/example.insights/" + id : null, 0, false, true, null)
        {
            SettingsScope = kind == UiContributionKinds.Settings ? UiSettingsScopes.User : null,
        };

    /// <summary>A plugin with a card, a section, a page, a top-bar item, a settings section and a theme; failures and removals on request.</summary>
    private sealed class FakeUi : IUiContributions
    {
        public List<UiContributionView> Views { get; } =
        [
            View("token-savings", UiContributionKinds.Card, "Token savings", UiSlots.Home),
            View("usage", UiContributionKinds.Section, "Usage by model", UiSlots.Home),
            View("insights", UiContributionKinds.Page, "Token insights"),
            View("savings-figure", UiContributionKinds.TopBar, "Savings") with { Route = "/plugins/example.insights/insights" },
            View("preferences", UiContributionKinds.Settings, "Insights preferences"),
        ];

        public HashSet<string> Failing { get; } = [];
        public HashSet<string> Throwing { get; } = [];
        public HashSet<string> Gone { get; } = [];
        public List<UiActionRequest> Actions { get; } = [];
        public List<UiVisibilityRequest> Visibility { get; } = [];
        public List<TopBarSettingsRequest> Saved { get; } = [];
        public List<UiThemeView> Themes { get; } = [];

        public Task<IReadOnlyList<UiContributionView>> ListAsync(AccessScope scope, bool all, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UiContributionView>>(Views.ToList());

        public Task<IReadOnlyList<UiContributionView>> VisibleAsync(AccessScope scope, string kind, string? slot, string? projectId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UiContributionView>>(Views.Where(v => v.Kind == kind && (slot is null || v.Slot == slot) && !v.Hidden).ToList());

        public Task<UiRenderedContribution> RenderAsync(AccessScope scope, string key, string? projectId, CancellationToken cancellationToken)
        {
            var view = Views.Single(v => v.Key == key);
            if (Gone.Contains(view.Id)) throw new NotFoundException("gone");
            if (Throwing.Contains(view.Id)) throw new InvalidOperationException("broken");
            return Task.FromResult(new UiRenderedContribution(view, new UiContent(
            [
                new UiText("1.2 M tokens saved") { Key = "summary" },
                new UiStats([new UiStat("Saved", "1.2 M", "this week", UiTones.Success)]),
                new UiTable("Per model", ["Model", "Tokens"], [["e5-small", "800 k"]]),
                new UiLink("Open the projects", "/projects"),
                new UiButtons([new UiButton("refresh", "Refresh") { Primary = true }]),
            ]) { Figure = new UiFigure("Saved", "1.2 M", "Saved tokens this week") }, Failing.Contains(view.Id)));
        }

        /// <summary>The next action answers with a download link.</summary>
        public UiDownloadLink? Download { get; set; }

        /// <summary>The validation errors the next save throws (field key → message).</summary>
        public Dictionary<string, string[]>? SaveErrors { get; set; }

        /// <summary>Number and text fields after the choice.</summary>
        public bool ScalarFields { get; set; }

        public List<string?> Downloads { get; } = [];

        public Task<UiActionOutcome> InvokeAsync(AccessScope scope, UiActionRequest request, CancellationToken cancellationToken)
        {
            Actions.Add(request);
            return Task.FromResult(new UiActionOutcome(request.Key, request.ActionId, true, Download is null ? "Refreshed." : null) { Download = Download });
        }

        public Task<UiDownloadFile> OpenDownloadAsync(AccessScope scope, string? token, CancellationToken cancellationToken)
        {
            Downloads.Add(token);
            return Task.FromResult(new UiDownloadFile("example.insights/ui/insights", "export.csv", "text/csv", [1, 2, 3], "00"));
        }

        public Task<TopBarSettingsView> GetSettingsAsync(AccessScope scope, string key, CancellationToken cancellationToken) =>
            Task.FromResult(new TopBarSettingsView(key, "Insights preferences", new TopBarSettingsForm("Preferences", "How the insights are computed.",
            [
                new TopBarSettingField("period", "Period", TopBarSettingKinds.Choice, [new("7d", "7 days"), new("30d", "30 days")], ["7d"]),
                .. ScalarFields
                    ? new[]
                    {
                        new TopBarSettingField("budget", "Daily budget", TopBarSettingKinds.Number, [], ["250000"], "A warning appears above it.")
                        {
                            Min = 1000, Max = 10_000_000, Step = 1000, Unit = "tokens", Required = true,
                        },
                        new TopBarSettingField("title", "Report title", TopBarSettingKinds.Text, [], ["Insights"]) { MaxLength = 60 },
                    }
                    : [],
            ])));

        public Task<TopBarSettingsView> SaveSettingsAsync(AccessScope scope, TopBarSettingsRequest request, CancellationToken cancellationToken)
        {
            Saved.Add(request);
            if (SaveErrors is { } errors) throw new ContextIndex.Modules.Projects.ValidationException(errors);
            return GetSettingsAsync(scope, request.Key, cancellationToken);
        }

        public Task<UiContributionView> SetHiddenAsync(AccessScope scope, UiVisibilityRequest request, CancellationToken cancellationToken)
        {
            Visibility.Add(request);
            var index = Views.FindIndex(v => v.Key == request.Key);
            Views[index] = Views[index] with { Hidden = request.Hidden };
            return Task.FromResult(Views[index]);
        }

        public IReadOnlySet<string> HiddenKeys() => Views.Where(v => v.Hidden).Select(v => v.Key).ToHashSet();

        public Task<IReadOnlyList<UiThemeView>> ThemesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UiThemeView>>(Themes.ToList());

        public Task<(string Css, string ETag)> ThemeStylesheetAsync(CancellationToken cancellationToken) => Task.FromResult(("", "\"0\""));

        public void CountThemeChosen(bool pluginTheme)
        {
        }
    }

    public UiContributionUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton<IUiContributions>(ui);
        context.Services.AddScoped<PageVisibility>();
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private IRenderedComponent<PluginSlot> Slot(string kind) =>
        context.Render<PluginSlot>(p => p.Add(c => c.Kind, kind).Add(c => c.Slot, UiSlots.Home).Add(c => c.UiId, "home.plugin-" + kind + "s"));

    [Fact]
    public void A_slot_renders_the_plugins_content_with_its_ui_ids_and_nothing_without_a_contribution()
    {
        var cut = Slot(UiContributionKinds.Card);
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-content]"), TestHost.Wait);
        var slot = One(cut, "[data-testid=plugin-slot]");
        Assert.Equal("home.plugin-cards", slot.GetAttribute("data-ui-id"));
        var card = One(cut, "[data-testid=plugin-contribution]");
        Assert.Equal(("plugins.example.insights.token-savings", "card"), (card.GetAttribute("data-ui-id"), card.GetAttribute("data-kind")));
        Assert.Equal("1.2 M tokens saved", One(cut, "[data-ui-id='plugins.example.insights.token-savings.summary']").TextContent);
        Assert.Contains("From the plugin Example insights", card.TextContent);
        Assert.Equal("Per model", One(cut, "table caption").TextContent);
        Assert.Equal("/projects", One(cut, "a[href='/projects']").GetAttribute("href"));

        ui.Views.Clear();
        var empty = Slot(UiContributionKinds.Card);
        Assert.Empty(All(empty, "[data-testid=plugin-slot]"));
        Assert.Equal("", empty.Markup.Trim());
    }

    [Fact]
    public void A_failing_plugin_shows_an_error_card_and_the_other_contributions_stay()
    {
        ui.Views.Add(View("second", UiContributionKinds.Card, "Second card", UiSlots.Home));
        ui.Failing.Add("token-savings");
        ui.Throwing.Add("second");
        var cut = Slot(UiContributionKinds.Card);
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=plugin-contribution-failed]").Count), TestHost.Wait);
        Assert.Contains("This part could not be shown", cut.Markup);
        Assert.Contains("The plugin Example insights failed or did not answer in time", cut.Markup);

        // A retry after the plugin recovered shows the content.
        ui.Failing.Clear();
        All(cut, "[data-testid=plugin-contribution-failed] button")[0].Click();
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-content]"), TestHost.Wait);
    }

    [Fact]
    public void A_contribution_that_is_gone_disappears_and_buttons_call_the_plugins_action()
    {
        ui.Views.Add(View("gone", UiContributionKinds.Section, "Gone", UiSlots.Home));
        ui.Gone.Add("gone");
        var cut = Slot(UiContributionKinds.Section);
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-content]"), TestHost.Wait);
        // The gone contribution answers on its own (its render call runs in parallel with the others): wait until it has disappeared.
        cut.WaitForAssertion(() => Assert.Single(All(cut, "[data-testid=plugin-contribution]")), TestHost.Wait);
        One(cut, "[data-testid=plugin-action]").Click();
        cut.WaitForAssertion(() => Assert.Single(ui.Actions), TestHost.Wait);
        Assert.Equal(("example.insights/ui/usage", "refresh"), (ui.Actions[0].Key, ui.Actions[0].ActionId));
    }

    [Fact]
    public void The_plugin_page_shows_its_header_and_content_and_an_unavailable_page_says_so()
    {
        var cut = context.Render<PluginPage>(p => p.Add(c => c.PluginId, "example.insights").Add(c => c.PageId, "insights"));
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-content]"), TestHost.Wait);
        Assert.Contains("Token insights", One(cut, "h1").TextContent);
        Assert.Equal("plugins.example.insights.insights", One(cut, "[data-testid=plugin-contribution]").GetAttribute("data-ui-id"));

        var missing = context.Render<PluginPage>(p => p.Add(c => c.PluginId, "example.insights").Add(c => c.PageId, "nothing"));
        missing.WaitForAssertion(() => One(missing, "[data-testid=plugin-page-unavailable]"), TestHost.Wait);
        Assert.Contains("This plugin page is not available", missing.Markup);
    }

    [Fact]
    public void The_sidebar_lists_the_plugin_pages_and_the_top_bar_shows_the_plugins_figure()
    {
        var nav = context.Render<PluginNavSection>();
        nav.WaitForAssertion(() => One(nav, "[data-testid=nav-plugin-page]"), TestHost.Wait);
        Assert.Equal("/plugins/example.insights/insights", One(nav, "[data-testid=nav-plugin-page]").GetAttribute("href"));
        Assert.Contains("Plugin pages", nav.Markup);

        var bar = context.Render<PluginTopBarItems>();
        bar.WaitForAssertion(() => One(bar, "[data-testid=plugin-top-bar-item]"), TestHost.Wait);
        var item = One(bar, "[data-testid=plugin-top-bar-item]");
        Assert.Equal(("plugins.example.insights.savings-figure", "/plugins/example.insights/insights"), (item.GetAttribute("data-ui-id"), item.GetAttribute("href")));
        Assert.Equal("Example insights: Saved 1.2 M. Saved tokens this week", item.GetAttribute("aria-label"));
        Assert.Equal(item.GetAttribute("aria-label"), item.GetAttribute("title"));
        // One line like the resource indicator: the shared indicator classes, the icon first, then one text span with the label and the emphasised value.
        Assert.Contains("ci-sysind", item.ClassName);
        Assert.Equal(["svg", "span"], item.Children.Select(c => c.LocalName).ToArray());
        Assert.Equal("Saved 1.2 M", item.QuerySelector(".ci-sysind-metric")!.TextContent.Trim());
        Assert.Equal("1.2 M", item.QuerySelector(".ci-sysind-metric b")!.TextContent);
    }

    [Fact]
    public void A_settings_section_renders_the_plugins_form_and_saves_the_chosen_values()
    {
        var cut = context.Render<PluginSettingsSlot>(p => p.Add(c => c.Scope, UiSettingsScopes.User).Add(c => c.UiId, "account.profile.plugin-settings"));
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-settings-field]"), TestHost.Wait);
        Assert.Equal("plugins.example.insights.preferences", One(cut, "[data-testid=plugin-settings-section]").GetAttribute("data-ui-id"));
        One(cut, "input[type=radio][id$='-30d']").Change(true);
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-settings-save]"), TestHost.Wait);
        One(cut, "[data-testid=plugin-settings-save]").Click();
        cut.WaitForAssertion(() => Assert.Single(ui.Saved), TestHost.Wait);
        Assert.Equal(["30d"], ui.Saved[0].Values!["period"]);

        // Settings of the installation are not on the Profile page.
        var global = context.Render<PluginSettingsSlot>(p => p.Add(c => c.Scope, UiSettingsScopes.Global).Add(c => c.UiId, "admin.settings.plugin-settings"));
        Assert.Empty(All(global, "[data-testid=plugin-settings-section]"));
    }

    [Fact]
    public void The_theme_switch_offers_the_light_theme_and_the_plugins_themes()
    {
        context.Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Server", isInteractive: true));
        var light = context.Render<ThemeToggle>();
        One(light, "[data-testid=theme-toggle]").Click();
        light.WaitForAssertion(() => Assert.Single(All(light, "[data-testid=theme-option]")), TestHost.Wait);
        Assert.Equal("light", One(light, "[data-testid=theme-option]").GetAttribute("data-ui-key"));

        ui.Themes.Add(new UiThemeView("example.insights/midnight", "Midnight", "dark", "plugins.example.insights.midnight"));
        context.JSInterop.Setup<string>("ci.theme.get").SetResult("light");
        context.JSInterop.Setup<string?>("ci.theme.plugin").SetResult(null);
        var cut = context.Render<ThemeToggle>();
        cut.WaitForAssertion(() => One(cut, "[data-testid=theme-switch]"), TestHost.Wait);
        One(cut, "[data-testid=theme-toggle]").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-testid=theme-option]").Count), TestHost.Wait);
        var plugin = All(cut, "[data-testid=theme-option]")[1];
        Assert.Equal(("example.insights/midnight", "plugins.example.insights.midnight"), (plugin.GetAttribute("data-ui-key"), plugin.GetAttribute("data-ui-id")));
        Assert.Contains("Midnight (plugin)", plugin.TextContent);
        plugin.Click();
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.theme.setPlugin"
            && Equals(i.Arguments[0], "example.insights/midnight") && Equals(i.Arguments[1], "dark")), TestHost.Wait);
    }

    [Fact]
    public void Administrators_hide_and_show_single_contributions()
    {
        var cut = context.Render<PluginUiContributionsSection>(p => p.Add(c => c.Items, ui.Views));
        cut.WaitForAssertion(() => Assert.Equal(5, All(cut, "[data-testid=ui-contribution-toggle]").Count), TestHost.Wait);
        Assert.Equal("admin.plugins.features.items", One(cut, "[data-testid=plugin-ui-contributions]").GetAttribute("data-ui-id"));
        All(cut, "[data-testid=ui-contribution-toggle]")[0].Click();
        cut.WaitForAssertion(() => Assert.Single(ui.Visibility), TestHost.Wait);
        Assert.Equal(("example.insights/ui/token-savings", true), (ui.Visibility[0].Key, ui.Visibility[0].Hidden));
        cut.WaitForAssertion(() => One(cut, "[data-testid=ui-contribution-hidden]"), TestHost.Wait);
    }

    [Fact]
    public void Number_and_text_fields_render_with_their_unit_range_and_length_and_save_the_typed_values()
    {
        ui.ScalarFields = true;
        var cut = context.Render<PluginSettingsSlot>(p => p.Add(c => c.Scope, UiSettingsScopes.User).Add(c => c.UiId, "account.profile.plugin-settings"));
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-settings-number]"), TestHost.Wait);
        var number = One(cut, "[data-testid=plugin-settings-number]");
        Assert.Equal(("number", "1000", "10000000", "1000", "250000", "ltr"),
            (number.GetAttribute("type"), number.GetAttribute("min"), number.GetAttribute("max"), number.GetAttribute("step"), number.GetAttribute("value"), number.GetAttribute("dir")));
        Assert.True(number.HasAttribute("required"));
        Assert.Equal("tokens", One(cut, "[data-testid=plugin-settings-unit]").TextContent);
        Assert.Equal("From 1,000 to 10,000,000", One(cut, "[data-testid=plugin-settings-range]").TextContent);
        // The unit, the range and the help are the input's description (screen readers read them with the field).
        var describedBy = number.GetAttribute("aria-describedby")!.Split(' ');
        Assert.Equal(3, describedBy.Length);
        Assert.Equal("tokens", One(cut, "#" + describedBy[0]).TextContent);
        Assert.Equal("A warning appears above it.", One(cut, "#" + describedBy[2]).TextContent);
        Assert.Equal(number.GetAttribute("id"), One(cut, "[data-kind=number] label").GetAttribute("for"));

        var text = One(cut, "[data-testid=plugin-settings-text]");
        Assert.Equal(("text", "60", "auto", "Insights"), (text.GetAttribute("type"), text.GetAttribute("maxlength"), text.GetAttribute("dir"), text.GetAttribute("value")));
        Assert.Equal("Maximum length: 60", One(cut, "[data-testid=plugin-settings-length]").TextContent);

        number.Change("500000");
        text.Change("Weekly report");
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-settings-save]"), TestHost.Wait);
        One(cut, "[data-testid=plugin-settings-save]").Click();
        cut.WaitForAssertion(() => Assert.Single(ui.Saved), TestHost.Wait);
        Assert.Equal(["500000"], ui.Saved[0].Values!["budget"]);
        Assert.Equal(["Weekly report"], ui.Saved[0].Values!["title"]);
        Assert.Equal(["7d"], ui.Saved[0].Values!["period"]);
    }

    [Fact]
    public void The_servers_validation_message_of_a_number_is_shown_at_the_field_and_linked_to_it()
    {
        ui.ScalarFields = true;
        ui.SaveErrors = new Dictionary<string, string[]> { ["budget"] = ["The value must be at least 1000."] };
        var cut = context.Render<PluginSettingsSlot>(p => p.Add(c => c.Scope, UiSettingsScopes.User).Add(c => c.UiId, "account.profile.plugin-settings"));
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-settings-number]"), TestHost.Wait);
        One(cut, "[data-testid=plugin-settings-number]").Change("5");
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-settings-save]"), TestHost.Wait);
        One(cut, "[data-testid=plugin-settings-save]").Click();
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-settings-error]"), TestHost.Wait);
        var error = One(cut, "[data-testid=plugin-settings-error]");
        Assert.Equal("The value must be at least 1000.", error.TextContent);
        Assert.Equal("alert", error.GetAttribute("role"));
        var input = One(cut, "[data-testid=plugin-settings-number]");
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Contains(error.GetAttribute("id")!, input.GetAttribute("aria-describedby")!.Split(' '));
        Assert.Contains("ci-control-invalid", input.ParentElement!.ClassList);
    }

    [Fact]
    public void Number_fields_stay_left_to_right_with_arabic_texts_and_numbers_in_arabic()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar");
        ui.ScalarFields = true;
        var cut = context.Render<PluginSettingsSlot>(p => p.Add(c => c.Scope, UiSettingsScopes.User).Add(c => c.UiId, "account.profile.plugin-settings"));
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-settings-number]"), TestHost.Wait);
        // The input takes invariant numbers left to right; the hint is Arabic, with the numbers in the user's format.
        Assert.Equal(("ltr", "250000"), (One(cut, "[data-testid=plugin-settings-number]").GetAttribute("dir"), One(cut, "[data-testid=plugin-settings-number]").GetAttribute("value")));
        var range = One(cut, "[data-testid=plugin-settings-range]").TextContent;
        Assert.StartsWith("من ", range);
        Assert.Contains(1000.ToString("#,0", CultureInfo.GetCultureInfo("ar")), range);
        Assert.Equal("auto", One(cut, "[data-testid=plugin-settings-text]").GetAttribute("dir"));
        Assert.DoesNotContain("Maximum length", cut.Markup);
    }

    [Fact]
    public void A_button_that_generates_a_file_starts_the_download_and_keeps_the_link()
    {
        context.Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Server", isInteractive: true));
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        ui.Download = new UiDownloadLink("/api/v1/ui-contributions/downloads/abc123", "token-usage.csv", "text/csv", 2048, new string('a', 64),
            new DateTimeOffset(2026, 11, 28, 12, 5, 0, TimeSpan.Zero));
        var cut = Slot(UiContributionKinds.Card);
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-action]"), TestHost.Wait);
        One(cut, "[data-testid=plugin-action]").Click();
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-download]"), TestHost.Wait);
        var notice = One(cut, "[data-testid=plugin-download]");
        Assert.Equal(("plugins.example.insights.token-savings.download", "status"), (notice.GetAttribute("data-ui-id"), notice.GetAttribute("role")));
        var link = One(cut, "[data-testid=plugin-download-link]");
        Assert.Equal(("http://localhost/api/v1/ui-contributions/downloads/abc123", "token-usage.csv"), (link.GetAttribute("href"), link.GetAttribute("download")));
        Assert.Contains("Your file is ready.", notice.TextContent);
        Assert.Contains("2", notice.TextContent);
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "ci.downloadUrl"
            && Equals(i.Arguments[0], "http://localhost/api/v1/ui-contributions/downloads/abc123") && Equals(i.Arguments[1], "token-usage.csv")), TestHost.Wait);
    }

    [Fact]
    public void The_download_notice_renders_right_to_left_with_the_file_name_isolated()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        context.Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Server", isInteractive: true));
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        ui.Download = new UiDownloadLink("/api/v1/ui-contributions/downloads/xyz", "token-usage.csv", "text/csv", 10, new string('b', 64), DateTimeOffset.UtcNow.AddMinutes(5));
        var cut = Slot(UiContributionKinds.Card);
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-action]"), TestHost.Wait);
        One(cut, "[data-testid=plugin-action]").Click();
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-download]"), TestHost.Wait);
        var notice = One(cut, "[data-testid=plugin-download]");
        Assert.Contains("ملفك جاهز.", notice.TextContent);
        Assert.DoesNotContain("Your file is ready", notice.TextContent);
        // The Latin file name is a bidi isolate inside the Arabic sentence.
        Assert.Equal("token-usage.csv", One(cut, "[data-testid=plugin-download-link] bdi").TextContent);
    }

    [Fact]
    public void Contributions_render_right_to_left_in_arabic()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        ui.Failing.Add("usage");
        var cut = Slot(UiContributionKinds.Section);
        cut.WaitForAssertion(() => One(cut, "[data-testid=plugin-contribution-failed]"), TestHost.Wait);
        // The host's texts are Arabic; the plugin's own texts stay as the plugin wrote them.
        Assert.DoesNotContain("This part could not be shown", cut.Markup);
        Assert.Contains("Example insights", cut.Markup);
        var cards = Slot(UiContributionKinds.Card);
        cards.WaitForAssertion(() => One(cards, "[data-testid=plugin-content]"), TestHost.Wait);
        // Arrows of links are mirrored in right-to-left pages (css/rtl.css).
        Assert.Contains("ci-icon-flip", One(cards, "a[href='/projects'] svg").GetAttribute("class"));
        Assert.DoesNotContain("From the plugin", cards.Markup);
    }
}
