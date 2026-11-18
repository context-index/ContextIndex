using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Reports;

public sealed record CountItem(string Name, long Count);

public sealed record DailyPoint(DateOnly Day, long Count, double AverageMs);

public sealed record ProjectStatisticsRow
{
    public required string ProjectId { get; init; }
    public required string Name { get; init; }
    public bool Enabled { get; init; }
    public long Documents { get; init; }
    public long MarkdownDocuments { get; init; }
    public long SourceCodeFiles { get; init; }
    public long Chunks { get; init; }
    public long Entities { get; init; }
    public long Relations { get; init; }
    public long UnresolvedRelations { get; init; }
    public long EmbeddedChunks { get; init; }
    public double EmbeddingCoverage { get; init; }
    public long ContentBytes { get; init; }
    public DateTimeOffset? LastSuccessfulIndex { get; init; }
    public string? LastRunStatus { get; init; }
    public int FailedRuns { get; init; }
    public int FileErrors { get; init; }
}

public sealed record DashboardStatistics
{
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
    public int PeriodDays { get; init; }
    public string? ProjectFilter { get; init; }
    public int Projects { get; init; }
    public long Documents { get; init; }
    public long MarkdownDocuments { get; init; }
    public long SourceCodeFiles { get; init; }
    public long Chunks { get; init; }
    public long Entities { get; init; }
    public long Relations { get; init; }
    public long UnresolvedRelations { get; init; }
    public long EmbeddedChunks { get; init; }
    public long Sections { get; init; }
    public IReadOnlyList<CountItem> DocumentsByKind { get; init; } = [];
    public IReadOnlyList<CountItem> EntitiesByKind { get; init; } = [];
    public IReadOnlyList<CountItem> RelationsByCertainty { get; init; } = [];
    public IReadOnlyList<CountItem> EmbeddingsByModel { get; init; } = [];
    public IReadOnlyList<ProjectStatisticsRow> PerProject { get; init; } = [];
    public int RunsInPeriod { get; init; }
    public int FailedRunsInPeriod { get; init; }
    public int FileErrorsInPeriod { get; init; }
    public IReadOnlyList<CountItem> RunsByStatus { get; init; } = [];
    public DateTimeOffset? LastSuccessfulIndex { get; init; }
    public long SearchRequests { get; init; }
    public double SearchAverageMs { get; init; }
    public double SearchP95Ms { get; init; }
    public long McpRequests { get; init; }
    public IReadOnlyList<CountItem> McpByOperation { get; init; } = [];
    public IReadOnlyList<CountItem> RequestsByChannel { get; init; } = [];
    public IReadOnlyList<DailyPoint> SearchesPerDay { get; init; } = [];
    public long? DatabaseSizeBytes { get; init; }
    public string StorageProvider { get; init; } = "";
    public string StorageDescription { get; init; } = "";
}

/// <summary>Aggregates knowledge, indexing and usage statistics for the dashboard and reports (project-filterable).</summary>
public sealed class StatisticsService(IKnowledgeIndexReader reader, IProjectsDb projectsDb, IIndexingDb indexingDb, IReportsDb reportsDb)
{
    private static readonly HashSet<string> CodeKinds = new(StringComparer.Ordinal) { "csharp", "sql", "dart" };

