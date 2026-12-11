// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>Monitoring UI building blocks: line chart, request analytics view, polling, navigation and formatting.</summary>
public sealed class MonitoringUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset T0 = new(2026, 11, 19, 10, 0, 0, TimeSpan.Zero);

    public MonitoringUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private IStringLocalizer<SharedResource> Localizer => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    private static ChartSeries Series(string name, params double[] values) =>
        new(name, values.Select((v, i) => new ChartPoint(T0.AddMinutes(i), v)).ToList());

    [Fact]
    public void LineChart_is_an_image_with_a_summary_legend_threshold_and_data_table()
    {
        var cut = context.Render<LineChart>(p => p
            .Add(c => c.Title, "CPU usage")
            .Add(c => c.Series, [Series("Host CPU", 10, 30, 20), Series("ContextIndex CPU", 1, 2, 3)])
            .Add(c => c.MaxValue, 100)
            .Add(c => c.Threshold, 90)
            .Add(c => c.ValueFormat, v => v.ToString("0", CultureInfo.InvariantCulture) + " %"));

        var image = One(cut, "svg[role=img]");
        var summary = image.GetAttribute("aria-label")!;
        Assert.StartsWith("CPU usage from ", summary, StringComparison.Ordinal);
        Assert.Contains("Host CPU: minimum 10 %, average 20 %, maximum 30 %, latest 20 %.", summary, StringComparison.Ordinal);
        Assert.Contains("ContextIndex CPU: minimum 1 %, average 2 %, maximum 3 %, latest 3 %.", summary, StringComparison.Ordinal);
        // Two series with distinct line styles, a legend entry per series plus the threshold.
        Assert.Equal(2, All(cut, "polyline.ci-linechart-line").Count);
        Assert.Single(All(cut, "polyline.ci-linechart-s1"));
        Assert.Single(All(cut, "polyline.ci-linechart-s2"));
        Assert.Single(All(cut, "svg[role=img] line.ci-linechart-threshold"));
        var legend = All(cut, ".ci-linechart-legend li").Select(li => li.TextContent).ToList();
        Assert.Equal(3, legend.Count);
        Assert.Contains("Host CPU", legend[0], StringComparison.Ordinal);
        Assert.Contains("Threshold 90 %", legend[2], StringComparison.Ordinal);
        // Text alternative: one row per sample time, one column per series.
        Assert.Equal(["Time", "Host CPU", "ContextIndex CPU"], All(cut, ".visually-hidden table thead th").Select(th => th.TextContent));
        Assert.Equal(3, All(cut, ".visually-hidden table tbody tr").Count);
    }

    [Fact]
    public void LineChart_breaks_the_line_at_gaps_and_never_interpolates()
    {
        var points = new List<ChartPoint>
        {
            new(T0, 1), new(T0.AddMinutes(1), 2), new(T0.AddMinutes(2), 3),
            new(T0.AddMinutes(30), 4), new(T0.AddMinutes(31), 5),
            new(T0.AddMinutes(60), 6),
        };
        var cut = context.Render<LineChart>(p => p
            .Add(c => c.Title, "Requests")
            .Add(c => c.Series, [new ChartSeries("Requests", points)])
            .Add(c => c.MaxGap, TimeSpan.FromMinutes(3)));

        // Three segments: two lines and a single sample drawn as a short mark.
        var lines = All(cut, "polyline.ci-linechart-line");
        Assert.Equal(3, lines.Count);
        Assert.Equal(3, lines[0].GetAttribute("points")!.Split(' ').Length);
        Assert.Equal(2, lines[2].GetAttribute("points")!.Split(' ').Length);
        // A single series has no legend.
        Assert.Empty(All(cut, ".ci-linechart-legend"));
    }

    [Fact]
    public void LineChart_shows_the_empty_text_without_samples_and_limits_the_data_table()
    {
        var empty = context.Render<LineChart>(p => p
            .Add(c => c.Title, "GPU")
            .Add(c => c.Series, [new ChartSeries("GPU", [])])
            .Add(c => c.EmptyText, "No samples in this period yet."));
        Assert.Contains("No samples in this period yet.", empty.Markup, StringComparison.Ordinal);
        Assert.Empty(All(empty, "svg"));

        var many = context.Render<LineChart>(p => p
            .Add(c => c.Title, "CPU")
            .Add(c => c.Series, [Series("CPU", Enumerable.Range(0, 500).Select(i => (double)(i % 100)).ToArray())]));
        var rows = All(many, ".visually-hidden table tbody tr");
        Assert.InRange(rows.Count, 2, 48);
        // The latest sample is always part of the text alternative.
        Assert.Equal(T0.AddMinutes(499).ToLocalTime().ToString("t", CultureInfo.CurrentCulture), rows[^1].QuerySelector("th")!.TextContent);
    }

    private static RequestStats Stats(long requests, long failures, double p95) => new()
    {
        Requests = requests, Failures = failures, ErrorRatePercent = requests == 0 ? 0 : Math.Round(100.0 * failures / requests, 2), P50Ms = p95 / 2, P95Ms = p95,
        P99Ms = p95 * 1.5, MaxMs = p95 * 2, AverageMs = p95 / 2, RequestsPerSecond = requests / 3600.0, AverageResponseBytes = 2048, ResponseBytes = requests * 2048,
    };

    private static RequestAnalytics Analytics(string groupBy = "operation", params string[] warnings) => new()
    {
        Channels = ["api"], Range = "1h", From = T0, To = T0.AddHours(1), ResolutionMinutes = 1, GroupBy = groupBy,
        Totals = Stats(120, 12, 300),
        StatusCodes = [new NamedCount("200", 108), new NamedCount("500", 10), new NamedCount("499", 2)],
        Groups =
        [
            new RequestGroup("GET /api/v1/search", Stats(100, 2, 120)),
            new RequestGroup("GET /api/v1/graph/impact", Stats(19, 10, 2400)),
            new RequestGroup("(none)", Stats(1, 0, 5)),
        ],
        Series = [new RequestTimePoint(T0, 60, 2, 0, 1, 50, 100), new RequestTimePoint(T0.AddMinutes(1), 60, 10, 1, 0, 80, 2400)],
        DistinctCallers = 3,
        Warnings = warnings,
    };

    [Fact]
    public void RequestAnalyticsView_shows_totals_trends_status_codes_and_slowest_groups()
    {
        var cut = context.Render<RequestAnalyticsView>(p => p
            .Add(c => c.Analytics, Analytics("operation", "Error rate 10% is above the threshold of 5%.", "P95 latency 300 ms is above the threshold of 200 ms."))
            .Add(c => c.GroupTitle, "Endpoint / tool")
            .Add(c => c.SlowThresholdMs, 3000));

        var totals = One(cut, "[data-testid=analytics-totals]").TextContent;
        Assert.Contains("120", totals, StringComparison.Ordinal);
        Assert.Contains("Error rate 10 %", totals, StringComparison.Ordinal);
        Assert.Contains("150 ms / 300 ms", totals, StringComparison.Ordinal);
        Assert.Contains("Distinct callers", totals, StringComparison.Ordinal);
        // The service's English warnings are shown in the UI language with the measured values.
        var warnings = All(cut, "[data-testid=analytics-warning]").Select(w => w.TextContent.Trim()).ToList();
        Assert.Equal(2, warnings.Count);
        Assert.Contains("The error rate of 10 % is above the configured threshold.", warnings[0], StringComparison.Ordinal);
        Assert.Contains("The P95 latency of 300 ms is above the configured threshold.", warnings[1], StringComparison.Ordinal);
        Assert.Contains("499 (client closed request)", One(cut, "[data-testid=status-distribution]").TextContent, StringComparison.Ordinal);
        // Slowest by P95 first; the "(none)" group is labelled.
        var slowest = All(cut, "[data-testid=slowest-groups] .ci-bar-label").Select(l => l.TextContent).ToList();
        Assert.Equal("GET /api/v1/graph/impact", slowest[0]);
        Assert.Contains("(none)", One(cut, "[data-testid=analytics-groups]").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, All(cut, "figure.ci-linechart svg[role=img]").Count);
    }

    [Fact]
    public void RequestAnalyticsView_labels_keys_and_marks_untrusted_client_labels()
    {
        var analytics = Analytics("clientLabel") with
        {
            Groups = [new RequestGroup("claude-code", Stats(5, 0, 10))],
            Totals = Stats(5, 0, 10) with { EstimatedTokens = 12_345 },
        };
        var cut = context.Render<RequestAnalyticsView>(p => p
            .Add(c => c.Analytics, analytics)
            .Add(c => c.GroupTitle, "Client label (self-reported)")
            .Add(c => c.ShowTokens, true)
            .Add(c => c.ShowCallers, false)
            .Add(c => c.KeyLabel, key => key.ToUpperInvariant())
            .Add(c => c.KeyHint, _ => "self-reported (untrusted)"));

        var row = One(cut, "[data-testid=analytics-groups] tbody tr").TextContent;
        Assert.Contains("CLAUDE-CODE", row, StringComparison.Ordinal);
        Assert.Contains("self-reported (untrusted)", row, StringComparison.Ordinal);
        Assert.Contains("Estimated tokens", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Distinct callers", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=analytics-warning]"));
    }

    [Fact]
    public async Task Poller_skips_hidden_tabs_and_refreshes_when_the_tab_becomes_visible()
    {
        var visibility = new PageVisibility(context.JSInterop.JSRuntime);
        var ticks = 0;
        var ticked = new TaskCompletionSource();
        using var poller = new Poller(() =>
        {
            Interlocked.Increment(ref ticks);
            ticked.TrySetResult();
            return Task.CompletedTask;
        }, visibility);
        poller.Start(TimeSpan.FromHours(1));
        Assert.True(poller.Active);

        visibility.SetHidden(true);
        Assert.True(visibility.Hidden);
        Assert.Equal(0, ticks);

        // Becoming visible refreshes at once instead of waiting for the next interval.
        visibility.SetHidden(false);
        await ticked.Task.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(1, ticks);

        poller.Stop();
        Assert.False(poller.Active);
        visibility.SetHidden(true);
        visibility.SetHidden(false);
        Assert.Equal(1, ticks);
    }

    [Fact]
    public void Monitoring_pages_are_administrator_navigation_entries_and_detail_pages_map_to_their_section()
    {
        var monitoring = NavCatalog.Sections.SelectMany(s => s.Entries)
            .Where(e => e.Href is "/operations" or "/monitoring/system" or "/monitoring/mcp" or "/monitoring/api" or "/monitoring/search" or "/monitoring/models"
                        or "/admin/monitoring")
            .ToList();
        Assert.Equal(7, monitoring.Count);
        Assert.All(monitoring, e => Assert.True(e.AdminOnly, e.Href));
        Assert.Equal("NavMonitoringSettings", NavCatalog.Find("admin/monitoring")!.Value.Entry.LabelKey);
        Assert.Equal("Administration", NavCatalog.Find("admin/monitoring")!.Value.Section.LabelKey);
        Assert.Equal("NavIndexingJobs", NavCatalog.Find("indexing/runs/" + Guid.NewGuid())!.Value.Entry.LabelKey);
        Assert.Equal("Projects", NavCatalog.Find("projects/shop/statistics")!.Value.Entry.LabelKey);
        Assert.Equal("NavSystemMonitor", NavCatalog.Find("monitoring/system")!.Value.Entry.LabelKey);
        Assert.Equal(NavLinkMatch.Prefix, NavCatalog.Find("monitoring/search")!.Value.Entry.Match);
        Assert.Equal("NavSearchQuality", NavCatalog.Find("monitoring/search")!.Value.Entry.LabelKey);
    }

    [Fact]
    public void Formatting_shows_measured_values_and_a_dash_when_unknown()
    {
        Assert.Equal("–", MonitoringUi.Percent(null));
        Assert.Equal("24 %", MonitoringUi.Percent(24.4));
        Assert.Equal("2.5 %", MonitoringUi.Percent(2.5));
        Assert.Equal("850 ms", Durations.Milliseconds(Localizer, 850));
        Assert.Equal("1.2 s", Durations.Milliseconds(Localizer, 1234));
        Assert.Equal("0.4 ms", Durations.Milliseconds(Localizer, 0.4));
        Assert.Equal("18.0 GB", MonitoringUi.Gigabytes(18L << 30));
        Assert.Equal("–", MonitoringUi.Gigabytes(null));
        Assert.Equal("0.0033", MonitoringUi.Rate(0.0033));
        Assert.Equal(Tone.Warning, MonitoringUi.UsageTone(91, 90));
        Assert.Equal(Tone.Error, MonitoringUi.UsageTone(98, 90));
        Assert.Equal(Tone.Accent, MonitoringUi.UsageTone(40, 90));
        Assert.Equal(Tone.Neutral, MonitoringUi.UsageTone(null, 90));
        Assert.Equal("/indexing/runs/" + Guid.Empty.ToString("D"), MonitoringUi.RunUrl(Guid.Empty));
        Assert.Equal("/projects/a%20b/statistics", MonitoringUi.ProjectStatisticsUrl("a b"));
    }

    [Fact]
    public void Notification_titles_and_service_texts_are_shown_in_the_ui_language()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        Assert.Equal("Indizierung von shop fehlgeschlagen", MonitoringUi.NotificationTitle(Localizer, "indexing.failed", "shop", "Indexing of Shop failed"));
        Assert.Equal("Wenig freier Speicherplatz", MonitoringUi.NotificationTitle(Localizer, "resource.disk", null, "Low disk space"));
        // Unknown kinds keep the server's title.
        Assert.Equal("Custom", MonitoringUi.NotificationTitle(Localizer, "custom.kind", null, "Custom"));
        Assert.Equal("Kritisch", MonitoringUi.SeverityName(Localizer, "critical"));
        Assert.Equal("Noch keine abgeschlossenen Läufe mit Messwerten", MonitoringUi.ReindexBasis(Localizer, "no completed runs with measurements yet"));
        Assert.Equal("MCP-Tool-Aufrufe", MonitoringUi.ChannelName(Localizer, "mcp"));
        Assert.Equal("API-Schlüssel {0}".Replace("{0}", "k", StringComparison.Ordinal),
            new AnalyticsDirectory([], [], []).Label(Localizer, "caller", "api-key:k"));
        Assert.Equal("Browsersitzung", AnalyticsDirectory.AuthMethodName(Localizer, "cookie"));
    }

    [Fact]
    public void Reindex_basis_texts_match_the_service()
    {
        // The UI translates the service's basis texts by value: they must stay in sync.
        var source = File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Modules.Monitoring", "Analytics", "IndexingAnalyticsService.cs"));
        foreach (var basis in new[] { "last full rebuild scaled to the current document count", "measured file and embedding throughput of recent runs",
                     "no completed runs with measurements yet" })
        {
            Assert.Contains($"\"{basis}\"", source, StringComparison.Ordinal);
            Assert.NotEqual(basis, MonitoringUi.ReindexBasis(Localizer, basis));
        }
    }

    [Fact]
    public void Closed_drawer_is_named_without_a_dangling_reference()
    {
        var cut = context.Render<Drawer>(p => p.Add(c => c.Title, "Notifications").Add(c => c.Open, false));
        var dialog = One(cut, "dialog");
        Assert.Null(dialog.GetAttribute("aria-labelledby"));
        Assert.Equal("Notifications", dialog.GetAttribute("aria-label"));

        cut.Render(p => p.Add(c => c.Open, true));
        dialog = One(cut, "dialog");
        Assert.Equal(One(cut, "h2").Id, dialog.GetAttribute("aria-labelledby"));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
