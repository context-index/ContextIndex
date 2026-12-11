// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The shared time range picker of the monitoring pages: presets within the retention, the custom from/until range in the
/// display time zone (daylight saving time affects the display only), the URL query state and the chart resolution captions.
/// </summary>
public sealed class TimeRangePickerTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.CreateCustomTimeZone("Test/Zurich", TimeSpan.FromHours(1), "Zurich", "CET", "CEST",
    [
        TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday)),
    ]);

    public TimeRangePickerTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private IRenderedComponent<TimeRangePicker> Render(TimeRangeSelection value, int maxDays, Action<TimeRangeSelection> changed, bool live = false) =>
        context.Render<TimeRangePicker>(p => p
            .Add(c => c.Value, value)
            .Add(c => c.MaxDays, maxDays)
            .Add(c => c.AllowLive, live)
            .Add(c => c.TimeZone, Zurich)
            .Add(c => c.Now, Now)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<TimeRangeSelection>(this, changed)));

    [Fact]
    public void Presets_beyond_the_retention_are_disabled_and_a_preset_is_chosen_with_one_click()
    {
        TimeRangeSelection? chosen = null;
        var cut = Render(new TimeRangeSelection("24h"), 90, v => chosen = v, live: true);
        var buttons = All(cut, "[role=radio]");
        Assert.Equal(["Live (5 min)", "1 h", "24 h", "7 days", "30 days", "90 days", "1 year", "Custom"], buttons.Select(b => b.TextContent.Trim()));
        Assert.True(buttons.Single(b => b.TextContent.Trim() == "1 year").HasAttribute("disabled"));
        Assert.False(buttons.Single(b => b.TextContent.Trim() == "90 days").HasAttribute("disabled"));
        Assert.Contains("90 days", buttons.Single(b => b.TextContent.Trim() == "1 year").GetAttribute("title"), StringComparison.Ordinal);
        buttons.Single(b => b.TextContent.Trim() == "7 days").Click();
        Assert.Equal(new TimeRangeSelection("7d"), chosen);
    }

    [Fact]
    public void A_custom_year_is_entered_in_the_display_time_zone_and_stored_in_utc()
    {
        TimeRangeSelection? chosen = null;
        var cut = Render(new TimeRangeSelection("24h"), 1825, v => chosen = v);
        All(cut, "[role=radio]").Single(b => b.TextContent.Trim() == "Custom").Click();
        // Prefilled with the current range ending now (13:00 in Zurich in November).
        Assert.Equal("2026-11-21T13:00", One(cut, "[data-testid=time-range-to]").GetAttribute("value"));
        One(cut, "[data-testid=time-range-from]").Input("2025-11-21T13:00");
        One(cut, "[data-testid=time-range-to]").Input("2026-11-21T13:00");
        One(cut, "[data-testid=time-range-apply]").Click();
        Assert.NotNull(chosen);
        Assert.True(chosen!.IsCustom);
        Assert.Equal(new DateTimeOffset(2025, 11, 21, 12, 0, 0, TimeSpan.Zero), chosen.From);
        Assert.Equal(Now, chosen.To);
        Assert.Equal(TimeSpan.FromDays(365), chosen.Span);
    }

    [Fact]
    public void Invalid_custom_ranges_are_explained_at_the_field()
    {
        var calls = 0;
        var cut = Render(new TimeRangeSelection("24h"), 30, _ => calls++);
        All(cut, "[role=radio]").Single(b => b.TextContent.Trim() == "Custom").Click();
        One(cut, "[data-testid=time-range-from]").Input("2026-11-20T10:00");
        One(cut, "[data-testid=time-range-to]").Input("2026-11-19T10:00");
        One(cut, "[data-testid=time-range-apply]").Click();
        Assert.Contains("The end must be after the start.", cut.Markup, StringComparison.Ordinal);
        One(cut, "[data-testid=time-range-from]").Input("2025-01-01T00:00");
        One(cut, "[data-testid=time-range-to]").Input("2026-11-20T00:00");
        One(cut, "[data-testid=time-range-apply]").Click();
        Assert.Contains("at most 30 days long", cut.Markup, StringComparison.Ordinal);
        One(cut, "[data-testid=time-range-from]").Input("not a date");
        One(cut, "[data-testid=time-range-apply]").Click();
        Assert.Contains("Enter a date and time.", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void A_custom_range_is_shown_as_a_summary_that_reopens_the_fields()
    {
        var value = new TimeRangeSelection(TimeRangeSelection.Custom, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero));
        var cut = Render(value, 1825, _ => { });
        var summary = One(cut, "[data-testid=time-range-summary]");
        // 01:00 CET in winter, 02:00 CEST in summer: the same UTC midnight, displayed with the zone's offset of that date.
        Assert.Contains("1/1/2026 1:00", summary.TextContent, StringComparison.Ordinal);
        Assert.Contains("7/1/2026 2:00", summary.TextContent, StringComparison.Ordinal);
        Assert.Equal("true", All(cut, "[role=radio]").Single(b => b.TextContent.Trim() == "Custom").GetAttribute("aria-checked"));
        summary.Click();
        Assert.Equal("2026-01-01T01:00", One(cut, "[data-testid=time-range-from]").GetAttribute("value"));
    }

    [Fact]
    public void The_url_query_round_trips_and_invalid_values_fall_back()
    {
        var custom = new TimeRangeSelection(TimeRangeSelection.Custom, Now.AddDays(-365), Now);
        var query = custom.QueryParameters;
        Assert.Equal(("custom", "2025-11-21T12:00:00Z", "2026-11-21T12:00:00Z"), (query["range"], query["from"], query["to"]));
        Assert.Equal(custom, TimeRangeSelection.FromQuery("custom", "2025-11-21T12:00:00Z", "2026-11-21T12:00:00Z", "24h", TimeRangeSelection.Presets, 1825, Now));
        var preset = new TimeRangeSelection("7d").QueryParameters;
        Assert.Equal(("7d", null, null), (preset["range"], preset["from"], preset["to"]));
        Assert.Equal(new TimeRangeSelection("1y"), TimeRangeSelection.FromQuery("365d", null, null, "24h", TimeRangeSelection.Presets, 1825, Now));
        Assert.Equal(new TimeRangeSelection("24h"), TimeRangeSelection.FromQuery("2y", null, null, "24h", TimeRangeSelection.Presets, 1825, Now));
        Assert.Equal(new TimeRangeSelection("24h"), TimeRangeSelection.FromQuery("custom", "garbage", "2026-11-21T12:00:00Z", "24h", TimeRangeSelection.Presets, 1825, Now));
        // Before the retention or reversed: not usable, the default range is shown.
        Assert.Equal(new TimeRangeSelection("24h"), TimeRangeSelection.FromQuery("custom", "2020-01-01T00:00:00Z", "2026-11-21T12:00:00Z", "24h", TimeRangeSelection.Presets, 365, Now));
        Assert.Equal(new TimeRangeSelection("24h"), TimeRangeSelection.FromQuery("custom", "2026-11-21T12:00:00Z", "2026-11-20T12:00:00Z", "24h", TimeRangeSelection.Presets, 365, Now));
        Assert.Equal((null, custom.From, custom.To), custom.Query);
        Assert.Equal(("7d", null, null), new TimeRangeSelection("7d").Query);
        Assert.Equal(["from=2025-11-21T12%3A00%3A00.0000000Z", "to=2026-11-21T12%3A00%3A00.0000000Z"], MonitoringUi.RangeParameters(custom));
        Assert.Equal(["range=1y"], MonitoringUi.RangeParameters(new TimeRangeSelection("1y")));
    }

    [Fact]
    public void Daylight_saving_time_only_changes_the_display()
    {
        // Spring forward (29 March 2026, 02:00 → 03:00): 02:30 does not exist and becomes 03:00 CEST = 01:00 UTC.
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), DisplayTime.FromInput("2026-03-29T02:30", Zurich));
        // Fall back (25 October 2026, 03:00 → 02:00): 02:30 exists twice and is read as standard time (01:30 UTC).
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.Zero), DisplayTime.FromInput("2026-10-25T02:30", Zurich));
        Assert.Equal(new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero), DisplayTime.FromInput("2026-07-01T12:00", Zurich));
        Assert.Equal("2026-07-01T12:00", DisplayTime.ToInput(new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero), Zurich));
        Assert.Equal("2026-01-01T11:00", DisplayTime.ToInput(new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero), Zurich));
        Assert.Null(DisplayTime.FromInput("", Zurich));
        Assert.Null(DisplayTime.FromInput("21.11.2026", Zurich));
        // Buckets stay UTC: a daily bucket starts at UTC midnight whatever the display zone.
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 0, 0, 0, TimeSpan.Zero), Resolution.Floor(new DateTimeOffset(2026, 3, 29, 3, 30, 0, TimeSpan.FromHours(2)), Resolution.Day));
    }

    [Fact]
    public void Charts_name_the_resolution_and_show_bucket_details_in_their_tooltips()
    {
        var points = Enumerable.Range(0, 30).Select(i => new ChartPoint(Now.AddDays(i - 30), 40 + i, 10, 90 + i % 3, 80)).ToList();
        var cut = context.Render<LineChart>(p => p
            .Add(c => c.Title, "CPU")
            .Add(c => c.Series, [new ChartSeries("Whole computer", points)])
            .Add(c => c.Resolution, TimeRangeSelection.ResolutionLabel(context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>(), Resolution.Day))
            .Add(c => c.ValueFormat, v => v.ToString("0", CultureInfo.InvariantCulture) + " %"));
        Assert.Equal("Daily averages", One(cut, "[data-testid=chart-resolution]").TextContent.Trim());
        Assert.Contains("Daily averages.", One(cut, "svg[role=img]").GetAttribute("aria-label"), StringComparison.Ordinal);
        var titles = All(cut, "rect.ci-linechart-hit title").Select(t => t.TextContent).ToList();
        Assert.NotEmpty(titles);
        Assert.Contains(titles, t => t.Contains("Whole computer: 69 %", StringComparison.Ordinal) && t.Contains("min 10 % · max", StringComparison.Ordinal) && t.Contains("p95 80 %", StringComparison.Ordinal));
    }

    [Fact]
    public void A_long_raw_series_is_decimated_to_a_bounded_polyline_that_keeps_its_peaks()
    {
        var points = Enumerable.Range(0, 3600).Select(i => new ChartPoint(Now.AddSeconds(i - 3600), i == 1800 ? 100 : 10)).ToList();
        var cut = context.Render<LineChart>(p => p
            .Add(c => c.Title, "CPU")
            .Add(c => c.Series, [new ChartSeries("Whole computer", points)])
            .Add(c => c.MaxValue, 100.0));
        var polyline = One(cut, "polyline").GetAttribute("points")!;
        var count = polyline.Split(' ').Length;
        Assert.InRange(count, 300, 1250);
        // The single peak at 100 % (y = 0) survives the decimation.
        Assert.Contains(polyline.Split(' '), p => p.EndsWith(",0", StringComparison.Ordinal));
    }

    [Fact]
    public void Resolution_labels_cover_every_tier()
    {
        var localizer = context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>();
        Assert.Equal("Raw samples (every 1 s)", TimeRangeSelection.ResolutionLabel(localizer, Resolution.Raw, 1));
        Assert.Equal("Minute averages", TimeRangeSelection.ResolutionLabel(localizer, Resolution.Minute));
        Assert.Equal("Hourly averages", TimeRangeSelection.ResolutionLabel(localizer, Resolution.Hour));
        Assert.Equal("Daily averages", TimeRangeSelection.ResolutionLabel(localizer, Resolution.Day));
        Assert.Equal(TimeSpan.FromDays(365), new TimeRangeSelection("1y").Span);
        Assert.Equal(TimeRange.SpanOf("90d"), new TimeRangeSelection("90d").Span);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
