// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;

namespace ContextIndex.Modules.Monitoring.Telemetry;

/// <summary>
/// Fixed-bucket latency histogram. Buckets can be merged across time buckets and dimensions, so percentiles of any
/// aggregation are computed from stored data (linear interpolation inside a bucket, capped at the observed maximum).
/// The error of a percentile is bounded by the width of its bucket.
/// </summary>
public sealed class LatencyHistogram
{
    /// <summary>Upper bounds (inclusive, milliseconds) of the buckets; the last bucket is unbounded.</summary>
    public static readonly double[] BoundsMs = [1, 2, 5, 10, 20, 50, 100, 200, 300, 500, 750, 1000, 1500, 2000, 3000, 5000, 10000, 30000, 60000];

    private readonly long[] counts = new long[BoundsMs.Length + 1];

    public long Total { get; private set; }
    public double MaxMs { get; private set; }
    public IReadOnlyList<long> Counts => counts;

    public void Add(double milliseconds)
    {
        if (double.IsNaN(milliseconds) || milliseconds < 0) milliseconds = 0;
        counts[BucketOf(milliseconds)]++;
        Total++;
        if (milliseconds > MaxMs) MaxMs = milliseconds;
    }

    /// <summary>Adds <paramref name="count"/> observations of one duration (a GROUP BY row): the same as that many <see cref="Add(double)"/> calls.</summary>
    public void Add(double milliseconds, long count)
    {
        if (count <= 0) return;
        if (double.IsNaN(milliseconds) || milliseconds < 0) milliseconds = 0;
        counts[BucketOf(milliseconds)] += count;
        Total += count;
        if (milliseconds > MaxMs) MaxMs = milliseconds;
    }

    public void Merge(LatencyHistogram other)
    {
        for (var i = 0; i < counts.Length; i++) counts[i] += other.counts[i];
        Total += other.Total;
        MaxMs = Math.Max(MaxMs, other.MaxMs);
    }

    /// <summary>Merges a serialized histogram (<see cref="Serialize"/>) with its observed maximum.</summary>
    public void Merge(string? serialized, double maxMs)
    {
        if (string.IsNullOrEmpty(serialized)) return;
        var parts = serialized.Split(',');
        for (var i = 0; i < parts.Length && i < counts.Length; i++)
        {
            if (!long.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0) continue;
            counts[i] += value;
            Total += value;
        }
        MaxMs = Math.Max(MaxMs, maxMs);
    }

    /// <summary>The bucket counts of a serialized histogram (parsed once, merged many times with <see cref="Merge(long[], double)"/>).</summary>
    public static long[] Parse(string? serialized)
    {
        var result = new long[BoundsMs.Length + 1];
        if (string.IsNullOrEmpty(serialized)) return result;
        var span = serialized.AsSpan();
        var index = 0;
        foreach (var range in span.Split(','))
        {
            if (index >= result.Length) break;
            if (long.TryParse(span[range], NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0) result[index] = value;
            index++;
        }
        return result;
    }

    /// <summary>Merges parsed bucket counts (<see cref="Parse"/>) with their observed maximum.</summary>
    public void Merge(long[] parsed, double maxMs)
    {
        for (var i = 0; i < counts.Length && i < parsed.Length; i++)
        {
            counts[i] += parsed[i];
            Total += parsed[i];
        }
        MaxMs = Math.Max(MaxMs, maxMs);
    }

    public string Serialize()
    {
        // Trailing empty buckets are omitted.
        var last = counts.Length - 1;
        while (last >= 0 && counts[last] == 0) last--;
        var builder = new StringBuilder();
        for (var i = 0; i <= last; i++)
        {
            if (i > 0) builder.Append(',');
            builder.Append(counts[i].ToString(CultureInfo.InvariantCulture));
        }
        return builder.ToString();
    }

    /// <summary>Estimated percentile (0-100) in milliseconds; 0 when empty.</summary>
    public double Percentile(double percentile)
    {
        if (Total == 0) return 0;
        var rank = Math.Clamp(percentile, 0, 100) / 100.0 * Total;
        long seen = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0) continue;
            if (seen + counts[i] >= rank)
            {
                var lower = i == 0 ? 0 : BoundsMs[i - 1];
                var upper = i < BoundsMs.Length ? BoundsMs[i] : Math.Max(MaxMs, lower);
                var fraction = counts[i] == 0 ? 1 : Math.Clamp((rank - seen) / counts[i], 0, 1);
                return Math.Round(Math.Min(MaxMs, lower + (upper - lower) * fraction), 1);
            }
            seen += counts[i];
        }
        return Math.Round(MaxMs, 1);
    }

    internal static int BucketOf(double milliseconds)
    {
        var index = Array.BinarySearch(BoundsMs, milliseconds);
        return index >= 0 ? index : ~index;
    }
}
