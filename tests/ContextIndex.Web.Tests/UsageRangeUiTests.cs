// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Web.Components.Pages.Account;
using ContextIndex.Web.Components.Pages.Projects;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The project's usage tab and "My usage" use the time range picker of the monitoring pages: presets up to one year (disabled beyond
/// the retention of their data), a custom from/until range, the range in the URL query (a reload or a shared link shows the same view)
/// and, on My usage, the chat usage export of the selected range. The analytics services are not registered here, so loading reports
/// its failure (the range controls stay usable).
/// </summary>
public sealed class UsageRangeUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly MonitoringSettings monitoring = new() { RequestDayRetentionDays = 400 };
    private readonly SystemSettings system = new() { UsageRetentionDays = 90 };

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) =>
            Task.FromResult(new AccessScope { IsAuthenticated = true, UserId = "user-1", DisplayName = "reader", ReadableProjects = new HashSet<string> { "alpha" } });
    }

    private sealed class MonitoringStore(MonitoringSettings settings) : IMonitoringSettingsStore
    {
        public Task<MonitoringSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(settings);
        public MonitoringSettings Current => settings;
        public MonitoringSettings Snapshot => settings;
        public Task SaveAsync(MonitoringSettings value, string? actor, string? actorId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class SystemStore(SystemSettings settings) : ISettingsStore
    {
        public Task<SystemSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(settings);
        public Task SaveAsync(SystemSettings value, string? actor, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    public UsageRangeUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(new ContextIndexOptions());
        context.Services.AddSingleton<IMonitoringSettingsStore>(new MonitoringStore(monitoring));
        context.Services.AddSingleton<ISettingsStore>(new SystemStore(system));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private NavigationManager Navigation => context.Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<ProjectUsagePanel> RenderPanel() => context.Render<ProjectUsagePanel>(p => p
        .Add(c => c.ProjectId, "alpha").Add(c => c.Now, Now).Add(c => c.TimeZone, TimeZoneInfo.Utc));

    private static IReadOnlyList<AngleSharp.Dom.IElement> Presets<T>(IRenderedComponent<T> cut) where T : IComponent => All(cut, "[data-testid=time-range-presets] [role=radio]");

    private static AngleSharp.Dom.IElement Preset<T>(IRenderedComponent<T> cut, string name) where T : IComponent => Presets(cut).Single(b => b.TextContent.Trim() == name);

    [Fact]
    public async Task The_project_usage_tab_offers_the_monitoring_presets_up_to_a_year_and_keeps_the_range_in_the_url()
    {
        Navigation.NavigateTo("/projects/alpha/statistics?tab=usage");
        var cut = RenderPanel();
        // The analytics service is not registered: the tab reports the failure with a retry.
        cut.WaitForAssertion(() => One(cut, "[data-testid=project-usage] .ci-error-state"));
        Assert.Equal(["1 h", "24 h", "7 days", "30 days", "90 days", "1 year", "Custom"], Presets(cut).Select(b => b.TextContent.Trim()));
        // The default is unchanged (24 h); a year is within the request rollups' retention (400 days).
        Assert.Equal("true", Preset(cut, "24 h").GetAttribute("aria-checked"));
        Assert.False(Preset(cut, "1 year").HasAttribute("disabled"));

        await cut.InvokeAsync(() => Preset(cut, "1 year").Click());
        cut.WaitForAssertion(() => Assert.Equal("true", Preset(cut, "1 year").GetAttribute("aria-checked")));
        var uri = new Uri(Navigation.Uri);
        Assert.Contains("range=1y", uri.Query, StringComparison.Ordinal);
        Assert.Contains("tab=usage", uri.Query, StringComparison.Ordinal);
        Assert.DoesNotContain("from=", uri.Query, StringComparison.Ordinal);
        // The reload of the new range has finished (the failure is shown again) before the next click.
        cut.WaitForAssertion(() => One(cut, "[data-testid=project-usage] .ci-error-state"));

        // A custom range from/until (here in UTC) is stored as from/to in UTC.
        await cut.InvokeAsync(() => Preset(cut, "Custom").Click());
        cut.WaitForAssertion(() => One(cut, "[data-testid=time-range-from]"));
        await cut.InvokeAsync(() => One(cut, "[data-testid=time-range-from]").Input("2026-10-01T00:00"));
        await cut.InvokeAsync(() => One(cut, "[data-testid=time-range-to]").Input("2026-11-01T00:00"));
        await cut.InvokeAsync(() => One(cut, "[data-testid=time-range-apply]").Click());
        cut.WaitForAssertion(() => Assert.Contains("range=custom", Navigation.Uri, StringComparison.Ordinal));
        Assert.Contains("from=2026-10-01T00%3A00%3A00Z", Navigation.Uri, StringComparison.Ordinal);
        Assert.Contains("to=2026-11-01T00%3A00%3A00Z", Navigation.Uri, StringComparison.Ordinal);
        One(cut, "[data-testid=time-range-summary]");
    }

    [Fact]
    public void The_project_usage_range_comes_from_the_url_and_presets_beyond_the_retention_are_disabled()
    {
        monitoring.RequestDayRetentionDays = 60;
        Navigation.NavigateTo("/projects/alpha/statistics?tab=usage&range=7d");
        var cut = RenderPanel();
        cut.WaitForAssertion(() => Assert.Equal("true", Preset(cut, "7 days").GetAttribute("aria-checked")));
        Assert.True(Preset(cut, "90 days").HasAttribute("disabled"));
        Assert.True(Preset(cut, "1 year").HasAttribute("disabled"));
        Assert.Contains("60 days", Preset(cut, "1 year").GetAttribute("title"), StringComparison.Ordinal);

        // A link with a range beyond the retention falls back to the default.
        Navigation.NavigateTo("/projects/alpha/statistics?tab=usage&range=custom&from=2025-01-01T00:00:00Z&to=2025-02-01T00:00:00Z");
        cut.WaitForAssertion(() => Assert.Equal("true", Preset(cut, "24 h").GetAttribute("aria-checked")));
        Assert.Empty(All(cut, "[data-testid=time-range-summary]"));
    }

    [Fact]
    public async Task My_usage_has_the_range_picker_and_exports_the_selected_range()
    {
        Navigation.NavigateTo("/account/usage");
        var cut = context.Render<MyUsagePage>(p => p.Add(c => c.Now, Now).Add(c => c.TimeZone, TimeZoneInfo.Utc));
        cut.WaitForAssertion(() => Assert.Equal("true", Preset(cut, "30 days").GetAttribute("aria-checked")));
        Assert.Equal("/api/v1/chat/usage.csv?range=30d", One(cut, "[data-testid=my-usage-export]").GetAttribute("href"));
        // MCP calls are kept for a year (request rollups, 400 days here) although chat usage follows the 90-day usage retention.
        Assert.False(Preset(cut, "1 year").HasAttribute("disabled"));

        await cut.InvokeAsync(() => Preset(cut, "1 year").Click());
        cut.WaitForAssertion(() => Assert.Equal("/api/v1/chat/usage.csv?range=1y", One(cut, "[data-testid=my-usage-export]").GetAttribute("href")));
        Assert.Contains("range=1y", Navigation.Uri, StringComparison.Ordinal);
        // The reload of the new range has finished (Refresh is no longer busy) before the next click.
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[aria-busy=true]")));

        await cut.InvokeAsync(() => Preset(cut, "Custom").Click());
        cut.WaitForAssertion(() => One(cut, "[data-testid=time-range-from]"));
        await cut.InvokeAsync(() => One(cut, "[data-testid=time-range-from]").Input("2026-11-01T08:00"));
        await cut.InvokeAsync(() => One(cut, "[data-testid=time-range-to]").Input("2026-11-15T20:30"));
        await cut.InvokeAsync(() => One(cut, "[data-testid=time-range-apply]").Click());
        cut.WaitForAssertion(() => Assert.Equal("/api/v1/chat/usage.csv?from=2026-11-01T08%3A00%3A00.0000000Z&to=2026-11-15T20%3A30%3A00.0000000Z",
            One(cut, "[data-testid=my-usage-export]").GetAttribute("href")));
        Assert.Contains("range=custom", Navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void My_usage_reads_its_range_from_the_url()
    {
        Navigation.NavigateTo("/account/usage?range=custom&from=2026-11-10T00:00:00Z&to=2026-11-20T00:00:00Z");
        var cut = context.Render<MyUsagePage>(p => p.Add(c => c.Now, Now).Add(c => c.TimeZone, TimeZoneInfo.Utc));
        cut.WaitForAssertion(() => Assert.Equal("true", Preset(cut, "Custom").GetAttribute("aria-checked")));
        One(cut, "[data-testid=time-range-summary]");
        Assert.StartsWith("/api/v1/chat/usage.csv?from=2026-11-10T00", One(cut, "[data-testid=my-usage-export]").GetAttribute("href"), StringComparison.Ordinal);
    }
}
