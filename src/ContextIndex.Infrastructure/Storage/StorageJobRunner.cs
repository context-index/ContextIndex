// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Text;
using System.Text.Json;
using System.Threading.Channels;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Pipeline;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// Executes database changes in the background, one job per project at a time: takes the project's indexing lease (indexing
/// of the project waits), copies (Method B) or rebuilds (Method A) the knowledge into the new database, validates record counts,
/// relationships, vectors and search, switches the project's database atomically, and rolls back on any failure (the new
/// database is removed, the project keeps its original database). The original database is never deleted.
/// </summary>
public sealed partial class StorageJobRunner(IServiceScopeFactory scopeFactory, ILogger<StorageJobRunner> logger) : BackgroundService
{
    private readonly Channel<Guid> queue = Channel.CreateUnbounded<Guid>();

    public void Enqueue(Guid jobId) => queue.Writer.TryWrite(jobId);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(stoppingToken);
        await foreach (var jobId in queue.Reader.ReadAllAsync(stoppingToken))
        {
            // Jobs of different projects run concurrently; the per-project lease and unique open-job index prevent conflicts.
            _ = Task.Run(() => RunAsync(jobId, stoppingToken), stoppingToken);
        }
    }

    /// <summary>Jobs interrupted by a restart are rolled back; queued jobs are started again.</summary>
    private async Task RecoverAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var open = await db.StorageJobs.Where(j => StorageJobStatuses.Open.Contains(j.Status)).ToListAsync(cancellationToken);
            foreach (var job in open)
            {
                if (job.Status == StorageJobStatuses.Queued) Enqueue(job.Id);
                else await FailAsync(scope.ServiceProvider, job, ServiceMessages.JobRestarted, CancellationToken.None);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Recovering database changes at startup failed");
        }
    }

    /// <summary>Runs a queued job to completion (also used directly by the command-line tool and tests).</summary>
    public async Task RunAsync(Guid jobId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ContextIndexDbContext>();
        var job = await db.StorageJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null || job.Status != StorageJobStatuses.Queued) return;
        ProjectIndexLease? lease = null;
        try
        {
            var paths = sp.GetRequiredService<IDataPaths>();
            await UpdateAsync(db, job, StorageJobStatuses.Running, 0, "waiting", ServiceMessages.JobWaitingForIndexing, cancellationToken);
            while ((lease = ProjectIndexLease.TryAcquire(paths, job.ProjectId)) is null)
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            job.StartedAt = DateTimeOffset.UtcNow;
            if (job.Method == StorageJobMethods.EngineIndex) await BuildEngineIndexAsync(sp, db, job, cancellationToken);
            else await ExecuteAsync(sp, db, job, cancellationToken);
        }
        catch (Exception ex)
        {
            var reason = ex is OperationCanceledException ? ServiceMessages.JobCancelled : SafeMessage(ex);
            if (ex is not OperationCanceledException) logger.LogError(ex, "Database change {Job} of {Project} failed", job.Id, job.ProjectId);
            db.ChangeTracker.Clear();
            var fresh = await db.StorageJobs.FirstAsync(j => j.Id == jobId, CancellationToken.None);
            await FailAsync(sp, fresh, reason, CancellationToken.None);
        }
        finally
        {
            lease?.Dispose();
        }
    }

    private async Task ExecuteAsync(IServiceProvider sp, ContextIndexDbContext db, StorageJob job, CancellationToken cancellationToken)
    {
        var catalog = sp.GetRequiredService<StorageCatalog>();
        var pool = sp.GetRequiredService<KnowledgeStorePool>();
        var shared = sp.GetRequiredService<SharedKnowledgeStore>();
        var target = await db.ProjectDatabases.FirstAsync(d => d.Id == job.TargetStorageId, cancellationToken);
        var source = job.SourceStorageId is { } sourceId ? await db.ProjectDatabases.FirstAsync(d => d.Id == sourceId, cancellationToken) : null;
        var route = await catalog.RouteAsync(job.ProjectId, cancellationToken);
        if (route.Database?.Id != source?.Id)
            throw new InvalidOperationException(ServiceMessages.JobSourceChanged);

        using var sourceHandle = source is null ? new StoreHandle(shared.Store, null) : new StoreHandle(null, await pool.AcquireAsync(source, cancellationToken));
        using var targetHandle = new StoreHandle(null, await pool.AcquireAsync(target, cancellationToken));
        var sourceCounts = await sourceHandle.Store.CountProjectAsync(job.ProjectId, cancellationToken);
        var targetBefore = await targetHandle.Store.CountProjectAsync(job.ProjectId, cancellationToken);
        if (targetBefore.Documents > 0) throw new InvalidOperationException(ServiceMessages.JobTargetNotEmpty);

        IndexRun? run = null;
        if (job.Method == StorageJobMethods.Copy)
        {
            await UpdateAsync(db, job, StorageJobStatuses.Running, 1, "copying", ServiceMessages.JobCopying, cancellationToken);
            long documents = 0;
            await foreach (var batch in sourceHandle.Store.ExportProjectAsync(job.ProjectId, 200, cancellationToken))
            {
                await targetHandle.Store.ImportAsync(batch, cancellationToken);
                documents += batch.Documents.Count;
                if (batch.Documents.Count > 0)
                {
                    var progress = sourceCounts.Documents == 0 ? 80 : (int)Math.Min(80, 1 + documents * 79 / sourceCounts.Documents);
                    await UpdateAsync(db, job, StorageJobStatuses.Running, progress, "copying", ServiceMessages.Format(ServiceMessages.JobCopied, documents, sourceCounts.Documents), cancellationToken);
                }
                else if (batch.Embeddings.Count > 0)
                    await UpdateAsync(db, job, StorageJobStatuses.Running, 85, "copying-vectors", ServiceMessages.JobCopyingVectors, cancellationToken);
            }
            await targetHandle.Store.CompleteImportAsync(cancellationToken);
        }
        else
        {
            await UpdateAsync(db, job, StorageJobStatuses.Running, 1, "reindexing", ServiceMessages.JobRebuilding, cancellationToken);
            run = await ReindexAsync(sp, db, job, target, catalog, logger, cancellationToken);
            await targetHandle.Store.CompleteImportAsync(cancellationToken);
        }

        await UpdateAsync(db, job, StorageJobStatuses.Validating, 90, "validating", ServiceMessages.JobValidating, cancellationToken);
        var targetCounts = await targetHandle.Store.CountProjectAsync(job.ProjectId, cancellationToken);
        var report = await ValidateAsync(job, sourceCounts, targetCounts, targetHandle.Store, run, cancellationToken);
        job.ValidationJson = JsonSerializer.Serialize(report, StorageJsonOptions.Default);
        if (!report.Passed)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.JobValidationFailed, string.Join(" ", report.Checks.Where(c => !c.Passed).Select(c => $"{c.Name}: {c.Detail}"))));

        // Atomic switch: the old database is retired and the new one activated in one transaction.
        await UpdateAsync(db, job, StorageJobStatuses.Validating, 97, "switching", ServiceMessages.JobSwitching, cancellationToken);
        await using (var tx = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (source is not null)
            {
                source.State = ProjectDatabaseStates.Retired;
                source.RetiredAt = DateTimeOffset.UtcNow;
                source.RetiredReason = $"Replaced by database change {job.Id}.";
                await db.SaveChangesAsync(cancellationToken);
            }
            target.State = ProjectDatabaseStates.Active;
            target.ActivatedAt = DateTimeOffset.UtcNow;
            target.LastCheckedAt = DateTimeOffset.UtcNow;
            target.LastCheckHealthy = true;
            target.LastCheckMessage = "Validated by the database change.";
            job.Status = StorageJobStatuses.Succeeded;
            job.Progress = 100;
            job.Phase = "completed";
            job.Message = source is null
                ? ServiceMessages.JobDoneFromShared
                : ServiceMessages.JobDone;
            job.FinishedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catalog.Invalidate();
        await sp.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = job.RequestedBy, ActorId = job.RequestedById, Action = "project.storage.changed", Target = job.ProjectId,
            Details = $"job {job.Id}: {job.Method} completed and validated; now {ProjectStorageProviders.For(target.Provider)} {target.Location}" +
                      (source is null ? " (shared rows kept)" : $" (previous {ProjectStorageProviders.For(source.Provider)} {source.Location} retired, kept)"),
        }, CancellationToken.None);
    }

    /// <summary>Runs the indexing pipeline with the project routed to the new database for this job only.</summary>
    private static async Task<IndexRun> ReindexAsync(IServiceProvider sp, ContextIndexDbContext db, StorageJob job, ProjectDatabase target, StorageCatalog catalog,
        ILogger logger, CancellationToken cancellationToken)
    {
        var runs = sp.GetRequiredService<IIndexingDb>();
        var run = new IndexRun
        {
            ProjectId = job.ProjectId, Trigger = IndexTrigger.StorageMigration, FullRebuild = true, RequestedBy = job.RequestedBy,
            Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow,
        };
        runs.IndexRuns.Add(run);
        await runs.SaveChangesAsync(cancellationToken);
        var progress = sp.GetRequiredService<IIndexProgressTracker>();
        try
        {
            // The pipeline records folder revisions in the management database; they describe the new database after the switch.
            using (catalog.OverrideRoute(target)) await sp.GetRequiredService<IndexingPipeline>().ExecuteAsync(run, cancellationToken);
        }
        catch (Exception ex)
        {
            // The job rolls back; its run ends too (it stayed "Running" until the next start).
            run.Status = ex is OperationCanceledException && cancellationToken.IsCancellationRequested ? IndexRunStatus.Interrupted : IndexRunStatus.Failed;
            if (run.Status == IndexRunStatus.Failed) run.Error ??= ex.Message;
            throw;
        }
        finally
        {
            progress.Complete(job.ProjectId, run.Status.ToString());
            run.FinishedAt = DateTimeOffset.UtcNow;
            await IndexRunFinalState.SaveAsync(sp.GetRequiredService<IServiceScopeFactory>(), runs, run, logger);
        }
        job.Message = ServiceMessages.Format(ServiceMessages.JobReindexFinished, run.Status, run.Summary);
        await db.SaveChangesAsync(cancellationToken);
        return run;
    }

    internal static async Task<StorageValidationReport> ValidateAsync(StorageJob job, KnowledgeCounts source, KnowledgeCounts target, IKnowledgeStore store,
        IndexRun? run, CancellationToken cancellationToken)
    {
        var checks = new List<StorageValidationCheck>();
        void Check(string name, bool passed, string detail) => checks.Add(new StorageValidationCheck(name, passed, detail));
        if (job.Method == StorageJobMethods.Copy)
        {
            Check("documents", target.Documents == source.Documents, $"{target.Documents} of {source.Documents}");
            Check("chunks", target.Chunks == source.Chunks, $"{target.Chunks} of {source.Chunks}");
            Check("sections", target.Sections == source.Sections, $"{target.Sections} of {source.Sections}");
            Check("entities", target.Entities == source.Entities, $"{target.Entities} of {source.Entities}");
            Check("relations", target.Relations == source.Relations, $"{target.Relations} of {source.Relations}");
            Check("resolved-relations", target.ResolvedRelations == source.ResolvedRelations, $"{target.ResolvedRelations} of {source.ResolvedRelations}");
            foreach (var (model, count) in source.EmbeddingsByModel)
            {
                var copied = target.EmbeddingsByModel.GetValueOrDefault(model);
                Check("vectors:" + model, copied == count, $"{copied} of {count}");
            }
            Check("content", target.DocumentFingerprint == source.DocumentFingerprint, "document paths and content hashes " +
                (target.DocumentFingerprint == source.DocumentFingerprint ? "match" : "differ"));
        }
        else
        {
            Check("indexing-run", run is { Status: IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors },
                run is null ? "no run" : $"{run.Status}: {run.Summary}");
            Check("documents", source.Documents == 0 || target.Documents > 0, $"{target.Documents} indexed (previously {source.Documents})");
            Check("relations", source.Relations == 0 || target.Relations > 0, $"{target.Relations} (previously {source.Relations})");
        }
        // Search works on the new database: a word of an indexed chunk finds its document.
        var sample = (await store.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [job.ProjectId], Limit = 5 }, cancellationToken)).FirstOrDefault();
        if (sample is null)
        {
            Check("search", target.Documents == 0, target.Documents == 0 ? "no documents to search" : "documents could not be listed");
        }
        else
        {
            var chunk = (await store.GetDocumentChunksAsync(sample.Id, cancellationToken)).FirstOrDefault();
            var term = chunk?.Text.Split([' ', '\n', '\r', '\t', '.', ',', ':', ';', '(', ')', '#', '`', '*', '"', '\'', '[', ']', '/', '\\', '-', '=', '<', '>'],
                StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4 && w.All(char.IsLetterOrDigit)).OrderByDescending(w => w.Length).FirstOrDefault();
            if (term is null) Check("search", true, "no searchable term in the sample document");
            else
            {
                var hits = await store.KeywordSearchAsync(new KeywordSearchRequest(term, new KnowledgeFilter { ProjectIds = [job.ProjectId] }, 50), cancellationToken);
                Check("search", hits.Any(h => h.DocumentId == sample.Id), $"keyword search for \"{term}\" " + (hits.Any(h => h.DocumentId == sample.Id) ? "finds" : "does not find") +
                    $" {sample.SourceName}/{sample.Path}");
            }
        }
        return new StorageValidationReport { Source = source, Target = target, Checks = checks };
    }

    /// <summary>Rollback: the new database is removed and marked failed; the project keeps its original database.</summary>
    private async Task FailAsync(IServiceProvider sp, StorageJob job, string reason, CancellationToken cancellationToken)
    {
        if (job.Method == StorageJobMethods.EngineIndex)
        {
            await FailEngineIndexAsync(sp, job, reason, cancellationToken);
            return;
        }
        var db = sp.GetRequiredService<ContextIndexDbContext>();
        var target = await db.ProjectDatabases.FirstOrDefaultAsync(d => d.Id == job.TargetStorageId, cancellationToken);
        var rolledBack = false;
        if (target is not null && target.State is ProjectDatabaseStates.Preparing)
        {
            rolledBack = await DropAsync(target, sp.GetRequiredService<KnowledgeStorePool>(), sp.GetRequiredService<ProjectDatabaseLocator>(), logger);
            target.State = ProjectDatabaseStates.Failed;
            target.RetiredAt = DateTimeOffset.UtcNow;
            target.RetiredReason = "The database change failed and was rolled back.";
        }
        job.Status = rolledBack ? StorageJobStatuses.RolledBack : StorageJobStatuses.Failed;
        job.Error = reason.Length > 4000 ? reason[..4000] : reason;
        job.Phase = "rolled-back";
        job.Message = rolledBack ? ServiceMessages.JobRolledBackRemoved : ServiceMessages.JobRolledBack;
        job.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        sp.GetRequiredService<StorageCatalog>().Invalidate();
        await sp.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = job.RequestedBy, ActorId = job.RequestedById, Action = "project.storage.change-failed", Target = job.ProjectId, Success = false,
            Details = $"job {job.Id} rolled back: {job.Error}",
        }, cancellationToken);
    }

    /// <summary>Removes a database created by ContextIndex (SQLite file or PostgreSQL database). Returns false when it could not be removed.</summary>
    internal static async Task<bool> DropAsync(ProjectDatabase row, KnowledgeStorePool pool, ProjectDatabaseLocator locator, ILogger logger, bool throwOnError = false) =>
        await DropAsync(row, pool, locator, logger, null, throwOnError) is not null;

    /// <summary>
    /// Removes a database created by ContextIndex. A SQLite file is deleted after this process released its handles (with retries); with
    /// <paramref name="schedule"/> a file still in use is marked and deleted at the next start (<see cref="DatabaseRemovalOutcome.Scheduled"/>).
    /// Returns null when it could not be removed (and <paramref name="throwOnError"/> is false).
    /// </summary>
    internal static async Task<DatabaseRemovalOutcome?> DropAsync(ProjectDatabase row, KnowledgeStorePool pool, ProjectDatabaseLocator locator, ILogger logger,
        SqliteDeletionRequest? schedule, bool throwOnError)
    {
        try
        {
            await pool.CloseAsync(row.Id);
            if (row.Provider == StorageProviderKind.Sqlite)
                return await SqliteDatabaseFiles.RemoveAsync(locator.SqliteFile(row), pool, locator, logger, schedule);
            var (connector, driver) = await locator.ConnectorAsync(row, CancellationToken.None);
            await driver.DropDatabaseAsync(connector, row.Location, CancellationToken.None);
            return DatabaseRemovalOutcome.Removed;
        }
        catch (Exception ex) when (!throwOnError)
        {
            logger.LogWarning(ex, "Removing the database {Location} of {Project} failed", row.Location, LogText.OneLine(row.ProjectId));
            return null;
        }
    }

    private static async Task UpdateAsync(ContextIndexDbContext db, StorageJob job, string status, int progress, string phase, string message,
        CancellationToken cancellationToken)
    {
        job.Status = status;
        job.Progress = Math.Clamp(progress, 0, 100);
        job.Phase = phase;
        job.Message = message;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string SafeMessage(Exception ex) => ex switch
    {
        InvalidOperationException or ArgumentException or IOException or ProjectStorageUnavailableException => ex.Message,
        System.Data.Common.DbException => ServiceMessages.Format(ServiceMessages.JobDatabaseError, ex.Message),
        _ => ServiceMessages.Format(ServiceMessages.JobUnexpectedError, ex.GetType().Name),
    };
}
