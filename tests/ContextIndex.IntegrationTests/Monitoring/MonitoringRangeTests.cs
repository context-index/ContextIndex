// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// Long monitoring ranges on SQLite and PostgreSQL: the daily tier written with every flush, UTC bucket edges, percentiles of
/// closed rollups, the one-time backfill of daily rows, retention per tier, the resolution of a range and a bounded number of
/// rows for a year of history.
/// </summary>
public sealed class MonitoringRangeTests
{
    private static readonly string Cpu = ResourceMetrics.HostCpuPercent;

    internal static MetricSample Sample(int resolution, DateTimeOffset bucket, double average, double min, double max, int count = 60, string metric = "host.cpu.percent",
        string instance = "test-host") => new()
    {
        ResolutionMinutes = resolution, BucketStart = bucket, Metric = metric, Instance = instance, Count = count, Sum = average * count, Min = min, Max = max,
    };

    private static RequestMetric Request(int resolution, DateTimeOffset bucket, long count, string operation = "GET /api/v1/search") => new()
    {
        ResolutionMinutes = resolution, BucketStart = bucket, Instance = "test-host", Channel = RequestChannels.Api, Transport = "http", Operation = operation,
        StatusCode = 200, Count = count, DurationSumMs = count * 10, DurationMaxMs = 40, Histogram = "0,0,0," + count.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Every_flush_writes_minute_hour_and_day_buckets_split_at_utc_edges(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var metrics = env.Services.GetRequiredService<MetricAggregator>();
        var flush = env.Services.GetRequiredService<TelemetryFlushService>();
        var midnight = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1);
        // The last millisecond of a day and the first of the next one; a local offset is converted to UTC first.
        metrics.Add("edge.metric", 10, midnight.AddMilliseconds(-1));
        metrics.Add("edge.metric", 30, midnight);
        metrics.Add("edge.metric", 50, midnight.AddMinutes(30).ToOffset(TimeSpan.FromHours(2)));
        await flush.FlushAsync(CancellationToken.None);

        await env.WithScopeAsync(async sp =>
        {
            var rows = await sp.GetRequiredService<IMonitoringDb>().MetricSamples.AsNoTracking().Where(m => m.Metric == "edge.metric").ToListAsync();
            // Minutes 23:59, 00:00 and 00:30 → 3 minute, 2 hourly and 2 daily rows.
            Assert.Equal(7, rows.Count);
            var days = rows.Where(r => r.ResolutionMinutes == Resolution.Day).OrderBy(r => r.BucketStart).ToList();
            Assert.Equal([midnight.AddDays(-1), midnight], days.Select(d => d.BucketStart.ToUniversalTime()));
            Assert.Equal((1, 10.0, 10.0), (days[0].Count, days[0].Min, days[0].Max));
            Assert.Equal((2, 30.0, 50.0, 80.0), (days[1].Count, days[1].Min, days[1].Max, days[1].Sum));
            var hours = rows.Where(r => r.ResolutionMinutes == Resolution.Hour).OrderBy(r => r.BucketStart).ToList();
            Assert.Equal([midnight.AddHours(-1), midnight], hours.Select(h => h.BucketStart.ToUniversalTime()));
            Assert.Equal(3, rows.Count(r => r.ResolutionMinutes == Resolution.Minute));
            Assert.All(rows, r => Assert.Equal(TimeSpan.Zero, r.BucketStart.ToUniversalTime().Offset));
            return 0;
        });
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Closed_rollups_get_the_95th_percentile_of_their_minute_averages_and_old_days_are_rebuilt_from_hours(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var now = DateTimeOffset.UtcNow;
        var hour = Resolution.Floor(now, Resolution.Hour).AddHours(-2);
        var today = Resolution.Floor(now, Resolution.Day);
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            // 20 minute buckets with averages 1..20 in a closed hour: p95 (nearest rank 19 of 20) = 19; min/max of the hour row are exact.
            for (var i = 1; i <= 20; i++) db.MetricSamples.Add(Sample(Resolution.Minute, hour.AddMinutes(i), i, i - 0.5, i + 0.5));
            db.MetricSamples.Add(Sample(Resolution.Hour, hour, 10.5, 0.5, 20.5, count: 1200));
            // The open hour gets no percentile yet.
            db.MetricSamples.Add(Sample(Resolution.Hour, Resolution.Floor(now, Resolution.Hour), 5, 5, 5));
            // Two old days recorded before the daily tier existed: hourly rows only.
            for (var d = 3; d <= 4; d++)
                for (var h = 0; h < 24; h++)
                    db.MetricSamples.Add(Sample(Resolution.Hour, today.AddDays(-d).AddHours(h), h, h - 1, h + 1));
            db.RequestMetrics.Add(Request(Resolution.Hour, today.AddDays(-3).AddHours(5), 7));
            db.RequestMetrics.Add(Request(Resolution.Hour, today.AddDays(-3).AddHours(6), 5));
            await db.SaveChangesAsync();
            return 0;
        });

