// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The extension point ui-contributions (plugin API 1.6) with a fake provider: without one nothing changes; with one its contributions are
/// checked (ids, kinds, versions, slots, themes), shown to their audience only while the plugin says they are available, their content is made
/// safe (plain texts, links of this application or https only, limits), a failing or slow plugin yields an error card and a fallback report,
/// actions are limited to the offered buttons and audited, settings are validated, stored per user or for the installation and audited, the
/// hide list is audited and also hides top-bar-indicators figures, and the theme style sheet holds --ci-* colour tokens only.
/// </summary>
public sealed class UiContributionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly AccessScope Admin = TestEnvironment.Admin;
    private static readonly AccessScope Reader = new()
    {
        IsAuthenticated = true, UserId = "reader-1", DisplayName = "reader", ReadableProjects = new HashSet<string> { "my-blog" },
    };
    private const string Provider = "test.plugin/insights";

    /// <summary>A provider with one contribution of every kind, some invalid ones and switchable behaviour.</summary>
    private sealed class TestUi() : TestExtension("insights"), IUiContributionProvider
    {
        public string Availability { get; set; } = "ok";
        public string Render { get; set; } = "ok";
        public List<UiRequest> Requests { get; } = [];
        public List<string> Actions { get; } = [];

        public IReadOnlyList<UiContribution> GetContributions() =>
        [
            new("insights", UiContributionKinds.Page, "Token insights") { Description = "Savings per project.", Icon = "chart" },
            new("token-savings", UiContributionKinds.Card, "Token savings") { Slot = UiSlots.Home, Order = 2 },
            new("project-usage", UiContributionKinds.Section, "Project usage") { Slot = UiSlots.Project },
            new("ops-only", UiContributionKinds.Section, "Operations view") { Slot = UiSlots.Operations },
            new("admins", UiContributionKinds.Card, "For administrators") { Slot = UiSlots.Home, Audience = UiAudiences.Administrators, Order = 1 },
            new("savings-figure", UiContributionKinds.TopBar, "Savings in the top bar") { Opens = "insights" },
            new("preferences", UiContributionKinds.Settings, "Insights preferences"),
            new("defaults", UiContributionKinds.Settings, "Insights defaults") { SettingsScope = UiSettingsScopes.Global },
            new("midnight", UiContributionKinds.Theme, "Midnight")
            {
                Theme = new UiTheme("dark", new Dictionary<string, string>
                {
                    ["--ci-bg"] = "#000000", ["--ci-accent"] = "rgb(10, 20, 30)", ["--ci-text"] = "url(https://example.org/x.png)",
                    ["color"] = "#ffffff", ["--ci-surface"] = "#fff; } body { display: none", ["--ci-border"] = "hsl(200, 10%, 20%)",
                }),
            },
            // Left out: an invalid id, an unknown kind, a section without a slot, a newer kind version, a theme without a base, a duplicate id.
            new("Bad Id", UiContributionKinds.Page, "Bad"),
            new("unknown", "widget", "Unknown kind"),
            new("no-slot", UiContributionKinds.Section, "No slot"),
            new("future", UiContributionKinds.Card, "Future") { Slot = UiSlots.Home, KindVersion = 99 },
            new("no-base", UiContributionKinds.Theme, "No base") { Theme = new UiTheme("sepia", new Dictionary<string, string>()) },
            new("insights", UiContributionKinds.Card, "Duplicate") { Slot = UiSlots.Home },
        ];

        public Task<UiAvailability> GetAvailabilityAsync(UiRequest request, CancellationToken cancellationToken) => Availability switch
        {
            "refuse" => throw new PluginWorkRefusedException("trial-ended"),
            "fail" => throw new InvalidOperationException("broken"),
            "off" => Task.FromResult(new UiAvailability(false, null, "Switched off in the plugin's settings.")),
            "partial" => Task.FromResult(new UiAvailability(true, ["token-savings"], "No data yet.")),
            _ => Task.FromResult(UiAvailability.All),
        };

        public async Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken)
        {
            lock (Requests) Requests.Add(request);
            switch (Render)
            {
                case "fail": throw new InvalidOperationException("render broke");
                case "slow": await Task.Delay(TimeSpan.FromSeconds(8), CancellationToken.None); break;
                case "refuse": throw new PluginWorkRefusedException("trial-ended");
            }
            var period = request.Settings.GetValueOrDefault("preferences")?.GetValueOrDefault("period")?.FirstOrDefault() ?? "7d";
            return new UiContent(
            [
                new UiHeading("Saved <b>tokens</b>\n"),
                new UiText("Line one\nLine two") { Key = "intro" },
                new UiStats([new UiStat("Saved", "1.2 M", "period " + period, UiTones.Success), new UiStat("Bad tone", "1", null, "purple")]),
                new UiTable("Per model", ["Model", "Tokens"], [["e5-small", "800 k", "extra cell"], ["bge-m3"]]),
                new UiBars([new UiBar("e5-small", 140), new UiBar("bge-m3", double.NaN, "0")]),
                new UiLink("Projects", "/projects"),
                new UiLink("Docs", "https://docs.example.org/insights"),
                new UiLink("Script", "javascript:alert(1)"),
                new UiLink("Other host", "//evil.example.org/"),
                new UiLink("Plain http", "http://example.org/"),
                new UiButtons([new UiButton("refresh", "Refresh") { Primary = true }, new UiButton("Bad Id", "Bad")]),
                new UiCallout("error", "Something to know") { Key = "Bad Key" },
            ]) { Figure = new UiFigure("Saved", "1.2 M", "Saved tokens this week", UiTones.Success) };
        }

        public Task<UiActionResult> InvokeActionAsync(UiRequest request, string actionId, CancellationToken cancellationToken)
        {
            lock (Actions) Actions.Add(actionId);
            return Task.FromResult(new UiActionResult("Refreshed.", [new ExtensionAuditChange("cache.generation", "1", "2")]));
        }

        public Task<TopBarSettingsForm> GetSettingsAsync(UiRequest request, CancellationToken cancellationToken)
        {
            var id = request.ContributionId!;
            var stored = request.Settings.GetValueOrDefault(id);
            return Task.FromResult(new TopBarSettingsForm(id == "preferences" ? "Preferences" : "Defaults", null,
            [
                new TopBarSettingField("period", "Period", TopBarSettingKinds.Choice, [new("7d", "7 days"), new("30d", "30 days")],
                    stored?.GetValueOrDefault("period") ?? ["7d"]),
            ]));
        }
    }

    private sealed class TestTopBar() : TestExtension("gpu"), ITopBarIndicatorProvider
    {
        public Task<TopBarIndicatorResult> GetFiguresAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new TopBarIndicatorResult([new TopBarFigure("gpu-0", "RTX 4090", 42)]));

        public Task<TopBarSettingsForm> GetSettingsAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new TopBarSettingsForm("GPU", null, []));
    }

    private static async Task<(TestEnvironment Env, FakeExtensionResolver Resolver, UiContributionService Service, TestUi Plugin)> CreateAsync(bool withProvider = true)
    {
        var resolver = new FakeExtensionResolver();
        var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddSingleton<IExtensionPointResolver>(resolver));
        var plugin = new TestUi();
        if (withProvider) resolver.Add(PluginExtensionPoints.UiContributions, plugin);
        var service = new UiContributionService(resolver, env.Services.GetRequiredService<ExtensionStateStore>(), env.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<UiContributionService>.Instance);
        return (env, resolver, service, plugin);
    }

    private static async Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct));

    [Fact]
    public async Task Without_a_provider_nothing_changes_and_the_host_registers_the_point_under_plugin_api_1_6()
    {
        var (env, _, service, _) = await CreateAsync(withProvider: false);
        await using var _env = env;
        Assert.Empty(await service.ListAsync(Admin, true, Ct));
        Assert.Empty(await service.VisibleAsync(Admin, UiContributionKinds.Card, UiSlots.Home, null, Ct));
        Assert.Empty(await service.ThemesAsync(Ct));
        Assert.DoesNotContain("data-ci-theme", (await service.ThemeStylesheetAsync(Ct)).Css, StringComparison.Ordinal);
        await Assert.ThrowsAsync<NotFoundException>(() => service.RenderAsync(Admin, Provider + "/insights", null, Ct));
        Assert.IsType<UiContributionService>(env.Services.GetRequiredService<IUiContributions>());
        var point = PluginExtensionPoints.Find(PluginExtensionPoints.UiContributions)!;
        Assert.Equal(6, PluginApiRevisions.UiContributions);
        Assert.Equal(PluginApiRevisions.UiContributions, PluginCapabilities.RevisionOf(point.Name));
        Assert.True(point.AllowsFeature(["dark-mode"]));
    }

    [Fact]
    public async Task Contributions_are_checked_and_shown_to_their_audience_only()
    {
        var (env, _, service, _) = await CreateAsync();
        await using var _env = env;
        var all = await service.ListAsync(Admin, true, Ct);
        Assert.Equal(["admins", "defaults", "insights", "midnight", "ops-only", "preferences", "project-usage", "savings-figure", "token-savings"],
            all.Select(v => v.Id).Order(StringComparer.Ordinal));
        var page = all.Single(v => v.Id == "insights");
        Assert.Equal((Provider + "/insights", "/plugins/test.plugin/insights", "plugins.test.plugin.insights", "chart"), (page.Key, page.Route, page.UiId, page.Icon));
        Assert.Equal("/plugins/test.plugin/insights", all.Single(v => v.Id == "savings-figure").Route);
        Assert.Equal(UiAudiences.Administrators, all.Single(v => v.Id == "ops-only").Audience);
        Assert.Equal(UiAudiences.Administrators, all.Single(v => v.Id == "defaults").Audience);
        Assert.Equal(("test.plugin/midnight", "dark"), (all.Single(v => v.Id == "midnight").ThemeId, all.Single(v => v.Id == "midnight").ThemeBase));

        // Cards of the home page in their order: the administrators' card first (order 1) for administrators, left out for readers.
        Assert.Equal(["admins", "token-savings"], (await service.VisibleAsync(Admin, UiContributionKinds.Card, UiSlots.Home, null, Ct)).Select(v => v.Id));
        Assert.Equal(["token-savings"], (await service.VisibleAsync(Reader, UiContributionKinds.Card, UiSlots.Home, null, Ct)).Select(v => v.Id));
        Assert.Empty(await service.VisibleAsync(Reader, UiContributionKinds.Section, UiSlots.Operations, null, Ct));
        Assert.DoesNotContain(await service.ListAsync(Reader, false, Ct), v => v.Audience == UiAudiences.Administrators);
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.ListAsync(Reader, true, Ct));
        Assert.Empty(await service.VisibleAsync(AccessScope.Anonymous, UiContributionKinds.Page, null, null, Ct));

        // A project section only for a readable project, with the project in the request.
        Assert.Empty(await service.VisibleAsync(Reader, UiContributionKinds.Section, UiSlots.Project, "advanced-calculator", Ct));
        Assert.Single(await service.VisibleAsync(Reader, UiContributionKinds.Section, UiSlots.Project, "my-blog", Ct));
        await Assert.ThrowsAsync<NotFoundException>(() => service.RenderAsync(Reader, Provider + "/project-usage", "advanced-calculator", Ct));
        var rendered = await service.RenderAsync(Reader, Provider + "/project-usage", "my-blog", Ct);
        Assert.False(rendered.Failed);
    }

    [Fact]
    public async Task Content_is_made_safe_and_shortened()
    {
        var (env, _, service, plugin) = await CreateAsync();
        await using var _env = env;
        var rendered = await service.RenderAsync(Reader, Provider + "/insights", null, Ct);
        Assert.False(rendered.Failed);
        var blocks = rendered.Content.Blocks;
        Assert.Equal("Saved <b>tokens</b>", Assert.IsType<UiHeading>(blocks[0]).Text);
        var text = Assert.IsType<UiText>(blocks[1]);
        Assert.Equal(("Line one\nLine two", "intro"), (text.Text, text.Key));
        var stats = Assert.IsType<UiStats>(blocks[2]);
        Assert.Equal([UiTones.Success, null], stats.Items.Select(s => s.Tone));
        var table = Assert.IsType<UiTable>(blocks[3]);
        Assert.All(table.Rows, r => Assert.Equal(2, r.Count));
        Assert.Equal([100d, 0d], Assert.IsType<UiBars>(blocks[4]).Items.Select(b => b.Percent));
        // Only links of this application and https addresses remain.
        Assert.Equal(["/projects", "https://docs.example.org/insights"], blocks.OfType<UiLink>().Select(l => l.Href));
        Assert.Equal(["refresh"], blocks.OfType<UiButtons>().Single().Items.Select(b => b.Id));
        Assert.Null(blocks.OfType<UiCallout>().Single().Key);
        // The figure is for top-bar items only.
        Assert.Null(rendered.Content.Figure);
        Assert.Equal("1.2 M", (await service.RenderAsync(Reader, Provider + "/savings-figure", null, Ct)).Content.Figure!.Value);
        var request = plugin.Requests.Last();
        Assert.Equal(("savings-figure", "reader-1", false), (request.ContributionId, request.UserId, request.IsAdministrator));
        Assert.Null(UiContributionService.SafeHref("data:text/html,x"));
        Assert.Null(UiContributionService.SafeHref("https://user:secret@example.org/"));
        Assert.Null(UiContributionService.SafeHref("/a b"));
    }

    [Fact]
    public async Task A_failing_or_refusing_plugin_never_breaks_the_page()
    {
        var (env, resolver, service, plugin) = await CreateAsync();
        await using var _env = env;
        plugin.Render = "fail";
        var failed = await service.RenderAsync(Admin, Provider + "/token-savings", null, Ct);
        Assert.True(failed.Failed);
        Assert.Empty(failed.Content.Blocks);
        Assert.Contains(resolver.Fallbacks, f => f.Point == PluginExtensionPoints.UiContributions && f.Key == Provider + "/token-savings" && f.Reason.Contains("render broke"));

        // A refusal (no licence) means "not available": the contribution disappears.
        plugin.Render = "refuse";
        await Assert.ThrowsAsync<NotFoundException>(() => service.RenderAsync(Admin, Provider + "/token-savings", null, Ct));

        // The provider's availability: off hides everything, a partial answer hides one contribution, a refusal or a failure hides everything.
        foreach (var (behaviour, visible) in new[] { ("off", 0), ("partial", 1), ("refuse", 0), ("fail", 0) })
        {
            plugin.Availability = behaviour;
            var fresh = new UiContributionService(resolver, env.Services.GetRequiredService<ExtensionStateStore>(), env.Services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<UiContributionService>.Instance);
            Assert.Equal(visible, (await fresh.VisibleAsync(Admin, UiContributionKinds.Card, UiSlots.Home, null, Ct)).Count);
            if (behaviour == "off")
                Assert.Equal("Switched off in the plugin's settings.", (await fresh.ListAsync(Admin, true, Ct)).First().Problem);
        }
    }

    [Fact]
    public async Task A_slow_plugin_shows_an_error_card_after_the_time_limit()
    {
        var (env, resolver, service, plugin) = await CreateAsync();
        await using var _env = env;
        plugin.Render = "slow";
        var started = DateTimeOffset.UtcNow;
        var rendered = await service.RenderAsync(Admin, Provider + "/insights", null, Ct);
        Assert.True(rendered.Failed);
        Assert.True(DateTimeOffset.UtcNow - started < TimeSpan.FromSeconds(7.5));
        Assert.Contains(resolver.Fallbacks, f => f.Reason.Contains("slower than"));
    }

    [Fact]
    public async Task Administrators_hide_contributions_for_everyone_audited_and_top_bar_figures_too()
    {
        var (env, resolver, service, _) = await CreateAsync();
        await using var _env = env;
        resolver.Add(PluginExtensionPoints.TopBarIndicators, new TestTopBar());
        var all = await service.ListAsync(Admin, true, Ct);
        var figures = Assert.Single(all, v => v.Point == PluginExtensionPoints.TopBarIndicators);
        Assert.Equal(("test.plugin/gpu", UiContributionKinds.TopBar), (figures.Key, figures.Kind));

        await Assert.ThrowsAsync<AccessDeniedException>(() => service.SetHiddenAsync(Reader, new UiVisibilityRequest(Provider + "/token-savings", true), Ct));
        await Assert.ThrowsAsync<NotFoundException>(() => service.SetHiddenAsync(Admin, new UiVisibilityRequest("test.plugin/insights/nothing", true), Ct));
        var hidden = await service.SetHiddenAsync(Admin, new UiVisibilityRequest(Provider + "/token-savings", true), Ct);
        Assert.True(hidden.Hidden);
        Assert.Empty(await service.VisibleAsync(Reader, UiContributionKinds.Card, UiSlots.Home, null, Ct));
        Assert.True((await service.ListAsync(Admin, true, Ct)).Single(v => v.Id == "token-savings").Hidden);
        await service.SetHiddenAsync(Admin, new UiVisibilityRequest(Provider + "/token-savings", true), Ct); // unchanged: no second entry
        await service.SetHiddenAsync(Admin, new UiVisibilityRequest("test.plugin/gpu", true), Ct);

        var audit = await AuditAsync(env, "ui-contribution.visibility-changed");
        Assert.Equal(2, audit.Count);
        Assert.Equal(Provider + "/token-savings", audit[0].Target);
        Assert.Contains("no", audit[0].Details);
        Assert.Contains("yes", audit[0].Details);

        // The top bar's figures of the hidden top-bar-indicators contribution are not shown.
        var topBar = new TopBarIndicatorService(resolver, env.Services.GetRequiredService<ExtensionStateStore>(), env.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<TopBarIndicatorService>.Instance) { Snapshot = () => null };
        Assert.Empty((await topBar.GetAsync(Admin, Ct)).Contributions);
        await service.SetHiddenAsync(Admin, new UiVisibilityRequest("test.plugin/gpu", false), Ct);
        env.Services.GetRequiredService<ExtensionStateStore>().Invalidate();
        Assert.Single((await topBar.GetAsync(Admin, Ct)).Contributions);
    }

    [Fact]
    public async Task Actions_are_limited_to_the_offered_buttons_and_audited()
    {
        var (env, _, service, plugin) = await CreateAsync();
        await using var _env = env;
        await Assert.ThrowsAsync<NotFoundException>(() => service.InvokeAsync(Reader, new UiActionRequest(Provider + "/insights", "delete-everything"), Ct));
        var readOnlyKey = Reader with { ApiKeyId = "key-1", ApiKeyScopes = [ApiKeyScopes.Read] };
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.InvokeAsync(readOnlyKey, new UiActionRequest(Provider + "/insights", "refresh"), Ct));
        Assert.Empty(plugin.Actions);

        var outcome = await service.InvokeAsync(Reader, new UiActionRequest(Provider + "/insights", "refresh"), Ct);
        Assert.Equal((true, "Refreshed."), (outcome.Succeeded, outcome.Message));
        Assert.Equal(["refresh"], plugin.Actions);
        var audit = Assert.Single(await AuditAsync(env, "ui-contribution.action"));
        Assert.Equal((Provider + "/insights", "reader-1", true), (audit.Target, audit.ActorId, audit.Success));
        Assert.Contains("action: refresh", audit.Details);
        Assert.Contains("cache.generation", audit.Details);
    }

    [Fact]
    public async Task Settings_are_validated_stored_per_user_or_for_the_installation_and_audited()
    {
        var (env, _, service, plugin) = await CreateAsync();
        await using var _env = env;
        var form = await service.GetSettingsAsync(Reader, Provider + "/preferences", Ct);
        Assert.Equal(["7d"], form.Form.Fields.Single().Values);
        var invalid = await Assert.ThrowsAsync<ValidationException>(() => service.SaveSettingsAsync(Reader,
            new TopBarSettingsRequest(Provider + "/preferences", new Dictionary<string, IReadOnlyList<string>> { ["period"] = ["1y"] }), Ct));
        Assert.Contains("period", invalid.Errors.Keys);

        var saved = await service.SaveSettingsAsync(Reader, new TopBarSettingsRequest(Provider + "/preferences",
            new Dictionary<string, IReadOnlyList<string>> { ["period"] = ["30d"] }), Ct);
        Assert.Equal(["30d"], saved.Form.Fields.Single().Values);
        // The value reaches the plugin's content for this user only.
        Assert.Equal("period 30d", Assert.IsType<UiStats>((await service.RenderAsync(Reader, Provider + "/insights", null, Ct)).Content.Blocks[2]).Items[0].Hint);
        Assert.Equal("period 7d", Assert.IsType<UiStats>((await service.RenderAsync(Admin, Provider + "/insights", null, Ct)).Content.Blocks[2]).Items[0].Hint);
        Assert.Equal(["30d"], plugin.Requests.First(r => r.UserId == "reader-1" && r.ContributionId == "insights").Settings["preferences"]["period"]);

        // Settings of the installation: administrators only.
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetSettingsAsync(Reader, Provider + "/defaults", Ct));
        await service.SaveSettingsAsync(Admin, new TopBarSettingsRequest(Provider + "/defaults", new Dictionary<string, IReadOnlyList<string>> { ["period"] = ["30d"] }), Ct);
        Assert.Equal(["30d"], (await service.GetSettingsAsync(Admin, Provider + "/defaults", Ct)).Form.Fields.Single().Values);
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetSettingsAsync(Reader, Provider + "/insights", Ct));

        var audit = await AuditAsync(env, "ui-contribution.settings-changed");
        Assert.Equal(2, audit.Count);
        Assert.Contains("7 days (7d)", audit[0].Details);
        Assert.Contains("30 days (30d)", audit[0].Details);
        Assert.EndsWith("(installation)", audit[1].Target);
    }

    [Fact]
    public async Task The_theme_style_sheet_holds_only_colour_tokens_of_available_themes()
    {
        var (env, _, service, _) = await CreateAsync();
        await using var _env = env;
        var theme = Assert.Single(await service.ThemesAsync(Ct));
        Assert.Equal(("test.plugin/midnight", "Midnight", "dark", "plugins.test.plugin.midnight"), (theme.Id, theme.Title, theme.Base, theme.UiId));
        var (css, etag) = await service.ThemeStylesheetAsync(Ct);
        Assert.Contains(":root[data-ci-theme=\"test.plugin/midnight\"] { color-scheme: dark; --ci-bg: #000000; --ci-accent: rgb(10, 20, 30); --ci-border: hsl(200, 10%, 20%); }", css);
        Assert.DoesNotContain("url(", css);
        Assert.DoesNotContain("display: none", css);
        Assert.DoesNotContain("color: #ffffff", css);
        Assert.StartsWith("\"", etag);

        await service.SetHiddenAsync(Admin, new UiVisibilityRequest(Provider + "/midnight", true), Ct);
        Assert.Empty(await service.ThemesAsync(Ct));
        Assert.DoesNotContain("midnight", (await service.ThemeStylesheetAsync(Ct)).Css);
    }
}
