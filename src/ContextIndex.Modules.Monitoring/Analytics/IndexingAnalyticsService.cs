// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Analytics;

public sealed record ProjectFileCounts
{
    /// <summary>Files found by the last completed scan.</summary>
    public int Registered { get; init; }
    /// <summary>Documents in the index.</summary>
    public long Indexed { get; init; }
    public long DocumentationFiles { get; init; }
    public long CodeFiles { get; init; }
    public long OtherFiles { get; init; }
    /// <summary>Binary/generated files skipped by the last run.</summary>
    public int Unsupported { get; init; }
    /// <summary>Files that failed in the last run (retried by the next run).</summary>
    public int Failed { get; init; }
    public long PendingEmbeddings { get; init; }
}

public sealed record ProjectContentStatistics
{
    public long ContentBytes { get; init; }
    public long Chunks { get; init; }
    public long EmbeddedChunks { get; init; }
    public double EmbeddingCoveragePercent { get; init; }
    public long Entities { get; init; }
    public long Relations { get; init; }
    public long UnresolvedRelations { get; init; }
    public long Sections { get; init; }
    public IReadOnlyList<NamedCount> DocumentsByKind { get; init; } = [];
    public IReadOnlyList<NamedCount> EntitiesByKind { get; init; } = [];
}

public sealed record ProjectDurations
{
    public double? LastRunSeconds { get; init; }
    public double? LastFullRebuildSeconds { get; init; }
    public double? AverageFullRebuildSeconds { get; init; }
    public double? AverageIncrementalSeconds { get; init; }
    public double? AverageQueueWaitSeconds { get; init; }
    /// <summary>Changed files per second (runs that processed files).</summary>
    public double? FilesPerSecond { get; init; }
    /// <summary>Megabytes read per second of read time.</summary>
    public double? ReadMegabytesPerSecond { get; init; }
    public double? EmbeddingsPerSecond { get; init; }
}

public sealed record ProjectFreshness
{
    public DateTimeOffset? LastSuccessfulIndex { get; init; }
    public double? AgeHours { get; init; }
    public bool Stale { get; init; }
    public string? LastRunStatus { get; init; }
    public bool Running { get; init; }
    public int QueuedRuns { get; init; }
    public IndexProgress? Progress { get; init; }
    /// <summary>
    /// The last run that ended with every stage bar: its snapshot in this process, otherwise from the stages stored with it (after a
    /// restart); null when no run ended.
    /// </summary>
    public IndexProgress? LastRun { get; init; }
    public string EffectiveIndexingMode { get; init; } = "";
}

public sealed record ProjectEmbeddingInfo(string? ProfileId, string? Provider, string? Model, int? Dimensions, string? ModelKey, bool UsesDefault, bool Enabled);

public sealed record ReindexEstimate(long Documents, long Chunks, long ContentBytes, double? EstimatedSeconds, string Basis);

public sealed record RunPerformancePoint(Guid RunId, DateTimeOffset QueuedAt, DateTimeOffset? StartedAt, double? DurationSeconds, bool FullRebuild, string Status,
    string Trigger, int FilesDiscovered, int FilesChanged, int FilesFailed, int ChunksEmbedded, IndexRunTimings? Timings);

public sealed record ProjectIndexingAnalytics
{
    public required string ProjectId { get; init; }
    public required string Name { get; init; }
    public bool Enabled { get; init; }
    public required ProjectFileCounts Files { get; init; }
    public required ProjectContentStatistics Content { get; init; }
    public required ProjectDurations Durations { get; init; }
    public required ProjectFreshness Freshness { get; init; }
    public required ProjectEmbeddingInfo Embedding { get; init; }
    public required ReindexEstimate Reindex { get; init; }
    public IReadOnlyList<RunPerformancePoint> History { get; init; } = [];
}

