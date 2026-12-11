// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Diagnostics;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>Monitoring persistence, aggregation, retention and indexing metrics on SQLite and PostgreSQL.</summary>
public sealed class MonitoringStoreTests
{
    private static RequestObservation Api(string operation, int status, double ms, string? project = null) => new()
    {
        Channel = RequestChannels.Api, Operation = operation, StatusCode = status, DurationMs = ms, ProjectId = project, UserId = "u1", AuthMethod = "cookie",
        RequestBytes = 10, ResponseBytes = 1000,
    };

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Flushes_merge_into_minute_and_hourly_buckets_and_analytics_aggregate_them(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var telemetry = env.Services.GetRequiredService<RequestTelemetry>();
        var flush = env.Services.GetRequiredService<TelemetryFlushService>();
        var metrics = env.Services.GetRequiredService<MetricAggregator>();
        // Both flushes belong to one minute: the clock is pinned to the current minute (under load the two flushes sometimes
        // straddled a minute boundary, and the observations then landed in two minute buckets).
        var minute = Resolution.Floor(DateTimeOffset.UtcNow, Resolution.Minute);
        telemetry.UtcNow = () => minute.AddSeconds(30);
        for (var i = 1; i <= 3; i++) telemetry.Record(Api("GET /api/v1/search", 200, i * 10, "alpha"));
        metrics.Add("host.cpu.percent", 20, minute.AddSeconds(10));
        await flush.FlushAsync(CancellationToken.None);
        telemetry.Record(Api("GET /api/v1/search", 200, 40, "alpha"));
        telemetry.Record(Api("GET /api/v1/search", 503, 2000, "alpha"));
        metrics.Add("host.cpu.percent", 40, minute.AddSeconds(20));
        await flush.FlushAsync(CancellationToken.None);

        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            var rows = await db.RequestMetrics.AsNoTracking().ToListAsync();
            // One row per (resolution, status) although the minute was flushed twice (merged, not duplicated).
            Assert.Equal(2, rows.Count(r => r.ResolutionMinutes == Resolution.Minute));
            Assert.Equal(2, rows.Count(r => r.ResolutionMinutes == Resolution.Hour));
            Assert.Equal(4, rows.Single(r => r.ResolutionMinutes == Resolution.Hour && r.StatusCode == 200).Count);
            var cpu = await db.MetricSamples.AsNoTracking().Where(m => m.Metric == "host.cpu.percent").ToListAsync();
            Assert.Equal(3, cpu.Count); // minute + hour + day
            Assert.All(cpu, c => Assert.Equal((2, 60.0, 20.0, 40.0), (c.Count, c.Sum, c.Min, c.Max)));

            var analytics = await sp.GetRequiredService<RequestAnalyticsService>().GetAsync(new RequestQuery { Range = "1h" }, CancellationToken.None);
            Assert.Equal(5, analytics.Totals.Requests);
            Assert.Equal(1, analytics.Totals.Failures);
            Assert.Equal(20, analytics.Totals.ErrorRatePercent);
            Assert.Equal(5000, analytics.Totals.ResponseBytes);
            Assert.InRange(analytics.Totals.P50Ms, 20, 50);
            Assert.InRange(analytics.Totals.P99Ms, 1500, 2000);
            Assert.Equal(2000, analytics.Totals.MaxMs);
            // 20 % errors, but below the minimum of 20 requests for an error-rate warning.
            Assert.DoesNotContain(analytics.Warnings, w => w.Contains("Error rate", StringComparison.Ordinal));
            var group = Assert.Single(analytics.Groups);
            Assert.Equal("GET /api/v1/search", group.Key);
            var byDay = await sp.GetRequiredService<RequestAnalyticsService>().GetAsync(new RequestQuery { Range = "24h", GroupBy = "status" }, CancellationToken.None);
            Assert.Equal(5, byDay.Totals.Requests); // hourly rollups
            Assert.Equal(["200", "503"], byDay.Groups.Select(g => g.Key).Order(StringComparer.Ordinal));
            return 0;
        });
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Retention_removes_expired_data_but_keeps_the_latest_runs_of_each_project(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var docs = Path.Combine(env.Root, "sources", "docs");
        Directory.CreateDirectory(docs);
        await File.WriteAllTextAsync(Path.Combine(docs, "a.md"), "# A\n\nText.\n");
        await env.CreateProjectAsync("retained", ("docs", docs, SourceKind.Documentation));
        var now = DateTimeOffset.UtcNow;
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            DateTimeOffset Days(int d) => Resolution.Floor(now.AddDays(-d), Resolution.Hour);
            db.MetricSamples.AddRange(
                new MetricSample { Metric = "m", ResolutionMinutes = Resolution.Minute, BucketStart = Days(10), Instance = "i", Count = 1 },
                new MetricSample { Metric = "m", ResolutionMinutes = Resolution.Minute, BucketStart = Days(1), Instance = "i", Count = 1 },
                new MetricSample { Metric = "m", ResolutionMinutes = Resolution.Hour, BucketStart = Days(400), Instance = "i", Count = 1 },
                new MetricSample { Metric = "m", ResolutionMinutes = Resolution.Hour, BucketStart = Days(10), Instance = "i", Count = 1 });
            db.RequestMetrics.AddRange(
                new RequestMetric { ResolutionMinutes = Resolution.Minute, BucketStart = Days(10), Instance = "i", Channel = "api", Operation = "x", Count = 1 },
                new RequestMetric { ResolutionMinutes = Resolution.Hour, BucketStart = Days(10), Instance = "i", Channel = "api", Operation = "x", Count = 1 });
            db.Notifications.AddRange(
                new MonitoringNotification { Key = "old", Kind = "k", Title = "t", Message = "m", ResolvedAt = now.AddDays(-200) },
                new MonitoringNotification { Key = "open", Kind = "k", Title = "t", Message = "m", CreatedAt = now.AddDays(-200) });
            db.UsageEvents.AddRange(
                new Core.Auditing.UsageEvent { Channel = "api", Operation = "search", Timestamp = now.AddDays(-30), Detail = "old query" },
                new Core.Auditing.UsageEvent { Channel = "api", Operation = "search", Timestamp = now.AddHours(-1), Detail = "new query" });
            IndexRun Run(int daysAgo, IndexRunStatus status) => new()
            {
                ProjectId = "retained", Status = status, QueuedAt = now.AddDays(-daysAgo), StartedAt = now.AddDays(-daysAgo), FinishedAt = now.AddDays(-daysAgo).AddMinutes(1),
            };
            var oldest = Run(500, IndexRunStatus.Succeeded);
            var lastSuccess = Run(450, IndexRunStatus.Succeeded);
            var lastRun = Run(400, IndexRunStatus.Failed);
            db.IndexRuns.AddRange(oldest, lastSuccess, lastRun);
            db.IndexDiagnostics.Add(new IndexDiagnostic { RunId = oldest.Id, ProjectId = "retained", Stage = "read", Message = "x", CreatedAt = now });
            await db.SaveChangesAsync();

            var result = await sp.GetRequiredService<MonitoringMaintenance>().RunAsync(CancellationToken.None);
            Assert.Equal((1, 1, 1, 0, 1, 1, 1), (result.MinuteBuckets, result.HourlyBuckets, result.RequestMinuteBuckets, result.RequestHourlyBuckets,
                result.Notifications, result.IndexRuns, result.QueryTexts));
            Assert.Equal(2, await db.MetricSamples.CountAsync());
            var runs = await db.IndexRuns.AsNoTracking().Where(r => r.ProjectId == "retained").Select(r => r.Id).ToListAsync();
            Assert.Equal(new[] { lastSuccess.Id, lastRun.Id }.Order(), runs.Order());
            Assert.DoesNotContain(oldest.Id, runs);
            Assert.False(await db.IndexDiagnostics.AnyAsync(d => d.RunId == oldest.Id));
            Assert.Equal(["new query"], await db.UsageEvents.AsNoTracking().Where(u => u.Detail != null).Select(u => u.Detail!).ToListAsync());
            Assert.True(await db.Notifications.AnyAsync(n => n.Key == "open"));
            return 0;
        });
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Indexing_persists_phase_timings_and_the_services_report_them(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var docs = Path.Combine(env.Root, "sources", "quality");
        Directory.CreateDirectory(docs);
        await File.WriteAllTextAsync(Path.Combine(docs, "guide.md"), "# Guide\n\nSee [setup](setup.md) and [missing](missing-page.md).\n\n## 1 Orders\n\nThe dbo.Orders table.\n");
        await File.WriteAllTextAsync(Path.Combine(docs, "setup.md"), "# Setup\n\n## 2.1 Install\n\nRun it.\n");
        await File.WriteAllTextAsync(Path.Combine(docs, "schema.sql"), "CREATE TABLE dbo.Orders (Id int NOT NULL PRIMARY KEY);\nCREATE TABLE dbo.Customers (Id int NOT NULL PRIMARY KEY);\n");
        await env.CreateProjectAsync("quality", ("docs", docs, SourceKind.Mixed));
        var run = await env.IndexAsync("quality");
        Assert.True(run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors, run.Error);
        Assert.True(run.BytesRead > 0);
        Assert.True(run.PeakWorkingSetBytes > 0);
        Assert.True(run.CpuTimeMs >= 0);
        Assert.True(run.ReadMs + run.ParseMs + run.StoreMs + run.ScanMs >= 0);

        await env.WithScopeAsync(async sp =>
        {
            var stored = await sp.GetRequiredService<IMonitoringDb>().IndexRuns.AsNoTracking().SingleAsync(r => r.Id == run.Id);
            Assert.Equal((run.BytesRead, run.PeakWorkingSetBytes, run.EmbedMs), (stored.BytesRead, stored.PeakWorkingSetBytes, stored.EmbedMs));

            var analytics = await sp.GetRequiredService<IndexingAnalyticsService>().GetAsync(TestEnvironment.Admin, "quality", 10, CancellationToken.None);
            Assert.Equal(3, analytics.Files.Indexed);
            Assert.Equal(2, analytics.Files.DocumentationFiles);
            Assert.Equal(1, analytics.Files.CodeFiles);
            Assert.Equal(3, analytics.Files.Registered);
            Assert.NotNull(analytics.Freshness.LastSuccessfulIndex);
            Assert.False(analytics.Freshness.Stale); // manual indexing mode is never stale
            Assert.Equal("hash-test", analytics.Embedding.Model);
            var point = Assert.Single(analytics.History);
            Assert.NotNull(point.Timings);
            Assert.NotNull(analytics.Reindex.EstimatedSeconds);

            var quality = await sp.GetRequiredService<KnowledgeQualityService>().GetAsync(TestEnvironment.Admin, "quality", CancellationToken.None);
            Assert.True(quality.BrokenDocumentReferences >= 1, $"broken refs {quality.BrokenDocumentReferences}, unresolved {quality.UnresolvedRelations}");
            Assert.Contains(quality.BrokenDocumentReferenceSamples, s => s.Key.Contains("missing-page", StringComparison.Ordinal));
            Assert.True(quality.UndocumentedEntities >= 1); // dbo.Customers is not mentioned by any document
            Assert.InRange(quality.Score, 0, 100);

            var log = await sp.GetRequiredService<IndexingLogService>().GetLogAsync(TestEnvironment.Admin, run.Id, new IndexLogQuery { Level = "debug" }, CancellationToken.None);
            Assert.Contains(log.Items, e => e.Level == LogLevels.Debug && e.Stage == "read");
            Assert.False(log.PathsRedacted);
            var errorsOnly = await sp.GetRequiredService<IndexingLogService>().GetLogAsync(TestEnvironment.Admin, run.Id, new IndexLogQuery { Level = "error" }, CancellationToken.None);
            Assert.All(errorsOnly.Items, e => Assert.Equal(LogLevels.Error, e.Level));
            return 0;
        });
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Notifications_are_deduplicated_resolved_and_scoped(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        await env.WithScopeAsync(async sp =>
        {
            var notifications = sp.GetRequiredService<NotificationService>();
            await notifications.RaiseAsync("project:p1:indexing.failed", NotificationKinds.IndexingFailed, "critical", "failed", "m1", "p1", CancellationToken.None);
            await notifications.RaiseAsync("project:p1:indexing.failed", NotificationKinds.IndexingFailed, "critical", "failed", "m2", "p1", CancellationToken.None);
            await notifications.RaiseAsync("system:resource.cpu", NotificationKinds.CpuHigh, "warning", "cpu", "m", null, CancellationToken.None);
            var all = await notifications.ListAsync(TestEnvironment.Admin, false, null, 100, CancellationToken.None);
            var failed = Assert.Single(all.Items, n => n.Kind == NotificationKinds.IndexingFailed);
            Assert.Equal((2, "m2"), (failed.Occurrences, failed.Message));
            Assert.Equal(1, all.Critical);

            var reader = new Core.Security.AccessScope { IsAuthenticated = true, UserId = "r", DisplayName = "r", ReadableProjects = new HashSet<string> { "p1" } };
            var visible = await notifications.ListAsync(reader, false, null, 100, CancellationToken.None);
            Assert.Equal([NotificationKinds.IndexingFailed], visible.Items.Select(n => n.Kind));
            await Assert.ThrowsAsync<Core.Security.AccessDeniedException>(() => notifications.AcknowledgeAsync(reader, failed.Id, CancellationToken.None));
            var outsider = reader with { ReadableProjects = new HashSet<string> { "p2" } };
            Assert.Empty((await notifications.ListAsync(outsider, false, null, 100, CancellationToken.None)).Items);

            Assert.Equal(1, await notifications.ResolveAsync("project:", new HashSet<string>(), CancellationToken.None));
            Assert.Equal([NotificationKinds.CpuHigh], (await notifications.ListAsync(TestEnvironment.Admin, false, null, 100, CancellationToken.None)).Items.Select(n => n.Kind));
            Assert.Equal(2, (await notifications.ListAsync(TestEnvironment.Admin, true, null, 100, CancellationToken.None)).Items.Count);
            return 0;
        });
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Query_text_is_stored_only_when_enabled_and_search_signals_are_recorded(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var docs = Path.Combine(env.Root, "sources", "signals");
        Directory.CreateDirectory(docs);
        await File.WriteAllTextAsync(Path.Combine(docs, "orders.md"), "# Orders\n\nOrders are shipped daily.\n");
        await env.CreateProjectAsync("signals", ("docs", docs, SourceKind.Documentation));
        await env.IndexAsync("signals");
        var usage = env.Services.GetRequiredService<ContextIndex.Modules.Reports.UsageRecorder>();

        async Task SearchAsync(string query, string mode = "hybrid") => await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = query, Mode = mode, Projects = ["signals"] }, CancellationToken.None));
        async Task<List<Core.Auditing.UsageEvent>> FlushedEventsAsync()
        {
            var list = new List<Core.Auditing.UsageEvent>();
            while (usage.Reader.TryRead(out var item)) list.Add(item);
            return await Task.FromResult(list);
        }

        await SearchAsync("orders shipped privatequeryone");
        await SearchAsync("zzqqxx nothing matches");
        await SearchAsync("zzqqxx nothing matches", "keyword");
        var events = await FlushedEventsAsync();
        Assert.Equal(3, events.Count);
        Assert.All(events, e => Assert.Null(e.Detail)); // RecordQueryText is off by default
        Assert.Equal(["hybrid", "hybrid", "keyword"], events.Select(e => e.Mode));
        Assert.False(events[0].LowConfidence);           // keyword and semantic agree on the best hit
        Assert.True(events[1].LowConfidence);            // only the (hash) vector search found something
        Assert.Equal(0, events[2].ResultCount);          // zero-result keyword search
        Assert.All(events, e => Assert.False(e.Degraded));

        await env.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<ISettingsStore>();
            var settings = await store.GetAsync();
            settings.RecordQueryText = true;
            await store.SaveAsync(settings, "test");
            return 0;
        });
        await SearchAsync("orders privatequerytwo");
        var recorded = Assert.Single(await FlushedEventsAsync());
        Assert.Equal("orders privatequerytwo", recorded.Detail);
    }
}
