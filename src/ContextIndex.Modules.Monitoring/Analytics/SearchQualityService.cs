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
public sealed class SearchQualityService(IMonitoringDb db, SearchService search, IndexingAnalyticsService indexing, ISettingsStore settings)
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
    /// The report of [<paramref name="from"/>, <paramref name="to"/>) (at most <see cref="TimeRange.MaxDays"/> days). Aggregated in the
    /// database with GROUP BY queries whose result size depends on days, channels, modes and distinct durations, never on the
    /// number of searches: a year of searches is read without loading them. Latency percentiles by mode and channel are exact;
    /// the daily 95th percentile uses durations rounded to two significant digits (at most 10 % off).
    /// </summary>
    public async Task<SearchQualityReport> GetAsync(AccessScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (from >= to) throw new ArgumentException("'from' must be before 'to'.");
        if (to - from > TimeSpan.FromDays(TimeRange.MaxDays)) throw new ArgumentException($"The time range is limited to {TimeRange.MaxDays} days.");
        var events = db.UsageEvents.AsNoTracking()
            .Where(u => u.Operation == "search" && u.Timestamp >= from && u.Timestamp < to && u.Channel != EvaluationChannel);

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

        var searches = counts.Sum(c => c.Count);
        var succeeded = counts.Where(c => c.Success).Sum(c => c.Count);
        var zero = counts.Where(c => c.Success && c.Zero).Sum(c => c.Count);
        var lowConfidence = counts.Where(c => c.Success && c.LowConfidence).Sum(c => c.Count);
        var recorded = (await settings.GetAsync(cancellationToken)).RecordQueryText;
        var freshness = (await indexing.GetManyAsync(scope, null, 0, cancellationToken))
            .Select(p => new ProjectFreshnessItem(p.ProjectId, p.Freshness.LastSuccessfulIndex, p.Freshness.AgeHours, p.Freshness.Stale)).ToList();
        var dailyP95 = daily.GroupBy(d => d.Day).ToDictionary(g => g.Key, g => Percentile(g.Select(d => (d.Duration, d.Count)).ToList(), 95));
        IReadOnlyList<NamedCount> topZero = [];
        if (scope.IsAdministrator)
        {
            topZero = (await events.Where(u => u.Success && u.ResultCount == 0 && u.Detail != null)
                    .GroupBy(u => u.Detail!.Trim().ToLower())
                    .Select(g => new { Query = g.Key, Count = g.LongCount() })
                    .OrderByDescending(g => g.Count).Take(20).ToListAsync(cancellationToken))
                .Where(g => !string.IsNullOrWhiteSpace(g.Query)).Select(g => new NamedCount(g.Query, g.Count)).ToList();
        }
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
            LatencyByMode = latency.GroupBy(l => l.Mode ?? "unknown").Select(g => Latency(g.Key, g.Select(l => (l.DurationMs, l.Count)).ToList()))
                .OrderByDescending(l => l.Requests).ToList(),
            LatencyByChannel = latency.GroupBy(l => l.Channel).Select(g => Latency(g.Key, g.Select(l => (l.DurationMs, l.Count)).ToList()))
                .OrderByDescending(l => l.Requests).ToList(),
            Days = counts.GroupBy(c => c.Day).OrderBy(g => g.Key).Select(g => new SearchQualityDay(DateOnly.FromDayNumber(g.Key), g.Sum(c => c.Count),
                g.Where(c => c.Success && c.Zero).Sum(c => c.Count), g.Where(c => c.LowConfidence).Sum(c => c.Count), g.Where(c => c.Degraded).Sum(c => c.Count),
                dailyP95.GetValueOrDefault(g.Key))).ToList(),
            QueryTextRecorded = recorded,
            TopZeroResultQueries = topZero,
            Freshness = freshness,
            ReferenceQueries = scope.IsAdministrator ? await SummaryAsync(cancellationToken) : null,
        };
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
        return await SummaryAsync(cancellationToken);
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