        var rollups = env.Services.GetRequiredService<MetricRollupService>();
        var first = await rollups.RunOnceAsync(CancellationToken.None, now);
        Assert.True(first.HourPercentiles >= 1);
        // Backfill proceeds newest first a few days per pass and completes after the oldest hourly row.
        for (var i = 0; i < 5 && !(await rollups.RunOnceAsync(CancellationToken.None, now)).BackfillComplete; i++) { }

        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            var closed = await db.MetricSamples.AsNoTracking().SingleAsync(m => m.ResolutionMinutes == Resolution.Hour && m.BucketStart == hour && m.Metric == Cpu);
            Assert.Equal(19, closed.P95);
            Assert.Equal((0.5, 20.5), (closed.Min, closed.Max));
            var open = await db.MetricSamples.AsNoTracking().SingleAsync(m => m.ResolutionMinutes == Resolution.Hour && m.BucketStart == Resolution.Floor(now, Resolution.Hour));
            Assert.Null(open.P95);

            var day = await db.MetricSamples.AsNoTracking().SingleAsync(m => m.ResolutionMinutes == Resolution.Day && m.BucketStart == today.AddDays(-3) && m.Metric == Cpu);
            Assert.Equal(24 * 60, day.Count);
            Assert.Equal((-1.0, 24.0), (day.Min, day.Max));
            Assert.Equal(11.5, day.Sum / day.Count, 6);
            // A closed day without minute buckets: the percentile of its hourly averages (0..23 → rank 23 of 24 = 22).
            Assert.Equal(22, day.P95);
            var requestDay = await db.RequestMetrics.AsNoTracking().SingleAsync(r => r.ResolutionMinutes == Resolution.Day && r.BucketStart == today.AddDays(-3));
            Assert.Equal(12, requestDay.Count);
            Assert.Equal(120, requestDay.DurationSumMs);
            Assert.Equal("0,0,0,12", requestDay.Histogram);
            return 0;
        });
        // Idempotent: a further pass changes nothing.
        var again = await rollups.RunOnceAsync(CancellationToken.None, now);
        Assert.Equal((0, 0, true), (again.HourPercentiles, again.BackfilledDays, again.BackfillComplete));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Retention_removes_each_tier_after_its_own_period(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var now = DateTimeOffset.UtcNow;
        var store = env.Services.GetRequiredService<IMonitoringSettingsStore>();
        var settings = (await store.GetAsync()).Clone();
        settings.RawMetricsRetentionDays = 2;
        settings.RollupRetentionDays = 30;
        settings.DayRollupRetentionDays = 400;
        settings.RequestMinuteRetentionDays = 1;
        settings.RequestHourRetentionDays = 10;
        settings.RequestDayRetentionDays = 100;
        await store.SaveAsync(settings, "test", null);
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            foreach (var (tier, ageDays) in new[] { (1, 1), (1, 3), (60, 20), (60, 40), (1440, 300), (1440, 500) })
                db.MetricSamples.Add(Sample(tier, Resolution.Floor(now.AddDays(-ageDays), tier), 1, 1, 1, metric: $"m.{tier}.{ageDays}"));
            foreach (var (tier, ageDays) in new[] { (1, 0.5), (1, 2.0), (60, 5.0), (60, 20.0), (1440, 50.0), (1440, 150.0) })
                db.RequestMetrics.Add(Request(tier, Resolution.Floor(now.AddDays(-ageDays), tier), 1, FormattableString.Invariant($"op {tier} {ageDays}")));
            await db.SaveChangesAsync();
            return 0;
        });

        var result = await env.WithScopeAsync(sp => sp.GetRequiredService<MonitoringMaintenance>().RunAsync(CancellationToken.None, now));
        Assert.Equal((1, 1, 1), (result.MinuteBuckets, result.HourlyBuckets, result.DailyBuckets));
        Assert.Equal((1, 1, 1), (result.RequestMinuteBuckets, result.RequestHourlyBuckets, result.RequestDailyBuckets));
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            Assert.Equal(["m.1.1", "m.1440.300", "m.60.20"], (await db.MetricSamples.AsNoTracking().Select(m => m.Metric).ToListAsync()).Order(StringComparer.Ordinal));
            Assert.Equal(["op 1 0.5", "op 1440 50", "op 60 5"], (await db.RequestMetrics.AsNoTracking().Select(m => m.Operation).ToListAsync()).Order(StringComparer.Ordinal));
            return 0;
        });
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Request_analytics_of_a_year_use_the_daily_tier(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var now = DateTimeOffset.UtcNow;
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            for (var d = 1; d <= 300; d++) db.RequestMetrics.Add(Request(Resolution.Day, Resolution.Floor(now.AddDays(-d), Resolution.Day), 2));
            for (var h = 1; h <= 48; h++) db.RequestMetrics.Add(Request(Resolution.Hour, Resolution.Floor(now.AddHours(-h), Resolution.Hour), 1));
            await db.SaveChangesAsync();
            return 0;
        });
        var analytics = await env.WithScopeAsync(sp => sp.GetRequiredService<RequestAnalyticsService>().GetAsync(new RequestQuery { Range = "1y" }, CancellationToken.None));
        Assert.Equal(Resolution.Day, analytics.ResolutionMinutes);
        Assert.Equal(600, analytics.Totals.Requests);
        Assert.Equal(300, analytics.Series.Count);
        var week = await env.WithScopeAsync(sp => sp.GetRequiredService<RequestAnalyticsService>().GetAsync(new RequestQuery { Range = "7d" }, CancellationToken.None));
        Assert.Equal(Resolution.Hour, week.ResolutionMinutes);
        Assert.Equal(48, week.Totals.Requests);
        var custom = await env.WithScopeAsync(sp => sp.GetRequiredService<RequestAnalyticsService>()
            .GetAsync(new RequestQuery { From = now.AddDays(-500), To = now }, CancellationToken.None));
        Assert.Equal(Resolution.Day, custom.ResolutionMinutes);
        Assert.Equal("custom", custom.Range);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_large_tier_is_aggregated_in_the_database_with_the_same_results(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var now = DateTimeOffset.UtcNow;
        var expected = new List<RequestMetric>();
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            ((DbContext)db).ChangeTracker.AutoDetectChangesEnabled = false;
            // More rows than the row budget in the daily tier: 310 days × 200 combinations of operation, status, user and key.
            for (var d = 1; d <= 310; d++)
            {
                for (var c = 0; c < 200; c++)
                {
                    var row = new RequestMetric
                    {
                        ResolutionMinutes = Resolution.Day, BucketStart = Resolution.Floor(now.AddDays(-d), Resolution.Day), Instance = "test-host",
                        Channel = RequestChannels.Api, Transport = "http", Operation = "op" + (c % 8), StatusCode = c % 10 == 0 ? 500 : 200, UserId = "u" + (c % 20),
                        ApiKeyId = c % 3 == 0 ? null : "k" + (c % 7), Count = 1 + c % 5, Failures = c % 10 == 0 ? 1 : 0, DurationSumMs = 10 * (1 + c % 5), DurationMaxMs = 30 + c % 50,
                        Histogram = $"0,0,{c % 4},{1 + c % 5}", RequestBytes = 100, ResponseBytes = 1000 + c, EstimatedTokens = 7,
                    };
                    db.RequestMetrics.Add(row);
                    expected.Add(row);
                    db.RequestMetrics.Add(new RequestMetric
                    {
                        ResolutionMinutes = row.ResolutionMinutes, BucketStart = row.BucketStart, Instance = row.Instance, Channel = RequestChannels.Mcp,
                        Transport = c % 2 == 0 ? "http" : "stdio", Operation = "tool" + (c % 6), StatusCode = 200, UserId = row.UserId, ApiKeyId = row.ApiKeyId,
                        ClientLabel = c % 4 == 0 ? "label" + (c % 3) : null, ProjectId = c % 5 == 0 ? "p" + (c % 2) : null, Count = row.Count, DurationSumMs = row.DurationSumMs,
                        DurationMaxMs = row.DurationMaxMs, Histogram = row.Histogram,
                    });
                }
            }
            await db.SaveChangesAsync();
            return 0;
        });
        Assert.True(expected.Count > RequestAnalyticsService.RowBudget);
        var range = TimeRange.Parse("1y", now: now, policy: ResolutionPolicy.Requests);
        var reference = RequestAnalyticsService.Stats(expected, range);
        foreach (var groupBy in new[] { "operation", "caller", "status", "statusClass" })
        {
            var analytics = await env.WithScopeAsync(sp => sp.GetRequiredService<RequestAnalyticsService>().GetAsync(new RequestQuery { Range = "1y", GroupBy = groupBy, MaxGroups = 1000 }, CancellationToken.None));
            Assert.Equal(Resolution.Day, analytics.ResolutionMinutes);
            Assert.Equal(reference with { RequestsPerSecond = analytics.Totals.RequestsPerSecond }, analytics.Totals);
            Assert.Equal(310, analytics.Series.Count);
            Assert.Equal(expected.Sum(r => r.Count), analytics.Series.Sum(p => p.Requests));
            var keys = groupBy switch
            {
                "operation" => expected.Select(r => r.Operation),
                "status" => expected.Select(r => r.StatusCode.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                "statusClass" => expected.Select(r => RequestTelemetry.StatusClass(r.StatusCode)),
                _ => expected.Select(r => r.ApiKeyId is not null ? "api-key:" + r.ApiKeyId : "user:" + r.UserId),
            };
            Assert.Equal(keys.Distinct().Order(StringComparer.Ordinal), analytics.Groups.Select(g => g.Key).Order(StringComparer.Ordinal));
            var first = analytics.Groups[0];
            if (groupBy == "operation") Assert.Equal(RequestAnalyticsService.Stats(expected.Where(r => r.Operation == first.Key).ToList(), range).P95Ms, first.Stats.P95Ms);
            Assert.Equal(expected.Select(r => r.ApiKeyId is not null ? "k" + r.ApiKeyId : "u" + r.UserId).Distinct().Count(), analytics.DistinctCallers);
            Assert.Equal([("200", expected.Where(r => r.StatusCode == 200).Sum(r => r.Count)), ("500", expected.Where(r => r.StatusCode == 500).Sum(r => r.Count))],
                analytics.StatusCodes.Select(s => (s.Name, s.Count)).Order());
        }
        var byUser = await env.WithScopeAsync(sp => sp.GetRequiredService<RequestAnalyticsService>().GetAsync(new RequestQuery { Range = "1y", GroupBy = "user", MaxGroups = 1000 }, CancellationToken.None));
        Assert.Equal(20, byUser.Groups.Count);

        // MCP on a large tier: tools collapsed by tool, breakdowns from one aggregate over the whole range.
        var mcp = await env.WithScopeAsync(sp => sp.GetRequiredService<RequestAnalyticsService>().GetMcpAsync(new RequestQuery { Range = "1y", MaxGroups = 1000 }, CancellationToken.None));
        var total = expected.Sum(r => r.Count);
        Assert.Equal(total, mcp.Tools.Totals.Requests);
        Assert.Equal(6, mcp.Tools.Groups.Count);
        Assert.Equal(["http", "stdio"], mcp.ByTransport.Select(g => g.Key).Order(StringComparer.Ordinal));
        Assert.Equal(total, mcp.ByTransport.Sum(g => g.Stats.Requests));
        Assert.Equal(20, mcp.ByUser.Count);
        Assert.Equal(3, mcp.ByClientLabel.Count);
        Assert.Equal(2, mcp.ByProject.Count);
        Assert.All(mcp.ByClient, g => Assert.StartsWith("api-key:", g.Key, StringComparison.Ordinal));
        Assert.Equal(expected.Where(r => r.ApiKeyId is not null).Sum(r => r.Count), mcp.ByClient.Sum(g => g.Stats.Requests));
        Assert.Equal(reference.P95Ms, mcp.Tools.Totals.P95Ms);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Storage_estimates_measure_rows_per_day_and_multiply_by_the_retention(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var now = DateTimeOffset.UtcNow;
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            // Two metrics, one hourly row each per hour for the last 7 days: 48 rows per day.
            foreach (var metric in new[] { "a", "b" })
                for (var h = 0; h < 24 * 7; h++) db.MetricSamples.Add(Sample(Resolution.Hour, Resolution.Floor(now, Resolution.Hour).AddHours(-h), 1, 1, 1, metric: metric));
            await db.SaveChangesAsync();
            return 0;
        });
        var estimate = await env.WithScopeAsync(sp => sp.GetRequiredService<StorageEstimateService>().GetAsync(CancellationToken.None, now));
        var hourly = estimate.Items.Single(i => i.Key == "resource.hour");
        Assert.True(hourly.Measured);
        Assert.Equal(2 * 24 * 7, hourly.Rows);
        Assert.InRange(hourly.RowsPerDay, 46, 50);
        Assert.Equal((long)Math.Round(hourly.RowsPerDay * 365 * hourly.BytesPerRow), hourly.EstimatedBytes(365));
        Assert.Null(hourly.EstimatedBytes(0));
        // Nothing recorded yet: the minute tier is estimated from the metrics that are collected (2 here).
        var minute = estimate.Items.Single(i => i.Key == "resource.minute");
        Assert.False(minute.Measured);
        Assert.Equal(2 * 1440, minute.RowsPerDay);
        Assert.Contains(estimate.Items, i => i.Key == "audit" && i.SettingsUrl == "/admin/settings");
        Assert.Contains(estimate.Items, i => i.Key == "chat.conversations");
        Assert.Equal(database == TestDatabase.PostgreSql, hourly.BytesPerRow > StorageEstimateService.MetricRowBytes);
    }
}

