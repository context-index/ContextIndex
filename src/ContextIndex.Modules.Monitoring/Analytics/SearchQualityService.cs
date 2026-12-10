// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Monitoring.Telemetry;
using ContextIndex.Modules.Reports;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Analytics;

public sealed record LatencySummary(string Name, long Requests, double AverageMs, double P50Ms, double P95Ms);

public sealed record SearchQualityDay(DateOnly Day, long Searches, long ZeroResults, long LowConfidence, long Degraded, double P95Ms);

public sealed record SearchQualityReport
{
    public int PeriodDays { get; init; }
    public long Searches { get; init; }
    public long Failures { get; init; }
    public long ZeroResults { get; init; }
    public double ZeroResultPercent { get; init; }
    /// <summary>Hybrid searches whose best hit was found by only one retriever (keyword or semantic).</summary>
    public long LowConfidence { get; init; }
    public double LowConfidencePercent { get; init; }
    /// <summary>Searches served in a weaker mode than requested (semantic search unavailable).</summary>
    public long Degraded { get; init; }
    public IReadOnlyList<LatencySummary> LatencyByMode { get; init; } = [];
    public IReadOnlyList<LatencySummary> LatencyByChannel { get; init; } = [];
    public IReadOnlyList<SearchQualityDay> Days { get; init; } = [];
    /// <summary>Whole days of the range read from the daily rollups (the rest from the usage events); the figures are the same.</summary>
    public int RollupDays { get; init; }
    /// <summary>Most frequent queries without results; only when query text recording is enabled (otherwise empty).</summary>
    public IReadOnlyList<NamedCount> TopZeroResultQueries { get; init; } = [];
    public bool QueryTextRecorded { get; init; }
    public IReadOnlyList<ProjectFreshnessItem> Freshness { get; init; } = [];
    public ReferenceEvaluationSummary? ReferenceQueries { get; init; }
}

public sealed record ProjectFreshnessItem(string ProjectId, DateTimeOffset? LastSuccessfulIndex, double? AgeHours, bool Stale);

public sealed record ReferenceQueryResult(long Id, string Query, string? ProjectId, string ExpectedPath, string Mode, DateTimeOffset? LastEvaluatedAt, int? LastRank,
    int? LastLatencyMs);

public sealed record ReferenceEvaluationSummary
{
    public int Queries { get; init; }
    public int Evaluated { get; init; }
    public double HitAt1Percent { get; init; }
    public double HitAt3Percent { get; init; }
    public double HitAt10Percent { get; init; }
    /// <summary>Mean reciprocal rank over the top 10 results.</summary>
    public double MeanReciprocalRank { get; init; }
    public double AverageLatencyMs { get; init; }
    public IReadOnlyList<ReferenceQueryResult> Items { get; init; } = [];
}

public sealed record ReferenceQueryRequest(string Query, string ExpectedPath, string? ProjectId, string? Mode);

