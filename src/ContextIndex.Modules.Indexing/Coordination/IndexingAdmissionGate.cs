// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Usage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// The <c>indexing-schedule</c> extension point in the indexing coordinator: before a worker starts a queued run, the selected schedule policy
/// may defer it (priorities, time windows, budgets) or lower the indexing CPU budget while it runs. Without a selected, licensed policy - or
/// when it throws or does not answer within <see cref="PolicyTimeout"/> - every run starts as before.
/// </summary>
public static class IndexingAdmissionGate
{
    public static readonly TimeSpan PolicyTimeout = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan MinRetry = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MaxRetry = TimeSpan.FromHours(1);

    private static readonly ConcurrentDictionary<Guid, int> Deferrals = new();
    private static readonly ConcurrentDictionary<Guid, int> Caps = new();

    /// <summary>Null to start the run now; otherwise how long to wait before offering it again.</summary>
    public static async Task<TimeSpan?> DeferAsync(IServiceProvider services, IndexRun run, IIndexingDb db, IReadOnlyCollection<Guid> running, ILogger logger,
        CancellationToken cancellationToken)
    {
        // Caps of runs that are no longer running (a run that ended with an exception) are lifted.
        foreach (var stale in Caps.Keys.Where(id => !running.Contains(id)).ToList()) Finished(stale);
        var resolver = services.GetService<IExtensionPointResolver>();
        var policy = resolver?.Resolve<IIndexingSchedulePolicy>(PluginExtensionPoints.IndexingSchedule);
        if (policy is null)
        {
            Deferrals.TryRemove(run.Id, out _);
            return null;
        }
        var queued = await db.IndexRuns.AsNoTracking().Where(r => r.Status == IndexRunStatus.Queued && r.Id != run.Id).OrderBy(r => r.QueuedAt).Take(200)
            .ToListAsync(cancellationToken);
        var active = running.Count == 0 ? [] : await db.IndexRuns.AsNoTracking().Where(r => running.Contains(r.Id)).ToListAsync(cancellationToken);
        var deferrals = Deferrals.GetValueOrDefault(run.Id);
        var request = new IndexingAdmissionRequest(Describe(run), queued.Select(Describe).ToList(), active.Select(Describe).ToList(), DateTimeOffset.UtcNow,
            IndexingCpuBudget.ConfiguredPercent, deferrals);
        IndexingAdmission? admission;
        try
        {
            var call = Task.Run(() => policy.Extension.Admit(request), CancellationToken.None);
            admission = await call.WaitAsync(PolicyTimeout, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver!.ReportFallback(PluginExtensionPoints.IndexingSchedule, policy.Key, ex is TimeoutException ? "The policy did not answer in time." : "The policy failed: " + ex.GetType().Name);
            admission = null;
        }
        if (admission is null || admission.Admit)
        {
            Deferrals.TryRemove(run.Id, out _);
            if (admission?.CpuPercent is { } cap)
            {
                Caps[run.Id] = Math.Clamp(cap, IndexingCpuBudget.MinPercent, IndexingCpuBudget.MaxPercent);
                ApplyCaps();
            }
            return null;
        }
        Deferrals[run.Id] = deferrals + 1;
        var retry = admission.RetryAfter is { } wait ? TimeSpan.FromTicks(Math.Clamp(wait.Ticks, MinRetry.Ticks, MaxRetry.Ticks)) : TimeSpan.FromMinutes(1);
        var reason = admission.Reason is { Length: > 0 } text ? (text.Length > 300 ? text[..300] : text) : "deferred by the schedule policy";
        logger.LogInformation("Indexing run {RunId} of {Project} deferred by {Policy} for {Retry}: {Reason}", run.Id, run.ProjectId, policy.Key, retry, reason);
        services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "indexing.run-deferred");
        if (deferrals == 0 && services.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = "system", Action = "indexing.run-deferred", Target = $"project {run.ProjectId}, run {run.Id}", Channel = AuditChannels.System,
                Details = $"policy {policy.Key}: {reason}; next attempt in {retry.TotalSeconds:0} s",
            }, cancellationToken);
        return retry;
    }

    /// <summary>The run ended: its CPU cap (if any) is lifted.</summary>
    public static void Finished(Guid runId)
    {
        Deferrals.TryRemove(runId, out _);
        if (Caps.TryRemove(runId, out _)) ApplyCaps();
    }

    private static void ApplyCaps() => IndexingCpuBudget.SetPolicyCap(Caps.IsEmpty ? null : Caps.Values.Min());

    private static ScheduledRun Describe(IndexRun run) => new(run.Id, run.ProjectId, Trigger(run.Trigger), run.FullRebuild, run.QueuedAt, run.StartedAt);

    private static string Trigger(IndexTrigger trigger) => trigger switch
    {
        IndexTrigger.ConfigurationChange => "configuration-change",
        IndexTrigger.StorageMigration => "storage-migration",
        IndexTrigger.ClientSync => "client-sync",
        _ => trigger.ToString().ToLowerInvariant(),
    };
}