/// <summary>Resolution policy, named and custom ranges, settings limits and the upgrade of stored settings.</summary>
public sealed class ResolutionPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 34, 56, TimeSpan.Zero);

    [Theory]
    [InlineData("1h", Resolution.Raw)]
    [InlineData("24h", Resolution.Minute)]
    [InlineData("7d", Resolution.Hour)]
    [InlineData("30d", Resolution.Hour)]
    [InlineData("90d", Resolution.Day)]
    [InlineData("1y", Resolution.Day)]
    [InlineData("365d", Resolution.Day)]
    public void Resource_ranges_choose_raw_minute_hour_or_day(string name, int expected)
    {
        var range = TimeRange.Parse(name, now: Now, policy: ResolutionPolicy.Resources);
        Assert.Equal(expected, range.ResolutionMinutes);
        if (expected == Resolution.Day) Assert.Equal(TimeSpan.Zero, range.From.TimeOfDay);
    }

    [Fact]
    public void Span_limits_of_the_resource_policy_are_inclusive()
    {
        var policy = ResolutionPolicy.Resources;
        Assert.Equal(Resolution.Raw, policy.Preferred(TimeSpan.FromHours(1)));
        Assert.Equal(Resolution.Minute, policy.Preferred(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1)));
        Assert.Equal(Resolution.Minute, policy.Preferred(TimeSpan.FromDays(2)));
        Assert.Equal(Resolution.Hour, policy.Preferred(TimeSpan.FromDays(60)));
        Assert.Equal(Resolution.Day, policy.Preferred(TimeSpan.FromDays(60.01)));
        // Requests never read raw samples (there are none) and use minutes up to 6 h.
        Assert.Equal(Resolution.Minute, ResolutionPolicy.Requests.Preferred(TimeSpan.FromMinutes(15)));
        Assert.Equal(Resolution.Hour, ResolutionPolicy.Requests.Preferred(TimeSpan.FromHours(7)));
    }

    [Fact]
    public void A_tier_whose_retention_ends_after_the_start_is_skipped()
    {
        var settings = new MonitoringSettings { RawMetricsRetentionDays = 1, RollupRetentionDays = 20, DayRollupRetentionDays = 1825 };
        var range = TimeRange.Parse(null, Now.AddDays(-2), Now, Now, ResolutionPolicy.Resources, settings.ResourceRetentionDays);
        Assert.Equal(Resolution.Hour, range.ResolutionMinutes);
        var month = TimeRange.Parse(null, Now.AddDays(-30), Now, Now, ResolutionPolicy.Resources, settings.ResourceRetentionDays);
        Assert.Equal(Resolution.Day, month.ResolutionMinutes);
        // The daily tier is the last resort, even before its retention.
        var old = TimeRange.Parse(null, Now.AddDays(-3000), Now, Now, ResolutionPolicy.Resources, settings.ResourceRetentionDays);
        Assert.Equal(Resolution.Day, old.ResolutionMinutes);
        Assert.Equal([Resolution.Hour, Resolution.Day], ResolutionPolicy.Resources.Candidates(Now.AddDays(-2), Now, Now, settings.ResourceRetentionDays));
    }

    [Fact]
    public void Custom_ranges_up_to_ten_years_are_accepted()
    {
        var range = TimeRange.Parse(null, Now.AddDays(-3650), Now, Now);
        Assert.Equal("custom", range.Name);
        Assert.Equal(Resolution.Day, range.ResolutionMinutes);
        Assert.Throws<ArgumentException>(() => TimeRange.Parse(null, Now.AddDays(-TimeRange.MaxDays - 1), Now, Now));
        Assert.Throws<ArgumentException>(() => TimeRange.Parse(null, Now, Now.AddHours(-1), Now));
        Assert.Throws<ArgumentException>(() => TimeRange.Parse("2y"));
        // A local offset is a display matter: the window is the same instant in UTC.
        var local = TimeRange.Parse(null, Now.AddDays(-7).ToOffset(TimeSpan.FromHours(-5)), Now.ToOffset(TimeSpan.FromHours(9)), Now);
        Assert.Equal(Now, local.To);
        Assert.Equal(TimeSpan.Zero, local.From.Offset);
    }

    [Fact]
    public void Settings_validate_the_tier_order_and_the_raised_limits()
    {
        new MonitoringSettings { RawMetricsRetentionDays = 365, RollupRetentionDays = 3650, DayRollupRetentionDays = 3650 }.Validate();
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { RawMetricsRetentionDays = 366, RollupRetentionDays = 400 }.Validate());
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { RollupRetentionDays = 400, DayRollupRetentionDays = 300 }.Validate());
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { RequestMinuteRetentionDays = 10, RequestHourRetentionDays = 5 }.Validate());
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { RequestDayRetentionDays = 3651 }.Validate());
    }

    [Fact]
    public void Settings_saved_before_the_request_tiers_keep_their_periods_for_requests()
    {
        var upgraded = MonitoringSettingsStore.Parse("""{"rawMetricsRetentionDays":14,"rollupRetentionDays":120}""");
        Assert.Equal((14, 120), (upgraded.RequestMinuteRetentionDays, upgraded.RequestHourRetentionDays));
        Assert.True(upgraded.DayRollupRetentionDays >= 120 && upgraded.RequestDayRetentionDays >= 120);
        upgraded.Validate();
        var current = MonitoringSettingsStore.Parse("""{"rawMetricsRetentionDays":14,"requestMinuteRetentionDays":3,"requestHourRetentionDays":30}""");
        Assert.Equal((3, 30), (current.RequestMinuteRetentionDays, current.RequestHourRetentionDays));
        var fresh = MonitoringSettingsStore.Parse(null);
        Assert.Equal((7, 365, 1825, 7, 90, 1825), (fresh.RawMetricsRetentionDays, fresh.RollupRetentionDays, fresh.DayRollupRetentionDays,
            fresh.RequestMinuteRetentionDays, fresh.RequestHourRetentionDays, fresh.RequestDayRetentionDays));
    }

    [Fact]
    public void The_95th_percentile_is_the_nearest_rank()
    {
        Assert.Equal(0, MetricRollupService.Percentile95([]));
        Assert.Equal(7, MetricRollupService.Percentile95([7]));
        Assert.Equal(19, MetricRollupService.Percentile95(Enumerable.Range(1, 20).Select(i => (double)i).Reverse().ToList()));
        Assert.Equal(95, MetricRollupService.Percentile95(Enumerable.Range(1, 100).Select(i => (double)i).ToList()));
    }
}

