// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>Rates from cumulative counters (bytes, packets, operations, CPU ticks) between two readings.</summary>
public static class CounterRates
{
    /// <summary>Shortest interval a rate is computed for (shorter ones are dominated by timer resolution).</summary>
    public const double MinimumSeconds = 0.05;

    /// <summary>
    /// Increase of a cumulative counter. A decrease means the counter wrapped or was reset: when the previous value was within
    /// <see cref="WrapWindow"/> below 2^32 and the new one is small, a 32-bit counter wrapped once (32-bit kernels, older
    /// drivers); anything else (64-bit counter going backwards, device re-created, statistics cleared) yields null for this
    /// interval instead of a wrong spike.
    /// </summary>
    public static ulong? Delta(ulong previous, ulong current)
    {
        if (current >= previous) return current - previous;
        if (previous <= uint.MaxValue && previous > uint.MaxValue - WrapWindow && current < WrapWindow) return uint.MaxValue - previous + 1 + current;
        return null;
    }

    /// <summary>Distance to 2^32 within which a decrease is read as a 32-bit wrap (1 GiB).</summary>
    public const ulong WrapWindow = 1UL << 30;

    /// <summary>Per-second rate of a cumulative counter, or null (no previous reading, interval too short, reset).</summary>
    public static double? PerSecond(ulong? previous, ulong current, double seconds) =>
        previous is { } p && seconds >= MinimumSeconds && Delta(p, current) is { } delta ? delta / seconds : null;
}

/// <summary>
/// Remembers the last cumulative counter values per device (disk, interface, ...) and turns new readings into per-second rates.
/// Devices that appear get rates from their second reading on; devices that disappear are forgotten (a device that comes back
/// starts again without a spike).
/// </summary>
public sealed class RateTracker<TKey> where TKey : notnull
{
    private readonly Dictionary<TKey, (ulong[] Values, long Timestamp)> last;

    public RateTracker(IEqualityComparer<TKey>? comparer = null) => last = new Dictionary<TKey, (ulong[], long)>(comparer);

    public int Count => last.Count;

    /// <summary>
    /// Rates of <paramref name="values"/> since the previous reading of <paramref name="key"/> (null entries on the first
    /// reading, after a reset or for intervals shorter than <see cref="CounterRates.MinimumSeconds"/>).
    /// </summary>
    public double?[] Update(TKey key, ulong[] values, long timestamp)
    {
        var rates = new double?[values.Length];
        if (last.TryGetValue(key, out var previous) && previous.Values.Length == values.Length)
        {
            var seconds = (timestamp - previous.Timestamp) / (double)System.Diagnostics.Stopwatch.Frequency;
            for (var i = 0; i < values.Length; i++) rates[i] = CounterRates.PerSecond(previous.Values[i], values[i], seconds);
        }
        last[key] = ((ulong[])values.Clone(), timestamp);
        return rates;
    }

    /// <summary>Forgets every device not in <paramref name="present"/> (call once per sample with the devices just read).</summary>
    public void Retain(IReadOnlySet<TKey> present)
    {
        foreach (var key in last.Keys.Where(k => !present.Contains(k)).ToList()) last.Remove(key);
    }
}