    public async Task<DashboardStatistics> GetAsync(AccessScope scope, string? projectId, int periodDays, CancellationToken cancellationToken)
    {
        periodDays = Math.Clamp(periodDays, 1, 365);
        var since = DateTimeOffset.UtcNow.AddDays(-periodDays);
        var projects = await projectsDb.Projects.AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var readable = projects.Where(p => scope.CanRead(p.Id) && (projectId is null || p.Id == projectId)).ToList();
        if (projectId is not null && readable.Count == 0) throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        var ids = readable.Select(p => p.Id).ToList();
        var stats = (await reader.GetStatisticsAsync(ids, cancellationToken)).ToDictionary(s => s.ProjectId);
        var runs = await indexingDb.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId)).ToListAsync(cancellationToken);
        var errorCounts = await indexingDb.IndexDiagnostics.AsNoTracking()
            .Where(d => ids.Contains(d.ProjectId) && d.Severity == DiagnosticSeverity.Error && d.CreatedAt >= since)
            .GroupBy(d => d.ProjectId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);

        var rows = readable.Select(p =>
        {
            stats.TryGetValue(p.Id, out var s);
            var projectRuns = runs.Where(r => r.ProjectId == p.Id).ToList();
            var lastOk = projectRuns.Where(r => r.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors)
                .OrderByDescending(r => r.FinishedAt).FirstOrDefault();
            var last = projectRuns.Where(r => r.FinishedAt is not null).OrderByDescending(r => r.FinishedAt).FirstOrDefault();
            var byKind = s?.DocumentsByKind ?? [];
            return new ProjectStatisticsRow
            {
                ProjectId = p.Id, Name = p.Name, Enabled = p.Enabled,
                Documents = s?.Documents ?? 0,
                MarkdownDocuments = byKind.Where(k => k.Key == "markdown").Sum(k => k.Count),
                SourceCodeFiles = byKind.Where(k => CodeKinds.Contains(k.Key)).Sum(k => k.Count),
                Chunks = s?.Chunks ?? 0, Entities = s?.Entities ?? 0, Relations = s?.Relations ?? 0,
                UnresolvedRelations = s?.UnresolvedRelations ?? 0, EmbeddedChunks = s?.EmbeddedChunks ?? 0,
                EmbeddingCoverage = s is { Chunks: > 0 } ? Math.Round(100.0 * s.EmbeddedChunks / s.Chunks, 1) : 0,
                ContentBytes = s?.ContentBytes ?? 0,
                LastSuccessfulIndex = lastOk?.FinishedAt,
                LastRunStatus = last?.Status.ToString(),
                FailedRuns = projectRuns.Count(r => r.Status == IndexRunStatus.Failed && r.QueuedAt >= since),
                FileErrors = errorCounts.FirstOrDefault(e => e.Key == p.Id)?.Count ?? 0,
            };
        }).ToList();

        static IReadOnlyList<CountItem> Merge(IEnumerable<IReadOnlyList<CountByKey>> lists) => lists.SelectMany(l => l)
            .GroupBy(c => c.Key).Select(g => new CountItem(g.Key, g.Sum(c => c.Count))).OrderByDescending(c => c.Count).ThenBy(c => c.Name).ToList();

        var usageQuery = reportsDb.UsageEvents.AsNoTracking().Where(u => u.Timestamp >= since);
        if (projectId is not null) usageQuery = usageQuery.Where(u => u.ProjectId == projectId);
        else if (!scope.IsAdministrator)
        {
            // Without a project filter, non-administrators only see usage of projects they can read and their own activity.
            var userId = scope.UserId;
            usageQuery = usageQuery.Where(u => (u.ProjectId != null && ids.Contains(u.ProjectId)) || (userId != null && u.UserId == userId));
        }
        var usage = await usageQuery.OrderByDescending(u => u.Id).Take(200_000)
            .Select(u => new { u.Timestamp, u.Channel, u.Operation, u.DurationMs }).ToListAsync(cancellationToken);
        var searches = usage.Where(u => u.Operation == "search").ToList();
        var durations = searches.Select(s => s.DurationMs).Order().ToArray();
        var storage = await reader.GetStorageInfoAsync(cancellationToken);
        var periodRuns = runs.Where(r => r.QueuedAt >= since).ToList();

        return new DashboardStatistics
        {
            PeriodDays = periodDays,
            ProjectFilter = projectId,
            Projects = readable.Count,
            Documents = rows.Sum(r => r.Documents),
            MarkdownDocuments = rows.Sum(r => r.MarkdownDocuments),
            SourceCodeFiles = rows.Sum(r => r.SourceCodeFiles),
            Chunks = rows.Sum(r => r.Chunks),
            Entities = rows.Sum(r => r.Entities),
            Relations = rows.Sum(r => r.Relations),
            UnresolvedRelations = rows.Sum(r => r.UnresolvedRelations),
            EmbeddedChunks = rows.Sum(r => r.EmbeddedChunks),
            Sections = stats.Values.Sum(s => s.Sections),
            DocumentsByKind = Merge(stats.Values.Select(s => s.DocumentsByKind)),
            EntitiesByKind = Merge(stats.Values.Select(s => s.EntitiesByKind)),
            RelationsByCertainty = Merge(stats.Values.Select(s => s.RelationsByCertainty)),
            EmbeddingsByModel = Merge(stats.Values.Select(s => s.EmbeddingsByModel)),
            PerProject = rows,
            RunsInPeriod = periodRuns.Count,
            FailedRunsInPeriod = periodRuns.Count(r => r.Status == IndexRunStatus.Failed),
            FileErrorsInPeriod = rows.Sum(r => r.FileErrors),
            RunsByStatus = periodRuns.GroupBy(r => r.Status.ToString()).Select(g => new CountItem(g.Key, g.Count())).OrderByDescending(c => c.Count).ToList(),
            LastSuccessfulIndex = rows.Max(r => r.LastSuccessfulIndex),
            SearchRequests = searches.Count,
            SearchAverageMs = searches.Count == 0 ? 0 : Math.Round(searches.Average(s => s.DurationMs), 1),
            SearchP95Ms = durations.Length == 0 ? 0 : durations[Math.Min(durations.Length - 1, (int)Math.Ceiling(durations.Length * 0.95) - 1)],
            McpRequests = usage.Count(u => u.Channel == "mcp" && u.Operation.StartsWith("tool:", StringComparison.Ordinal)),
            McpByOperation = usage.Where(u => u.Channel == "mcp" && u.Operation.StartsWith("tool:", StringComparison.Ordinal)).GroupBy(u => u.Operation[5..]).Select(g => new CountItem(g.Key, g.Count())).OrderByDescending(c => c.Count).ToList(),
            RequestsByChannel = usage.GroupBy(u => u.Channel).Select(g => new CountItem(g.Key, g.Count())).OrderByDescending(c => c.Count).ToList(),
            SearchesPerDay = searches.GroupBy(s => DateOnly.FromDateTime(s.Timestamp.UtcDateTime))
                .Select(g => new DailyPoint(g.Key, g.Count(), Math.Round(g.Average(x => x.DurationMs), 1))).OrderBy(p => p.Day).ToList(),
            DatabaseSizeBytes = storage.DatabaseSizeBytes,
            StorageProvider = storage.Provider,
            // The description names the database file/server; it is only shown to administrators.
            StorageDescription = scope.IsAdministrator ? storage.Description : storage.Provider,
        };
    }
}
