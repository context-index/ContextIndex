// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring;

public sealed record MonitoringCleanupResult(int MinuteBuckets, int HourlyBuckets, int RequestMinuteBuckets, int RequestHourlyBuckets, int Notifications,
    int IndexRuns, int QueryTexts, int DailyBuckets = 0, int RequestDailyBuckets = 0, int SearchRollups = 0);

/// <summary>
/// Bounded retention of monitoring data (run by the daily maintenance service). Every tier of the resource history and of the
/// request analytics has its own retention: minute buckets go first, hourly and daily rollups are kept longer. The daily
/// search-quality rollups follow the usage events they summarize (run after the usage retention).
/// </summary>
public sealed class MonitoringMaintenance(IMonitoringDb db, IMonitoringSettingsStore settingsStore)
{
    public async Task<MonitoringCleanupResult> RunAsync(CancellationToken cancellationToken, DateTimeOffset? now = null)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var at = now ?? DateTimeOffset.UtcNow;
        Task<int> Metrics(int resolution, int days)
        {
            var cutoff = at.AddDays(-days);
            return db.MetricSamples.Where(m => m.ResolutionMinutes == resolution && m.BucketStart < cutoff).ExecuteDeleteAsync(cancellationToken);
        }
        Task<int> Requests(int resolution, int days)
        {
            var cutoff = at.AddDays(-days);
            return db.RequestMetrics.Where(m => m.ResolutionMinutes == resolution && m.BucketStart < cutoff).ExecuteDeleteAsync(cancellationToken);
        }
        var minute = await Metrics(Resolution.Minute, settings.RawMetricsRetentionDays);
        var hourly = await Metrics(Resolution.Hour, settings.RollupRetentionDays);
        var daily = await Metrics(Resolution.Day, settings.DayRollupRetentionDays);
        var requestMinute = await Requests(Resolution.Minute, settings.RequestMinuteRetentionDays);
        var requestHourly = await Requests(Resolution.Hour, settings.RequestHourRetentionDays);
        var requestDaily = await Requests(Resolution.Day, settings.RequestDayRetentionDays);
        var notificationCutoff = at.AddDays(-settings.NotificationRetentionDays);
        // Personal notifications (the in-app channel) are removed after the retention even when nobody acknowledged them.
        var notifications = await db.Notifications.Where(n => (n.ResolvedAt != null && n.ResolvedAt < notificationCutoff)
                                                              || (n.UserId != null && n.CreatedAt < notificationCutoff)).ExecuteDeleteAsync(cancellationToken);
        var queryCutoff = at.AddDays(-settings.QueryTextRetentionDays);
        var queryTexts = await db.UsageEvents.Where(u => u.Detail != null && u.Timestamp < queryCutoff)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.Detail, (string?)null), cancellationToken);
        var searchRollups = await Analytics.SearchQualityRollups.PurgeAsync(db, cancellationToken);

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
        return new MonitoringCleanupResult(minute, hourly, requestMinute, requestHourly, notifications, runs, queryTexts, daily, requestDaily, searchRollups);
    }
}
