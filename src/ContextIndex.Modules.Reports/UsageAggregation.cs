// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Reports;

/// <summary>
/// Database functions used by the usage aggregation. They only exist in queries: the management database context maps each one
/// to SQL for its provider (SQLite stores timestamps as EF's binary ticks, PostgreSQL as <c>timestamptz</c>).
/// </summary>
public static class UsageDbFunctions
{
    /// <summary>The UTC calendar day of <paramref name="timestamp"/> as a <see cref="DateOnly.DayNumber"/> (SQL only).</summary>
    public static int UtcDayNumber(DateTimeOffset timestamp) =>
        throw new NotSupportedException($"{nameof(UtcDayNumber)} can only be used in database queries.");

    /// <summary>
    /// Case-sensitive ordinal prefix test that an index can serve (SQL only): SQLite compares a constant prefix as a key range
    /// (its <c>LIKE</c> is case-insensitive and never uses an index), PostgreSQL uses <c>starts_with</c> (independent of the collation).
    /// </summary>
    public static bool StartsWithOrdinal(string value, string prefix) =>
        throw new NotSupportedException($"{nameof(StartsWithOrdinal)} can only be used in database queries.");
}

/// <summary>Usage figures of a period, aggregated in the database.</summary>
internal sealed record UsageAggregate
{
    public long SearchRequests { get; init; }
    public double SearchAverageMs { get; init; }
    public double SearchP95Ms { get; init; }
    public long McpRequests { get; init; }
    public IReadOnlyList<CountItem> McpByOperation { get; init; } = [];
    public IReadOnlyList<CountItem> RequestsByChannel { get; init; } = [];
    public IReadOnlyList<DailyPoint> SearchesPerDay { get; init; } = [];
}

/// <summary>
/// Aggregates usage events with GROUP BY queries whose result size depends on the number of distinct channels, operations,
/// durations and days, never on the number of events: the dashboard stays fast and its memory constant however large the
/// history grows (previously the newest 200,000 events of the period were loaded and aggregated in memory).
/// </summary>
internal static class UsageAggregation
{
    public const string SearchOperation = "search";
    private const string McpChannel = "mcp";
    private const string ToolPrefix = "tool:";

    /// <param name="events">The events of the period, already filtered by time and access scope.</param>
    /// <param name="includeBreakdown">
    /// Also compute requests by channel, MCP calls by tool and searches per day (reports). Without it (the overview) only the
    /// search count/latency and the number of MCP tool calls are computed, which reads the MCP part of an index instead of all of it.
    /// </param>
    public static async Task<UsageAggregate> ComputeAsync(IQueryable<UsageEvent> events, bool includeBreakdown, CancellationToken cancellationToken)
    {
        var searches = events.Where(u => u.Operation == SearchOperation);
        // Search latency histogram (one row per distinct duration in ms): exact average and p95 without loading the searches.
        var histogram = await searches.GroupBy(u => u.DurationMs)
            .Select(g => new LatencyBucket(g.Key, g.LongCount()))
            .ToListAsync(cancellationToken);
        var (count, average, p95) = Latency(histogram);
        if (!includeBreakdown)
        {
            var mcpCalls = await events.Where(u => u.Channel == McpChannel && UsageDbFunctions.StartsWithOrdinal(u.Operation, ToolPrefix))
                .LongCountAsync(cancellationToken);
            return new UsageAggregate { SearchRequests = count, SearchAverageMs = average, SearchP95Ms = p95, McpRequests = mcpCalls };
        }

        // Requests per channel and operation: a few dozen rows.
        var byOperation = await events.GroupBy(u => new { u.Channel, u.Operation })
            .Select(g => new { g.Key.Channel, g.Key.Operation, Count = g.LongCount() })
            .ToListAsync(cancellationToken);
        var perDay = await searches.GroupBy(u => UsageDbFunctions.UtcDayNumber(u.Timestamp))
            .Select(g => new DayBucket(g.Key, g.LongCount(), g.Sum(u => (long)u.DurationMs)))
            .ToListAsync(cancellationToken);

        var mcp = byOperation.Where(o => o.Channel == McpChannel && o.Operation.StartsWith(ToolPrefix, StringComparison.Ordinal)).ToList();
        return new UsageAggregate
        {
            SearchRequests = count,
            SearchAverageMs = average,
            SearchP95Ms = p95,
            McpRequests = mcp.Sum(o => o.Count),
            McpByOperation = mcp.GroupBy(o => o.Operation[ToolPrefix.Length..], StringComparer.Ordinal)
                .Select(g => new CountItem(g.Key, g.Sum(o => o.Count))).OrderByDescending(c => c.Count).ThenBy(c => c.Name, StringComparer.Ordinal).ToList(),
            RequestsByChannel = byOperation.GroupBy(o => o.Channel, StringComparer.Ordinal)
                .Select(g => new CountItem(g.Key, g.Sum(o => o.Count))).OrderByDescending(c => c.Count).ThenBy(c => c.Name, StringComparer.Ordinal).ToList(),
            SearchesPerDay = perDay.OrderBy(d => d.Day)
                .Select(d => new DailyPoint(DateOnly.FromDayNumber(d.Day), d.Count, Math.Round((double)d.TotalMs / d.Count, 1))).ToList(),
        };
    }

    internal readonly record struct LatencyBucket(int DurationMs, long Count);

    private readonly record struct DayBucket(int Day, long Count, long TotalMs);

    /// <summary>Count, average and p95 of a duration histogram: the same values as over the sorted list of all durations.</summary>
    internal static (long Count, double AverageMs, double P95Ms) Latency(IReadOnlyCollection<LatencyBucket> histogram)
    {
        var count = histogram.Sum(b => b.Count);
        if (count == 0) return (0, 0, 0);
        var total = histogram.Sum(b => b.DurationMs * b.Count);
        // Nearest rank: the element at index ceil(0.95 n) - 1 of the ascending durations.
        var rank = Math.Min(count - 1, (long)Math.Ceiling(count * 0.95) - 1);
        long seen = 0;
        var p95 = 0;
        foreach (var bucket in histogram.OrderBy(b => b.DurationMs))
        {
            seen += bucket.Count;
            if (seen > rank)
            {
                p95 = bucket.DurationMs;
                break;
            }
        }
        return (count, Math.Round((double)total / count, 1), p95);
    }
}
