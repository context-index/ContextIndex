// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Shared.SystemMonitor;

/// <summary>
/// What the system monitor panels show: the current sample, either the live window (samples kept in memory, one per sampling
/// interval) or a stored history range, and the view options (tables instead of charts, network unit).
/// </summary>
public sealed class MonitorView
{
    /// <summary>Points of the small trend lines (the last minute at one sample per second).</summary>
    public const int SparklinePoints = 60;

    public required ResourceSnapshot Current { get; init; }
    /// <summary>Samples of the live window (oldest first); used for charts in live mode and for the per-device trend lines.</summary>
    public IReadOnlyList<ResourceSnapshot> Live { get; init; } = [];
    /// <summary>Stored history (minute or hour buckets); null in live mode.</summary>
    public ResourceHistory? History { get; init; }
    public MonitoringSettings Settings { get; init; } = new();
    /// <summary>Show tables instead of charts (table alternative).</summary>
    public bool Tables { get; init; }
    /// <summary>Network rates in bits per second (default) or bytes per second.</summary>
    public bool Bits { get; init; } = true;
    public int IntervalSeconds { get; init; } = 1;
    /// <summary>The live window shown in live mode.</summary>
    public TimeSpan LiveWindow { get; init; } = TimeSpan.FromMinutes(5);

    public bool IsLive => History is null;

    public DateTimeOffset From => History?.From ?? Current.Timestamp - LiveWindow;

    public DateTimeOffset To => History?.To ?? Current.Timestamp;

    /// <summary>Samples further apart are not connected (a gap means missing samples, never interpolated).</summary>
    public TimeSpan MaxGap => History is { } history ? MonitoringUi.GapFor(history.ResolutionMinutes, IntervalSeconds) : TimeSpan.FromSeconds(Math.Max(3, IntervalSeconds * 3));

    /// <summary>What one chart point is ("Hourly averages"; live: samples every n s), shown below every chart.</summary>
    public string? ResolutionLabel { get; init; }

    /// <summary>A chart series: live samples through <paramref name="live"/>, or the stored bucket averages of <paramref name="metric"/>.</summary>
    public ChartSeries Series(string name, Func<ResourceSnapshot, double?> live, string? metric, Func<double, double>? scale = null)
    {
        if (History is { } history)
            return metric is null ? new ChartSeries(name, []) : MonitoringUi.Series(history, metric, name, scale);
        var points = new List<ChartPoint>(Live.Count);
        foreach (var sample in Live)
            if (live(sample) is { } value) points.Add(new ChartPoint(sample.Timestamp, scale is null ? value : scale(value)));
        return new ChartSeries(name, points);
    }

    /// <summary>The last <see cref="SparklinePoints"/> live values (for trend lines of devices that have no stored history).</summary>
    public IReadOnlyList<double> Recent(Func<ResourceSnapshot, double?> selector)
    {
        var values = new List<double>(SparklinePoints);
        for (var i = Math.Max(0, Live.Count - SparklinePoints); i < Live.Count; i++)
            if (selector(Live[i]) is { } value) values.Add(value);
        return values;
    }

    /// <summary>The reason code why a metric group is unavailable, or null.</summary>
    public string? Unavailable(string group) => Current.Unavailable.TryGetValue(group, out var reason) ? reason : null;
}