/// <summary>Per-project indexing statistics, freshness, performance history and reindex estimates (project read permission).</summary>
public sealed class IndexingAnalyticsService(
    IProjectsDb projectsDb,
    IMonitoringDb db,
    IKnowledgeIndexReader reader,
    IEmbeddingProfileStore profiles,
    ISettingsStore systemSettings,
    IMonitoringSettingsStore monitoringSettings,
    IIndexProgressTracker progress,
    IIndexingCoordinator? coordinator = null)
{
    /// <summary>Programming, script and build languages (C#, SQL, Dart and the languages of the generic code analyzer).</summary>
    internal static readonly IReadOnlySet<string> CodeKinds = ContextIndex.Core.Text.SourceLanguages.CodeKinds;
    internal static readonly HashSet<string> DocumentationKinds = new(StringComparer.Ordinal) { "markdown", "text", "html", "svg", "mermaid" };

    public async Task<ProjectIndexingAnalytics> GetAsync(AccessScope scope, string projectId, int historyLimit, CancellationToken cancellationToken)
    {
        var list = await GetManyAsync(scope, [projectId], historyLimit, cancellationToken);
        return list.Count == 1 ? list[0] : throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
    }

    /// <summary>All readable projects (or the given ones).</summary>
    public Task<IReadOnlyList<ProjectIndexingAnalytics>> GetManyAsync(AccessScope scope, IReadOnlyCollection<string>? projectIds, int historyLimit,
        CancellationToken cancellationToken) =>
        GetManyAsync(scope, projectIds, historyLimit, wholeHistory: false, cancellationToken);

    /// <param name="wholeHistory">
    /// True: every run of the projects is read and counted in memory (the previous computation, the reference the windowed reads are
    /// compared with in tests). False: only the runs the figures use (<see cref="LoadRunsAsync"/>).
    /// </param>
    internal async Task<IReadOnlyList<ProjectIndexingAnalytics>> GetManyAsync(AccessScope scope, IReadOnlyCollection<string>? projectIds, int historyLimit,
        bool wholeHistory, CancellationToken cancellationToken)
    {
        var projects = await projectsDb.Projects.AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var readable = projects.Where(p => scope.CanRead(p.Id) && (projectIds is null || projectIds.Contains(p.Id, StringComparer.OrdinalIgnoreCase))).ToList();
        if (readable.Count == 0) return [];
        var ids = readable.Select(p => p.Id).ToList();
        var stats = (await reader.GetStatisticsAsync(ids, cancellationToken)).ToDictionary(s => s.ProjectId);
        var (runs, runCounts) = wholeHistory ? await LoadAllRunsAsync(ids, cancellationToken) : await LoadRunsAsync(ids, historyLimit, cancellationToken);
        var settings = await systemSettings.GetAsync(cancellationToken);
        var monitoring = await monitoringSettings.GetAsync(cancellationToken);
        var allProfiles = await profiles.ListAsync(cancellationToken);
        var defaultProfile = allProfiles.FirstOrDefault(p => p.IsDefault && p.Enabled);
        var now = DateTimeOffset.UtcNow;
        return readable.Select(project =>
        {
            stats.TryGetValue(project.Id, out var s);
            var projectRuns = runs.Where(r => r.ProjectId == project.Id).OrderByDescending(r => r.QueuedAt).ToList();
            var finished = projectRuns.Where(r => r.FinishedAt is not null && r.StartedAt is not null).ToList();
            var completed = finished.Where(r => r.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors).ToList();
            var lastCompleted = completed.FirstOrDefault();
            var lastFinished = finished.FirstOrDefault();
            var full = completed.Where(r => r.FullRebuild).ToList();
            var incremental = completed.Where(r => !r.FullRebuild).Take(20).ToList();
            var withFiles = completed.Where(r => r.FilesAdded + r.FilesChanged + r.FilesRenamed > 0).Take(20).ToList();
            var withReads = completed.Where(r => r.ReadMs > 0 && r.BytesRead > 0).Take(20).ToList();
            var withEmbeddings = completed.Where(r => r.EmbedMs > 0 && r.ChunksEmbedded > 0).Take(20).ToList();
            var byKind = s?.DocumentsByKind ?? [];
            var mode = IndexingCoordinator.EffectiveMode(project, settings);
            var profile = project.EmbeddingProfileId is null ? defaultProfile : allProfiles.FirstOrDefault(p => p.Id == project.EmbeddingProfileId);
            var age = lastCompleted?.FinishedAt is { } at ? (now - at).TotalHours : (double?)null;
            var filesPerSecond = withFiles.Count == 0 ? (double?)null
                : withFiles.Sum(r => r.FilesAdded + r.FilesChanged + r.FilesRenamed) / Math.Max(0.001, withFiles.Sum(r => r.Duration!.Value.TotalSeconds));
            var embeddingsPerSecond = withEmbeddings.Count == 0 ? (double?)null
                : withEmbeddings.Sum(r => (double)r.ChunksEmbedded) / Math.Max(0.001, withEmbeddings.Sum(r => r.EmbedMs) / 1000.0);
            return new ProjectIndexingAnalytics
            {
                ProjectId = project.Id, Name = project.Name, Enabled = project.Enabled,
                Files = new ProjectFileCounts
                {
                    Registered = lastCompleted?.FilesDiscovered ?? 0,
                    Indexed = s?.Documents ?? 0,
                    DocumentationFiles = byKind.Where(k => DocumentationKinds.Contains(k.Key)).Sum(k => k.Count),
                    CodeFiles = byKind.Where(k => CodeKinds.Contains(k.Key)).Sum(k => k.Count),
                    OtherFiles = byKind.Where(k => !CodeKinds.Contains(k.Key) && !DocumentationKinds.Contains(k.Key)).Sum(k => k.Count),
                    Unsupported = lastCompleted?.FilesSkipped ?? 0,
                    Failed = lastFinished?.FilesFailed ?? 0,
                    PendingEmbeddings = profile is { Enabled: true } && s is not null ? Math.Max(0, s.Chunks - s.EmbeddedChunks) : 0,
                },
                Content = new ProjectContentStatistics
                {
                    ContentBytes = s?.ContentBytes ?? 0, Chunks = s?.Chunks ?? 0, EmbeddedChunks = s?.EmbeddedChunks ?? 0,
                    EmbeddingCoveragePercent = s is { Chunks: > 0 } ? Math.Round(100.0 * s.EmbeddedChunks / s.Chunks, 1) : 0,
                    Entities = s?.Entities ?? 0, Relations = s?.Relations ?? 0, UnresolvedRelations = s?.UnresolvedRelations ?? 0, Sections = s?.Sections ?? 0,
                    DocumentsByKind = byKind.Select(k => new NamedCount(k.Key, k.Count)).OrderByDescending(k => k.Count).ToList(),
                    EntitiesByKind = (s?.EntitiesByKind ?? []).Select(k => new NamedCount(k.Key, k.Count)).OrderByDescending(k => k.Count).ToList(),
                },
                Durations = new ProjectDurations
                {
                    LastRunSeconds = Round(lastFinished?.Duration?.TotalSeconds),
                    LastFullRebuildSeconds = Round(full.FirstOrDefault()?.Duration?.TotalSeconds),
                    AverageFullRebuildSeconds = Round(full.Take(10).Select(r => r.Duration!.Value.TotalSeconds).DefaultIfEmpty().Average(), full.Count == 0),
                    AverageIncrementalSeconds = Round(incremental.Select(r => r.Duration!.Value.TotalSeconds).DefaultIfEmpty().Average(), incremental.Count == 0),
                    AverageQueueWaitSeconds = Round(finished.Take(20).Select(r => Math.Max(0, (r.StartedAt!.Value - r.QueuedAt).TotalSeconds)).DefaultIfEmpty().Average(), finished.Count == 0),
                    FilesPerSecond = Round(filesPerSecond),
                    ReadMegabytesPerSecond = withReads.Count == 0 ? null
                        : Round(withReads.Sum(r => (double)r.BytesRead) / 1_048_576.0 / Math.Max(0.001, withReads.Sum(r => r.ReadMs) / 1000.0)),
                    EmbeddingsPerSecond = Round(embeddingsPerSecond),
                },
                Freshness = new ProjectFreshness
                {
                    LastSuccessfulIndex = lastCompleted?.FinishedAt, AgeHours = Round(age),
                    Stale = project.Enabled && mode != IndexingMode.Manual && (age is null ? (now - project.CreatedAt).TotalHours > monitoring.StaleIndexHours : age > monitoring.StaleIndexHours),
                    LastRunStatus = lastFinished?.Status.ToString(),
                    Running = coordinator?.IsRunning(project.Id) ?? runCounts.GetValueOrDefault(project.Id).Running > 0,
                    QueuedRuns = runCounts.GetValueOrDefault(project.Id).Queued,
                    Progress = progress.Get(project.Id),
                    LastRun = progress.LastFinished(project.Id) is { } kept && (lastFinished is null || kept.RunId == lastFinished.Id || kept.FinishedAt >= lastFinished.FinishedAt)
                        ? kept : lastFinished is null ? null : IndexRunSummary.From(lastFinished).ToProgress(),
                    EffectiveIndexingMode = mode.ToString(),
                },
                Embedding = new ProjectEmbeddingInfo(profile?.Id, profile?.Provider, profile?.Model, profile?.Dimensions is > 0 ? profile.Dimensions : null, profile?.ModelKey,
                    project.EmbeddingProfileId is null, profile?.Enabled ?? false),
                Reindex = Estimate(s, full.FirstOrDefault(), filesPerSecond, embeddingsPerSecond),
                History = projectRuns.Take(Math.Clamp(historyLimit, 0, 500)).Select(r => new RunPerformancePoint(r.Id, r.QueuedAt, r.StartedAt, Round(r.Duration?.TotalSeconds),
                    r.FullRebuild, r.Status.ToString(), r.Trigger.ToString(), r.FilesDiscovered, r.FilesAdded + r.FilesChanged + r.FilesRenamed, r.FilesFailed,
                    r.ChunksEmbedded, IndexRunTimings.From(r))).ToList(),
            };
        }).ToList();
    }

    /// <summary>Runs read per project and figure: the newest of each kind the analytics use (see <see cref="LoadRunsAsync"/>).</summary>
    internal const int RecentRuns = 20;
    internal const int RecentFullRebuilds = 10;
    internal const int MaxHistory = 500;
    private const int ProjectsPerQuery = 100;

    /// <summary>
    /// The runs the analytics of the projects read, instead of the whole run history (up to a year of runs: a project indexed on every
    /// change has thousands): per project the newest <see cref="RecentRuns"/> finished, incremental, file-changing, reading and
    /// embedding runs, the newest <see cref="RecentFullRebuilds"/> full rebuilds, the newest completed run and the newest
    /// <paramref name="historyLimit"/> runs ("newest N of the project" subqueries, ORDER BY QueuedAt DESC LIMIT N on the (ProjectId, QueuedAt)
    /// index, combined with UNION ALL; the same SQL on SQLite and PostgreSQL). Every figure takes the newest runs of one of these kinds,
    /// so the union holds all runs it reads and the figures are the same as over the whole history. Queued and running runs are
    /// counted in the database.
    /// </summary>
    private async Task<(List<IndexRun> Runs, Dictionary<string, (int Queued, int Running)> Counts)> LoadRunsAsync(List<string> ids, int historyLimit,
        CancellationToken cancellationToken)
    {
        var all = db.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId));
        var finished = all.Where(r => r.FinishedAt != null && r.StartedAt != null);
        var completed = finished.Where(r => r.Status == IndexRunStatus.Succeeded || r.Status == IndexRunStatus.CompletedWithErrors);
        var sets = new List<(IQueryable<IndexRun> Runs, int Count)>
        {
            (finished, RecentRuns),
            (completed, 1),
            (completed.Where(r => r.FullRebuild), RecentFullRebuilds),
            (completed.Where(r => !r.FullRebuild), RecentRuns),
            (completed.Where(r => r.FilesAdded + r.FilesChanged + r.FilesRenamed > 0), RecentRuns),
            (completed.Where(r => r.ReadMs > 0 && r.BytesRead > 0), RecentRuns),
            (completed.Where(r => r.EmbedMs > 0 && r.ChunksEmbedded > 0), RecentRuns),
        };
        var history = Math.Clamp(historyLimit, 0, MaxHistory);
        if (history > 0) sets.Add((all, history));
        var runs = new Dictionary<Guid, IndexRun>();
        foreach (var (query, count) in sets)
        {
            // One UNION ALL of "newest N of the project" subqueries per kind (at most ProjectsPerQuery, below SQLite's limit of compound
            // SELECT terms); each is a backward range scan of the (ProjectId, QueuedAt) index on both providers.
            foreach (var chunk in ids.Chunk(ProjectsPerQuery))
            {
                IQueryable<IndexRun>? newest = null;
                foreach (var id in chunk)
                {
                    var project = query.Where(r => r.ProjectId == id).OrderByDescending(r => r.QueuedAt).Take(count);
                    newest = newest is null ? project : newest.Concat(project);
                }
                foreach (var run in await newest!.ToListAsync(cancellationToken)) runs.TryAdd(run.Id, run);
            }
        }
        var counts = (await all.Where(r => r.Status == IndexRunStatus.Queued || r.Status == IndexRunStatus.Running)
                .GroupBy(r => r.ProjectId)
                .Select(g => new
                {
                    ProjectId = g.Key,
                    Queued = g.Count(r => r.Status == IndexRunStatus.Queued),
                    Running = g.Count(r => r.Status == IndexRunStatus.Running),
                })
                .ToListAsync(cancellationToken))
            .ToDictionary(c => c.ProjectId, c => (c.Queued, c.Running), StringComparer.Ordinal);
        return (runs.Values.ToList(), counts);
    }

    private async Task<(List<IndexRun> Runs, Dictionary<string, (int Queued, int Running)> Counts)> LoadAllRunsAsync(List<string> ids,
        CancellationToken cancellationToken)
    {
        var runs = await db.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId)).ToListAsync(cancellationToken);
        var counts = runs.GroupBy(r => r.ProjectId).ToDictionary(g => g.Key,
            g => (g.Count(r => r.Status == IndexRunStatus.Queued), g.Count(r => r.Status == IndexRunStatus.Running)), StringComparer.Ordinal);
        return (runs, counts);
    }

    /// <summary>
    /// Full reindex estimate: the last full rebuild scaled to today's document count, otherwise the measured file and embedding
    /// throughput applied to the current documents and chunks.
    /// </summary>
    internal static ReindexEstimate Estimate(ProjectKnowledgeStatistics? s, IndexRun? lastFull, double? filesPerSecond, double? embeddingsPerSecond)
    {
        var documents = s?.Documents ?? 0;
        var chunks = s?.Chunks ?? 0;
        var bytes = s?.ContentBytes ?? 0;
        if (lastFull?.Duration is { } duration && lastFull.FilesDiscovered > 0)
            return new ReindexEstimate(documents, chunks, bytes, Math.Round(duration.TotalSeconds * Math.Max(1, documents) / lastFull.FilesDiscovered, 0),
                "last full rebuild scaled to the current document count");
        if (filesPerSecond is > 0)
        {
            var seconds = documents / filesPerSecond.Value + (embeddingsPerSecond is > 0 ? chunks / embeddingsPerSecond.Value : 0);
            return new ReindexEstimate(documents, chunks, bytes, Math.Round(seconds, 0), "measured file and embedding throughput of recent runs");
        }
        return new ReindexEstimate(documents, chunks, bytes, null, "no completed runs with measurements yet");
    }

    private static double? Round(double? value, bool empty = false) => empty || value is null ? null : Math.Round(value.Value, 2);
}