/// <summary>
/// Search quality signals from usage metrics (zero results, low-confidence and degraded searches, latency by mode,
/// index freshness) and an administrator-managed reference query set evaluated against the live index.
/// </summary>
public sealed class SearchQualityService(IMonitoringDb db, SearchService search, IndexingAnalyticsService indexing, ISettingsStore settings,
    Core.Auditing.IAuditLog? audit = null)
{
    public const string EvaluationChannel = "evaluation";
    private const int MaxReferenceQueries = 200;

    public Task<SearchQualityReport> GetAsync(AccessScope scope, int days, CancellationToken cancellationToken)
    {
        days = Math.Clamp(days, 1, TimeRange.MaxDays);
        var now = DateTimeOffset.UtcNow;
        return GetAsync(scope, now.AddDays(-days), now, cancellationToken);
    }

    /// <summary>
    /// The report of [<paramref name="from"/>, <paramref name="to"/>) (at most <see cref="TimeRange.MaxDays"/> days). Whole days covered
    /// by the daily rollups (<see cref="SearchQualityRollups"/>) are read from them, the rest (the partial first and last day, today,
    /// days not rolled up yet) from the usage events with GROUP BY queries whose result size depends on days, channels, modes and
    /// distinct durations, never on the number of searches; the figures are the same either way. Latency percentiles by mode and
    /// channel are exact; the daily 95th percentile uses durations rounded to two significant digits (at most 10 % off).
    /// </summary>
    public Task<SearchQualityReport> GetAsync(AccessScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        GetAsync(scope, from, to, useRollups: true, cancellationToken);

    /// <param name="useRollups">False: every figure from the usage events (the reference the rollups are compared with in tests).</param>
    internal async Task<SearchQualityReport> GetAsync(AccessScope scope, DateTimeOffset from, DateTimeOffset to, bool useRollups, CancellationToken cancellationToken)
    {
        if (from >= to) throw new ArgumentException("'from' must be before 'to'.");
        if (to - from > TimeSpan.FromDays(TimeRange.MaxDays)) throw new ArgumentException($"The time range is limited to {TimeRange.MaxDays} days.");
        var aggregate = new Aggregate();
        var (rolledFrom, rolledUntil) = useRollups ? await RolledDaysAsync(from, to, cancellationToken) : (0, 0);
        if (rolledUntil > rolledFrom)
        {
            DateTimeOffset start = SearchQualityRollups.StartOf(rolledFrom), end = SearchQualityRollups.StartOf(rolledUntil);
            if (from < start) await AddEventsAsync(aggregate, from, start, cancellationToken);
            await AddRollupsAsync(aggregate, rolledFrom, rolledUntil, cancellationToken);
            if (end < to) await AddEventsAsync(aggregate, end, to, cancellationToken);
        }
        else
        {
            await AddEventsAsync(aggregate, from, to, cancellationToken);
        }

        var counts = aggregate.Counts.Select(c => (c.Key.Day, c.Key.Success, c.Key.Zero, c.Key.LowConfidence, c.Key.Degraded, Count: c.Value)).ToList();
        var searches = counts.Sum(c => c.Count);
        var succeeded = counts.Where(c => c.Success).Sum(c => c.Count);
        var zero = counts.Where(c => c.Success && c.Zero).Sum(c => c.Count);
        var lowConfidence = counts.Where(c => c.Success && c.LowConfidence).Sum(c => c.Count);
        var recorded = (await settings.GetAsync(cancellationToken)).RecordQueryText;
        var freshness = (await indexing.GetManyAsync(scope, null, 0, cancellationToken))
            .Select(p => new ProjectFreshnessItem(p.ProjectId, p.Freshness.LastSuccessfulIndex, p.Freshness.AgeHours, p.Freshness.Stale)).ToList();
        var dailyP95 = aggregate.Daily.GroupBy(d => d.Key.Day).ToDictionary(g => g.Key, g => Percentile(g.Select(d => (d.Key.Duration, d.Value)).ToList(), 95));
        IReadOnlyList<NamedCount> topZero = [];
        if (scope.IsAdministrator)
        {
            // Read from the events (the rollups hold no query text) through the partial index of the events that have one. Searches in
            // another user's personal project are left out (their text is about that project).
            var hidden = scope.HiddenProjects.ToList();
            topZero = (await SearchQualityRollups.Searches(db)
                    .Where(u => u.Timestamp >= from && u.Timestamp < to && u.Success && u.ResultCount == 0 && u.Detail != null)
                    .Where(u => u.ProjectId == null || !hidden.Contains(u.ProjectId))
                    .GroupBy(u => u.Detail!.Trim().ToLower())
                    .Select(g => new { Query = g.Key, Count = g.LongCount() })
                    .OrderByDescending(g => g.Count).ThenBy(g => g.Query).Take(20).ToListAsync(cancellationToken))
                .Where(g => !string.IsNullOrWhiteSpace(g.Query)).Select(g => new NamedCount(g.Query, g.Count)).ToList();
        }
        var latency = aggregate.Latency.Select(l => (l.Key.Mode, l.Key.Channel, l.Key.Duration, Count: l.Value)).ToList();
        return new SearchQualityReport
        {
            PeriodDays = Math.Max(1, (int)Math.Round((to - from).TotalDays)),
            Searches = searches,
            Failures = searches - succeeded,
            ZeroResults = zero,
            ZeroResultPercent = Percent(zero, succeeded),
            LowConfidence = lowConfidence,
            LowConfidencePercent = Percent(lowConfidence, succeeded),
            Degraded = counts.Where(c => c.Degraded).Sum(c => c.Count),
            LatencyByMode = latency.GroupBy(l => l.Mode ?? "unknown").Select(g => Latency(g.Key, g.Select(l => (l.Duration, l.Count)).ToList()))
                .OrderByDescending(l => l.Requests).ThenBy(l => l.Name, StringComparer.Ordinal).ToList(),
            LatencyByChannel = latency.GroupBy(l => l.Channel).Select(g => Latency(g.Key, g.Select(l => (l.Duration, l.Count)).ToList()))
                .OrderByDescending(l => l.Requests).ThenBy(l => l.Name, StringComparer.Ordinal).ToList(),
            Days = counts.GroupBy(c => c.Day).OrderBy(g => g.Key).Select(g => new SearchQualityDay(DateOnly.FromDayNumber(g.Key), g.Sum(c => c.Count),
                g.Where(c => c.Success && c.Zero).Sum(c => c.Count), g.Where(c => c.LowConfidence).Sum(c => c.Count), g.Where(c => c.Degraded).Sum(c => c.Count),
                dailyP95.GetValueOrDefault(g.Key))).ToList(),
            RollupDays = rolledUntil - rolledFrom,
            QueryTextRecorded = recorded,
            TopZeroResultQueries = topZero,
            Freshness = freshness,
            ReferenceQueries = scope.IsAdministrator ? await SummaryAsync(cancellationToken) : null,
        };
    }

    /// <summary>
    /// The whole days of the range that are read from the rollups: covered, and after the oldest day that still has searches (the
    /// usage retention may have removed part of that day after it was rolled up). (0, 0) when none.
    /// </summary>
    private async Task<(int From, int Until)> RolledDaysAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (await SearchQualityRollups.CoverageAsync(db, cancellationToken) is not { } coverage) return (0, 0);
        var firstWhole = SearchQualityRollups.DayOf(from) + (SearchQualityRollups.StartOf(SearchQualityRollups.DayOf(from)) == from ? 0 : 1);
        var first = Math.Max(coverage.From, firstWhole);
        var until = Math.Min(coverage.Until, SearchQualityRollups.DayOf(to));
        if (first >= until) return (0, 0);
        if (await SearchQualityRollups.OldestDayAsync(db, cancellationToken) is not { } oldest) return (0, 0);
        first = Math.Max(first, oldest + 1);
        return first < until ? (first, until) : (0, 0);
    }

    /// <summary>The searches of [<paramref name="from"/>, <paramref name="to"/>) from the usage events (the raw computation).</summary>
    private async Task AddEventsAsync(Aggregate aggregate, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var events = SearchQualityRollups.Searches(db).Where(u => u.Timestamp >= from && u.Timestamp < to);
        var counts = await events
            .GroupBy(u => new { Day = UsageDbFunctions.UtcDayNumber(u.Timestamp), u.Success, Zero = u.ResultCount == 0, u.LowConfidence, u.Degraded })
            .Select(g => new { g.Key.Day, g.Key.Success, g.Key.Zero, g.Key.LowConfidence, g.Key.Degraded, Count = g.LongCount() })
            .ToListAsync(cancellationToken);
        var latency = await events.GroupBy(u => new { u.Mode, u.Channel, u.DurationMs })
            .Select(g => new { g.Key.Mode, g.Key.Channel, g.Key.DurationMs, Count = g.LongCount() })
            .ToListAsync(cancellationToken);
        var daily = await events
            .GroupBy(u => new
            {
                Day = UsageDbFunctions.UtcDayNumber(u.Timestamp),
                Duration = u.DurationMs < 100 ? u.DurationMs : u.DurationMs < 1000 ? u.DurationMs / 10 * 10 : u.DurationMs < 10000 ? u.DurationMs / 100 * 100 : u.DurationMs / 1000 * 1000,
            })
            .Select(g => new { g.Key.Day, g.Key.Duration, Count = g.LongCount() })
            .ToListAsync(cancellationToken);
        foreach (var c in counts) Aggregate.Add(aggregate.Counts, (c.Day, c.Success, c.Zero, c.LowConfidence, c.Degraded), c.Count);
        foreach (var l in latency) Aggregate.Add(aggregate.Latency, (l.Mode, l.Channel, l.DurationMs), l.Count);
        foreach (var d in daily) Aggregate.Add(aggregate.Daily, (d.Day, d.Duration), d.Count);
    }

    /// <summary>The searches of the days [<paramref name="from"/>, <paramref name="until"/>) from the daily rollups.</summary>
    private async Task AddRollupsAsync(Aggregate aggregate, int from, int until, CancellationToken cancellationToken)
    {
        var rows = await db.SearchQualityRollups.AsNoTracking().Where(r => r.Day >= from && r.Day < until)
            .Select(r => new { r.Day, r.Channel, r.Mode, r.Success, r.ZeroResults, r.LowConfidence, r.Degraded, r.Count, r.Durations })
            .ToListAsync(cancellationToken);
        foreach (var r in rows)
        {
            Aggregate.Add(aggregate.Counts, (r.Day, r.Success, r.ZeroResults, r.LowConfidence, r.Degraded), r.Count);
            var mode = r.Mode.Length == 0 ? null : r.Mode;
            SearchQualityRollups.Parse(r.Durations, (duration, count) =>
            {
                Aggregate.Add(aggregate.Latency, (mode, r.Channel, duration), count);
                Aggregate.Add(aggregate.Daily, (r.Day, RoundedDuration(duration)), count);
            });
        }
    }

    /// <summary>A duration rounded down to two significant digits (as the daily GROUP BY in SQL; durations are not negative).</summary>
    internal static int RoundedDuration(int duration) => duration switch
    {
        < 100 => duration,
        < 1000 => duration / 10 * 10,
        < 10000 => duration / 100 * 100,
        _ => duration / 1000 * 1000,
    };

    /// <summary>Counts by day and outcome, the latency histogram by mode and channel and the rounded daily histogram, merged from both sources.</summary>
    private sealed class Aggregate
    {
        public readonly Dictionary<(int Day, bool Success, bool Zero, bool LowConfidence, bool Degraded), long> Counts = [];
        public readonly Dictionary<(string? Mode, string Channel, int Duration), long> Latency = [];
        public readonly Dictionary<(int Day, int Duration), long> Daily = [];

        public static void Add<TKey>(Dictionary<TKey, long> target, TKey key, long count) where TKey : notnull =>
            System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(target, key, out _) += count;
    }

    /// <summary>Nearest-rank percentile of a duration histogram (duration, count).</summary>
    internal static double Percentile(IReadOnlyCollection<(int Duration, long Count)> histogram, double percentile)
    {
        var total = histogram.Sum(h => h.Count);
        if (total == 0) return 0;
        var rank = Math.Clamp((long)Math.Ceiling(total * percentile / 100) - 1, 0, total - 1);
        long seen = 0;
        foreach (var (duration, count) in histogram.OrderBy(h => h.Duration))
        {
            seen += count;
            if (seen > rank) return duration;
        }
        return histogram.Max(h => h.Duration);
    }

    private static LatencySummary Latency(string name, IReadOnlyCollection<(int Duration, long Count)> histogram)
    {
        var total = histogram.Sum(h => h.Count);
        var average = total == 0 ? 0 : Math.Round(histogram.Sum(h => (double)h.Duration * h.Count) / total, 1);
        return new LatencySummary(name, total, average, Percentile(histogram, 50), Percentile(histogram, 95));
    }

    public async Task<IReadOnlyList<ReferenceQueryResult>> ListReferenceQueriesAsync(CancellationToken cancellationToken) =>
        (await db.ReferenceQueries.AsNoTracking().OrderBy(q => q.Id).ToListAsync(cancellationToken)).Select(ToResult).ToList();

    public async Task<ReferenceQueryResult> AddReferenceQueryAsync(AccessScope scope, ReferenceQueryRequest request, CancellationToken cancellationToken)
    {
        var query = request.Query?.Trim() ?? "";
        var expected = request.ExpectedPath?.Trim().Replace('\\', '/') ?? "";
        var mode = string.IsNullOrWhiteSpace(request.Mode) ? SearchModes.Hybrid : request.Mode.Trim().ToLowerInvariant();
        if (query.Length is 0 or > 500) throw new ArgumentException("The query must contain 1-500 characters.");
        if (expected.Length is 0 or > 512) throw new ArgumentException("The expected path must contain 1-512 characters.");
        if (!SearchModes.IsValid(mode)) throw new ArgumentException("Mode must be hybrid, keyword or semantic.");
        if (request.ProjectId is { } project && !scope.CanRead(project)) throw new NotFoundException($"Project '{project}' was not found or you do not have access to it.");
        if (await db.ReferenceQueries.CountAsync(cancellationToken) >= MaxReferenceQueries)
            throw new InvalidOperationException($"At most {MaxReferenceQueries} reference queries are supported.");
        var entity = new ReferenceQuery { Query = query, ExpectedPath = expected, ProjectId = request.ProjectId, Mode = mode, CreatedBy = scope.DisplayName };
        db.ReferenceQueries.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return ToResult(entity);
    }

    public async Task<bool> DeleteReferenceQueryAsync(long id, CancellationToken cancellationToken)
    {
        var entity = await db.ReferenceQueries.FirstOrDefaultAsync(q => q.Id == id, cancellationToken);
        if (entity is null) return false;
        db.ReferenceQueries.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Runs every reference query (top 10 results) with the caller's permissions and stores rank and latency.</summary>
    public async Task<ReferenceEvaluationSummary> EvaluateAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var queries = await db.ReferenceQueries.OrderBy(q => q.Id).ToListAsync(cancellationToken);
        var evaluationScope = scope with { Channel = EvaluationChannel };
        foreach (var reference in queries)
        {
            var stopwatch = Stopwatch.StartNew();
            int? rank = null;
            try
            {
                var response = await search.SearchAsync(evaluationScope, new SearchRequest
                {
                    Query = reference.Query, Mode = reference.Mode, Projects = reference.ProjectId is null ? null : [reference.ProjectId], PageSize = 10,
                    IncludeRelatedEntities = false,
                }, cancellationToken);
                for (var i = 0; i < response.Results.Count; i++)
                {
                    var item = response.Results[i];
                    if (Matches(item.Path, reference.ExpectedPath) || Matches(item.Source + "/" + item.Path, reference.ExpectedPath)) { rank = i + 1; break; }
                }
            }
            catch (ArgumentException)
            {
                rank = null;
            }
            reference.LastRank = rank;
            reference.LastLatencyMs = (int)stopwatch.ElapsedMilliseconds;
            reference.LastEvaluatedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(cancellationToken);
        var summary = await SummaryAsync(cancellationToken);
        if (audit is not null)
            await audit.WriteAsync(new Core.Auditing.AuditEvent
            {
                Action = "reference-query.evaluated", Target = "reference queries",
                Details = FormattableString.Invariant($"queries: {summary.Evaluated}; hit@1: {summary.HitAt1Percent:0.#}%; hit@10: {summary.HitAt10Percent:0.#}%"),
            }, cancellationToken);
        return summary;
    }

    private async Task<ReferenceEvaluationSummary> SummaryAsync(CancellationToken cancellationToken)
    {
        var items = await ListReferenceQueriesAsync(cancellationToken);
        var evaluated = items.Where(i => i.LastEvaluatedAt is not null).ToList();
        return new ReferenceEvaluationSummary
        {
            Queries = items.Count,
            Evaluated = evaluated.Count,
            HitAt1Percent = Percent(evaluated.Count(i => i.LastRank is 1), evaluated.Count),
            HitAt3Percent = Percent(evaluated.Count(i => i.LastRank is <= 3), evaluated.Count),
            HitAt10Percent = Percent(evaluated.Count(i => i.LastRank is <= 10), evaluated.Count),
            MeanReciprocalRank = evaluated.Count == 0 ? 0 : Math.Round(evaluated.Average(i => i.LastRank is { } r ? 1.0 / r : 0), 3),
            AverageLatencyMs = evaluated.Count == 0 ? 0 : Math.Round(evaluated.Average(i => i.LastLatencyMs ?? 0), 1),
            Items = items,
        };
    }

    private static bool Matches(string path, string expected) =>
        path.Replace('\\', '/').StartsWith(expected, StringComparison.OrdinalIgnoreCase);

    private static ReferenceQueryResult ToResult(ReferenceQuery q) =>
        new(q.Id, q.Query, q.ProjectId, q.ExpectedPath, q.Mode, q.LastEvaluatedAt, q.LastRank, q.LastLatencyMs);

    private static double Percent(long part, long total) => total == 0 ? 0 : Math.Round(100.0 * part / total, 2);
}
