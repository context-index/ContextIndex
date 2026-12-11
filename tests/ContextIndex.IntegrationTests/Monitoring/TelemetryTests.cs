// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Telemetry;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>Settings store double: fixed settings, no database.</summary>
internal sealed class FixedSettings(MonitoringSettings? settings = null) : IMonitoringSettingsStore
{
    public MonitoringSettings Value { get; set; } = settings ?? new MonitoringSettings();
    public MonitoringSettings Current => Value.Clone();
    public MonitoringSettings Snapshot => Value;
    public Task<MonitoringSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Value.Clone());
    public Task SaveAsync(MonitoringSettings settings, string? actor, string? actorId, CancellationToken cancellationToken = default)
    {
        Value = settings;
        return Task.CompletedTask;
    }
}

public sealed class LatencyHistogramTests
{
    [Fact]
    public void Percentiles_of_uniform_latencies_are_within_the_bucket_width()
    {
        var histogram = new LatencyHistogram();
        for (var i = 1; i <= 1000; i++) histogram.Add(i); // 1..1000 ms
        Assert.Equal(1000, histogram.Total);
        Assert.InRange(histogram.Percentile(50), 300, 750);   // true value 500, bucket 300-500 / 500-750
        Assert.InRange(histogram.Percentile(95), 750, 1000);  // true value 950
        Assert.InRange(histogram.Percentile(99), 750, 1000);  // capped at the observed maximum
        Assert.Equal(1000, histogram.MaxMs);
        Assert.True(histogram.Percentile(50) <= histogram.Percentile(95));
    }

    [Fact]
    public void Serialized_histograms_merge_losslessly()
    {
        var a = new LatencyHistogram();
        var b = new LatencyHistogram();
        foreach (var value in new double[] { 0.5, 3, 3, 12, 250 }) a.Add(value);
        foreach (var value in new double[] { 4000, 70_000 }) b.Add(value);
        var merged = new LatencyHistogram();
        merged.Merge(a.Serialize(), a.MaxMs);
        merged.Merge(b.Serialize(), b.MaxMs);
        Assert.Equal(7, merged.Total);
        Assert.Equal(70_000, merged.MaxMs);
        Assert.Equal(a.Counts.Zip(b.Counts, (x, y) => x + y), merged.Counts);
        Assert.Equal(70_000, merged.Percentile(100));
    }

    [Fact]
    public void Empty_and_invalid_inputs_are_safe()
    {
        var histogram = new LatencyHistogram();
        Assert.Equal(0, histogram.Percentile(95));
        Assert.Equal("", histogram.Serialize());
        histogram.Merge("x,,-3,2", 5);
        Assert.Equal(2, histogram.Total);
        histogram.Add(double.NaN);
        histogram.Add(-1);
        Assert.Equal(4, histogram.Total);
    }
}

public sealed class RequestTelemetryTests
{
    private static RequestObservation Observation(string operation, int status = 200, double ms = 10, string? user = "u1") => new()
    {
        Channel = RequestChannels.Api, Operation = operation, StatusCode = status, DurationMs = ms, UserId = user, ResponseBytes = 100, RequestBytes = 10,
    };

    [Fact]
    public void Observations_aggregate_per_minute_and_dimension()
    {
        var telemetry = new RequestTelemetry(new MonitoringOptions(), new FixedSettings());
        telemetry.Record(Observation("GET /api/v1/search"));
        telemetry.Record(Observation("GET /api/v1/search", ms: 30));
        telemetry.Record(Observation("GET /api/v1/search", status: 500));
        telemetry.Record(Observation("GET /api/v1/search", status: 429));
        telemetry.Record(Observation("GET /api/v1/search", status: 401, user: null));
        var drained = telemetry.Drain();
        var ok = Assert.Single(drained, d => d.Key.StatusCode == 200);
        Assert.Equal(2, ok.Value.Count);
        Assert.Equal(40, ok.Value.DurationSumMs);
        Assert.Equal(200, ok.Value.ResponseBytes);
        Assert.Equal(1, drained.Single(d => d.Key.StatusCode == 500).Value.Failures);
        Assert.Equal(1, drained.Single(d => d.Key.StatusCode == 429).Value.RateLimited);
        Assert.Equal(1, drained.Single(d => d.Key.StatusCode == 401).Value.AuthFailures);
        Assert.Empty(telemetry.Drain());
    }

    [Fact]
    public void Cardinality_is_bounded_per_minute()
    {
        var telemetry = new RequestTelemetry(new MonitoringOptions { MaxSeriesPerMinute = 100 }, new FixedSettings());
        for (var i = 0; i < 1000; i++) telemetry.Record(Observation("GET /api/v1/search", user: "user-" + i));
        var drained = telemetry.Drain();
        Assert.True(drained.Count <= 101, drained.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(1000, drained.Sum(d => d.Value.Count));
        Assert.Contains(drained, d => d.Key.Operation == "(other)" && d.Key.UserId is null);
        Assert.True(telemetry.Collapsed >= 899);
    }

    [Fact]
    public void Nothing_is_recorded_when_collection_is_disabled()
    {
        var settings = new FixedSettings(new MonitoringSettings { CollectionEnabled = false });
        var telemetry = new RequestTelemetry(new MonitoringOptions(), settings);
        telemetry.Record(Observation("GET /api/v1/search"));
        Assert.Empty(telemetry.Drain());
        Assert.False(new RequestTelemetry(new MonitoringOptions { Enabled = false }, new FixedSettings()).Enabled);
    }

    [Fact]
    public async Task Concurrent_recording_loses_no_observation()
    {
        var telemetry = new RequestTelemetry(new MonitoringOptions(), new FixedSettings());
        var drainedTotal = 0L;
        using var stop = new CancellationTokenSource();
        var drainer = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                Interlocked.Add(ref drainedTotal, telemetry.Drain().Sum(d => d.Value.Count));
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }, TestContext.Current.CancellationToken);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < 5000; i++) telemetry.Record(Observation("GET /api/v1/op" + (i % 7), ms: i % 100));
        }, TestContext.Current.CancellationToken)));
        await stop.CancelAsync();
        await drainer;
        drainedTotal += telemetry.Drain().Sum(d => d.Value.Count);
        Assert.Equal(40_000, drainedTotal);
    }
}

