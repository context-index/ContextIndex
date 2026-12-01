// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Modules;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// Measures the model-performance report and the indexing analytics on a year of history (730,000 searches of six projects, 60,000
/// index runs): the database aggregation against the previous computation (the raw rows loaded and aggregated in memory). Measurement
/// only (it seeds for minutes): skipped unless <c>CONTEXTINDEX_MEASURE_ANALYTICS=1</c>; the timings are sent as diagnostic messages and
/// appended to <c>analytics.txt</c> in <c>CONTEXTINDEX_TEST_EVAL_REPORT_DIR</c>.
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class AnalyticsMeasurementTests
{
    private const int RunsPerProject = 10_000;

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Measure_model_performance_and_indexing_analytics_over_a_year(TestDatabase database)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_ANALYTICS") == "1", "Set CONTEXTINDEX_MEASURE_ANALYTICS=1.");
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var projects = Enumerable.Range(0, 6).Select(i => "project-" + i).ToList();
        foreach (var id in projects)
            await env.CreateProjectAsync(id, ("docs", Directory.CreateDirectory(Path.Combine(env.Root, "sources", id)).FullName, SourceKind.Documentation));
        var now = DateTimeOffset.UtcNow;
        await SearchQualityMeasurementTests.SeedAsync(env, now);
        var random = new Random(9);
        foreach (var project in projects)
        {
            var runs = Enumerable.Range(0, RunsPerProject).Select(i =>
            {
                var queued = now.AddMinutes(-(i * 50 + random.Next(1, 50)));
                return new IndexRun
                {
                    ProjectId = project, Status = i % 10 == 0 ? IndexRunStatus.Failed : IndexRunStatus.Succeeded, QueuedAt = queued,
                    StartedAt = queued.AddSeconds(1), FinishedAt = queued.AddSeconds(5 + random.Next(300)), FullRebuild = i % 200 == 0,
                    FilesDiscovered = 1000, FilesChanged = random.Next(0, 5), ReadMs = random.Next(0, 50), BytesRead = random.Next(0, 100_000),
                    EmbedMs = random.Next(0, 3) == 0 ? random.Next(1, 5000) : 0, ChunksEmbedded = random.Next(0, 300),
                    Summary = "1 changed, 999 unchanged; 0 unresolved relations; 12 chunks embedded",
                };
            }).ToList();
            await env.WithScopeAsync(async sp =>
            {
                var db = sp.GetRequiredService<ContextIndexDbContext>();
                db.ChangeTracker.AutoDetectChangesEnabled = false;
                db.IndexRuns.AddRange(runs);
                return await db.SaveChangesAsync();
            });
        }

        var lines = new List<string>();
        await MeasureAsync("model performance (database)", sp => sp.GetRequiredService<ModelPerformanceService>().GetAsync(false, CancellationToken.None));
        await MeasureAsync("model performance (previous: rows in memory)", async sp =>
        {
            // The previous computation: up to 200,000 searches and every embedding run of 30 days loaded and aggregated in memory.
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            var since = DateTimeOffset.UtcNow.AddDays(-30);
            var runs = await db.IndexRuns.AsNoTracking().Where(r => r.QueuedAt >= since && r.EmbedMs > 0 && r.ChunksEmbedded > 0)
                .Select(r => new { r.ProjectId, r.EmbedMs, r.ChunksEmbedded }).ToListAsync();
            var searches = await db.UsageEvents.AsNoTracking()
                .Where(u => u.Operation == "search" && u.Timestamp >= since && u.Success && (u.Mode == "semantic" || u.Mode == "hybrid") && u.ProjectId != null)
                .OrderByDescending(u => u.Id).Take(200_000).Select(u => new { u.ProjectId, u.DurationMs }).ToListAsync();
            var histogram = new LatencyHistogram();
            foreach (var s in searches) histogram.Add(s.DurationMs);
            return (runs.Count, searches.Count, histogram.Percentile(95));
        });
        await MeasureAsync("indexing analytics (newest runs)", sp => sp.GetRequiredService<IndexingAnalyticsService>().GetManyAsync(TestEnvironment.Admin, null, 0, CancellationToken.None));
        await MeasureAsync("indexing analytics (previous: whole history)", sp => sp.GetRequiredService<IndexingAnalyticsService>()
            .GetManyAsync(TestEnvironment.Admin, null, 0, wholeHistory: true, CancellationToken.None));
        await MeasureAsync("search-quality report 30 days", sp => sp.GetRequiredService<SearchQualityService>()
            .GetAsync(TestEnvironment.Admin, now.AddDays(-30), now, CancellationToken.None));

        async Task MeasureAsync<T>(string name, Func<IServiceProvider, Task<T>> action)
        {
            var timings = new List<double>();
            long allocated = 0;
            for (var run = 0; run < 5; run++)
            {
                using var scope = env.Services.CreateScope();
                var before = GC.GetTotalAllocatedBytes(precise: true);
                var stopwatch = Stopwatch.StartNew();
                await action(scope.ServiceProvider);
                timings.Add(stopwatch.Elapsed.TotalMilliseconds);
                allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
            }
            var warm = timings.Skip(1).Order().ToList();
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{database} {name}: median {warm[warm.Count / 2]:0} ms (first {timings[0]:0} ms), {allocated / 1048576.0:0.0} MB allocated"));
        }
        foreach (var line in lines) TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } reports)
        {
            Directory.CreateDirectory(reports);
            await File.AppendAllLinesAsync(Path.Combine(reports, "analytics.txt"), lines, TestContext.Current.CancellationToken);
        }
    }
}
