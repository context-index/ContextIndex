// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// How indexing loads an installation, as hourly counters from the system monitor's minute buckets (nothing is recorded for the statistics
/// themselves): minutes with index runs side by side by the most runs in the minute (<see cref="UsageMetrics.IndexConcurrencyMinutes"/>), and
/// minutes with writes into the knowledge databases by the rows per second while writing (<see cref="UsageMetrics.IndexDbWriteMinutes"/>).
/// Classes only; absent while the system monitor does not collect (like the API counters). Several instances of one installation count their
/// own runs and writes: per minute the most runs and the summed write speed.
/// </summary>
public static class IndexingLoadUsage
{
    public static async Task AddAsync(ContextIndexDbContext db, DateTimeOffset from, DateTimeOffset to, Func<DateTimeOffset, UsageCounterSet> hour,
        CancellationToken cancellationToken)
    {
        var rows = await db.MetricSamples.AsNoTracking()
            .Where(m => m.ResolutionMinutes == Resolution.Minute && m.BucketStart >= from && m.BucketStart < to
                        && (m.Metric == ResourceMetrics.IndexingActiveRuns || m.Metric == ResourceMetrics.IndexingDbWriteRowsPerSecond))
            .Select(m => new { m.Metric, m.BucketStart, m.Count, m.Sum, m.Max })
            .ToListAsync(cancellationToken);
        foreach (var minute in rows.Where(r => r.Metric == ResourceMetrics.IndexingActiveRuns).GroupBy(r => r.BucketStart))
        {
            if (UsageClasses.ConcurrentRuns(minute.Max(r => r.Max)) is { } runs)
                hour(minute.Key).Add(UsageMetrics.IndexConcurrencyMinutes, 1, ("runs", runs));
        }
        foreach (var minute in rows.Where(r => r.Metric == ResourceMetrics.IndexingDbWriteRowsPerSecond && r.Count > 0).GroupBy(r => r.BucketStart))
        {
            // The rows per second while writing: the samples are recorded only while something is written.
            var speed = minute.Sum(r => r.Sum / r.Count);
            if (speed > 0) hour(minute.Key).Add(UsageMetrics.IndexDbWriteMinutes, 1, ("le", UsageClasses.Le(speed, UsageClasses.WriteRowsPerSecondBounds)));
        }
    }
}
