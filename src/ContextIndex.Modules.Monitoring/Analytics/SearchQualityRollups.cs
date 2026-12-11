// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Reports;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Analytics;

/// <summary>What one pass of the search-quality rollup did (tests and logs).</summary>
public sealed record SearchRollupResult(int DaysBuilt, int DaysVerified, int RowsRemoved, bool Complete);

/// <summary>
/// Daily rollups of the searches (<see cref="SearchQualityRollup"/>, one row per closed UTC day and combination of channel, mode
/// and outcome, with the exact latency histogram) for the search-quality report over long ranges.
/// <list type="bullet">
/// <item>Coverage: the days <c>[From, Until)</c> recorded in the settings table (<see cref="StateKey"/>) are rolled up; a day is
/// rolled up once it is closed (<see cref="Grace"/> after its UTC midnight). The first passes after an upgrade backfill the existing
/// history, newest first, a bounded number of days per pass; later passes add each new day and verify the newest two against the
/// usage events (a late write rebuilds the day).</item>
/// <item>Exactness: a day is rebuilt from the same GROUP BY over its events as the raw report, replacing the old rows in one
/// transaction (one SaveChanges); the unique index keeps two hosts from writing a day twice. The report reads rollups only for
/// whole covered days after the oldest day that still has events, and the edges (the partial first and last day, today, days not
/// yet covered, the oldest day — the usage retention may have removed part of it) from the events: the figures are the same as
/// from the events alone.</item>
/// <item>Retention: rows of days before the oldest remaining event are removed (with every pass and with the daily retention
/// run), so the rollups never keep searches the usage retention deleted. They hold no query text, project or user.</item>
/// </list>
/// </summary>
public static class SearchQualityRollups
{
    public const string StateKey = "monitoring.search-rollups";
    /// <summary>A day is closed this long after its UTC midnight (usage events are written within seconds).</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(10);
    private const int MaxDaysPerPass = 400;
    private static readonly TimeSpan TimePerPass = TimeSpan.FromSeconds(4);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Covered days (UTC day numbers): [<see cref="From"/>, <see cref="Until"/>).</summary>
    public sealed record Coverage(int From, int Until);

    private sealed class State
    {
        public int? From { get; set; }
        public int? Until { get; set; }
    }

    /// <summary>Searches counted by the report (reference query evaluations excluded).</summary>
    internal static IQueryable<UsageEvent> Searches(IMonitoringDb db) =>
        db.UsageEvents.AsNoTracking().Where(u => u.Operation == UsageAggregation.SearchOperation && u.Channel != SearchQualityService.EvaluationChannel);

    internal static DateTimeOffset StartOf(int day) => new(DateOnly.FromDayNumber(day).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    internal static int DayOf(DateTimeOffset instant) => DateOnly.FromDateTime(instant.UtcDateTime).DayNumber;

    /// <summary>The covered days, or null before the first pass.</summary>
    public static async Task<Coverage?> CoverageAsync(IMonitoringDb db, CancellationToken cancellationToken)
    {
        var state = ReadState((await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == StateKey, cancellationToken))?.Value);
        return state is { From: { } from, Until: { } until } && from <= until ? new Coverage(from, until) : null;
    }

    /// <summary>The UTC day of the oldest search, or null when there is none.</summary>
    public static async Task<int?> OldestDayAsync(IMonitoringDb db, CancellationToken cancellationToken)
    {
        // ORDER BY + LIMIT 1 reads the first entry of the (Operation, Timestamp) index on both providers.
        var oldest = await Searches(db).OrderBy(u => u.Timestamp).Select(u => (DateTimeOffset?)u.Timestamp).FirstOrDefaultAsync(cancellationToken);
        return oldest is { } value ? DayOf(value) : null;
    }

    /// <summary>
    /// One pass at <paramref name="now"/>: verify the newest two covered days, add the closed days after the coverage, extend it back
    /// to the oldest search (bounded: <see cref="MaxDaysPerPass"/> days or a few seconds) and remove rows the usage retention left behind.
    /// </summary>
    public static async Task<SearchRollupResult> RunAsync(IMonitoringDb db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var closed = DayOf(now - Grace);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == StateKey, cancellationToken);
        var state = ReadState(row?.Value) ?? new State();
        int from = state.From ?? closed, until = state.Until ?? closed;
        if (from > until || until > closed + 1) (from, until) = (closed, closed);
        var oldest = await OldestDayAsync(db, cancellationToken);
        int built = 0, verified = 0;
        bool Budget() => built < MaxDaysPerPass && stopwatch.Elapsed < TimePerPass;

        // Late writes (another host's buffered events, clock skew): the newest covered days are compared with their events.
        for (var day = Math.Max(from, until - 2); day < until; day++)
        {
            verified++;
            DateTimeOffset start = StartOf(day), end = StartOf(day + 1);
            var number = day;
            var events = await Searches(db).Where(u => u.Timestamp >= start && u.Timestamp < end).LongCountAsync(cancellationToken);
            var rolled = await db.SearchQualityRollups.Where(r => r.Day == number).SumAsync(r => (long?)r.Count, cancellationToken) ?? 0;
            if (events != rolled) { await RebuildDayAsync(db, day, cancellationToken); built++; }
        }
        while (until < closed && Budget()) { await RebuildDayAsync(db, until, cancellationToken); until++; built++; }
        var lowest = oldest ?? from;
        while (from > lowest && Budget()) { await RebuildDayAsync(db, from - 1, cancellationToken); from--; built++; }
        var removed = await PurgeAsync(db, oldest, cancellationToken);

