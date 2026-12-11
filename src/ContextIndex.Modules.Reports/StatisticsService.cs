// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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
    private static readonly IReadOnlySet<string> CodeKinds = ContextIndex.Core.Text.SourceLanguages.CodeKinds;

    public Task<DashboardStatistics> GetAsync(AccessScope scope, string? projectId, int periodDays, CancellationToken cancellationToken) =>
        GetAsync(scope, projectId, periodDays, includeUsageBreakdown: true, cancellationToken);

    /// <param name="includeUsageBreakdown">
    /// Compute <see cref="DashboardStatistics.RequestsByChannel"/>, <see cref="DashboardStatistics.McpByOperation"/> and
    /// <see cref="DashboardStatistics.SearchesPerDay"/> (reports). The overview does not show them and skips those queries (they stay empty).
    /// </param>
    /// <remarks>
    /// Every figure is aggregated in the database (GROUP BY / MAX / COUNT): the rows read depend on the number of projects,
    /// statuses, channels, operations, distinct durations and days, not on the length of the usage or indexing history.
    /// </remarks>
    public async Task<DashboardStatistics> GetAsync(AccessScope scope, string? projectId, int periodDays, bool includeUsageBreakdown, CancellationToken cancellationToken)
    {
        periodDays = Math.Clamp(periodDays, 1, 365);
        var since = DateTimeOffset.UtcNow.AddDays(-periodDays);
        var projects = await projectsDb.Projects.AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var readable = projects.Where(p => scope.CanRead(p.Id) && (projectId is null || p.Id == projectId)).ToList();
        if (projectId is not null && readable.Count == 0) throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        var ids = readable.Select(p => p.Id).ToList();
        var stats = (await reader.GetStatisticsAsync(ids, cancellationToken)).ToDictionary(s => s.ProjectId);
        // Runs of the period by project and status, and per project the latest finished run's status and last success.
        var periodRuns = await indexingDb.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId) && r.QueuedAt >= since)
            .GroupBy(r => new { r.ProjectId, r.Status }).Select(g => new { g.Key.ProjectId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var latest = (await indexingDb.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId) && r.FinishedAt != null)
            .GroupBy(r => r.ProjectId)
            .Select(g => new
            {
                ProjectId = g.Key,
                LastStatus = g.OrderByDescending(r => r.FinishedAt).Select(r => r.Status).First(),
                LastSuccess = g.Where(r => r.Status == IndexRunStatus.Succeeded || r.Status == IndexRunStatus.CompletedWithErrors).Max(r => r.FinishedAt),
            })
            .ToListAsync(cancellationToken)).ToDictionary(l => l.ProjectId);
        var errorCounts = await indexingDb.IndexDiagnostics.AsNoTracking()
            .Where(d => ids.Contains(d.ProjectId) && d.Severity == DiagnosticSeverity.Error && d.CreatedAt >= since)
            .GroupBy(d => d.ProjectId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);

        var rows = readable.Select(p =>
        {
            stats.TryGetValue(p.Id, out var s);
            latest.TryGetValue(p.Id, out var last);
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
                LastSuccessfulIndex = last?.LastSuccess,
                LastRunStatus = last?.LastStatus.ToString(),
                FailedRuns = periodRuns.Where(r => r.ProjectId == p.Id && r.Status == IndexRunStatus.Failed).Sum(r => r.Count),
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
        var usage = await UsageAggregation.ComputeAsync(usageQuery, includeUsageBreakdown, cancellationToken);
        var storage = await reader.GetStorageInfoAsync(cancellationToken);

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
            RunsInPeriod = periodRuns.Sum(r => r.Count),
            FailedRunsInPeriod = periodRuns.Where(r => r.Status == IndexRunStatus.Failed).Sum(r => r.Count),
            FileErrorsInPeriod = rows.Sum(r => r.FileErrors),
            RunsByStatus = periodRuns.GroupBy(r => r.Status.ToString()).Select(g => new CountItem(g.Key, g.Sum(r => r.Count)))
                .OrderByDescending(c => c.Count).ThenBy(c => c.Name, StringComparer.Ordinal).ToList(),
            LastSuccessfulIndex = rows.Max(r => r.LastSuccessfulIndex),
            SearchRequests = usage.SearchRequests,
            SearchAverageMs = usage.SearchAverageMs,
            SearchP95Ms = usage.SearchP95Ms,
            McpRequests = usage.McpRequests,
            McpByOperation = usage.McpByOperation,
            RequestsByChannel = usage.RequestsByChannel,
            SearchesPerDay = usage.SearchesPerDay,
            DatabaseSizeBytes = storage.DatabaseSizeBytes,
            StorageProvider = storage.Provider,
            // The description names the database file/server; it is only shown to administrators.
            StorageDescription = scope.IsAdministrator ? storage.Description : storage.Provider,
        };
    }
}
