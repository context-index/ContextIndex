// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;

namespace ContextIndex.Modules.Monitoring.Analytics;

/// <summary>
/// Which bucket resolution a time range is read from: the finest tier whose span limit the range does not exceed
/// (<see cref="RawUpTo"/>, <see cref="MinuteUpTo"/>, <see cref="HourUpTo"/>, daily beyond), moving to a coarser tier when the
/// finer one's retention does not reach back to the start of the range. Long ranges therefore never read minute buckets
/// (and never raw samples): a year is 365 daily points whatever the sampling interval.
/// </summary>
public sealed record ResolutionPolicy(TimeSpan RawUpTo, TimeSpan MinuteUpTo, TimeSpan HourUpTo)
{
    /// <summary>Resource history: raw samples up to 1 h, minutes up to 2 days, hours up to 60 days, days beyond.</summary>
    public static readonly ResolutionPolicy Resources = new(TimeSpan.FromHours(1), TimeSpan.FromDays(2), TimeSpan.FromDays(60));

    /// <summary>
    /// Request analytics (many dimension combinations per bucket): minutes up to 6 h, hours up to 60 days, days beyond; the
    /// service moves to a coarser tier when a tier holds more rows than its budget.
    /// </summary>
    public static readonly ResolutionPolicy Requests = new(TimeSpan.Zero, TimeSpan.FromHours(6), TimeSpan.FromDays(60));

    /// <summary>The tier the span asks for, ignoring retention.</summary>
    public int Preferred(TimeSpan span) =>
        span <= RawUpTo ? Resolution.Raw : span <= MinuteUpTo ? Resolution.Minute : span <= HourUpTo ? Resolution.Hour : Resolution.Day;

    /// <summary>
    /// The tiers to try for a range, finest first: the preferred tier and every coarser one, without tiers whose retention
    /// (<paramref name="retentionDays"/>, null = unlimited) ends after <paramref name="from"/>. Never empty (daily rollups last).
    /// </summary>
    public IReadOnlyList<int> Candidates(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, Func<int, double>? retentionDays = null)
    {
        var preferred = Preferred(to - from);
        var tiers = new List<int>();
        foreach (var tier in new[] { Resolution.Raw, Resolution.Minute, Resolution.Hour, Resolution.Day })
        {
            if (tier < preferred || (tier == Resolution.Raw && RawUpTo <= TimeSpan.Zero)) continue;
            // A bucket-sized tolerance: a range of exactly the retention starts one bucket before the oldest one kept.
            var tolerance = TimeSpan.FromMinutes(Math.Max(1, tier) * 2);
            if (tier != Resolution.Day && retentionDays is not null && from < now - TimeSpan.FromDays(retentionDays(tier)) - tolerance) continue;
            tiers.Add(tier);
        }
        if (tiers.Count == 0) tiers.Add(Resolution.Day);
        return tiers;
    }
}

/// <summary>
/// A query time window and the bucket resolution used for it (see <see cref="ResolutionPolicy"/>). Times are UTC; the
/// browser's or server's time zone only changes how the window is displayed and entered.
/// </summary>
public sealed record TimeRange(DateTimeOffset From, DateTimeOffset To, int ResolutionMinutes, string Name)
{
    /// <summary>Named ranges accepted by the APIs (the pages offer 1h, 24h, 7d, 30d, 90d and 1y).</summary>
    public static readonly IReadOnlyList<string> Names = ["15m", "1h", "6h", "24h", "7d", "30d", "90d", "1y"];

    /// <summary>Longest custom range: ten years (the longest retention) plus leap days.</summary>
    public const int MaxDays = 3660;

    /// <summary>Length of a named range, or null when the name is unknown ("1d" = "24h", "365d" = "1y").</summary>
    public static TimeSpan? SpanOf(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "15m" => TimeSpan.FromMinutes(15),
        "1h" => TimeSpan.FromHours(1),
        "6h" => TimeSpan.FromHours(6),
        "24h" or "1d" => TimeSpan.FromHours(24),
        "7d" => TimeSpan.FromDays(7),
        "30d" => TimeSpan.FromDays(30),
        "90d" => TimeSpan.FromDays(90),
        "1y" or "365d" => TimeSpan.FromDays(365),
        _ => null,
    };

    /// <summary>
    /// Parses a named range (15m, 1h, 6h, 24h, 7d, 30d, 90d, 1y) or explicit from/to (UTC, at most <see cref="MaxDays"/> days) and
    /// chooses the resolution with <paramref name="policy"/> (default: <see cref="ResolutionPolicy.Requests"/>) and the retention
    /// of each tier (<paramref name="retentionDays"/>; null = unlimited).
    /// </summary>
    public static TimeRange Parse(string? range, DateTimeOffset? from = null, DateTimeOffset? to = null, DateTimeOffset? now = null,
        ResolutionPolicy? policy = null, Func<int, double>? retentionDays = null)
    {
        var current = (now ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var end = (to ?? current).ToUniversalTime();
        DateTimeOffset start;
        string name;
        if (from is { } explicitFrom)
        {
            start = explicitFrom.ToUniversalTime();
            if (start >= end) throw new ArgumentException("'from' must be before 'to'.");
            if (end - start > TimeSpan.FromDays(MaxDays)) throw new ArgumentException($"The time range is limited to {MaxDays} days.");
            name = "custom";
        }
        else
        {
            name = string.IsNullOrWhiteSpace(range) ? "24h" : range.Trim().ToLowerInvariant();
            if (name == "365d") name = "1y";
            var span = SpanOf(name) ?? throw new ArgumentException("range must be one of " + string.Join(", ", Names) + " (or pass from/to).");
            start = end - span;
        }
        var resolution = (policy ?? ResolutionPolicy.Requests).Candidates(start, end, current, retentionDays)[0];
        return new TimeRange(resolution == Resolution.Raw ? start : Resolution.Floor(start, resolution), end, resolution, name);
    }

    /// <summary>The same window read from another tier (the start is floored to that tier's buckets).</summary>
    public TimeRange WithResolution(int resolutionMinutes) =>
        this with { ResolutionMinutes = resolutionMinutes, From = resolutionMinutes == Resolution.Raw ? From : Resolution.Floor(From, resolutionMinutes) };

    public double Seconds => Math.Max(1, (To - From).TotalSeconds);
}

/// <summary>CSV writing with formula-injection protection (cells starting with = + - @ are prefixed with an apostrophe).</summary>
public static class Csv
{
    public static string Write(IEnumerable<string> header, IEnumerable<IEnumerable<object?>> rows)
    {
        var builder = new StringBuilder();
        builder.AppendJoin(',', header.Select(Cell)).Append("\r\n");
        foreach (var row in rows) builder.AppendJoin(',', row.Select(Cell)).Append("\r\n");
        return builder.ToString();
    }

    public static string Cell(object? value)
    {
        var text = value switch
        {
            null => "",
            DateTimeOffset d => d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
        if (text.Length > 0 && value is string && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r') text = "'" + text;
        return text.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : text;
    }
}