public sealed class MetricAggregatorTests
{
    [Fact]
    public void Samples_are_aggregated_with_min_max_and_average()
    {
        var aggregator = new MetricAggregator();
        var at = new DateTimeOffset(2026, 11, 19, 10, 15, 20, TimeSpan.Zero);
        aggregator.Add("host.cpu.percent", 10, at);
        aggregator.Add("host.cpu.percent", 30, at.AddSeconds(10));
        aggregator.Add("host.cpu.percent", null, at);
        aggregator.Add("host.cpu.percent", double.NaN, at);
        aggregator.Add("host.cpu.percent", 50, at.AddMinutes(1));
        var drained = aggregator.Drain().OrderBy(d => d.Minute).ToList();
        Assert.Equal(2, drained.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 19, 10, 15, 0, TimeSpan.Zero), drained[0].Minute);
        Assert.Equal(2, drained[0].Value.Count);
        Assert.Equal(10, drained[0].Value.Min);
        Assert.Equal(30, drained[0].Value.Max);
        Assert.Equal(40, drained[0].Value.Sum);
    }
}

public sealed class TimeRangeAndCsvTests
{
    [Theory]
    [InlineData("1h", Resolution.Minute)]
    [InlineData("6h", Resolution.Minute)]
    [InlineData("24h", Resolution.Hour)]
    [InlineData("30d", Resolution.Hour)]
    public void Named_ranges_choose_the_resolution(string name, int resolution)
    {
        var range = TimeRange.Parse(name, now: new DateTimeOffset(2026, 11, 19, 12, 34, 56, TimeSpan.Zero));
        Assert.Equal(resolution, range.ResolutionMinutes);
        Assert.Equal(0, range.From.Second);
        Assert.True(range.From < range.To);
    }

    [Fact]
    public void Invalid_ranges_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => TimeRange.Parse("2y"));
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<ArgumentException>(() => TimeRange.Parse(null, now, now.AddHours(-1)));
        Assert.Throws<ArgumentException>(() => TimeRange.Parse(null, now.AddDays(-4000), now));
    }

    [Fact]
    public void Csv_cells_are_quoted_and_protected_against_formula_injection()
    {
        var csv = Csv.Write(["a", "b"], [["=cmd|' /C calc'!A0", "x,\"y\""], ["+1", 1.5]]);
        Assert.Contains("'=cmd|' /C calc'!A0", csv, StringComparison.Ordinal);
        Assert.Contains("\"x,\"\"y\"\"\"", csv, StringComparison.Ordinal);
        Assert.Contains("'+1,1.5", csv, StringComparison.Ordinal);
        Assert.StartsWith("a,b\r\n", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void Bucket_floor_is_utc_and_aligned()
    {
        var local = new DateTimeOffset(2026, 11, 19, 12, 34, 56, TimeSpan.FromHours(2));
        Assert.Equal(new DateTimeOffset(2026, 11, 19, 10, 34, 0, TimeSpan.Zero), Resolution.Floor(local, Resolution.Minute));
        Assert.Equal(new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero), Resolution.Floor(local, Resolution.Hour));
    }
}

public sealed class MonitoringSettingsTests
{
    [Fact]
    public void Defaults_are_valid_and_out_of_range_values_are_rejected()
    {
        new MonitoringSettings().Validate();
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { ResourceSampleIntervalSeconds = 0 }.Validate());
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { TemperatureWarningCelsius = -1 }.Validate());
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { GpuMemoryWarningPercent = 101 }.Validate());
        new MonitoringSettings { ResourceSampleIntervalSeconds = 1, DiskActiveWarningPercent = 95, NetworkErrorsWarningPerMinute = 60 }.Validate();
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { RawMetricsRetentionDays = 30, RollupRetentionDays = 10 }.Validate());
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { CpuWarningPercent = 0 }.Validate());
        Assert.Throws<ArgumentException>(() => new MonitoringSettings { QueryTextRetentionDays = 0 }.Validate());
    }

    [Fact]
    public void Changes_are_described_for_the_audit_log()
    {
        Assert.Null(MonitoringSettings.DescribeChanges(new MonitoringSettings(), new MonitoringSettings()));
        var changes = MonitoringSettings.DescribeChanges(new MonitoringSettings(), new MonitoringSettings { CpuWarningPercent = 80, StoreMcpClientLabels = false });
        Assert.Contains("CpuWarningPercent: 90 → 80", changes, StringComparison.Ordinal);
        Assert.Contains("StoreMcpClientLabels: True → False", changes, StringComparison.Ordinal);
    }
}
