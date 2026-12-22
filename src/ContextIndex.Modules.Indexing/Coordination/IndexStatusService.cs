// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>Which runs <see cref="IndexStatusService.GetRunsAsync"/> reads. The limit counts only these runs.</summary>
public enum IndexRunFilter
{
    /// <summary>Every run.</summary>
    All,
    /// <summary>Runs that ended, with any result.</summary>
    Finished,
    /// <summary>
    /// Runs with an added, changed, deleted, renamed or failed file, and the running ones. Scheduled runs mostly find nothing to change (one
    /// per project and interval, by default every 30 minutes): among the newest runs of any kind they displace the runs that did.
    /// </summary>
    WithFileChanges,
}

public sealed record IndexRunSummary
{
    public required Guid Id { get; init; }
    public required string ProjectId { get; init; }
    public required string Status { get; init; }
    public required string Trigger { get; init; }
    public bool FullRebuild { get; init; }
    public DateTimeOffset QueuedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public double? DurationSeconds { get; init; }
    public int FilesDiscovered { get; init; }
    public int FilesAdded { get; init; }
    public int FilesChanged { get; init; }
    public int FilesUnchanged { get; init; }
    public int FilesDeleted { get; init; }
    public int FilesRenamed { get; init; }
    public int FilesFailed { get; init; }
    public int FilesSkipped { get; init; }
    public int ChunksEmbedded { get; init; }
    public int EmbeddingsPending { get; init; }
    public int EntitiesExtracted { get; init; }
    public int RelationsExtracted { get; init; }
    public string? Summary { get; init; }
    public string? Error { get; init; }
    public string? RequestedBy { get; init; }
    /// <summary>Phase timings and resource use (null for runs recorded before they were measured).</summary>
    public IndexRunTimings? Timings { get; init; }
    /// <summary>The phase the run was in when its progress was last persisted (running and paused runs).</summary>
    public string? Phase { get; init; }
    /// <summary>Files the file stage finished.</summary>
    public int FilesProcessed { get; init; }
    /// <summary>Texts the embedding stage has to embed in this run.</summary>
    public int EmbeddingsTotal { get; init; }
    /// <summary>When the progress columns were last written (every IndexingProgressPersistSeconds while the run works).</summary>
    public DateTimeOffset? ProgressUpdatedAt { get; init; }
    /// <summary>
    /// Every stage of the run as stored with it (state, done / total with the unit, step, duration, start and end), in the pipeline's order;
    /// a run that ended has final states, a run recorded before the stages were stored has every stage as "not-recorded"; null for a run that
    /// never started.
    /// </summary>
    public IReadOnlyList<IndexStageProgress>? Stages { get; init; }

    /// <summary>
    /// The run's progress view from its stored data (the stage bars after a restart): null for a run that never started. A run that ended has
    /// its <see cref="IndexProgress.Outcome"/> set.
    /// </summary>
    public IndexProgress? ToProgress()
    {
        if (Stages is not { Count: > 0 } stages) return null;
        var ended = Status is not (nameof(IndexRunStatus.Running) or nameof(IndexRunStatus.Queued));
        var recorded = stages.Any(s => s.State != IndexStageStates.NotRecorded);
        return new IndexProgress
        {
            RunId = Id, ProjectId = ProjectId, Phase = Phase ?? (Status == nameof(IndexRunStatus.Failed) ? IndexPhases.Failed : IndexPhases.Completed),
            FilesTotal = FilesDiscovered, FilesProcessed = FilesProcessed, EmbeddingsTotal = EmbeddingsTotal, EmbeddingsDone = ChunksEmbedded,
            Errors = FilesFailed, StartedAt = StartedAt ?? QueuedAt, UpdatedAt = ProgressUpdatedAt ?? FinishedAt ?? QueuedAt, Stages = stages,
            OverallPercent = recorded ? IndexStageWeights.Overall(stages)
                : Status is nameof(IndexRunStatus.Succeeded) or nameof(IndexRunStatus.CompletedWithErrors) ? 100 : null,
            Outcome = ended ? Status : null, FinishedAt = ended ? FinishedAt ?? ProgressUpdatedAt : null,
        };
    }

