// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Events;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Indexing.Coordination;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// Indexing run metrics for analysis (extension point <c>indexing-analytics</c>): the stable <see cref="IndexRunMetrics"/> record of every
/// finished run, readable by administrators (API, CLI) and delivered in the background to the selected run observers. The metrics are the
/// ones every run stores anyway; nothing new is measured and nothing leaves the installation unless an observer plugin sends it.
/// </summary>
public sealed class IndexRunAnalytics(IServiceScopeFactory scopes, IExtensionPointResolver resolver, ILogger<IndexRunAnalytics> logger)
    : IDomainEventHandler<IndexRunCompleted>
{
    public static readonly TimeSpan ObserverTimeout = TimeSpan.FromSeconds(30);
    public const int MaxRuns = 500;

    /// <summary>The metrics of a run record.</summary>
    public static IndexRunMetrics ToMetrics(IndexRun run) => new()
    {
        RunId = run.Id, ProjectId = run.ProjectId, Status = Status(run.Status), Trigger = Trigger(run.Trigger), FullRebuild = run.FullRebuild,
        QueuedAt = run.QueuedAt, StartedAt = run.StartedAt, FinishedAt = run.FinishedAt,
        QueueMs = run.StartedAt is { } started ? Math.Max(0, (long)(started - run.QueuedAt).TotalMilliseconds) : 0,
        DurationMs = run.Duration is { } duration ? (long)duration.TotalMilliseconds : 0,
        FilesDiscovered = run.FilesDiscovered, FilesAdded = run.FilesAdded, FilesChanged = run.FilesChanged, FilesUnchanged = run.FilesUnchanged,
        FilesDeleted = run.FilesDeleted, FilesFailed = run.FilesFailed, FilesSkipped = run.FilesSkipped, ChunksWritten = run.ChunksWritten,
        ChunksEmbedded = run.ChunksEmbedded, TokensEmbedded = run.TokensEmbedded, EmbeddingsPending = run.EmbeddingsPending,
        EntitiesExtracted = run.EntitiesExtracted, RelationsExtracted = run.RelationsExtracted,
        StageMs = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["scan"] = run.ScanMs, ["read"] = run.ReadMs, ["parse"] = run.ParseMs, ["store"] = run.StoreMs, ["corpus"] = run.CorpusMs, ["link"] = run.LinkMs,
            ["embed"] = run.EmbedMs,
        },
        BytesRead = run.BytesRead, CpuTimeMs = run.CpuTimeMs, PeakWorkingSetBytes = run.PeakWorkingSetBytes,
    };

    /// <summary>The metrics of the newest finished runs (administrators; optionally of one project, since a time).</summary>
    public async Task<IReadOnlyList<IndexRunMetrics>> ListAsync(AccessScope scope, string? projectId, DateTimeOffset? since, int? limit, CancellationToken cancellationToken)
    {
        Plugins.PluginAccess.EnsureAdministrator(scope);
        using var services = scopes.CreateScope();
        var db = services.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var query = db.IndexRuns.AsNoTracking().Where(r => r.FinishedAt != null);
        if (!string.IsNullOrWhiteSpace(projectId)) query = query.Where(r => r.ProjectId == projectId.Trim().ToLowerInvariant());
        var runs = await query.ToListAsync(cancellationToken);
        return runs.Where(r => since is null || r.FinishedAt >= since).OrderByDescending(r => r.FinishedAt).Take(Math.Clamp(limit ?? 100, 1, MaxRuns))
            .Select(ToMetrics).ToList();
    }

    public Task HandleAsync(IndexRunCompleted domainEvent, CancellationToken cancellationToken)
    {
        IndexingAdmissionGate.Finished(domainEvent.Run.Id);
        var observers = resolver.ResolveAll<IIndexRunObserver>(PluginExtensionPoints.IndexingAnalytics);
        if (observers.Count == 0) return Task.CompletedTask;
        var metrics = ToMetrics(domainEvent.Run);
        foreach (var observer in observers)
            _ = Task.Run(async () =>
            {
                using var timeout = new CancellationTokenSource(ObserverTimeout);
                try { await observer.Extension.OnRunCompletedAsync(metrics, timeout.Token).WaitAsync(timeout.Token); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "The indexing run observer {Observer} failed for run {Run}", observer.Key, metrics.RunId);
                    resolver.ReportFallback(PluginExtensionPoints.IndexingAnalytics, observer.Key,
                        ex is OperationCanceledException or TimeoutException ? "The observer did not finish in time." : "The observer failed: " + ex.GetType().Name);
                }
            });
        return Task.CompletedTask;
    }

    private static string Status(IndexRunStatus status) => status switch
    {
        IndexRunStatus.CompletedWithErrors => "completed-with-errors",
        _ => status.ToString().ToLowerInvariant(),
    };

    private static string Trigger(IndexTrigger trigger) => trigger switch
    {
        IndexTrigger.ConfigurationChange => "configuration-change",
        IndexTrigger.StorageMigration => "storage-migration",
        IndexTrigger.ClientSync => "client-sync",
        _ => trigger.ToString().ToLowerInvariant(),
    };
}
