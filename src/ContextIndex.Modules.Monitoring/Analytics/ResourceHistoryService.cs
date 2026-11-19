using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Analytics;

public sealed record MetricPoint(DateTimeOffset Start, double Average, double Min, double Max, int Samples);

public sealed record MetricSeries(string Metric, IReadOnlyList<MetricPoint> Points);

public sealed record ResourceHistory
{
    public required string Range { get; init; }
    public DateTimeOffset From { get; init; }
    public DateTimeOffset To { get; init; }
    public int ResolutionMinutes { get; init; }
    public required string Instance { get; init; }
    public IReadOnlyList<string> Instances { get; init; } = [];
    public IReadOnlyList<MetricSeries> Series { get; init; } = [];
}

/// <summary>Resource time series (minute buckets up to 6 h, hourly rollups beyond) of one instance.</summary>
public sealed class ResourceHistoryService(IMonitoringDb db, MonitoringInstance instance, TelemetryFlushService flush)
{
    public async Task<ResourceHistory> GetAsync(IReadOnlyList<string>? metrics, string? range, DateTimeOffset? from, DateTimeOffset? to, string? instanceName,
        CancellationToken cancellationToken)
    {
        var window = TimeRange.Parse(range, from, to);
        var requested = metrics is { Count: > 0 } ? metrics.Distinct(StringComparer.Ordinal).ToList() : ResourceMetrics.All.ToList();
        var unknown = requested.Where(m => !ResourceMetrics.All.Contains(m, StringComparer.Ordinal)).ToList();
        if (unknown.Count > 0) throw new ArgumentException("Unknown metric(s): " + string.Join(", ", unknown) + ". Known: " + string.Join(", ", ResourceMetrics.All) + ".");
        await flush.FlushAsync(cancellationToken);
        var target = string.IsNullOrWhiteSpace(instanceName) ? instance.Name : instanceName.Trim();
        var rows = await db.MetricSamples.AsNoTracking()
            .Where(m => m.ResolutionMinutes == window.ResolutionMinutes && m.Instance == target && m.BucketStart >= window.From && m.BucketStart < window.To
                        && requested.Contains(m.Metric))
            .OrderBy(m => m.BucketStart).Take(200_000).ToListAsync(cancellationToken);
        var since = DateTimeOffset.UtcNow.AddDays(-7);
        var instances = await db.MetricSamples.AsNoTracking().Where(m => m.ResolutionMinutes == Resolution.Hour && m.BucketStart >= since)
            .Select(m => m.Instance).Distinct().Take(100).ToListAsync(cancellationToken);
        if (!instances.Contains(instance.Name)) instances.Add(instance.Name);
        return new ResourceHistory
        {
            Range = window.Name, From = window.From, To = window.To, ResolutionMinutes = window.ResolutionMinutes, Instance = target,
            Instances = instances.Order(StringComparer.Ordinal).ToList(),
            Series = requested.Select(metric => new MetricSeries(metric, rows.Where(r => r.Metric == metric)
                .Select(r => new MetricPoint(r.BucketStart, r.Count == 0 ? 0 : Math.Round(r.Sum / r.Count, 2), Math.Round(r.Min, 2), Math.Round(r.Max, 2), r.Count))
                .ToList())).ToList(),
        };
    }
}