    public static IndexRunSummary From(IndexRun r) => new()
    {
        Id = r.Id, ProjectId = r.ProjectId, Status = r.Status.ToString(), Trigger = r.Trigger.ToString(), FullRebuild = r.FullRebuild,
        QueuedAt = r.QueuedAt, StartedAt = r.StartedAt, FinishedAt = r.FinishedAt, DurationSeconds = r.Duration?.TotalSeconds,
        FilesDiscovered = r.FilesDiscovered, FilesAdded = r.FilesAdded, FilesChanged = r.FilesChanged, FilesUnchanged = r.FilesUnchanged,
        FilesDeleted = r.FilesDeleted, FilesRenamed = r.FilesRenamed, FilesFailed = r.FilesFailed, FilesSkipped = r.FilesSkipped,
        ChunksEmbedded = r.ChunksEmbedded, EmbeddingsPending = r.EmbeddingsPending, EntitiesExtracted = r.EntitiesExtracted,
        RelationsExtracted = r.RelationsExtracted, Summary = r.Summary, Error = r.Error, RequestedBy = r.RequestedBy,
        Timings = IndexRunTimings.From(r),
        Phase = r.Phase, FilesProcessed = r.FilesProcessed, EmbeddingsTotal = r.EmbeddingsTotal, ProgressUpdatedAt = r.ProgressUpdatedAt,
        Stages = IndexRunStages.Of(r),
    };
}

/// <summary>Phase timings (milliseconds), queue wait, throughput and resource use of a run.</summary>
public sealed record IndexRunTimings
{
    public double? QueueWaitMs { get; init; }
    public long ScanMs { get; init; }
    public long ReadMs { get; init; }
    public long ParseMs { get; init; }
    public long StoreMs { get; init; }
    public long CorpusMs { get; init; }
    public long LinkMs { get; init; }
    public long EmbedMs { get; init; }
    public long BytesRead { get; init; }
    public long CpuTimeMs { get; init; }
    /// <summary>Average process CPU use during the run in percent of all logical processors.</summary>
    public double? CpuPercent { get; init; }
    public long PeakWorkingSetBytes { get; init; }
    /// <summary>Changed files (added, changed, renamed) processed per second of run time.</summary>
    public double? FilesPerSecond { get; init; }
    /// <summary>Chunks embedded per second of embedding phase.</summary>
    public double? EmbeddingsPerSecond { get; init; }

    public static IndexRunTimings? From(IndexRun r)
    {
        var measured = r.ScanMs + r.ReadMs + r.ParseMs + r.StoreMs + r.CorpusMs + r.LinkMs + r.EmbedMs + r.CpuTimeMs > 0 || r.PeakWorkingSetBytes > 0;
        if (!measured) return null;
        var seconds = r.Duration?.TotalSeconds;
        var changed = r.FilesAdded + r.FilesChanged + r.FilesRenamed;
        return new IndexRunTimings
        {
            QueueWaitMs = r.StartedAt is { } started ? Math.Max(0, (started - r.QueuedAt).TotalMilliseconds) : null,
            ScanMs = r.ScanMs, ReadMs = r.ReadMs, ParseMs = r.ParseMs, StoreMs = r.StoreMs, CorpusMs = r.CorpusMs, LinkMs = r.LinkMs,
            EmbedMs = r.EmbedMs, BytesRead = r.BytesRead, CpuTimeMs = r.CpuTimeMs, PeakWorkingSetBytes = r.PeakWorkingSetBytes,
            CpuPercent = seconds is > 0 ? Math.Round(100.0 * r.CpuTimeMs / 1000.0 / seconds.Value / Environment.ProcessorCount, 1) : null,
            FilesPerSecond = seconds is > 0 ? Math.Round(changed / seconds.Value, 2) : null,
            EmbeddingsPerSecond = r.EmbedMs > 0 ? Math.Round(r.ChunksEmbedded / (r.EmbedMs / 1000.0), 2) : null,
        };
    }
}

