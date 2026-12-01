// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Monitoring.Analytics;

/// <summary>What one rollup pass did (tests and logs).</summary>
public sealed record RollupResult(int HourPercentiles, int DayPercentiles, int BackfilledDays, bool BackfillComplete, SearchRollupResult? Search = null);

/// <summary>
/// Maintains the resource and request rollups incrementally (web host, every five minutes):
/// <list type="bullet">
/// <item>the 95th percentile of every closed hourly resource bucket, from its minute averages;</item>
/// <item>the 95th percentile of every closed daily resource bucket, from its minute averages (from its hourly averages once
/// the minute buckets are gone);</item>
/// <item>once after an upgrade: daily rows of the days recorded before the daily tier existed, rebuilt from the hourly rows
/// (newest first, a few days per pass; progress is kept in the settings table, so a restart continues where it stopped);</item>
/// <item>the daily search-quality rollups (<see cref="SearchQualityRollups"/>): each closed day, the backfill of the existing
/// history and the removal of days the usage retention emptied.</item>
/// </list>
/// Count, sum, minimum, maximum and latency histograms are merged exactly by <see cref="TelemetryFlushService"/> into all three
/// tiers; percentiles cannot be merged, so they are computed here when a bucket is closed. Every pass reads a bounded number
/// of buckets, so its cost does not grow with the size of the history.
/// </summary>
public sealed class MetricRollupService(
    IServiceScopeFactory scopeFactory,
    IMonitoringSettingsStore settingsStore,
    TelemetryFlushService flush,
    ILogger<MetricRollupService> logger) : BackgroundService
{
    public const string StateKey = "monitoring.rollups";
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    /// <summary>Hourly and daily buckets (per instance) whose percentile is computed in one pass.</summary>
    private const int HoursPerPass = 96;
    private const int DaysPerPass = 14;
    private const int BackfillDaysPerPass = 14;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class State
    {
        /// <summary>Days before this UTC day start are rebuilt from hourly rows (set by the first pass: tomorrow).</summary>
        public DateTimeOffset? BackfillBefore { get; set; }
        /// <summary>Oldest day rebuilt so far (null: none yet).</summary>
        public DateTimeOffset? BackfilledDownTo { get; set; }
        public bool BackfillComplete { get; set; }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken); }
        catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                var result = await RunOnceAsync(stoppingToken);
                if (result.HourPercentiles + result.DayPercentiles + result.BackfilledDays + (result.Search?.DaysBuilt ?? 0) > 0)
                    logger.LogDebug("Monitoring rollups: {Hours} hourly and {Days} daily percentiles, {Backfilled} days rebuilt, {SearchDays} search-quality days",
                        result.HourPercentiles, result.DayPercentiles, result.BackfilledDays, result.Search?.DaysBuilt ?? 0);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Maintaining the monitoring rollups failed; retried with the next pass");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try { return await timer.WaitForNextTickAsync(cancellationToken); }
        catch (OperationCanceledException) { return false; }
    }

    /// <summary>One pass (also used by tests with a fixed <paramref name="now"/>).</summary>
    public async Task<RollupResult> RunOnceAsync(CancellationToken cancellationToken, DateTimeOffset? now = null)
    {
        var at = (now ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var settings = await settingsStore.GetAsync(cancellationToken);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
        var (backfilled, complete) = await BackfillDaysAsync(db, at, cancellationToken);
        var hours = await HourPercentilesAsync(db, at, settings, cancellationToken);
        var days = await DayPercentilesAsync(db, at, settings, cancellationToken);
        // Its own context: a backfill pass writes hundreds of days.
        using var searchScope = scopeFactory.CreateScope();
        var search = await SearchQualityRollups.RunAsync(searchScope.ServiceProvider.GetRequiredService<IMonitoringDb>(), at, cancellationToken);
        return new RollupResult(hours, days, backfilled, complete, search);
    }

    /// <summary>Nearest-rank 95th percentile (the element at index ceil(0.95 n) - 1 of the ascending values).</summary>
    public static double Percentile95(IReadOnlyCollection<double> values)
    {
        if (values.Count == 0) return 0;
        var sorted = values.Order().ToList();
        var rank = Math.Clamp((int)Math.Ceiling(sorted.Count * 0.95) - 1, 0, sorted.Count - 1);
        return sorted[rank];
    }

    private static async Task<int> HourPercentilesAsync(IMonitoringDb db, DateTimeOffset now, MonitoringSettings settings, CancellationToken cancellationToken)
    {
        var open = Resolution.Floor(now, Resolution.Hour);
        var cutoff = Resolution.Floor(now.AddDays(-settings.RawMetricsRetentionDays), Resolution.Hour);
        var buckets = await db.MetricSamples.AsNoTracking()
            .Where(m => m.ResolutionMinutes == Resolution.Hour && m.P95 == null && m.BucketStart >= cutoff && m.BucketStart < open)
            .Select(m => new { m.Instance, m.BucketStart }).Distinct()
            .OrderBy(b => b.BucketStart).Take(HoursPerPass).ToListAsync(cancellationToken);
        var updated = 0;
        foreach (var bucket in buckets)
        {
            var end = bucket.BucketStart.AddHours(1);
            var minutes = await db.MetricSamples.AsNoTracking()
                .Where(m => m.ResolutionMinutes == Resolution.Minute && m.Instance == bucket.Instance && m.BucketStart >= bucket.BucketStart && m.BucketStart < end)
                .Select(m => new { m.Metric, m.Sum, m.Count }).ToListAsync(cancellationToken);
            updated += await SetPercentilesAsync(db, Resolution.Hour, bucket.Instance, bucket.BucketStart,
                minutes.Where(m => m.Count > 0).GroupBy(m => m.Metric, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(m => m.Sum / m.Count).ToList(), StringComparer.Ordinal),
                cancellationToken);
        }
        return updated;
    }

    private static async Task<int> DayPercentilesAsync(IMonitoringDb db, DateTimeOffset now, MonitoringSettings settings, CancellationToken cancellationToken)
    {
        var open = Resolution.Floor(now, Resolution.Day);
        var cutoff = Resolution.Floor(now.AddDays(-settings.RollupRetentionDays), Resolution.Day);
        var buckets = await db.MetricSamples.AsNoTracking()
            .Where(m => m.ResolutionMinutes == Resolution.Day && m.P95 == null && m.BucketStart >= cutoff && m.BucketStart < open)
            .Select(m => new { m.Instance, m.BucketStart }).Distinct()
            .OrderBy(b => b.BucketStart).Take(DaysPerPass).ToListAsync(cancellationToken);
        var updated = 0;
        foreach (var bucket in buckets)
        {
            var end = bucket.BucketStart.AddDays(1);
            // Minute averages while the day's minute buckets still exist (the usual case: the pass runs minutes after midnight).
            var source = await db.MetricSamples.AsNoTracking()
                .Where(m => m.ResolutionMinutes == Resolution.Minute && m.Instance == bucket.Instance && m.BucketStart >= bucket.BucketStart && m.BucketStart < end)
                .Select(m => new { m.Metric, m.Sum, m.Count }).ToListAsync(cancellationToken);
            if (source.Count == 0)
            {
                source = await db.MetricSamples.AsNoTracking()
                    .Where(m => m.ResolutionMinutes == Resolution.Hour && m.Instance == bucket.Instance && m.BucketStart >= bucket.BucketStart && m.BucketStart < end)
                    .Select(m => new { m.Metric, m.Sum, m.Count }).ToListAsync(cancellationToken);
            }
            updated += await SetPercentilesAsync(db, Resolution.Day, bucket.Instance, bucket.BucketStart,
                source.Where(m => m.Count > 0).GroupBy(m => m.Metric, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(m => m.Sum / m.Count).ToList(), StringComparer.Ordinal),
                cancellationToken);
        }
        return updated;
    }

    /// <summary>Sets the percentile of every row of one bucket; a metric without finer data gets its own average (one value).</summary>
    private static async Task<int> SetPercentilesAsync(IMonitoringDb db, int resolution, string instance, DateTimeOffset bucket,
        Dictionary<string, List<double>> averages, CancellationToken cancellationToken)
    {
        var rows = await db.MetricSamples.Where(m => m.ResolutionMinutes == resolution && m.Instance == instance && m.BucketStart == bucket && m.P95 == null)
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
            row.P95 = Math.Round(averages.TryGetValue(row.Metric, out var values) && values.Count > 0
                ? Percentile95(values)
                : row.Count == 0 ? 0 : row.Sum / row.Count, 4);
        await db.SaveChangesAsync(cancellationToken);
        return rows.Count;
    }

    // ------------------------------------------------------------------ backfill of the daily tier

    private async Task<(int Days, bool Complete)> BackfillDaysAsync(IMonitoringDb db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == StateKey, cancellationToken);
        var state = Parse(row?.Value);
        if (state.BackfillComplete) return (0, true);
        state.BackfillBefore ??= Resolution.Floor(now, Resolution.Day).AddDays(1);
        var oldestMetric = await db.MetricSamples.Where(m => m.ResolutionMinutes == Resolution.Hour).MinAsync(m => (DateTimeOffset?)m.BucketStart, cancellationToken);
        var oldestRequest = await db.RequestMetrics.Where(m => m.ResolutionMinutes == Resolution.Hour).MinAsync(m => (DateTimeOffset?)m.BucketStart, cancellationToken);
        var oldest = new[] { oldestMetric, oldestRequest }.Where(d => d is not null).Select(d => d!.Value).DefaultIfEmpty(state.BackfillBefore.Value).Min();
        var oldestDay = Resolution.Floor(oldest, Resolution.Day);
        var days = 0;
        var day = (state.BackfilledDownTo ?? state.BackfillBefore.Value).AddDays(-1);
        while (days < BackfillDaysPerPass && day >= oldestDay)
        {
            var current = day;
            // The current day is also written by every flush: rebuild it while no flush runs.
            if (current.AddDays(1) > now) await flush.RunExclusiveAsync(() => RebuildDayAsync(db, current, cancellationToken), cancellationToken);
            else await RebuildDayAsync(db, current, cancellationToken);
            state.BackfilledDownTo = current;
            days++;
            day = day.AddDays(-1);
        }
        state.BackfillComplete = day < oldestDay;
        var json = JsonSerializer.Serialize(state, Json);
        if (row is null) db.Settings.Add(new SettingEntry { Key = StateKey, Value = json, UpdatedBy = "system" });
        else { row.Value = json; row.UpdatedAt = DateTimeOffset.UtcNow; }
        await db.SaveChangesAsync(cancellationToken);
        return (days, state.BackfillComplete);
    }

    private static State Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new State();
        try { return JsonSerializer.Deserialize<State>(json, Json) ?? new State(); }
        catch (JsonException) { return new State(); }
    }

    /// <summary>
    /// Replaces the daily rows of <paramref name="day"/> by the merge of its hourly rows (resource and request metrics). A day
    /// without hourly rows is left alone (its hourly rows were removed by retention; its daily rows are all that is left).
    /// </summary>
    internal static async Task RebuildDayAsync(IMonitoringDb db, DateTimeOffset day, CancellationToken cancellationToken)
    {
        var end = day.AddDays(1);
        var hours = await db.MetricSamples.AsNoTracking()
            .Where(m => m.ResolutionMinutes == Resolution.Hour && m.BucketStart >= day && m.BucketStart < end).ToListAsync(cancellationToken);
        if (hours.Count > 0)
        {
            await db.MetricSamples.Where(m => m.ResolutionMinutes == Resolution.Day && m.BucketStart == day).ExecuteDeleteAsync(cancellationToken);
            foreach (var group in hours.GroupBy(h => (h.Instance, h.Metric)))
            {
                var counted = group.Where(h => h.Count > 0).ToList();
                db.MetricSamples.Add(new MetricSample
                {
                    ResolutionMinutes = Resolution.Day, BucketStart = day, Instance = group.Key.Instance, Metric = group.Key.Metric,
                    Count = group.Sum(h => h.Count), Sum = group.Sum(h => h.Sum),
                    Min = counted.Count == 0 ? 0 : counted.Min(h => h.Min), Max = counted.Count == 0 ? 0 : counted.Max(h => h.Max),
                });
            }
            await db.SaveChangesAsync(cancellationToken);
        }

        var requestHours = await db.RequestMetrics.AsNoTracking()
            .Where(r => r.ResolutionMinutes == Resolution.Hour && r.BucketStart >= day && r.BucketStart < end).ToListAsync(cancellationToken);
        if (requestHours.Count == 0) return;
        await db.RequestMetrics.Where(r => r.ResolutionMinutes == Resolution.Day && r.BucketStart == day).ExecuteDeleteAsync(cancellationToken);
        foreach (var group in requestHours.GroupBy(r => (r.Instance, r.Channel, r.Transport, r.Operation, r.StatusCode, r.ProjectId, r.UserId, r.ApiKeyId, r.ClientId,
                     r.ClientLabel, r.AuthMethod)))
        {
            var histogram = new LatencyHistogram();
            foreach (var r in group) histogram.Merge(r.Histogram, r.DurationMaxMs);
            var k = group.Key;
            db.RequestMetrics.Add(new RequestMetric
            {
                ResolutionMinutes = Resolution.Day, BucketStart = day, Instance = k.Instance, Channel = k.Channel, Transport = k.Transport, Operation = k.Operation,
                StatusCode = k.StatusCode, ProjectId = k.ProjectId, UserId = k.UserId, ApiKeyId = k.ApiKeyId, ClientId = k.ClientId, ClientLabel = k.ClientLabel,
                AuthMethod = k.AuthMethod,
                Count = group.Sum(r => r.Count), Failures = group.Sum(r => r.Failures), Cancellations = group.Sum(r => r.Cancellations), Timeouts = group.Sum(r => r.Timeouts),
                RateLimited = group.Sum(r => r.RateLimited), AuthFailures = group.Sum(r => r.AuthFailures), DurationSumMs = group.Sum(r => r.DurationSumMs),
                DurationMaxMs = histogram.MaxMs, Histogram = histogram.Serialize(), RequestBytes = group.Sum(r => r.RequestBytes),
                ResponseBytes = group.Sum(r => r.ResponseBytes), EstimatedTokens = group.Sum(r => r.EstimatedTokens),
            });
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
