// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>The rebuild of a project's engine search index as a background job (<see cref="EngineIndexService"/>).</summary>
public sealed partial class StorageJobRunner
{
    private static async Task BuildEngineIndexAsync(IServiceProvider sp, ContextIndexDbContext db, StorageJob job, CancellationToken cancellationToken)
    {
        var indexes = sp.GetRequiredService<EngineIndexes>();
        // The setting can have been switched off since the job was queued.
        if (!indexes.Enabled) throw new InvalidOperationException(ServiceMessages.EngineIndexDisabled);
        var route = await sp.GetRequiredService<StorageCatalog>().RouteAsync(job.ProjectId, cancellationToken);
        if (route.Database is not { } database || database.Id != job.TargetStorageId) throw new InvalidOperationException(ServiceMessages.JobSourceChanged);

        await UpdateAsync(db, job, StorageJobStatuses.Running, 1, "building", ServiceMessages.EngineIndexBuilding, cancellationToken);
        var checks = await indexes.RebuildAsync(database, async p =>
            {
                var progress = p.CopyingVectors ? 85 : p.Total == 0 ? 80 : (int)Math.Min(80, 1 + p.Documents * 79L / p.Total);
                if (progress <= job.Progress) return;
                await UpdateAsync(db, job, StorageJobStatuses.Running, progress, p.CopyingVectors ? "copying-vectors" : "building",
                    p.CopyingVectors ? ServiceMessages.JobCopyingVectors : ServiceMessages.Format(ServiceMessages.JobCopied, p.Documents, p.Total), cancellationToken);
            },
            () => UpdateAsync(db, job, StorageJobStatuses.Validating, 90, "validating", ServiceMessages.EngineIndexComparing, cancellationToken), cancellationToken);

        KnowledgeCounts counts;
        using (var lease = await sp.GetRequiredService<KnowledgeStorePool>().AcquireAsync(database, cancellationToken))
            counts = await lease.Store.CountProjectAsync(job.ProjectId, cancellationToken);
        // Every check passed: the index has the same documents, chunks and vectors.
        var target = new KnowledgeCounts { Documents = counts.Documents, Chunks = counts.Chunks, EmbeddingsByModel = counts.EmbeddingsByModel };
        job.ValidationJson = JsonSerializer.Serialize(new StorageValidationReport { Source = counts, Target = target, Checks = checks }, StorageJsonOptions.Default);
        job.FinishedAt = DateTimeOffset.UtcNow;
        await UpdateAsync(db, job, StorageJobStatuses.Succeeded, 100, "completed", ServiceMessages.EngineIndexReady, CancellationToken.None);
        await sp.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = job.RequestedBy, ActorId = job.RequestedById, Action = "project.storage.engine-index-built", Target = job.ProjectId,
            Details = $"job {job.Id}: built and compared ({counts.Documents} documents, {counts.Chunks} chunks); waits for the confirmation.",
        }, CancellationToken.None);
    }

    /// <summary>A failed or interrupted rebuild: its files are deleted. Searches never used them, so nothing is rolled back.</summary>
    private async Task FailEngineIndexAsync(IServiceProvider sp, StorageJob job, string reason, CancellationToken cancellationToken)
    {
        var db = sp.GetRequiredService<ContextIndexDbContext>();
        try
        {
            if (await db.ProjectDatabases.AsNoTracking().FirstOrDefaultAsync(d => d.Id == job.TargetStorageId && d.State == ProjectDatabaseStates.Active, cancellationToken) is { } database)
                await sp.GetRequiredService<EngineIndexes>().DropUnusedAsync(database, cancellationToken);
        }
        catch (Exception ex)
        {
            // Unused files are deleted with the next rebuild.
            Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(logger, ex, "Deleting the unfinished search index of job {Job} failed", job.Id);
        }
        job.Status = StorageJobStatuses.RolledBack;
        job.Error = reason.Length > 4000 ? reason[..4000] : reason;
        job.Phase = "rolled-back";
        job.Message = ServiceMessages.EngineIndexFailed;
        job.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await sp.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = job.RequestedBy, ActorId = job.RequestedById, Action = "project.storage.engine-index-failed", Target = job.ProjectId, Success = false,
            Details = $"job {job.Id}: {job.Error}",
        }, cancellationToken);
    }
}