/// <summary>
/// A year of resource history read from the daily rollups, with its wall-clock bound: in the performance collection (not in parallel with the
/// other test classes), because the bound measures the query, not the load of the rest of the suite on the same process.
/// </summary>
[Collection(ContextIndex.IntegrationTests.Modules.PerformanceCollection.Name)]
public sealed class MonitoringRangePerformanceTests
{
    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_year_of_resource_history_is_read_from_daily_rollups_with_a_bounded_number_of_rows(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var instance = env.Services.GetRequiredService<MonitoringInstance>().Name;
        var now = DateTimeOffset.UtcNow;
        var metrics = new[] { ResourceMetrics.HostCpuPercent, ResourceMetrics.HostMemoryUsedBytes, ResourceMetrics.DiskActivePercent };
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            var today = Resolution.Floor(now, Resolution.Day);
            foreach (var metric in metrics)
            {
                for (var d = 0; d < 400; d++) db.MetricSamples.Add(MonitoringRangeTests.Sample(Resolution.Day, today.AddDays(-d), 40, 5, 90, 1440, metric, instance));
                // Hourly rows of 60 days and minute rows of 2 days (what a 1-year query must not read).
                for (var h = 0; h < 24 * 60; h++) db.MetricSamples.Add(MonitoringRangeTests.Sample(Resolution.Hour, Resolution.Floor(now, Resolution.Hour).AddHours(-h), 40, 5, 90, 60, metric, instance));
                for (var m = 0; m < 60 * 48; m++) db.MetricSamples.Add(MonitoringRangeTests.Sample(Resolution.Minute, Resolution.Floor(now, Resolution.Minute).AddMinutes(-m), 40, 5, 90, 60, metric, instance));
            }
            await db.SaveChangesAsync();
            return 0;
        });

        await env.WithScopeAsync(async sp =>
        {
            var history = sp.GetRequiredService<ResourceHistoryService>();
            var watch = Stopwatch.StartNew();
            var year = await history.GetAsync(metrics, "1y", null, null, null, CancellationToken.None);
            watch.Stop();
            Assert.Equal(Resolution.Day, year.ResolutionMinutes);
            Assert.Equal("day", year.Resolution);
            Assert.InRange(year.RowsRead, 3 * 365, 3 * 367);
            Assert.All(year.Series, s => Assert.InRange(s.Points.Count, 365, 367));
            // Generous bound for loaded CI machines; the measured time is reported in docs/OBSERVABILITY.md.
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"1-year history took {watch.ElapsedMilliseconds} ms");

            var custom = await history.GetAsync(metrics, null, now.AddDays(-30), now, null, CancellationToken.None);
            Assert.Equal(Resolution.Hour, custom.ResolutionMinutes);
            Assert.InRange(custom.RowsRead, 3 * 719, 3 * 721);
            var twoDays = await history.GetAsync(metrics, null, now.AddDays(-2), now, null, CancellationToken.None);
            Assert.Equal(Resolution.Minute, twoDays.ResolutionMinutes);
            return 0;
        });

        // Retention decides as well: with minute buckets kept for one day, a 2-day range is read from hourly rollups.
        var store = env.Services.GetRequiredService<IMonitoringSettingsStore>();
        var settings = (await store.GetAsync()).Clone();
        settings.RawMetricsRetentionDays = 1;
        await store.SaveAsync(settings, "test", null);
        var fallback = await env.WithScopeAsync(sp => sp.GetRequiredService<ResourceHistoryService>().GetAsync(metrics, null, now.AddDays(-2), now, null, CancellationToken.None));
        Assert.Equal(Resolution.Hour, fallback.ResolutionMinutes);
    }

    /// <summary>Every GPU and NPU has its own stored series (the System monitor's per-device charts); unknown metric names are refused.</summary>
    [Fact]
    public async Task Per_device_gpu_series_are_stored_and_returned_by_their_key()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var metrics = env.Services.GetRequiredService<MetricAggregator>();
        var flush = env.Services.GetRequiredService<TelemetryFlushService>();
        var key = GpuDeviceHistory.Keys([new GpuMetrics { Id = "pci:0000:01:00.0", Name = "GPU", Source = "test" }])["pci:0000:01:00.0"];
        var now = DateTimeOffset.UtcNow;
        metrics.Add(GpuDeviceHistory.Utilization(key), 40, now.AddMinutes(-3));
        metrics.Add(GpuDeviceHistory.Utilization(key), 60, now.AddMinutes(-3));
        metrics.Add(GpuDeviceHistory.Memory(key), 25, now.AddMinutes(-3));
        await flush.FlushAsync(CancellationToken.None);

        var history = await env.WithScopeAsync(sp => sp.GetRequiredService<ResourceHistoryService>()
            .GetAsync([GpuDeviceHistory.Utilization(key), GpuDeviceHistory.Memory(key)], null, now.AddHours(-2), now, null, CancellationToken.None));
        Assert.Equal(Resolution.Minute, history.ResolutionMinutes);
        Assert.Equal(50, Assert.Single(history.Series[0].Points).Average);
        Assert.Equal(25, Assert.Single(history.Series[1].Points).Average);
        var unknown = await Assert.ThrowsAsync<ArgumentException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ResourceHistoryService>()
            .GetAsync(["gpu.device.not-a-key.utilization_percent"], "1h", null, null, null, CancellationToken.None)));
        Assert.Contains("per GPU/NPU gpu.device.<key>.utilization_percent", unknown.Message, StringComparison.Ordinal);
    }
}
