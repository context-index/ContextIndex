// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// "Share this plugin's usage statistics": the switch of a plugin (on its card and on its page): on follows the global setting, off excludes the
/// plugin; its hint says what that means (by name, in the third-party totals, excluded, usage statistics off), a change calls the service with the
/// plugin id and the channel "ui" and tells the page to reload, and the per-plugin list below the usage statistics preview shows which plugins
/// the report leaves out. Stable UI ids; right-to-left in Arabic.
/// </summary>
public sealed class PluginUsageSharingUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FakeSharing fake = new();

    /// <summary>Records the changes instead of touching a database (the service's own rules are tested with the real one).</summary>
    private sealed class FakeSharing : PluginUsageSharingService
    {
        public FakeSharing() : base(null!, null!)
        {
        }

        public List<(string PluginId, bool Enabled, string Channel)> Changes { get; } = [];

        public override Task<PluginUsageSharingEntry> SetAsync(AccessScope scope, string pluginId, SetPluginUsageSharingRequest request, string channel, CancellationToken cancellationToken)
        {
            Changes.Add((pluginId, request.Enabled, channel));
            return Task.FromResult(new PluginUsageSharingEntry(pluginId, null, true, request.Enabled, request.Enabled, PluginUsageReporting.ByName));
        }
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public PluginUsageSharingUiTests()
    {
        UseCulture("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton<PluginUsageSharingService>(fake);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    private IRenderedComponent<PluginUsageSharingSwitch> Switch(bool share = true, bool active = true, bool byName = true, Action? changed = null) =>
        context.Render<PluginUsageSharingSwitch>(p => p.Add(c => c.PluginId, "contextindex.gpu-top-bar").Add(c => c.Share, share).Add(c => c.Active, active)
            .Add(c => c.ByName, byName).Add(c => c.OnChanged, () => changed?.Invoke()));

    [Fact]
    public void The_switch_follows_the_plugin_state_and_says_what_it_means()
    {
        var on = Switch();
        var block = One(on, "[data-testid=plugin-usage-sharing]");
        Assert.Equal("admin.plugins.assemblies.card.usage-sharing", block.GetAttribute("data-ui-id"));
        Assert.Equal("contextindex.gpu-top-bar", block.GetAttribute("data-ui-key"));
        Assert.Equal("true", block.GetAttribute("data-shared"));
        var input = One(on, "[data-testid=plugin-usage-sharing-switch]");
        Assert.Equal("switch", input.GetAttribute("role"));
        Assert.True(input.HasAttribute("checked"));
        Assert.Equal("admin.plugins.assemblies.card.usage-sharing.switch", input.GetAttribute("data-ui-id"));
        Assert.Contains("Share this plugin's usage statistics", on.Markup, StringComparison.Ordinal);
        Assert.Contains("Follows the global usage statistics setting. Off keeps this plugin out of every report", on.Markup, StringComparison.Ordinal);

        var totals = Switch(byName: false);
        Assert.Contains("only adds to the totals of third-party plugins, never by name", totals.Markup, StringComparison.Ordinal);

        var off = Switch(share: false);
        Assert.False(One(off, "[data-testid=plugin-usage-sharing-switch]").HasAttribute("checked"));
        Assert.Equal("false", One(off, "[data-testid=plugin-usage-sharing]").GetAttribute("data-shared"));
        Assert.Contains("Not shared: this plugin's usage is not counted and never part of a report.", off.Markup, StringComparison.Ordinal);

        var global = Switch(active: false);
        Assert.Equal("false", One(global, "[data-testid=plugin-usage-sharing]").GetAttribute("data-active"));
        Assert.Contains("Usage statistics or feature usage are off, so nothing is sent for any plugin.", global.Markup, StringComparison.Ordinal);
        // The switch itself stays usable: the choice applies once the global settings are on.
        Assert.False(One(global, "[data-testid=plugin-usage-sharing-switch]").HasAttribute("disabled"));
    }

    [Fact]
    public void Changing_the_switch_saves_it_through_the_service_and_tells_the_page_to_reload()
    {
        var reloads = 0;
        var cut = Switch(changed: () => reloads++);
        One(cut, "[data-testid=plugin-usage-sharing-switch]").Change(false);
        cut.WaitForAssertion(() => Assert.Equal(1, reloads), TestHost.Wait);
        Assert.Equal(("contextindex.gpu-top-bar", false, "ui"), Assert.Single(fake.Changes));

        One(cut, "[data-testid=plugin-usage-sharing-switch]").Change(true);
        cut.WaitForAssertion(() => Assert.Equal(2, reloads), TestHost.Wait);
        Assert.Equal(("contextindex.gpu-top-bar", true, "ui"), fake.Changes[1]);
    }

    [Fact]
    public void The_page_of_a_plugin_uses_its_own_stable_id()
    {
        var cut = context.Render<PluginUsageSharingSwitch>(p => p.Add(c => c.PluginId, "acme.lines").Add(c => c.UiId, "admin.plugins.detail.usage-sharing"));
        Assert.Equal("admin.plugins.detail.usage-sharing", One(cut, "[data-testid=plugin-usage-sharing]").GetAttribute("data-ui-id"));
        Assert.Equal("admin.plugins.detail.usage-sharing.switch", One(cut, "[data-testid=plugin-usage-sharing-switch]").GetAttribute("data-ui-id"));
    }

    [Theory]
    [InlineData("de", "Nutzungsstatistik dieses Plugins teilen")]
    [InlineData("fr", "Partager les statistiques d'utilisation de ce plugin")]
    [InlineData("tr", "Bu eklentinin kullanım istatistiklerini paylaş")]
    public void The_switch_is_localized(string language, string label)
    {
        UseCulture(language);
        Assert.Contains(label, Switch().Markup, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ the list below the preview

    private IRenderedComponent<UsageStatisticsPanel> Panel(PluginUsageSharingOverview? sharing, bool enabled = true, bool featureUsage = true) =>
        context.Render<UsageStatisticsPanel>(p => p
            .Add(c => c.Status, new UsageStatisticsStatus { Enabled = enabled, FeatureUsage = featureUsage, EndpointConfigured = true, EndpointSource = "configuration", ChainVerified = true, RetentionDays = 30 })
            .Add(c => c.PreviewJson, """{"schema":2,"features":{"counts":{"feature:plugin.ocr.licence.valid":1}}}""")
            .Add(c => c.SentReports, [])
            .Add(c => c.PluginSharing, sharing));

    private static PluginUsageSharingOverview Overview(bool enabled = true, bool featureUsage = true) => new(enabled, featureUsage,
    [
        new("contextindex.gpu-top-bar", "GPU top bar", true, false, false, PluginUsageReporting.ByName),
        new("contextindex.ocr", "OCR", true, true, enabled && featureUsage, PluginUsageReporting.ByName),
        new("acme.lines", "Lines", true, true, enabled && featureUsage, PluginUsageReporting.Totals),
    ]);

    [Fact]
    public void The_preview_lists_which_plugins_the_report_leaves_out()
    {
        var cut = Panel(Overview());
        var section = One(cut, "[data-ui-id='admin.usage-statistics.preview.plugin-sharing']");
        Assert.Contains("Usage statistics per plugin", section.TextContent, StringComparison.Ordinal);
        var rows = All(cut, "[data-testid=usage-plugin-sharing-row]");
        Assert.Equal(["contextindex.gpu-top-bar", "contextindex.ocr", "acme.lines"], rows.Select(r => r.QuerySelector("td")!.GetAttribute("data-plugin-id")));
        Assert.Equal(["excluded", "included", "included"], rows.Select(r => r.QuerySelector("td")!.GetAttribute("data-state")));
        Assert.Equal(["Excluded", "Included", "Included"], All(cut, "[data-testid=usage-plugin-sharing-state]").Select(b => b.TextContent.Trim()));
        Assert.Contains("By name", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("In the third-party totals", rows[2].TextContent, StringComparison.Ordinal);
        // A link to the plugin's own page.
        Assert.EndsWith("/admin/plugins/contextindex.gpu-top-bar", rows[0].QuerySelector("[data-testid=usage-plugin-sharing-open]")!.GetAttribute("href"), StringComparison.Ordinal);
        // The existing plugin meters table stays below the same preview section.
        Assert.NotNull(One(cut, "[data-ui-id='admin.usage-statistics.preview.plugin-meters']"));
    }

    [Fact]
    public void While_usage_statistics_are_off_the_list_says_nothing_is_sent_and_without_the_list_the_section_is_hidden()
    {
        var off = Panel(Overview(featureUsage: false), featureUsage: false);
        Assert.Equal(["Excluded", "Not sent (usage statistics or feature usage are off)", "Not sent (usage statistics or feature usage are off)"],
            All(off, "[data-testid=usage-plugin-sharing-state]").Select(b => b.TextContent.Trim()));
        Assert.Empty(All(Panel(null), "[data-testid=usage-plugin-sharing]"));
        var none = Panel(new PluginUsageSharingOverview(true, true, []));
        Assert.Equal("No plugin is installed.", One(none, "[data-testid=usage-plugin-sharing-none]").TextContent.Trim());
    }

    [Fact]
    public void Right_to_left_keeps_the_plugin_ids_left_to_right()
    {
        UseCulture("ar");
        var cut = Panel(Overview());
        Assert.Contains("إحصاءات الاستخدام لكل مكوّن إضافي", One(cut, "[data-testid=usage-plugin-sharing]").TextContent, StringComparison.Ordinal);
        var id = All(cut, "[data-testid=usage-plugin-sharing-row]")[0].QuerySelector(".ci-mono")!;
        Assert.Equal("ltr", id.GetAttribute("dir"));
        Assert.Equal("contextindex.gpu-top-bar", id.TextContent.Trim());
        Assert.Equal("مستبعد", All(cut, "[data-testid=usage-plugin-sharing-state]")[0].TextContent.Trim());
    }
}
