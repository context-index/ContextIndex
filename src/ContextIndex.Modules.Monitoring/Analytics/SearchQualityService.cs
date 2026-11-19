using System.Diagnostics;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Monitoring.Telemetry;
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

    public async Task<SearchQualityReport> GetAsync(AccessScope scope, int days, CancellationToken cancellationToken)
    {
        days = Math.Clamp(days, 1, 365);
        var since = DateTimeOffset.UtcNow.AddDays(-days);
        var events = await db.UsageEvents.AsNoTracking()
            .Where(u => u.Operation == "search" && u.Timestamp >= since && u.Channel != EvaluationChannel)
            .OrderByDescending(u => u.Id).Take(500_000)
            .Select(u => new { u.Timestamp, u.Channel, u.Mode, u.DurationMs, u.ResultCount, u.Success, u.LowConfidence, u.Degraded, u.Detail })
            .ToListAsync(cancellationToken);
        var succeeded = events.Where(e => e.Success).ToList();
        var zero = succeeded.Where(e => e.ResultCount == 0).ToList();
        var recorded = (await settings.GetAsync(cancellationToken)).RecordQueryText;
        var freshness = (await indexing.GetManyAsync(scope, null, 0, cancellationToken))
            .Select(p => new ProjectFreshnessItem(p.ProjectId, p.Freshness.LastSuccessfulIndex, p.Freshness.AgeHours, p.Freshness.Stale)).ToList();
        return new SearchQualityReport
        {
            PeriodDays = days,
            Searches = events.Count,
            Failures = events.Count - succeeded.Count,
            ZeroResults = zero.Count,
            ZeroResultPercent = Percent(zero.Count, succeeded.Count),
            LowConfidence = succeeded.Count(e => e.LowConfidence),
            LowConfidencePercent = Percent(succeeded.Count(e => e.LowConfidence), succeeded.Count),
            Degraded = events.Count(e => e.Degraded),
            LatencyByMode = events.GroupBy(e => e.Mode ?? "unknown").Select(g => Latency(g.Key, g.Select(e => e.DurationMs))).OrderByDescending(l => l.Requests).ToList(),
            LatencyByChannel = events.GroupBy(e => e.Channel).Select(g => Latency(g.Key, g.Select(e => e.DurationMs))).OrderByDescending(l => l.Requests).ToList(),
            Days = events.GroupBy(e => DateOnly.FromDateTime(e.Timestamp.UtcDateTime)).OrderBy(g => g.Key).Select(g => new SearchQualityDay(g.Key, g.Count(),
                g.Count(e => e.Success && e.ResultCount == 0), g.Count(e => e.LowConfidence), g.Count(e => e.Degraded), Latency("", g.Select(e => e.DurationMs)).P95Ms)).ToList(),
            QueryTextRecorded = recorded,
            TopZeroResultQueries = scope.IsAdministrator
                ? zero.Where(e => !string.IsNullOrWhiteSpace(e.Detail)).GroupBy(e => e.Detail!.Trim().ToLowerInvariant())
                    .Select(g => new NamedCount(g.Key, g.Count())).OrderByDescending(g => g.Count).Take(20).ToList()
                : [],
            Freshness = freshness,
            ReferenceQueries = scope.IsAdministrator ? await SummaryAsync(cancellationToken) : null,
        };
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

    private static LatencySummary Latency(string name, IEnumerable<int> durations)
    {
        var histogram = new LatencyHistogram();
        long count = 0;
        double sum = 0;
        foreach (var d in durations)
        {
            histogram.Add(d);
            sum += d;
            count++;
        }
        return new LatencySummary(name, count, count == 0 ? 0 : Math.Round(sum / count, 1), histogram.Percentile(50), histogram.Percentile(95));
    }

    private static double Percent(long part, long total) => total == 0 ? 0 : Math.Round(100.0 * part / total, 2);
}
