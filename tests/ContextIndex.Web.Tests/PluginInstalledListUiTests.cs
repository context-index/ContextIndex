// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Bunit;
using ContextIndex.Analyzers;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Pages.Admin;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Administration → Plugins → Plugin assemblies for hundreds of plugins: compact rows (status, verified publisher, licence in short, update
/// available, Approve and a menu), search, filters and pages of 25 rows; a row expands to its details with shortened hashes and the dependency
/// files behind one summary; a deep link opens, scrolls to and highlights a plugin's row; a free plugin's licence shows the state of its free licence
/// without the activation warning; right to left in Arabic.
/// </summary>
public sealed partial class PluginInstalledListUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FeatureUsageCounters usage = new();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public PluginInstalledListUiTests()
    {
        UseCulture("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton(usage);
        context.Services.AddBuiltInAnalyzers();
        context.Services.AddSingleton<AnalyzerRegistry>();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    private static string Hash(int seed, char fill = 'a') => (seed.ToString("x8", CultureInfo.InvariantCulture) + new string(fill, 56))[..64];

    /// <summary>A plugin row: every fifth waits for an approval, every seventh failed, others are active; publishers alternate.</summary>
    private static PluginInfo Plugin(int i, string? status = null, PluginPricing? pricing = null, PluginLicenseInfo? license = null, int dependencies = 8,
        bool dependenciesApproved = true)
    {
        status ??= i % 5 == 0 ? PluginStatuses.NotApproved : i % 7 == 0 ? PluginStatuses.Failed : PluginStatuses.Active;
        var id = $"acme.plugin-{i:000}";
        var publisher = i % 2 == 0 ? "Acme Ltd" : "Example GmbH";
        return new PluginInfo($"{id}/Acme.Plugin{i}.dll", Hash(i), 40_000 + i, Hash(i, 'b'), status, status == PluginStatuses.Failed ? "The plugin threw on load." : null,
            id, status == PluginStatuses.Active ? id : null, $"Plugin {i:000}", "1.0." + i, "Acme.Plugin" + i, status == PluginStatuses.Active ? "database" : null, null,
            Enumerable.Range(1, dependencies).Select(d => new PluginDependencyInfo($"{id}/lib/Dependency{d}.dll", Hash(i * 100 + d, 'c'), 10_000, dependenciesApproved)).ToList(),
            status == PluginStatuses.Active ? ["content-analyzer:acme"] : [], false, FileOnDisk: true, UnloadPending: false,
            CanApprove: status == PluginStatuses.NotApproved, CanRevoke: status == PluginStatuses.Active, Folder: id, CanUninstall: true,
            Verification: new PluginPackageVerificationInfo(i % 3 == 0 ? PluginPackageVerificationInfo.Untrusted : PluginPackageVerificationInfo.Trusted, publisher,
                Hash(i, 'f'), "AB:CD:EF:01:23:45:67:89:AB:CD:EF:01:23:45:67:89", "ECDSA P-256", DateTimeOffset.UtcNow, ""),
            License: license, Publisher: publisher, Pricing: pricing ?? new PluginPricing(i % 4 == 0 ? PluginPricingModels.Paid : PluginPricingModels.Free, false),
            Capabilities: i % 2 == 0 ? ["content-analyzer"] : ["content-analyzer", PluginExtensionPoints.UiContributions]);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(15, false)]
    public async Task Approval_requires_review_for_verified_packages_and_the_id_for_unverified_packages(int index, bool trusted)
    {
        var plugin = Plugin(index);
        var cut = context.Render<PluginApprovalDialog>();
        await cut.InvokeAsync(() => cut.Instance.Open(plugin));
        Assert.True(One(cut, "[data-testid=plugin-approve-confirm]").HasAttribute("disabled"));
        if (trusted)
        {
            Assert.Empty(All(cut, "[data-testid=plugin-confirm-id]"));
            One(cut, "[data-testid=plugin-reviewed]").Change(true);
        }
        else
        {
            Assert.Empty(All(cut, "[data-testid=plugin-reviewed]"));
            One(cut, "[data-testid=plugin-confirm-id]").Input(plugin.ExpectedPluginId);
        }
        Assert.False(One(cut, "[data-testid=plugin-approve-confirm]").HasAttribute("disabled"));
    }

    [Fact]
    public async Task A_package_this_installation_refuses_opens_a_dialog_that_says_why_and_offers_no_approval()
    {
        var plugin = Plugin(5) with { CanApprove = false };
        var cut = context.Render<PluginApprovalDialog>();
        await cut.InvokeAsync(() => cut.Instance.Open(plugin));
        Assert.Contains(ContextIndex.Core.Text.ServiceMessages.PluginFirstPartyRequired, One(cut, "[data-testid=plugin-approve-refused]").TextContent, StringComparison.Ordinal);
        Assert.True(One(cut, "[data-testid=plugin-approve-confirm]").HasAttribute("disabled"));
        Assert.Empty(All(cut, "[data-testid=plugin-confirm-id], [data-testid=plugin-reviewed], [data-ui-id='admin.plugins.approve-dialog.note']"));
    }

    private static IReadOnlyList<PluginInfo> Many(int count) => Enumerable.Range(1, count).Select(i => Plugin(i)).ToList();

    private IRenderedComponent<PluginInstalledList> List(IReadOnlyList<PluginInfo> plugins, string? focus = null, IReadOnlyDictionary<string, string>? updates = null,
        Action<PluginInfo>? approved = null) =>
        context.Render<PluginInstalledList>(p => p
            .Add(c => c.Plugins, plugins.Select(plugin => plugin with { Lifecycle = PluginLifecycle.Describe(plugin, [], updates?.GetValueOrDefault(plugin.ExpectedPluginId)) }).ToList())
            .Add(c => c.OnApprove, (PluginInfo plugin) => approved?.Invoke(plugin)));

    [Fact]
    public void The_installed_test_package_has_a_test_badge()
    {
        var cut = List([Plugin(1) with { IsTest = true }, Plugin(2)]);
        Assert.Equal("Test", Assert.Single(cut.FindAll("[data-ui-id='admin.plugins.assemblies.card.test']")).TextContent.Trim());
    }

    [Fact]
    public void Every_plugin_card_has_the_usage_sharing_switch_with_the_state_of_its_plugin()
    {
        var cut = List([Plugin(1) with { SharesUsageStatistics = false }, Plugin(2), Plugin(3) with { UsageStatisticsActive = false }]);
        var blocks = All(cut, "[data-ui-id='admin.plugins.assemblies.card.usage-sharing']");
        Assert.Equal(["acme.plugin-001", "acme.plugin-002", "acme.plugin-003"], blocks.Select(b => b.GetAttribute("data-ui-key")));
        Assert.Equal(["false", "true", "true"], blocks.Select(b => b.GetAttribute("data-shared")));
        Assert.Equal(["true", "true", "false"], blocks.Select(b => b.GetAttribute("data-active")));
        var switches = All(cut, "[data-ui-id='admin.plugins.assemblies.card.usage-sharing.switch']");
        Assert.Equal([false, true, true], switches.Select(s => s.HasAttribute("checked")));
        // The switch belongs to the card of its plugin.
        Assert.All(All(cut, "[data-testid=plugin-card]"), card => Assert.NotNull(card.QuerySelector("[data-testid=plugin-usage-sharing]")));
    }

    private static IReadOnlyList<string> RowIds(IRenderedComponent<PluginInstalledList> cut) =>
        All(cut, "[data-testid=plugin-card]").Select(r => r.GetAttribute("data-plugin-id")!).ToList();

    [Fact]
    public void Two_hundred_and_fifty_plugins_render_one_page_of_compact_rows_quickly_and_the_pager_moves_through_them()
    {
        var plugins = Many(250);
        var watch = Stopwatch.StartNew();
        var cut = List(plugins);
        watch.Stop();
        One(cut, "input[data-testid=plugin-installed-search]").Input("acme.plugin-");
        // Performance sanity: one page of rows is rendered, not 250 cards with every detail.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Rendering took {watch.Elapsed}.");
        Assert.Equal(PluginInstalledList.DefaultPageSize, All(cut, "[data-testid=plugin-card]").Count);
        Assert.Empty(All(cut, "[data-testid=plugin-details]"));
        Assert.Empty(All(cut, "[data-testid=plugin-dependency]"));
        Assert.StartsWith("Showing 250 of ", One(cut, "[data-testid=plugin-installed-count]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(One(cut, "[data-ui-id='admin.plugins.assemblies']"));
        Assert.NotNull(One(cut, ".ci-installed-pager"));

        // The plugins waiting for an approval come first, each with its Approve button.
        var first = RowIds(cut);
        Assert.Equal(Enumerable.Range(1, 25).Select(i => $"acme.plugin-{i * 5:000}"), first);

        // Every row once over the pages.
        var seen = new HashSet<string>(first);
        for (var page = 2; page <= 10; page++)
        {
            // The pager's last button is "Next page".
            All(cut, ".ci-installed-pager .ci-pagination-pages > button").Last().Click();
            Assert.Equal(page.ToString(CultureInfo.InvariantCulture), One(cut, ".ci-installed-pager [aria-current=page]").TextContent.Trim());
            var ids = RowIds(cut);
            Assert.InRange(ids.Count, 1, PluginInstalledList.DefaultPageSize);
            foreach (var id in ids) Assert.True(seen.Add(id), $"{id} is shown twice.");
        }
        Assert.Equal(250, seen.Count);
        Assert.True(usage.Snapshot().GetValueOrDefault("feature:plugins.installed.page") >= 1);
    }

    [Theory]
    [InlineData("admin/plugins")]
    [InlineData("admin/plugins?tab=installed")]
    [InlineData("admin/plugins#plugin-assemblies")]
    public async Task Installed_routes_keep_the_inventory_and_keyboard_operable_controls(string path)
    {
        var reveal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        this.context.JSInterop.Setup<bool>("ci.reveal", invocation =>
        {
            if (Equals(invocation.Arguments.FirstOrDefault(), "plugin-assemblies")) reveal.TrySetResult();
            return true;
        }).SetResult(true);
        this.context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/" + path);
        var cut = this.context.Render<PluginsPage>();
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("installed", One(cut, "[data-ui-id='admin.plugins.tabs.link'][aria-current=page]").GetAttribute("data-ui-key"));
            Assert.Equal("true", One(cut, "#plugin-assemblies button[data-ui-key=all]").GetAttribute("aria-pressed"));
            Assert.Equal("button", One(cut, "#plugin-assemblies [data-ui-key=built-in]").LocalName);
            Assert.NotEmpty(All(cut, "[data-ui-id='admin.plugins.installed.built-in.open'][href]"));
        }, TestHost.Wait);
        // OnAfterRender can reveal the section after the last DOM change.
        if (path.Contains('#', StringComparison.Ordinal)) await reveal.Task.WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("en", "Built in")]
    [InlineData("ar", "مدمج")]
    public void Built_in_rows_are_searchable_read_only_and_survive_an_empty_plugin_directory(string culture, string badge)
    {
        UseCulture(culture);
        var cut = List([]);
        var all = One(cut, "[data-testid=plugin-filter][data-ui-key=all]");
        var chip = One(cut, "[data-testid=plugin-filter][data-ui-key=built-in]");
        Assert.Equal("true", all.GetAttribute("aria-pressed"));
        Assert.Equal(all.QuerySelector(".ci-chip-value")!.TextContent, chip.QuerySelector(".ci-chip-value")!.TextContent);
        Assert.Contains(badge, chip.TextContent, StringComparison.Ordinal);
        chip.Click();
        Assert.Equal(1, this.usage.Snapshot().GetValueOrDefault("feature:plugins.installed.filter.built-in"));
        var expected = new Dictionary<string, string>
        {
            ["analyzer.csharp-roslyn"] = "admin/settings#analyzer-registry",
            ["filesystem"] = "projects?settings=project-folders", ["git-worktree"] = "projects?settings=project-folders",
            ["git-ref"] = "projects?settings=project-folders",
            ["onnx"] = "admin/models?tab=providers", ["ollama"] = "admin/models?tab=providers", ["openai-compatible"] = "admin/models?tab=providers",
            ["cpu"] = "admin/models?tab=hardware", ["coreml"] = "admin/models?tab=hardware", ["directml"] = "admin/models?tab=hardware",
            ["sqlite"] = "projects?settings=vector-spaces", ["pgvector"] = "projects?settings=vector-spaces", ["light"] = "admin/plugins#theme-switch",
        };
        foreach (var (id, href) in expected)
        {
            One(cut, "input[data-testid=plugin-installed-search]").Input(id);
            var row = One(cut, $"[data-ui-id='admin.plugins.installed.built-in'][data-ui-key='{id}']");
            Assert.Contains(badge, row.TextContent, StringComparison.Ordinal);
            Assert.Equal(href, row.QuerySelector("a")!.GetAttribute("href"));
            Assert.Empty(row.QuerySelectorAll("button,input,select"));
        }
        Assert.Empty(RowIds(cut));
        One(cut, "[data-testid=plugin-filter][data-ui-key=attention]").Click();
        Assert.NotNull(One(cut, "[data-testid=plugin-installed-no-match]"));
    }

    [Fact]
    public void All_counts_packages_and_built_ins_matching_the_same_search()
    {
        var cut = List([Plugin(1) with { DisplayName = "SQLite plugin" }, Plugin(5) with { DisplayName = "Z plugin" }]);
        var rows = All(cut, "[data-testid=plugin-installed-rows] > li");
        Assert.Equal(PluginInstalledList.DefaultPageSize, rows.Count);
        Assert.Equal("acme.plugin-005", rows[0].GetAttribute("data-plugin-id"));
        Assert.NotNull(rows[0].QuerySelector("[data-testid=plugin-approve]"));
        Assert.Equal("acme.plugin-001", rows[1].GetAttribute("data-plugin-id"));
        Assert.All(rows.Skip(2), row => Assert.Equal("admin.plugins.installed.built-in", row.GetAttribute("data-ui-id")));
        One(cut, "input[data-testid=plugin-installed-search]").Input("sqlite");
        Assert.Equal(2, All(cut, "[data-testid=plugin-installed-rows] > li").Count);
        Assert.Equal("2", One(cut, "[data-ui-key=all] .ci-chip-value").TextContent);
        Assert.Equal("1", One(cut, "[data-ui-key=built-in] .ci-chip-value").TextContent);
        One(cut, "[data-testid=plugin-filter][data-ui-key=built-in]").Click();
        Assert.Empty(RowIds(cut));
        Assert.Single(All(cut, "[data-testid=plugin-installed-rows] > li"));
    }

    [Fact]
    public void Search_and_the_status_licence_publisher_and_capability_filters_narrow_the_rows()
    {
        var plugins = Many(250);
        var cut = List(plugins);

        One(cut, "input[data-testid=plugin-installed-search]").Input("plugin-123");
        Assert.Equal(["acme.plugin-123"], RowIds(cut));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugins.installed.search.used"));
        One(cut, "input[data-testid=plugin-installed-search]").Input("");

        One(cut, "[data-testid=plugin-filter][data-ui-key=failed]").Click();
        Assert.All(All(cut, "[data-testid=plugin-card]"), row => Assert.Equal(PluginStatuses.Failed, row.GetAttribute("data-status")));
        One(cut, "[data-testid=plugin-filter][data-ui-key=in-use]").Click();
        Assert.All(All(cut, "[data-testid=plugin-status]"), chip => Assert.Equal("in-use", chip.GetAttribute("data-lifecycle")));
        One(cut, "input[data-testid=plugin-installed-search]").Input("no such plugin");
        Assert.NotNull(One(cut, "[data-testid=plugin-installed-no-match]"));
        One(cut, "[data-testid=plugin-installed-clear]").Click();
        Assert.Equal(PluginInstalledList.DefaultPageSize, All(cut, "[data-testid=plugin-installed-rows] > li").Count);
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugins.installed.filter.in-use"));
    }

    [Fact]
    public void A_row_expands_to_its_details_with_shortened_hashes_and_the_dependency_files_behind_one_summary()
    {
        var plugin = Plugin(1);
        var cut = context.Render<PluginInstalledDetails>(p => p.Add(c => c.Plugin, plugin).Add(c => c.TechnicalOnly, true));

        var sha = One(cut, "[data-testid=plugin-sha256]");
        Assert.Equal(plugin.Sha256, sha.GetAttribute("data-value"));
        Assert.Equal(plugin.Sha256[..8] + "…" + plugin.Sha256[^8..], sha.TextContent.Trim());
        Assert.NotEqual(plugin.Sha256, sha.TextContent.Trim());

        // Eight dependency files: one summary; the files themselves (with shortened hashes) only when it is opened.
        var summary = One(cut, "[data-testid=plugin-dependencies-summary]");
        Assert.Equal("8 dependency files — all approved", summary.TextContent.Trim());
        Assert.False(One(cut, "details[data-testid=plugin-dependencies]").HasAttribute("open"));
        Assert.Equal(8, All(cut, "[data-testid=plugin-dependency]").Count);
        Assert.All(All(cut, "[data-testid=plugin-dependency-sha256]"), h => Assert.Contains("…", h.TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void A_row_shows_the_licence_in_short_the_verified_publisher_and_an_update_and_approve_is_one_click()
    {
        var trial = new PluginLicenseInfo(false, true, null, null, null, null, null, null, null, null, [], null,
            new PluginLicenseStatus(PluginLicenseStates.Valid, "Trial.", DateTimeOffset.UtcNow, "TRIAL-1", null, DateTimeOffset.UtcNow.AddDays(9).AddHours(1), Trial: true));
        var licensed = new PluginLicenseInfo(true, true, "x.cilic", new string('a', 64), DateTimeOffset.UtcNow, "admin", "LIC", "Example GmbH", null, null, [], "trusted",
            new PluginLicenseStatus(PluginLicenseStates.Valid, "Licensed.", DateTimeOffset.UtcNow, "LIC"));
        var needed = new PluginLicenseInfo(false, true, null, null, null, null, null, null, null, null, [], null,
            new PluginLicenseStatus(PluginLicenseStates.Missing, "No licence.", DateTimeOffset.UtcNow));
        var paid = new PluginPricing(PluginPricingModels.Paid, false);
        PluginInfo? approving = null;
        var cut = List([Plugin(2, pricing: new PluginPricing(PluginPricingModels.Free, true)), Plugin(4, pricing: paid, license: trial), Plugin(6, pricing: paid, license: licensed),
                        Plugin(8, pricing: paid, license: needed), Plugin(10)],
            updates: new Dictionary<string, string> { ["acme.plugin-006"] = "2.0.0" }, approved: p => approving = p);

        One(cut, "input[data-testid=plugin-installed-search]").Input("acme.plugin-");

        string Status(string id) => One(cut, $"[data-plugin-id='{id}'] [data-testid=plugin-status]").TextContent.Trim();
        Assert.Equal("In use", Status("acme.plugin-002"));
        Assert.Equal("In use", Status("acme.plugin-004"));
        Assert.Equal("Update available: 2.0.0", Status("acme.plugin-006"));
        Assert.Equal("License needed", Status("acme.plugin-008"));
        Assert.Equal("Acme Ltd", One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-verification-chip]").TextContent.Trim());
        Assert.Equal(PluginPackageVerificationInfo.Trusted, One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-verification-chip]").GetAttribute("data-state"));

        One(cut, "[data-plugin-id='acme.plugin-010'] [data-testid=plugin-approve]").Click();
        Assert.Equal("acme.plugin-010", approving?.ExpectedPluginId);

        // Revoke and Remove are in the row's menu.
        One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-actions]").Click();
        Assert.NotNull(One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-revoke]"));
        Assert.NotNull(One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-uninstall]"));
    }

    [Fact]
    public void A_row_links_to_the_details_page_without_opening_technical_data_on_the_overview()
    {
        var cut = List(Many(20));
        One(cut, "input[data-testid=plugin-installed-search]").Input("acme.plugin-001");
        Assert.Equal(PluginStoreLinks.Installed("acme.plugin-001"), One(cut, "[data-plugin-id='acme.plugin-001'] a").GetAttribute("href"));
        Assert.Empty(All(cut, "[data-testid=plugin-sha256]"));
    }

    [Fact]
    public void A_free_plugin_shows_its_free_licence_without_the_activation_warning_and_offers_a_licence_quietly()
    {
        FreeLicenceIs(new CloudFreeLicenseStatus(true, true, null));
        // The Dark Mode case: free (with free-plugin terms), it checks licences, no licence file, the host reports "missing".
        var missing = new PluginLicenseInfo(false, true, null, null, null, null, null, null, null, null, [], null, null,
            HostState: PluginLicenseStates.Missing, HostMessage: "No license file is installed for this plugin.");
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.dark-mode").Add(c => c.License, missing)
            .Add(c => c.Pricing, new PluginPricing(PluginPricingModels.Free, true)));

        cut.WaitForState(() => One(cut, "[data-testid=plugin-license-free]").GetAttribute("data-state") != "loading");
        Assert.Equal("Free · no free licence yet: the plugin is inactive until it has one (ContextIndex requests it automatically while online)", One(cut, "[data-testid=plugin-license-free]").TextContent.Trim());
        Assert.Equal("true", One(cut, "[data-testid=plugin-license]").GetAttribute("data-free"));
        Assert.DoesNotContain("become paid", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(All(cut, "[data-testid=plugin-license-internet-required]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-state]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-upload]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-paste]"));
        Assert.DoesNotContain("functions are disabled", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("No license file", cut.Markup, StringComparison.Ordinal);

        // "Add a license" shows the upload, still without the red warning or the "disabled" text.
        One(cut, "[data-testid=plugin-license-add]").Click();
        cut.WaitForElement("[data-testid=plugin-license-upload]", TestHost.Wait);
        Assert.Empty(All(cut, "[data-testid=plugin-license-internet-required]"));
        Assert.DoesNotContain("functions are disabled", cut.Markup, StringComparison.Ordinal);
    }

    private sealed class FreeLicences(CloudFreeLicenseStatus status) : ICloudFreeLicenseReader
    {
        public Task<CloudFreeLicenseStatus> GetFreeLicenseStatusAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
        {
            Assert.True(scope.IsAdministrator);
            return Task.FromResult(status);
        }
    }

    private void FreeLicenceIs(CloudFreeLicenseStatus status) => context.Services.AddSingleton<ICloudFreeLicenseReader>(new FreeLicences(status));

    private static readonly DateTimeOffset Later = new(2099, 3, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Earlier = new(2020, 3, 4, 12, 0, 0, TimeSpan.Zero);

    private static CloudFreeLicenseInfo Renewed(DateTimeOffset expires, string? error = null, bool confirm = false, bool paid = false) =>
        new("contextindex.dark-mode", "LIC-1", expires, null, 10, null, "2026-11", null, false, null, null, error, confirm, paid, null, null);

    private static CloudFreePluginAttempt Attempt(string error) => new(DateTimeOffset.UtcNow, error, "install");

    private static PluginLicenseInfo Free(bool installed, string state = PluginLicenseStates.Missing, DateTimeOffset? expires = null, string? id = null) =>
        new(installed, true, installed ? "personal.cilic" : null, null, installed ? DateTimeOffset.UtcNow : null, installed ? "admin" : null, id, null, expires, null, [], null, null,
            Lifecycle: installed ? state : null, HostState: state);

    private IRenderedComponent<PluginLicensePanel> FreePanel(CloudFreeLicenseStatus status, PluginLicenseInfo license)
    {
        FreeLicenceIs(status);
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.dark-mode").Add(c => c.License, license)
            .Add(c => c.Pricing, new PluginPricing(PluginPricingModels.Free, true)));
        cut.WaitForState(() => One(cut, "[data-testid=plugin-license-free]").GetAttribute("data-state") != "loading");
        return cut;
    }

    public static TheoryData<string, string, string, string?> FreeStates => new()
    {
        { "active", "success", "Free · free licence active until", null },
        { "unreachable", "warning", "Free · free licence could not be renewed: ContextIndex Cloud could not be reached", "get" },
        { "refused", "warning", "Free · free licence could not be renewed: the renewal was refused (rate-limited)", "get" },
        { "confirm", "warning", "Free · free licence could not be renewed: the non-commercial use must be confirmed again", "confirm" },
        { "became-paid", "warning", "Free · free licence could not be renewed: the plugin no longer offers a free licence", null },
        { "failed-and-expired", "failed", "Free · free licence could not be renewed: ContextIndex Cloud could not be reached", "get" },
        { "expired", "failed", "Free · free licence expired on", "get" },
        { "free-kind-active", "success", "Free · free licence active until", null },
        { "unusable", "failed", "Free · licence: Signature invalid", null },
        { "uploaded", "success", "Free · licence valid until", null },
        { "perpetual", "success", "Free · licence installed", null },
        { "removed", "warning", "Free · no free licence yet: the plugin is inactive until it has one (ContextIndex requests it automatically while online)", "get" },
        { "unknown-catalog", "warning", "Free · no free licence yet: the plugin is inactive until it has one (ContextIndex requests it automatically while online)", "get" },
        { "request-failed", "warning", "Free · the free licence could not be obtained yet (ContextIndex Cloud could not be reached): the plugin is inactive until it has one", "get" },
        { "request-no-email", "warning", "Free · the free licence could not be obtained yet (no account of this installation has an e-mail address", "get" },
        { "request-refused", "warning", "Free · the free licence could not be obtained yet (the ContextIndex Cloud refused it (rate-limited))", "get" },
        { "free-kind-renewal", "warning", "Free · free licence could not be renewed: the renewal was refused (terms-outdated)", "get" },
        { "not-offered", "neutral", "Free · ContextIndex Cloud offers no free licence for this plugin", null },
        { "off", "neutral", "Free · no free licence while ContextIndex Cloud is switched off", null },
    };

    [Theory]
    [MemberData(nameof(FreeStates))]
    public void The_panel_of_a_free_plugin_shows_the_real_state_of_its_free_licence(string scenario, string kind, string text, string? action)
    {
        var installed = Free(true, PluginLicenseStates.Valid, Later, "LIC-1");
        static CloudFreeLicenseStatus With(CloudFreeLicenseInfo? license, bool? offered = true) => new(true, offered, license);
        var (status, license) = scenario switch
        {
            "active" => (With(Renewed(Later)), installed),
            "unreachable" => (With(Renewed(Later, "unreachable")), installed),
            "refused" => (With(Renewed(Later, "rate-limited")), installed),
            "confirm" => (With(Renewed(Later, "terms-outdated", confirm: true)), installed),
            "became-paid" => (With(Renewed(Later, "plugin-became-paid", paid: true)), installed),
            "failed-and-expired" => (With(Renewed(Earlier, "unreachable")), Free(true, PluginLicenseStates.Expired, Earlier, "LIC-1")),
            "expired" => (With(Renewed(Earlier)), Free(true, PluginLicenseStates.Expired, Earlier, "LIC-1")),
            "unusable" => (With(Renewed(Later)), Free(true, "signature-invalid", Later, "LIC-1")),
            "uploaded" => (With(Renewed(Later, "unreachable")), Free(true, PluginLicenseStates.Valid, Later, "LIC-OTHER")),
            "perpetual" => (CloudFreeLicenseStatus.Off, Free(true, PluginLicenseStates.Valid, null, "LIC-2")),
            "removed" => (With(Renewed(Later)), Free(false)),
            "unknown-catalog" => (With(null, null), Free(false)),
            "request-failed" => (With(null) with { Attempt = Attempt("unreachable") }, Free(false)),
            "request-no-email" => (With(null) with { Attempt = Attempt("no-seat-email") }, Free(false)),
            "request-refused" => (With(null) with { Attempt = Attempt("rate-limited") }, Free(false)),
            // The free-plugin licence (kind free) never asks for the non-commercial confirmation: a refused renewal offers "Get the free licence".
            "free-kind-renewal" => (With(Renewed(Later, "terms-outdated", confirm: true) with { Kind = CloudFreeLicenseKinds.Free }), installed),
            "free-kind-active" => (With(Renewed(Later) with { Kind = CloudFreeLicenseKinds.Free }), installed),
            "not-offered" => (With(null, false), Free(false)),
            _ => (CloudFreeLicenseStatus.Off, Free(false)),
        };
        var cut = FreePanel(status, license);

        var chip = One(cut, "[data-ui-id='admin.plugins.assemblies.card.license.free']");
        Assert.Equal(kind, chip.GetAttribute("data-status"));
        Assert.StartsWith(text, chip.TextContent.Trim(), StringComparison.Ordinal);
        if (scenario == "active") Assert.EndsWith("(renews automatically)", chip.TextContent.Trim(), StringComparison.Ordinal);
        if (scenario == "uploaded") Assert.EndsWith("(not renewed automatically)", chip.TextContent.Trim(), StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=plugin-license-state]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-internet-required]"));
        Assert.DoesNotContain("license needed", cut.Markup, StringComparison.OrdinalIgnoreCase);
        var get = All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.free.get']");
        var confirm = All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.free.confirm']");
        Assert.Equal(action == "get" ? 1 : 0, get.Count);
        Assert.Equal(action == "confirm" ? 1 : 0, confirm.Count);
        // "Get the free licence" requests the licence in place (the same request ContextIndex makes automatically), no detour via the store.
        if (action == "get") Assert.Equal("BUTTON", get[0].TagName);
        if (action == "confirm") Assert.Equal(PluginStoreLinks.Cloud, confirm[0].GetAttribute("href"));
    }

    [Fact]
    public void The_free_plugin_terms_shown_in_the_interface_are_the_servers_terms()
    {
        Assert.Equal("2026-12-03", FreePluginTerms.Version);
        Assert.Equal("This plugin is free. It needs a free licence for this computer, which ContextIndex requests and renews automatically while you use the plugin.",
            FreePluginTerms.Text);
        var localizer = context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>();
        Assert.Equal(FreePluginTerms.Text, localizer["FreePluginTermsText"].Value);
    }

    [Fact]
    public void A_paid_plugin_without_a_licence_keeps_the_licence_state_the_upload_and_the_online_activation_warning()
    {
        var missing = new PluginLicenseInfo(false, true, null, null, null, null, null, null, null, null, [], null, null,
            HostState: PluginLicenseStates.Missing, HostMessage: "No license file is installed for this plugin.");
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.paid").Add(c => c.License, missing)
            .Add(c => c.Pricing, new PluginPricing(PluginPricingModels.Paid, false)));
        Assert.Empty(All(cut, "[data-testid=plugin-license-free]"));
        Assert.Equal("No license", One(cut, "[data-testid=plugin-license-state]").TextContent.Trim());
        Assert.NotNull(One(cut, "[data-testid=plugin-license-upload]"));
        Assert.NotNull(One(cut, "[data-testid=plugin-license-internet-required]"));
        Assert.Contains("Licensed functions are disabled", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_list_is_in_Arabic_right_to_left_without_physical_sides()
    {
        UseCulture("ar");
        var cut = List(Many(30), focus: "acme.plugin-002");
        Assert.Contains("المكوّنات الإضافية المثبّتة والمكوّنات المدمجة", One(cut, "#plugin-list-title").TextContent, StringComparison.Ordinal);
        One(cut, "input[data-testid=plugin-installed-search]").Input("acme.plugin-002");
        Assert.Equal("قيد الاستخدام", One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-status]").TextContent.Trim());
        Assert.DoesNotContain("PluginInstalled", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("PluginLicenseShort", cut.Markup, StringComparison.Ordinal);
        Assert.All(All(cut, ".ci-installed-id"), e => Assert.Equal("ltr", e.GetAttribute("dir")));
        Assert.DoesNotMatch(PhysicalSide(), cut.Markup);
        foreach (var file in new[] { "PluginInstalledList.razor.css", "PluginInstalledDetails.razor.css", "PluginExtensionPointsSection.razor.css" })
            Assert.DoesNotMatch(PhysicalSide(), File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components", "Pages", "Admin", "Plugins", file)));
    }

    /// <summary>A dialog that shows a validation message itself (the store's install dialog): no toast, no form prefix, the real message once.</summary>
    private sealed class InlineProbe : ContextIndex.Web.Components.Shared.AppComponentBase
    {
        public Task<bool> RunAsync(Exception error) => TryInlineAsync(() => Task.FromException(error));
        public Task<bool> RunToastAsync(Exception error) => TryAsync(() => Task.FromException(error));
        public string? Error => ErrorFor("pluginId");
    }

    [Fact]
    public async Task An_inline_validation_error_is_shown_once_where_the_dialog_shows_it_without_the_form_prefix_toast()
    {
        var toasts = context.Services.GetRequiredService<ContextIndex.Web.Components.UI.ToastService>();
        var probe = context.Render<InlineProbe>();
        const string message = "The package could not be downloaded: timeout";
        var ok = await probe.InvokeAsync(() => probe.Instance.RunAsync(ContextIndex.Modules.Projects.ValidationException.For("pluginId", message)));
        Assert.False(ok);
        Assert.Equal(message, probe.Instance.Error);
        Assert.Empty(toasts.Items);

        // TryAsync keeps its toast for forms (the prefix names the highlighted fields).
        await probe.InvokeAsync(() => probe.Instance.RunToastAsync(ContextIndex.Modules.Projects.ValidationException.For("pluginId", message)));
        Assert.Contains(toasts.Items, t => t.Message.EndsWith(message, StringComparison.Ordinal));
    }

    [GeneratedRegex(@"\b(margin|padding|border)-(left|right)\b|\btext-align:\s*(left|right)\b|\b(left|right):\s*\d")]
    private static partial Regex PhysicalSide();
}