public sealed record DiagnosticSummary(long Id, Guid RunId, string ProjectId, string? Path, string Stage, string? Component,
    string Severity, string Message, int? Line, int Attempts, DateTimeOffset CreatedAt);

public sealed record ProjectIndexingStatus
{
    public required string ProjectId { get; init; }
    public bool Running { get; init; }
    public IndexProgress? Progress { get; init; }
    public IndexRunSummary? LastRun { get; init; }
    public IndexRunSummary? LastSuccessfulRun { get; init; }
    public int QueuedRuns { get; init; }
    public long Documents { get; init; }
    public long EmbeddedChunks { get; init; }
    public long Chunks { get; init; }
    public long UnresolvedRelations { get; init; }
    /// <summary>False when the status was read without the knowledge counts (they are 0 then, not known). Not part of the API and MCP output.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasCounts { get; init; } = true;
    public IReadOnlyList<DiagnosticSummary> RecentProblems { get; init; } = [];
    /// <summary>A paused run of the project (it continues where it stopped when resumed); null when none.</summary>
    public IndexRunSummary? PausedRun { get; init; }
    /// <summary>
    /// True when nothing is running, queued or paused, the last run finished (succeeded or completed with errors) and every chunk has a vector
    /// (projects with semantic search; chunks the opt-in embedding scope leaves keyword-only count as pending).
    /// </summary>
    public bool UpToDate { get; init; }
    /// <summary>The approximate vector indexes (PostgreSQL: deferred, building, ready; searches are exact unless ready). Empty for SQLite.</summary>
    public IReadOnlyList<VectorIndexStatus> VectorIndexes { get; init; } = [];

    /// <summary>This status with the counts of <paramref name="counts"/> (the project's databases read separately).</summary>
    public ProjectIndexingStatus WithCounts(ProjectIndexCounts counts) => this with
    {
        Documents = counts.Documents, Chunks = counts.Chunks, EmbeddedChunks = counts.EmbeddedChunks, UnresolvedRelations = counts.UnresolvedRelations,
        HasCounts = true,
    };
}

/// <summary>The knowledge counts of a project shown next to its indexing status.</summary>
public sealed record ProjectIndexCounts(string ProjectId, long Documents, long Chunks, long EmbeddedChunks, long UnresolvedRelations);

public sealed record IndexingStatus
{
    public IReadOnlyList<ProjectIndexingStatus> Projects { get; init; } = [];
    public IReadOnlyList<IndexRunSummary> RecentRuns { get; init; } = [];
}

