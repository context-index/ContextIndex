// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Analytics;

/// <summary>
/// One point of a resource series: the bucket start, average, minimum and maximum of the samples in the bucket, their number and
/// (hourly and daily rollups of closed buckets) the 95th percentile of the minute averages. A raw sample has all values equal.
/// </summary>
public sealed record MetricPoint(DateTimeOffset Start, double Average, double Min, double Max, int Samples, double? P95 = null);

public sealed record MetricSeries(string Metric, IReadOnlyList<MetricPoint> Points);

public sealed record ResourceHistory
{
    public required string Range { get; init; }
    public DateTimeOffset From { get; init; }
    public DateTimeOffset To { get; init; }
    /// <summary>0 = raw samples (in memory, last hour), 1 = minute buckets, 60 = hourly, 1440 = daily rollups.</summary>
    public int ResolutionMinutes { get; init; }
    /// <summary>raw, minute, hour or day.</summary>
    public string Resolution => Monitoring.Resolution.Name(ResolutionMinutes);
    public required string Instance { get; init; }
    public IReadOnlyList<string> Instances { get; init; } = [];
    public IReadOnlyList<MetricSeries> Series { get; init; } = [];
    /// <summary>Stored rows read for the answer (bounded by the resolution: a year is at most 366 rows per metric).</summary>
    public int RowsRead { get; init; }
}

/// <summary>
/// Resource time series of one instance. The resolution follows the range (<see cref="ResolutionPolicy.Resources"/>): raw
/// samples up to 1 h (from memory, this process only), minute buckets up to 2 days, hourly rollups up to 60 days and daily
/// rollups beyond, each only while its retention reaches back to the start of the range (otherwise the next coarser tier).
/// </summary>
public sealed class ResourceHistoryService(IMonitoringDb db, MonitoringInstance instance, TelemetryFlushService flush, MetricAggregator aggregator,
    IMonitoringSettingsStore settingsStore)
{
    /// <summary>Upper bound of stored rows per answer (a safety net; the resolution keeps answers far below it).</summary>
    public const int MaxRows = 200_000;

    public async Task<ResourceHistory> GetAsync(IReadOnlyList<string>? metrics, string? range, DateTimeOffset? from, DateTimeOffset? to, string? instanceName,
        CancellationToken cancellationToken, DateTimeOffset? now = null)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var current = now ?? DateTimeOffset.UtcNow;
        var window = TimeRange.Parse(range, from, to, current, ResolutionPolicy.Resources, settings.ResourceRetentionDays);
        var requested = metrics is { Count: > 0 } ? metrics.Distinct(StringComparer.Ordinal).ToList() : ResourceMetrics.All.ToList();
        var unknown = requested.Where(m => !ResourceMetrics.All.Contains(m, StringComparer.Ordinal) && !GpuDeviceHistory.IsDeviceMetric(m)).ToList();
        if (unknown.Count > 0)
            throw new ArgumentException("Unknown metric(s): " + string.Join(", ", unknown) + ". Known: " + string.Join(", ", ResourceMetrics.All)
                + ", and per GPU/NPU " + GpuDeviceHistory.Prefix + "<key>" + GpuDeviceHistory.UtilizationSuffix + " / " + GpuDeviceHistory.MemorySuffix + ".");
        var target = string.IsNullOrWhiteSpace(instanceName) ? instance.Name : instanceName.Trim();
        // Raw samples only exist in this process's memory, and only when they cover the whole range (otherwise minute buckets).
        if (window.ResolutionMinutes == Resolution.Raw
            && (target != instance.Name || aggregator.OldestRaw is not { } oldest || oldest > window.From + TimeSpan.FromSeconds(30)))
            window = window.WithResolution(Resolution.Minute);

        var since = current.AddDays(-7);
        var instances = await db.MetricSamples.AsNoTracking().Where(m => m.ResolutionMinutes == Resolution.Hour && m.BucketStart >= since)
            .Select(m => m.Instance).Distinct().Take(100).ToListAsync(cancellationToken);
        if (!instances.Contains(instance.Name)) instances.Add(instance.Name);

        IReadOnlyList<MetricSeries> series;
        var rowsRead = 0;
        if (window.ResolutionMinutes == Resolution.Raw)
        {
            series = requested.Select(metric => new MetricSeries(metric, aggregator.Raw(metric, window.From, window.To)
                .Select(s => new MetricPoint(s.Time, Math.Round(s.Value, 2), Math.Round(s.Value, 2), Math.Round(s.Value, 2), 1)).ToList())).ToList();
        }
        else
        {
            await flush.FlushAsync(cancellationToken);
            var rows = await db.MetricSamples.AsNoTracking()
                .Where(m => m.ResolutionMinutes == window.ResolutionMinutes && m.Instance == target && m.BucketStart >= window.From && m.BucketStart < window.To
                            && requested.Contains(m.Metric))
                .OrderBy(m => m.BucketStart).Take(MaxRows)
                .Select(m => new { m.Metric, m.BucketStart, m.Count, m.Sum, m.Min, m.Max, m.P95 })
                .ToListAsync(cancellationToken);
            rowsRead = rows.Count;
            var byMetric = rows.GroupBy(r => r.Metric, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
            series = requested.Select(metric => new MetricSeries(metric, (byMetric.TryGetValue(metric, out var list) ? list : [])
                .Select(r => new MetricPoint(r.BucketStart, r.Count == 0 ? 0 : Math.Round(r.Sum / r.Count, 2), Math.Round(r.Min, 2), Math.Round(r.Max, 2), r.Count,
                    r.P95 is { } p95 ? Math.Round(p95, 2) : null))
                .ToList())).ToList();
        }
        return new ResourceHistory
        {
            Range = window.Name, From = window.From, To = window.To, ResolutionMinutes = window.ResolutionMinutes, Instance = target,
            Instances = instances.Order(StringComparer.Ordinal).ToList(), Series = series, RowsRead = rowsRead,
        };
    }
}
