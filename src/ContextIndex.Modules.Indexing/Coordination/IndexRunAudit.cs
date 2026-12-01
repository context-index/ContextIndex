// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// Audit entries of indexing runs: queued (by a user, the API, the CLI or the system's scheduler, watcher and startup), cancelled and
/// finished. Runs the system starts are attributed to "system" (never to whoever last changed a project: watcher and timer callbacks may
/// carry the context that created them).
/// </summary>
public static class IndexRunAudit
{
    /// <summary>Triggers of the system itself.</summary>
    public static bool IsSystemTrigger(IndexTrigger trigger) => trigger is IndexTrigger.Schedule or IndexTrigger.Watch or IndexTrigger.Startup or IndexTrigger.StorageMigration;

    public static AuditEvent Queued(IndexRun run, bool merged) => new()
    {
        Actor = IsSystemTrigger(run.Trigger) ? AuditActor.System.Actor : "", Action = "indexing.run-queued", Target = run.ProjectId,
        Details = $"run: {run.Id}; trigger: {run.Trigger}; full rebuild: {(run.FullRebuild ? "yes" : "no")}" +
                  (run.RequestedBy is null ? "" : $"; requested by: {run.RequestedBy}") + (merged ? "; merged into the queued run" : ""),
    };

    public static AuditEvent Cancelled(Guid runId, string projectId, bool running) => new()
    {
        Action = "indexing.run-cancelled", Target = projectId, Details = $"run: {runId}; {(running ? "while running" : "before start")}",
    };

    /// <summary>A running run was paused (in-flight work written) at a phase.</summary>
    public static AuditEvent Paused(Guid runId, string projectId, string? phase) => new()
    {
        Action = "indexing.run-paused", Target = projectId, Details = $"run: {runId}" + (phase is null ? "" : $"; phase: {phase}"),
    };

    /// <summary>A paused run was queued again (it continues where it stopped).</summary>
    public static AuditEvent Resumed(IndexRun run, bool byRequest) => new()
    {
        Actor = byRequest ? "" : AuditActor.System.Actor, Action = "indexing.run-resumed", Target = run.ProjectId,
        Details = $"run: {run.Id}; phase when paused: {run.Phase ?? "-"}; files processed: {run.FilesProcessed}; vectors: {run.ChunksEmbedded}" +
                  (byRequest ? "" : "; merged a new indexing request"),
    };

    /// <summary>The configured embedding scheduler (a plugin's) could not be used; the built-in one ran instead.</summary>
    public static AuditEvent SchedulerFellBack(IndexRun run, string configured, string reason) => new()
    {
        Actor = AuditActor.System.Actor, Action = "indexing.embedding-scheduler-fell-back", Target = run.ProjectId, Success = false,
        Details = $"run: {run.Id}; configured: {configured}; {reason}",
    };

    /// <summary>The embedding stage ran on a device pool: what each device did (texts, throughput, share), and the devices refused or failed.</summary>
    public static AuditEvent DevicePoolUsed(IndexRun run, IReadOnlyList<Engine.EmbeddingPoolDeviceOutcome> devices, string? note) => new()
    {
        Actor = AuditActor.System.Actor, Action = "indexing.embedding-device-pool-used", Target = run.ProjectId,
        Success = devices.All(d => d.State is Engine.EmbeddingPoolDeviceStates.Active or Engine.EmbeddingPoolDeviceStates.Refused),
        Details = Clip($"run: {run.Id}; " + string.Join("; ", devices.Select(Describe)) + (note is { Length: > 0 } ? "; note: " + note : "")),
    };

    /// <summary>A device of the run's device pool failed or paused and was taken out; the others took its work.</summary>
    public static AuditEvent DeviceFailed(IndexRun run, Engine.EmbeddingPoolDeviceOutcome device) => new()
    {
        Actor = AuditActor.System.Actor, Action = "indexing.embedding-device-failed", Target = run.ProjectId, Success = false,
        Details = Clip($"run: {run.Id}; device: {device.Name} ({device.DeviceId}); state: {device.State}; texts before: {device.Texts}; {device.Reason ?? "-"}"),
    };

    private static string Describe(Engine.EmbeddingPoolDeviceOutcome d)
    {
        if (d.State != Engine.EmbeddingPoolDeviceStates.Active) return $"{d.Name} ({d.DeviceId}): {d.State}" + (d.Reason is { } why ? " - " + why : "");
        var rate = d.TextsPerSecond is { } perSecond ? perSecond.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "/s" : "-";
        return $"{d.Name} ({d.DeviceId}): {d.Texts} texts, {rate}, {Math.Round(d.Share * 100)} %";
    }

    private static string Clip(string text) => text.Length <= 2000 ? text : text[..1999] + "…";

    public static AuditEvent Finished(IndexRun run) => new()
    {
        Actor = AuditActor.System.Actor, Action = "indexing.run-finished", Target = run.ProjectId,
        Success = run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors or IndexRunStatus.Cancelled or IndexRunStatus.Paused,
        Details = $"run: {run.Id}; status: {run.Status}; trigger: {run.Trigger}; full rebuild: {(run.FullRebuild ? "yes" : "no")}; " +
                  $"files: +{run.FilesAdded} ~{run.FilesChanged} -{run.FilesDeleted}, failed {run.FilesFailed}" +
                  (run.StartedAt is { } started && run.FinishedAt is { } finished ? $"; duration: {(finished - started).TotalSeconds:0}s" : "") +
                  (run.Status == IndexRunStatus.Failed && run.Error is { Length: > 0 } error ? "; error: " + (error.Length > 300 ? error[..300] + "…" : error) : ""),
    };

    /// <summary>Writes the entry when an audit log is registered.</summary>
    public static async Task WriteAsync(IServiceProvider services, AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        if (services.GetService<IAuditLog>() is not { } audit) return;
        await audit.WriteAsync(auditEvent, cancellationToken);
    }
}