        state.From = from;
        state.Until = until;
        var json = JsonSerializer.Serialize(state, Json);
        if (row is null) db.Settings.Add(new SettingEntry { Key = StateKey, Value = json, UpdatedBy = "system" });
        else if (row.Value != json) { row.Value = json; row.UpdatedAt = DateTimeOffset.UtcNow; }
        await db.SaveChangesAsync(cancellationToken);
        return new SearchRollupResult(built, verified, removed, until >= closed && from <= lowest);
    }

    /// <summary>Removes the rows of days before the oldest remaining search (all rows when there is none): the usage retention's share.</summary>
    public static async Task<int> PurgeAsync(IMonitoringDb db, CancellationToken cancellationToken) =>
        await PurgeAsync(db, await OldestDayAsync(db, cancellationToken), cancellationToken);

    private static Task<int> PurgeAsync(IMonitoringDb db, int? oldest, CancellationToken cancellationToken) => oldest is { } day
        ? db.SearchQualityRollups.Where(r => r.Day < day).ExecuteDeleteAsync(cancellationToken)
        : db.SearchQualityRollups.ExecuteDeleteAsync(cancellationToken);

    /// <summary>
    /// Replaces the rows of <paramref name="day"/> by the aggregate of its searches: only rows that differ are written, in one
    /// SaveChanges (one transaction), so a concurrent report sees the old or the new day, never a part of it.
    /// </summary>
    internal static async Task RebuildDayAsync(IMonitoringDb db, int day, CancellationToken cancellationToken)
    {
        DateTimeOffset start = StartOf(day), end = StartOf(day + 1);
        var cells = await Searches(db).Where(u => u.Timestamp >= start && u.Timestamp < end)
            .GroupBy(u => new { u.Channel, u.Mode, u.Success, Zero = u.ResultCount == 0, u.LowConfidence, u.Degraded, u.DurationMs })
            .Select(g => new { g.Key.Channel, g.Key.Mode, g.Key.Success, g.Key.Zero, g.Key.LowConfidence, g.Key.Degraded, g.Key.DurationMs, Count = g.LongCount() })
            .ToListAsync(cancellationToken);
        var wanted = cells
            .GroupBy(c => (c.Channel, Mode: c.Mode ?? "", c.Success, c.Zero, c.LowConfidence, c.Degraded))
            .ToDictionary(g => g.Key, g => (Count: g.Sum(c => c.Count), Durations: Format(g.Select(c => (c.DurationMs, c.Count)))));
        var existing = await db.SearchQualityRollups.Where(r => r.Day == day).ToListAsync(cancellationToken);
        var touched = new List<SearchQualityRollup>(existing);
        foreach (var current in existing)
        {
            var key = (current.Channel, current.Mode, current.Success, current.ZeroResults, current.LowConfidence, current.Degraded);
            if (!wanted.Remove(key, out var value)) db.SearchQualityRollups.Remove(current);
            else if (current.Count != value.Count || current.Durations != value.Durations) (current.Count, current.Durations) = value;
        }
        foreach (var ((channel, mode, success, zero, low, degraded), (count, durations)) in wanted)
        {
            var added = new SearchQualityRollup
            {
                Day = day, Channel = channel, Mode = mode, Success = success, ZeroResults = zero, LowConfidence = low, Degraded = degraded,
                Count = count, Durations = durations,
            };
            db.SearchQualityRollups.Add(added);
            touched.Add(added);
        }
        await db.SaveChangesAsync(cancellationToken);
        // A backfill rebuilds hundreds of days with one context: stop tracking the rows written (SaveChanges stays proportional to one day).
        foreach (var entity in touched) db.SearchQualityRollups.Entry(entity).State = EntityState.Detached;
    }

    /// <summary>"duration:count" pairs in ascending order of the duration, comma separated.</summary>
    internal static string Format(IEnumerable<(int Duration, long Count)> histogram)
    {
        var text = new StringBuilder();
        foreach (var (duration, count) in histogram.GroupBy(h => h.Duration).Select(g => (g.Key, g.Sum(h => h.Count))).OrderBy(h => h.Key))
        {
            if (text.Length > 0) text.Append(',');
            text.Append(duration.ToString(CultureInfo.InvariantCulture)).Append(':').Append(count.ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    /// <summary>Calls <paramref name="add"/> for every pair of a histogram written by <see cref="Format"/> (malformed pairs are skipped).</summary>
    internal static void Parse(string durations, Action<int, long> add)
    {
        var span = durations.AsSpan();
        while (span.Length > 0)
        {
            var comma = span.IndexOf(',');
            var pair = comma < 0 ? span : span[..comma];
            span = comma < 0 ? [] : span[(comma + 1)..];
            var colon = pair.IndexOf(':');
            if (colon > 0 && int.TryParse(pair[..colon], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var duration)
                && long.TryParse(pair[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var count))
                add(duration, count);
        }
    }

    private static State? ReadState(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<State>(json, Json); }
        catch (JsonException) { return null; }
    }
}
