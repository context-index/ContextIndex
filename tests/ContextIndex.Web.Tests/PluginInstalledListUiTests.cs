using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Bunit;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Administration → Plugins → Plugin assemblies for hundreds of plugins: compact rows (status, verified publisher, licence in short, update
/// available, Approve and a menu), search, filters and pages of 25 rows; a row expands to its details with shortened hashes and the dependency
/// files behind one summary; a deep link opens, scrolls to and highlights a plugin's row; a free plugin's licence says "no licence needed"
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

    private static IReadOnlyList<PluginInfo> Many(int count) => Enumerable.Range(1, count).Select(i => Plugin(i)).ToList();

    private IRenderedComponent<PluginInstalledList> List(IReadOnlyList<PluginInfo> plugins, string? focus = null, IReadOnlyDictionary<string, string>? updates = null,
        Action<PluginInfo>? approved = null) =>
        context.Render<PluginInstalledList>(p => p
            .Add(c => c.Plugins, plugins.Select(plugin => plugin with { Lifecycle = PluginLifecycle.Describe(plugin, [], updates?.GetValueOrDefault(plugin.ExpectedPluginId)) }).ToList())
            .Add(c => c.Focus, focus)
            .Add(c => c.OnApprove, (PluginInfo plugin) => approved?.Invoke(plugin)));

    private static IReadOnlyList<string> RowIds(IRenderedComponent<PluginInstalledList> cut) =>
        All(cut, "[data-testid=plugin-card]").Select(r => r.GetAttribute("data-plugin-id")!).ToList();

    [Fact]
    public void Two_hundred_and_fifty_plugins_render_one_page_of_compact_rows_quickly_and_the_pager_moves_through_them()
    {
        var plugins = Many(250);
        var watch = Stopwatch.StartNew();
        var cut = List(plugins);
        watch.Stop();
        // Performance sanity: one page of rows is rendered, not 250 cards with every detail.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Rendering took {watch.Elapsed}.");
        Assert.Equal(PluginInstalledList.DefaultPageSize, All(cut, "[data-testid=plugin-card]").Count);
        Assert.Empty(All(cut, "[data-testid=plugin-details]"));
        Assert.Empty(All(cut, "[data-testid=plugin-dependency]"));
        Assert.Contains("of 250 plugins shown", One(cut, "[data-testid=plugin-installed-count]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(One(cut, "[data-ui-id='admin.plugins.assemblies']"));
        Assert.NotNull(One(cut, ".ci-installed-pager"));

        // The plugins waiting for an approval come first, each with its Approve button.
        var first = RowIds(cut);
        Assert.All(first, id => Assert.Equal(PluginStatuses.NotApproved, plugins.Single(p => PluginInstalledList.IdOf(p) == id).Status));
        Assert.Equal(PluginInstalledList.DefaultPageSize, All(cut, "[data-testid=plugin-approve]").Count);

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

    [Fact]
    public void Search_and_the_status_licence_publisher_and_capability_filters_narrow_the_rows()
    {
        var plugins = Many(250);
        var cut = List(plugins);

        One(cut, "input[data-testid=plugin-installed-search]").Input("plugin-123");
        Assert.Equal(["acme.plugin-123"], RowIds(cut));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugins.installed.search.used"));
        One(cut, "input[data-testid=plugin-installed-search]").Input("");

        One(cut, "select[data-testid=plugin-installed-filter-status]").Change("pending");
        Assert.Contains("50 of 250 plugins shown", One(cut, "[data-testid=plugin-installed-count]").TextContent, StringComparison.Ordinal);
        Assert.All(All(cut, "[data-testid=plugin-card]"), r => Assert.Equal(PluginStatuses.NotApproved, r.GetAttribute("data-status")));
        One(cut, "select[data-testid=plugin-installed-filter-status]").Change("");

        One(cut, "select[data-testid=plugin-installed-filter-license]").Change("needed");
        Assert.All(RowIds(cut), id => Assert.Equal("needed", PluginLifecycle.LicenceState(plugins.Single(p => p.ExpectedPluginId == id))));
        Assert.Contains(All(cut, "[data-testid=plugin-status]"), chip => chip.TextContent.Trim() == "License needed");
        One(cut, "select[data-testid=plugin-installed-filter-license]").Change("");

        One(cut, "select[data-testid=plugin-installed-filter-publisher]").Change("Example GmbH");
        Assert.Contains("125 of 250 plugins shown", One(cut, "[data-testid=plugin-installed-count]").TextContent, StringComparison.Ordinal);
        One(cut, "select[data-testid=plugin-installed-filter-capability]").Change(PluginExtensionPoints.UiContributions);
        Assert.Contains("125 of 250 plugins shown", One(cut, "[data-testid=plugin-installed-count]").TextContent, StringComparison.Ordinal);
        One(cut, "select[data-testid=plugin-installed-filter-status]").Change("failed");
        Assert.All(All(cut, "[data-testid=plugin-card]"), r => Assert.Equal(PluginStatuses.Failed, r.GetAttribute("data-status")));

        One(cut, "input[data-testid=plugin-installed-search]").Input("no such plugin");
        Assert.NotNull(One(cut, "[data-testid=plugin-installed-no-match]"));
        One(cut, "[data-testid=plugin-installed-clear]").Click();
        Assert.Equal(PluginInstalledList.DefaultPageSize, All(cut, "[data-testid=plugin-card]").Count);
        Assert.Equal(2, usage.Snapshot().GetValueOrDefault("feature:plugins.installed.filter.status"));
    }

    [Fact]
    public void A_row_expands_to_its_details_with_shortened_hashes_and_the_dependency_files_behind_one_summary()
    {
        var plugin = Plugin(1);
        var cut = List([plugin, Plugin(2, dependencies: 3, dependenciesApproved: false)]);

        var row = One(cut, "[data-plugin-id='acme.plugin-001']");
        Assert.Equal("In use", row.QuerySelector("[data-testid=plugin-status]")!.TextContent.Trim());
        Assert.Contains("Acme", cut.Markup, StringComparison.Ordinal);
        One(cut, "[data-plugin-id='acme.plugin-001'] [data-testid=plugin-expand]").Click();
        Assert.Equal("true", One(cut, "[data-plugin-id='acme.plugin-001'] [data-testid=plugin-expand]").GetAttribute("aria-expanded"));
        Assert.NotNull(One(cut, "[data-plugin-id='acme.plugin-001'] [data-ui-id='admin.plugins.assemblies.card.details']"));

        var sha = One(cut, "[data-plugin-id='acme.plugin-001'] [data-testid=plugin-sha256]");
        Assert.Equal(plugin.Sha256, sha.GetAttribute("data-value"));
        Assert.Equal(plugin.Sha256[..8] + "…" + plugin.Sha256[^8..], sha.TextContent.Trim());
        Assert.NotEqual(plugin.Sha256, sha.TextContent.Trim());

        // Eight dependency files: one summary; the files themselves (with shortened hashes) only when it is opened.
        var summary = One(cut, "[data-plugin-id='acme.plugin-001'] [data-testid=plugin-dependencies-summary]");
        Assert.Equal("8 dependency files — all approved", summary.TextContent.Trim());
        Assert.False(One(cut, "[data-plugin-id='acme.plugin-001'] details[data-testid=plugin-dependencies]").HasAttribute("open"));
        Assert.Equal(8, All(cut, "[data-plugin-id='acme.plugin-001'] [data-testid=plugin-dependency]").Count);
        Assert.All(All(cut, "[data-plugin-id='acme.plugin-001'] [data-testid=plugin-dependency-sha256]"), h => Assert.Contains("…", h.TextContent, StringComparison.Ordinal));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugins.installed.details.opened"));

        One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-expand]").Click();
        Assert.Equal("3 dependency files — 3 not approved",
            One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-dependencies-summary]").TextContent.Trim());

        // Collapsing hides the details again.
        One(cut, "[data-plugin-id='acme.plugin-001'] [data-testid=plugin-expand]").Click();
        Assert.Empty(All(cut, "[data-plugin-id='acme.plugin-001'] [data-testid=plugin-details]"));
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
    public void A_deep_link_clears_the_filters_turns_to_the_rows_page_opens_it_and_asks_the_page_to_scroll_to_and_highlight_it()
    {
        var plugins = Many(250);
        var cut = List(plugins, focus: "acme.plugin-201");

        var row = One(cut, "[data-plugin-id='acme.plugin-201']");
        Assert.Equal(PluginStoreLinks.RowId("acme.plugin-201"), row.GetAttribute("id"));
        Assert.Contains("is-highlighted", row.GetAttribute("class"), StringComparison.Ordinal);
        Assert.NotNull(One(cut, "[data-plugin-id='acme.plugin-201'] [data-testid=plugin-details]"));
        cut.WaitForAssertion(() => Assert.Contains(context.JSInterop.Invocations,
            i => i.Identifier == "ci.reveal" && (string?)i.Arguments[0] == PluginStoreLinks.RowId("acme.plugin-201")));
        Assert.Equal(1, usage.Snapshot().GetValueOrDefault("feature:plugins.installed.deep-link"));
        Assert.Equal("/admin/plugins?installed=acme.plugin-201#plugin-row-acme-plugin-201", PluginStoreLinks.Installed("acme.plugin-201"));
    }

    [Fact]
    public void A_free_plugin_says_no_licence_is_needed_without_the_activation_warning_and_offers_a_licence_quietly()
    {
        // The Dark Mode case: free (it may become paid), it checks licences, no licence file, the host reports "missing".
        var missing = new PluginLicenseInfo(false, true, null, null, null, null, null, null, null, null, [], null, null,
            HostState: PluginLicenseStates.Missing, HostMessage: "No license file is installed for this plugin.");
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.dark-mode").Add(c => c.License, missing)
            .Add(c => c.Pricing, new PluginPricing(PluginPricingModels.Free, true)));

        Assert.Equal("Free — no license needed", One(cut, "[data-testid=plugin-license-free]").TextContent.Trim());
        Assert.Equal("true", One(cut, "[data-testid=plugin-license]").GetAttribute("data-free"));
        Assert.NotNull(One(cut, "[data-testid=plugin-license-free-may-become-paid]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-internet-required]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-state]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-upload]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-paste]"));
        Assert.DoesNotContain("functions are disabled", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("No license file", cut.Markup, StringComparison.Ordinal);

        // "Add a license" shows the upload, still without the red warning or the "disabled" text.
        One(cut, "[data-testid=plugin-license-add]").Click();
        Assert.NotNull(One(cut, "[data-testid=plugin-license-upload]"));
        Assert.Empty(All(cut, "[data-testid=plugin-license-internet-required]"));
        Assert.DoesNotContain("functions are disabled", cut.Markup, StringComparison.Ordinal);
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
        Assert.Contains("تجميعات المكوّنات الإضافية", One(cut, "#plugin-list-title").TextContent, StringComparison.Ordinal);
        Assert.Contains("ملفات تبعيات", One(cut, "[data-plugin-id='acme.plugin-002'] [data-testid=plugin-dependencies-summary]").TextContent, StringComparison.Ordinal);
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
