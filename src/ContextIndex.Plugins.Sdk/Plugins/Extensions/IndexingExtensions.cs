// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// Decides when a queued indexing run starts and under which CPU budget (extension point <c>indexing-schedule</c>): priorities across
/// projects, time windows, budgets per project or team. Asked each time a worker picks up a run, with a time limit; a policy that fails or
/// does not answer in time admits the run (the built-in behaviour). Deferred runs stay queued and are offered again after
/// <see cref="IndexingAdmission.RetryAfter"/>.
/// </summary>
public interface IIndexingSchedulePolicy : IPluginExtension
{
    IndexingAdmission Admit(IndexingAdmissionRequest request);
}

/// <summary>A queued or running run as a schedule policy sees it.</summary>
/// <param name="Trigger">manual, schedule, watch, startup, api, cli, configuration-change, storage-migration or client-sync (plugin API 1.9).</param>
public sealed record ScheduledRun(Guid RunId, string ProjectId, string Trigger, bool FullRebuild, DateTimeOffset QueuedAt, DateTimeOffset? StartedAt);

/// <summary>The input of <see cref="IIndexingSchedulePolicy.Admit"/>.</summary>
/// <param name="Run">The run a worker wants to start.</param>
/// <param name="Queued">The other queued runs (oldest first).</param>
/// <param name="Running">The runs in progress.</param>
/// <param name="Now">The host's clock.</param>
/// <param name="CpuPercent">The configured indexing CPU budget (percent of the logical processors).</param>
/// <param name="Deferrals">How often this run was deferred already.</param>
public sealed record IndexingAdmissionRequest(ScheduledRun Run, IReadOnlyList<ScheduledRun> Queued, IReadOnlyList<ScheduledRun> Running, DateTimeOffset Now,
    int CpuPercent, int Deferrals);

/// <summary>A policy's decision.</summary>
/// <param name="Admit">Start the run now (false: defer it).</param>
/// <param name="RetryAfter">When deferred: when to ask again (5 seconds to 1 hour).</param>
/// <param name="CpuPercent">When admitted: a lower indexing CPU budget while the run is in progress (10-100; null: the configured one).</param>
/// <param name="Reason">Why (shown in the run's log and the audit; plain text).</param>
public sealed record IndexingAdmission(bool Admit, TimeSpan? RetryAfter = null, int? CpuPercent = null, string? Reason = null)
{
    public static IndexingAdmission Now { get; } = new(true);
    public static IndexingAdmission Later(TimeSpan retryAfter, string reason) => new(false, retryAfter, null, reason);
}

/// <summary>
/// Receives the metrics of every finished indexing run (extension point <c>indexing-analytics</c>): a stable, versioned record of the stage
/// timings, counts and resources. Called in the background after the run is stored; a slow or failing observer never delays indexing.
/// The same records are readable through <c>GET /api/v1/admin/extension-points/indexing-analytics/runs</c>.
/// </summary>
public interface IIndexRunObserver : IPluginExtension
{
    Task OnRunCompletedAsync(IndexRunMetrics metrics, CancellationToken cancellationToken);
}

/// <summary>The metrics of a finished indexing run (versioned schema; members are only ever added).</summary>
public sealed record IndexRunMetrics
{
    /// <summary>The version of this record's schema.</summary>
    public const int CurrentSchemaVersion = 1;
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public Guid RunId { get; init; }
    public string ProjectId { get; init; } = "";
    /// <summary>succeeded, completed-with-errors, failed, cancelled or interrupted.</summary>
    public string Status { get; init; } = "";
    public string Trigger { get; init; } = "";
    public bool FullRebuild { get; init; }
    public DateTimeOffset QueuedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    /// <summary>Waiting time in the queue (start - queued).</summary>
    public long QueueMs { get; init; }
    public long DurationMs { get; init; }
    public int FilesDiscovered { get; init; }
    public int FilesAdded { get; init; }
    public int FilesChanged { get; init; }
    public int FilesUnchanged { get; init; }
    public int FilesDeleted { get; init; }
    public int FilesFailed { get; init; }
    public int FilesSkipped { get; init; }
    public int ChunksWritten { get; init; }
    public int ChunksEmbedded { get; init; }
    public long TokensEmbedded { get; init; }
    public int EmbeddingsPending { get; init; }
    public int EntitiesExtracted { get; init; }
    public int RelationsExtracted { get; init; }
    /// <summary>Stage times in milliseconds: scan, read, parse, store, corpus, link, embed.</summary>
    public IReadOnlyDictionary<string, long> StageMs { get; init; } = new Dictionary<string, long>();
    public long BytesRead { get; init; }
    public long CpuTimeMs { get; init; }
    public long PeakWorkingSetBytes { get; init; }
}

/// <summary>
/// Proposes how a large repository is split into partitions that are indexed as separate projects and searched together as one project
/// composition (extension point <c>project-partitioning</c>, monorepo partitioning). The core stores compositions, keeps their members
/// consistent and expands a composition to its members in searches; the plugin proposes the partitions (by team, ownership file, build
/// graph, ...).
/// </summary>
public interface IProjectPartitioner : IPluginExtension
{
    /// <summary>Partitions for the folders of a project (no files are changed; the administrator reviews the proposal).</summary>
    Task<IReadOnlyList<ProjectPartitionProposal>> ProposeAsync(ProjectPartitionRequest request, CancellationToken cancellationToken);
}

/// <summary>A project to partition: its id and its source folders (name → absolute path on the server).</summary>
public sealed record ProjectPartitionRequest(string ProjectId, IReadOnlyDictionary<string, string> Folders);

/// <summary>One proposed partition: a project id, a name and the paths inside one source folder of the project.</summary>
public sealed record ProjectPartitionProposal(string ProjectId, string Name, string Folder, IReadOnlyList<string> Paths, string? Owner);

/// <summary>A project composition: one logical project made of member projects (partitions) that are searched together.</summary>
/// <param name="Id">The id searches use (a project id that does not belong to a project).</param>
/// <param name="Members">The member project ids.</param>
public sealed record ProjectCompositionInfo(string Id, string Name, IReadOnlyList<string> Members, string? Source, DateTimeOffset UpdatedAt, string? UpdatedBy);
