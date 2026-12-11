// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Monitoring.Telemetry;

/// <summary>
/// The <c>ContextIndex</c> meter (System.Diagnostics.Metrics). Instruments cost nothing without a listener; when an
/// OpenTelemetry OTLP exporter is configured the host subscribes to this meter.
/// </summary>
public static class ContextIndexMetrics
{
    public const string MeterName = ContextIndex.Core.Diagnostics.ContextIndexTelemetry.MeterName;
    public static Meter Meter => ContextIndex.Core.Diagnostics.ContextIndexTelemetry.Meter;
}

/// <summary>Name of this process in stored metrics.</summary>
public sealed class MonitoringInstance(string name)
{
    public string Name { get; } = name.Length <= 128 ? name : name[..128];
}

/// <summary>
/// Persists aggregated request and resource buckets every 30 seconds (and on shutdown): minute rows plus hourly and daily
/// rollups, merged into existing rows of the same bucket (count, sum, min, max and latency histograms merge exactly).
/// Batching keeps metrics off the request path. Percentiles of resource rollups are added by <see cref="Analytics.MetricRollupService"/>.
/// </summary>
public sealed class TelemetryFlushService(
    RequestTelemetry requests,
    MetricAggregator metrics,
    MonitoringInstance instance,
    IMonitoringSettingsStore settings,
    IServiceScopeFactory scopeFactory,
    ILogger<TelemetryFlushService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim flushGate = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await settings.GetAsync(stoppingToken); // refreshes the cached settings used on the request path
                    await FlushAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Persisting monitoring metrics failed; they are retried with the next flush");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        try { await FlushAsync(CancellationToken.None); }
        catch (Exception ex) { logger.LogDebug(ex, "Final monitoring flush failed"); }
    }

    /// <summary>Writes all pending buckets now (also used by tests and before exports).</summary>
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        await flushGate.WaitAsync(cancellationToken);
        try
        {
            var drainedRequests = requests.Drain();
            var drainedMetrics = metrics.Drain();
            if (drainedRequests.Count == 0 && drainedMetrics.Count == 0) return;
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
                foreach (var tier in Resolution.StoredTiers)
                {
                    await UpsertRequestsAsync(db, drainedRequests, tier, cancellationToken);
                    await UpsertMetricsAsync(db, drainedMetrics, tier, cancellationToken);
                }
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                requests.Restore(drainedRequests);
                throw;
            }
        }
        finally
        {
            flushGate.Release();
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> while no flush writes (the rollup job rebuilds daily rows from the hourly rows without
    /// racing a concurrent merge into them).
    /// </summary>
    public async Task RunExclusiveAsync(Func<Task> work, CancellationToken cancellationToken)
    {
        await flushGate.WaitAsync(cancellationToken);
        try { await work(); }
        finally { flushGate.Release(); }
    }

    private async Task UpsertRequestsAsync(IMonitoringDb db, List<(DateTimeOffset Minute, RequestKey Key, RequestAccumulator Value)> items, int resolution,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0) return;
        var grouped = new Dictionary<(DateTimeOffset Bucket, RequestKey Key), RequestAccumulator>();
        foreach (var (minute, key, value) in items)
        {
            var bucket = Resolution.Floor(minute, resolution);
            if (!grouped.TryGetValue((bucket, key), out var target)) grouped[(bucket, key)] = target = new RequestAccumulator();
            target.Merge(value);
        }
        var buckets = grouped.Keys.Select(k => k.Bucket).Distinct().ToList();
        var existing = await db.RequestMetrics
            .Where(r => r.ResolutionMinutes == resolution && r.Instance == instance.Name && buckets.Contains(r.BucketStart))
            .ToListAsync(cancellationToken);
        var rows = existing.GroupBy(r => (r.BucketStart, KeyOf(r))).ToDictionary(g => g.Key, g => g.First());
        foreach (var ((bucket, key), value) in grouped)
        {
            if (!rows.TryGetValue((bucket, key), out var row))
            {
                row = new RequestMetric
                {
                    ResolutionMinutes = resolution, BucketStart = bucket, Instance = instance.Name, Channel = key.Channel, Transport = key.Transport,
                    Operation = key.Operation, StatusCode = key.StatusCode, ProjectId = key.ProjectId, UserId = key.UserId, ApiKeyId = key.ApiKeyId,
                    ClientId = key.ClientId, ClientLabel = key.ClientLabel, AuthMethod = key.AuthMethod,
                };
                db.RequestMetrics.Add(row);
                rows[(bucket, key)] = row;
            }
            var histogram = new LatencyHistogram();
            histogram.Merge(row.Histogram, row.DurationMaxMs);
            histogram.Merge(value.Histogram);
            row.Count += value.Count;
            row.Failures += value.Failures;
            row.Cancellations += value.Cancellations;
            row.Timeouts += value.Timeouts;
            row.RateLimited += value.RateLimited;
            row.AuthFailures += value.AuthFailures;
            row.DurationSumMs += value.DurationSumMs;
            row.DurationMaxMs = histogram.MaxMs;
            row.Histogram = histogram.Serialize();
            row.RequestBytes += value.RequestBytes;
            row.ResponseBytes += value.ResponseBytes;
            row.EstimatedTokens += value.EstimatedTokens;
        }
    }

    private async Task UpsertMetricsAsync(IMonitoringDb db, List<(DateTimeOffset Minute, string Metric, MetricAccumulator Value)> items, int resolution,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0) return;
        var grouped = new Dictionary<(DateTimeOffset Bucket, string Metric), MetricAccumulator>();
        foreach (var (minute, metric, value) in items)
        {
            var bucket = Resolution.Floor(minute, resolution);
            if (!grouped.TryGetValue((bucket, metric), out var target)) grouped[(bucket, metric)] = target = new MetricAccumulator();
            target.Merge(value);
        }
        var buckets = grouped.Keys.Select(k => k.Bucket).Distinct().ToList();
        var existing = await db.MetricSamples
            .Where(m => m.ResolutionMinutes == resolution && m.Instance == instance.Name && buckets.Contains(m.BucketStart))
            .ToListAsync(cancellationToken);
        var rows = existing.GroupBy(m => (m.BucketStart, m.Metric)).ToDictionary(g => g.Key, g => g.First());
        foreach (var ((bucket, metric), value) in grouped)
        {
            if (!rows.TryGetValue((bucket, metric), out var row))
            {
                row = new MetricSample { ResolutionMinutes = resolution, BucketStart = bucket, Instance = instance.Name, Metric = metric, Min = value.Min, Max = value.Max };
                db.MetricSamples.Add(row);
                rows[(bucket, metric)] = row;
            }
            row.Min = row.Count == 0 ? value.Min : Math.Min(row.Min, value.Min);
            row.Max = row.Count == 0 ? value.Max : Math.Max(row.Max, value.Max);
            row.Count += value.Count;
            row.Sum += value.Sum;
        }
    }

    private static RequestKey KeyOf(RequestMetric r) =>
        new(r.Channel, r.Transport, r.Operation, r.StatusCode, r.ProjectId, r.UserId, r.ApiKeyId, r.ClientId, r.ClientLabel, r.AuthMethod);

    public override void Dispose()
    {
        flushGate.Dispose();
        base.Dispose();
    }
}
