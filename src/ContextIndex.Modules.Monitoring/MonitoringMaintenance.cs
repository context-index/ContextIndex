using ContextIndex.Core.Indexing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring;

public sealed record MonitoringCleanupResult(int MinuteBuckets, int HourlyBuckets, int RequestMinuteBuckets, int RequestHourlyBuckets, int Notifications,
    int IndexRuns, int QueryTexts);

/// <summary>Bounded retention of monitoring data (run by the daily maintenance service).</summary>
public sealed class MonitoringMaintenance(IMonitoringDb db, IMonitoringSettingsStore settingsStore)
{
    public async Task<MonitoringCleanupResult> RunAsync(CancellationToken cancellationToken, DateTimeOffset? now = null)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var at = now ?? DateTimeOffset.UtcNow;
        var rawCutoff = at.AddDays(-settings.RawMetricsRetentionDays);
        var rollupCutoff = at.AddDays(-settings.RollupRetentionDays);
        var minute = await db.MetricSamples.Where(m => m.ResolutionMinutes == Resolution.Minute && m.BucketStart < rawCutoff).ExecuteDeleteAsync(cancellationToken);
        var hourly = await db.MetricSamples.Where(m => m.ResolutionMinutes == Resolution.Hour && m.BucketStart < rollupCutoff).ExecuteDeleteAsync(cancellationToken);
        var requestMinute = await db.RequestMetrics.Where(m => m.ResolutionMinutes == Resolution.Minute && m.BucketStart < rawCutoff).ExecuteDeleteAsync(cancellationToken);
        var requestHourly = await db.RequestMetrics.Where(m => m.ResolutionMinutes == Resolution.Hour && m.BucketStart < rollupCutoff).ExecuteDeleteAsync(cancellationToken);
        var notificationCutoff = at.AddDays(-settings.NotificationRetentionDays);
        // Personal notifications (the in-app channel) are removed after the retention even when nobody acknowledged them.
        var notifications = await db.Notifications.Where(n => (n.ResolvedAt != null && n.ResolvedAt < notificationCutoff)
                                                              || (n.UserId != null && n.CreatedAt < notificationCutoff)).ExecuteDeleteAsync(cancellationToken);
        var queryCutoff = at.AddDays(-settings.QueryTextRetentionDays);
        var queryTexts = await db.UsageEvents.Where(u => u.Detail != null && u.Timestamp < queryCutoff)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.Detail, (string?)null), cancellationToken);

        // Finished runs beyond retention, except the latest run and the latest successful run of each project (freshness).
        var runCutoff = at.AddDays(-settings.IndexRunRetentionDays);
        var candidates = await db.IndexRuns.Where(r => r.FinishedAt != null && r.QueuedAt < runCutoff)
            .Select(r => new { r.Id, r.ProjectId }).ToListAsync(cancellationToken);
        var runs = 0;
        if (candidates.Count > 0)
        {
            var projects = candidates.Select(c => c.ProjectId).Distinct().ToList();
            var latest = await db.IndexRuns.Where(r => projects.Contains(r.ProjectId) && r.FinishedAt != null)
                .Select(r => new { r.Id, r.ProjectId, r.QueuedAt, r.Status }).ToListAsync(cancellationToken);
            var keep = latest.GroupBy(r => r.ProjectId).SelectMany(g => new[]
            {
                g.OrderByDescending(r => r.QueuedAt).First().Id,
                g.Where(r => r.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors).OrderByDescending(r => r.QueuedAt).FirstOrDefault()?.Id ?? Guid.Empty,
            }).ToHashSet();
            var delete = candidates.Select(c => c.Id).Where(id => !keep.Contains(id)).ToList();
            foreach (var chunk in delete.Chunk(500))
            {
                var ids = chunk.ToList();
                await db.IndexDiagnostics.Where(d => ids.Contains(d.RunId)).ExecuteDeleteAsync(cancellationToken);
                runs += await db.IndexRuns.Where(r => ids.Contains(r.Id)).ExecuteDeleteAsync(cancellationToken);
            }
        }
        return new MonitoringCleanupResult(minute, hourly, requestMinute, requestHourly, notifications, runs, queryTexts);
    }
}