/// <summary>
/// Indexing state for dashboards and the <c>get_indexing_status</c> MCP tool. Run errors, summaries and diagnostic messages can contain
/// absolute server paths: callers who cannot manage a project get them with the paths redacted (<see cref="ServerPathRedaction"/>, the same
/// rules as the monitoring path redactor and the index log).
/// </summary>
public sealed class IndexStatusService(IIndexingDb db, IProjectsDb projectsDb, IKnowledgeIndexReader reader,
    IIndexProgressTracker progress, IIndexingCoordinator? coordinator = null, IVectorIndexMaintenance? vectorIndexes = null)
{
    public Task<IndexingStatus> GetAsync(AccessScope scope, string? projectId, int recentRuns, CancellationToken cancellationToken) =>
        GetAsync(scope, projectId, recentRuns, includeCounts: true, cancellationToken);

    /// <param name="includeCounts">
    /// False: the knowledge counts (documents, chunks, embeddings, unresolved relations) stay 0 and the project databases are not read; the
    /// management database alone answers in milliseconds. Pages that must not wait for the counts of a large project (computing them reads
    /// its indexes: seconds on a project with half a million chunks) load them separately with <see cref="GetCountsAsync"/>.
    /// </param>
    public async Task<IndexingStatus> GetAsync(AccessScope scope, string? projectId, int recentRuns, bool includeCounts, CancellationToken cancellationToken)
    {
        var ids = await ReadableAsync(scope, projectId, cancellationToken);
        var stats = includeCounts
            ? (await reader.GetStatisticsAsync(ids, cancellationToken)).ToDictionary(s => s.ProjectId)
            : new Dictionary<string, ProjectKnowledgeStatistics>();
        // Only what is shown is read (the run history can hold a year of runs per project): queued/running counts, and per
        // project the latest completed and the latest successful run (one row each, picked in the database).
        var runs = db.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId));
        var active = await runs.Where(r => r.Status == IndexRunStatus.Queued || r.Status == IndexRunStatus.Running)
            .GroupBy(r => new { r.ProjectId, r.Status }).Select(g => new { g.Key.ProjectId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var paused = (await runs.Where(r => r.Status == IndexRunStatus.Paused).ToListAsync(cancellationToken))
            .GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.QueuedAt).First());
        var lastRuns = (await runs.Where(r => r.Status != IndexRunStatus.Queued && r.Status != IndexRunStatus.Running && r.Status != IndexRunStatus.Paused)
            .GroupBy(r => r.ProjectId).Select(g => g.OrderByDescending(r => r.QueuedAt).First())
            .ToListAsync(cancellationToken)).ToDictionary(r => r.ProjectId);
        var lastOkRuns = (await runs.Where(r => r.Status == IndexRunStatus.Succeeded || r.Status == IndexRunStatus.CompletedWithErrors)
            .GroupBy(r => r.ProjectId).Select(g => g.OrderByDescending(r => r.QueuedAt).First())
            .ToListAsync(cancellationToken)).ToDictionary(r => r.ProjectId);
        var take = Math.Clamp(recentRuns, 0, 200);
        List<IndexRun> recent = take == 0 ? [] : await runs.OrderByDescending(r => r.QueuedAt).Take(take).ToListAsync(cancellationToken);
        var since = DateTimeOffset.UtcNow.AddDays(-7);
        var problems = await db.IndexDiagnostics.AsNoTracking()
            .Where(d => ids.Contains(d.ProjectId) && WarningOrWorse.Contains(d.Severity))
            .OrderByDescending(d => d.Id).Take(200).ToListAsync(cancellationToken);
        var vectorStates = new Dictionary<string, IReadOnlyList<VectorIndexStatus>>(StringComparer.Ordinal);
        if (vectorIndexes is not null && projectId is not null)
        {
            // Only for one project (it reads the vector table's model counts): the dashboards list every project and do not need it.
            foreach (var id in ids)
            {
                try { vectorStates[id] = await vectorIndexes.GetVectorIndexStatesAsync(id, cancellationToken); }
                catch (Exception ex) when (ex is not OperationCanceledException) { vectorStates[id] = []; }
            }
        }
        var projects = ids.Select(id =>
        {
            var last = lastRuns.GetValueOrDefault(id);
            var lastOk = lastOkRuns.GetValueOrDefault(id);
            stats.TryGetValue(id, out var s);
            return new ProjectIndexingStatus
            {
                ProjectId = id,
                Running = coordinator?.IsRunning(id) ?? active.Any(r => r.ProjectId == id && r.Status == IndexRunStatus.Running),
                Progress = progress.Get(id),
                LastRun = last is null ? null : IndexRunSummary.From(last),
                LastSuccessfulRun = lastOk is null ? null : IndexRunSummary.From(lastOk),
                QueuedRuns = active.Where(r => r.ProjectId == id && r.Status == IndexRunStatus.Queued).Sum(r => r.Count),
                Documents = s?.Documents ?? 0, Chunks = s?.Chunks ?? 0, EmbeddedChunks = s?.EmbeddedChunks ?? 0,
                UnresolvedRelations = s?.UnresolvedRelations ?? 0, HasCounts = includeCounts,
                RecentProblems = problems.Where(p => p.ProjectId == id && (last is null || p.RunId == last.Id || p.CreatedAt > since)).Take(20).Select(ToSummary).ToList(),
                PausedRun = paused.TryGetValue(id, out var pausedRun) ? IndexRunSummary.From(pausedRun) : null,
                UpToDate = !(coordinator?.IsRunning(id) ?? false) && !active.Any(r => r.ProjectId == id) && !paused.ContainsKey(id)
                           && last is { Status: IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors }
                           && (s is null || s.EmbeddedChunks >= s.Chunks || last.EmbeddingsPending == 0 && s.EmbeddedChunks == 0),
                VectorIndexes = vectorStates.GetValueOrDefault(id) ?? [],
            };
        }).ToList();
        var redaction = new Redaction(projectsDb, scope);
        return new IndexingStatus
        {
            Projects = await redaction.ProjectsAsync(projects, cancellationToken),
            RecentRuns = await redaction.RunsAsync(recent.Select(IndexRunSummary.From), cancellationToken),
        };
    }

    /// <summary>
    /// The knowledge counts of the readable projects (documents, chunks, embedded chunks, unresolved relations): the part of
    /// <see cref="GetAsync(AccessScope, string?, int, CancellationToken)"/> that reads the project databases.
    /// </summary>
    public async Task<IReadOnlyList<ProjectIndexCounts>> GetCountsAsync(AccessScope scope, string? projectId, CancellationToken cancellationToken)
    {
        var ids = await ReadableAsync(scope, projectId, cancellationToken);
        if (ids.Count == 0) return [];
        return (await reader.GetStatisticsAsync(ids, cancellationToken))
            .Select(s => new ProjectIndexCounts(s.ProjectId, s.Documents, s.Chunks, s.EmbeddedChunks, s.UnresolvedRelations)).ToList();
    }

    private async Task<List<string>> ReadableAsync(AccessScope scope, string? projectId, CancellationToken cancellationToken)
    {
        var all = await projectsDb.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);
        var ids = all.Where(scope.CanRead).Where(p => projectId is null || p == projectId.Trim().ToLowerInvariant()).ToList();
        if (projectId is not null && ids.Count == 0) throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        return ids;
    }

    /// <param name="manageableOnly">Only projects the caller can manage (the management API); otherwise readable projects, redacted.</param>
    public async Task<(IReadOnlyList<DiagnosticSummary> Items, int Total)> GetDiagnosticsAsync(AccessScope scope, string? projectId, Guid? runId,
        string? minimumSeverity, int offset, int limit, CancellationToken cancellationToken, bool manageableOnly = false)
    {
        var all = await projectsDb.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);
        var ids = all.Where(manageableOnly ? scope.CanManage : scope.CanRead).Where(p => projectId is null || p == projectId).ToList();
        var query = db.IndexDiagnostics.AsNoTracking().Where(d => ids.Contains(d.ProjectId));
        if (runId is not null) query = query.Where(d => d.RunId == runId);
        if (Enum.TryParse<DiagnosticSeverity>(minimumSeverity, true, out var severity))
        {
            var severities = AtLeast(severity);
            query = query.Where(d => severities.Contains(d.Severity));
        }
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(d => d.Id).Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 500)).ToListAsync(cancellationToken);
        return (await new Redaction(projectsDb, scope).DiagnosticsAsync(items.Select(ToSummary), cancellationToken), total);
    }

    /// <param name="manageableOnly">Only projects the caller can manage (the management API); otherwise readable projects, redacted.</param>
    /// <param name="filter">Which runs count (the filter runs in the database, before the limit).</param>
    public async Task<IReadOnlyList<IndexRunSummary>> GetRunsAsync(AccessScope scope, string? projectId, int limit, CancellationToken cancellationToken,
        bool manageableOnly = false, IndexRunFilter filter = IndexRunFilter.All)
    {
        var all = await projectsDb.Projects.AsNoTracking().Select(p => p.Id).ToListAsync(cancellationToken);
        var ids = all.Where(manageableOnly ? scope.CanManage : scope.CanRead).Where(p => projectId is null || p == projectId).ToList();
        var query = db.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId));
        query = filter switch
        {
            IndexRunFilter.Finished => query.Where(r => r.FinishedAt != null),
            IndexRunFilter.WithFileChanges => query.Where(r => r.Status == IndexRunStatus.Running || r.Status != IndexRunStatus.Queued
                && (r.FilesAdded > 0 || r.FilesChanged > 0 || r.FilesDeleted > 0 || r.FilesRenamed > 0 || r.FilesFailed > 0)),
            _ => query,
        };
        var runs = await query.OrderByDescending(r => r.QueuedAt).Take(Math.Clamp(limit, 1, 500)).ToListAsync(cancellationToken);
        return await new Redaction(projectsDb, scope).RunsAsync(runs.Select(IndexRunSummary.From), cancellationToken);
    }

    /// <summary>Redacts server paths in the texts of projects the caller cannot manage (folder roots loaded once, when needed).</summary>
    private sealed class Redaction(IProjectsDb projectsDb, AccessScope scope)
    {
        private List<(string Path, string Replacement)>? roots;

        private async Task<string?> TextAsync(string projectId, string? text, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(text) || scope.CanManage(projectId)) return text;
            roots ??= ServerPathRedaction.Roots((await projectsDb.SourceFolders.AsNoTracking()
                .Select(f => new { f.ProjectId, f.Name, f.Path, f.RemoteUrl }).ToListAsync(cancellationToken))
                .Select(f => (f.ProjectId, f.Name, (string?)f.Path, f.RemoteUrl)));
            return ServerPathRedaction.Redact(text, roots);
        }

        public async Task<IndexRunSummary?> RunAsync(IndexRunSummary? run, CancellationToken cancellationToken) => run is null || scope.CanManage(run.ProjectId)
            ? run
            : run with { Error = await TextAsync(run.ProjectId, run.Error, cancellationToken), Summary = await TextAsync(run.ProjectId, run.Summary, cancellationToken) };

        public async Task<IReadOnlyList<IndexRunSummary>> RunsAsync(IEnumerable<IndexRunSummary> runs, CancellationToken cancellationToken)
        {
            var list = new List<IndexRunSummary>();
            foreach (var run in runs) list.Add((await RunAsync(run, cancellationToken))!);
            return list;
        }

        public async Task<IReadOnlyList<DiagnosticSummary>> DiagnosticsAsync(IEnumerable<DiagnosticSummary> items, CancellationToken cancellationToken)
        {
            var list = new List<DiagnosticSummary>();
            foreach (var item in items) list.Add(item with { Message = await TextAsync(item.ProjectId, item.Message, cancellationToken) ?? "" });
            return list;
        }

        public async Task<IReadOnlyList<ProjectIndexingStatus>> ProjectsAsync(IEnumerable<ProjectIndexingStatus> projects, CancellationToken cancellationToken)
        {
            var list = new List<ProjectIndexingStatus>();
            foreach (var project in projects)
            {
                list.Add(scope.CanManage(project.ProjectId) ? project : project with
                {
                    LastRun = await RunAsync(project.LastRun, cancellationToken),
                    LastSuccessfulRun = await RunAsync(project.LastSuccessfulRun, cancellationToken),
                    PausedRun = await RunAsync(project.PausedRun, cancellationToken),
                    RecentProblems = await DiagnosticsAsync(project.RecentProblems, cancellationToken),
                });
            }
            return list;
        }
    }

    // Severity is stored as text, so ">=" in SQL would compare names alphabetically ("Error" < "Info" < "Warning").
    private static readonly List<DiagnosticSeverity> WarningOrWorse = AtLeast(DiagnosticSeverity.Warning);

    private static List<DiagnosticSeverity> AtLeast(DiagnosticSeverity minimum) => Enum.GetValues<DiagnosticSeverity>().Where(s => s >= minimum).ToList();

    private static DiagnosticSummary ToSummary(IndexDiagnostic d) =>
        new(d.Id, d.RunId, d.ProjectId, d.Path, d.Stage, d.Component, d.Severity.ToString().ToLowerInvariant(), d.Message, d.Line, d.Attempts, d.CreatedAt);
}
