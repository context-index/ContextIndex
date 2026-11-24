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

    public static AuditEvent Finished(IndexRun run) => new()
    {
        Actor = AuditActor.System.Actor, Action = "indexing.run-finished", Target = run.ProjectId,
        Success = run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors or IndexRunStatus.Cancelled,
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
