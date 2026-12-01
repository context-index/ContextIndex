// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Data.Common;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// The model-performance report and the indexing analytics (project pages, operations, alerts and the freshness of the search-quality
/// report) read aggregates and the newest runs of each kind instead of the history (they used to load up to 200,000 searches and every
/// index run), with the same figures as the previous in-memory computation over all rows.
/// </summary>
public sealed class AnalyticsAggregationTests
{
    private const int Events = 6000;
    private const int RunsPerProject = 400;
    private static readonly string[] Projects = ["alpha", "beta", "gamma"];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Model_performance_aggregates_in_the_database_with_the_in_memory_figures(TestDatabase database)
    {
        var log = new CommandLog();
        await using var env = await CreateAsync(database, log);
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
            {
                Id = "second", DisplayName = "Second", Provider = HashEmbeddingProviderFactory.Id, Model = "hash-second", Dimensions = 64,
            }, Ct);
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            (await db.Projects.SingleAsync(p => p.Id == "gamma", Ct)).EmbeddingProfileId = "second";
            return await db.SaveChangesAsync(Ct);
        });
        var random = new Random(5);
        var now = DateTimeOffset.UtcNow;
        // Whole minutes and nothing within a day of the 30-day boundary: the expected figures never depend on timing.
        DateTimeOffset Age(int minDays, int maxDays) => now.AddMinutes(-random.Next(minDays * 1440, maxDays * 1440));
        string?[] modes = ["semantic", "hybrid", "hybrid", "keyword", null];
        var events = Enumerable.Range(0, Events).Select(i => new UsageEvent
        {
            Timestamp = i % 6 == 0 ? Age(31, 60) : Age(0, 29), Channel = i % 3 == 0 ? "mcp" : "ui", Operation = i % 7 == 0 ? "get_document" : "search",
            ProjectId = random.Next(10) == 0 ? null : Projects[random.Next(Projects.Length)], Mode = modes[random.Next(modes.Length)],
            Success = random.Next(12) != 0, DurationMs = random.Next(8) == 0 ? random.Next(900, 1100) : random.Next(1, 120),
        }).ToList();
        var runs = Projects.SelectMany((project, p) => Enumerable.Range(0, 60).Select(i => new IndexRun
        {
            ProjectId = project, Status = IndexRunStatus.Succeeded, QueuedAt = i % 4 == 0 ? Age(31, 60) : Age(0, 29),
            EmbedMs = i % 5 == 0 ? 0 : random.Next(1, 90_000), ChunksEmbedded = i % 9 == 0 ? 0 : random.Next(1, 40_000),
        })).ToList();
        await SaveAsync(env, events, runs);

        log.Start();
        var report = await env.WithScopeAsync(sp => sp.GetRequiredService<ModelPerformanceService>().GetAsync(false, Ct));
        var commands = log.Stop();

        // Searches and runs are read as aggregates: rows per project (and distinct duration), not per search or run.
        var usage = commands.Where(c => c.Sql.Contains("ci_usage_events", StringComparison.Ordinal)).ToList();
        Assert.Single(usage);
        Assert.Contains("GROUP BY", usage[0].Sql, StringComparison.OrdinalIgnoreCase);
        Assert.True(usage[0].Rows <= Projects.Length * 320, $"{usage[0].Rows} rows");
        var runCommands = commands.Where(c => c.Sql.Contains("ci_index_runs", StringComparison.Ordinal)).ToList();
        Assert.Single(runCommands);
        Assert.True(runCommands[0].Rows <= Projects.Length + 1, $"{runCommands[0].Rows} rows");

        // The figures of the previous computation over every search and run of the period.
        var since = now.AddDays(-30);
        var profiles = new Dictionary<string, string[]> { ["second"] = ["gamma"] };
        foreach (var profile in report.Profiles)
        {
            var projects = profiles.GetValueOrDefault(profile.ProfileId) ?? (profile.IsDefault ? ["alpha", "beta"] : []);
            Assert.Equal(projects, profile.Projects);
            var durations = events.Where(u => u.Operation == "search" && u.Timestamp >= since && u.Success && u.Mode is "semantic" or "hybrid"
                                              && u.ProjectId is not null && projects.Contains(u.ProjectId)).Select(u => u.DurationMs).ToList();
            var histogram = new LatencyHistogram();
            foreach (var d in durations) histogram.Add(d);
            var profileRuns = runs.Where(r => r.QueuedAt >= since && r.EmbedMs > 0 && r.ChunksEmbedded > 0 && projects.Contains(r.ProjectId)).ToList();
            Assert.Equal(durations.Count, profile.Queries);
            Assert.Equal(durations.Count == 0 ? (double?)null : Math.Round(durations.Average(), 1), profile.QueryAverageMs);
            Assert.Equal(durations.Count == 0 ? (double?)null : histogram.Percentile(95), profile.QueryP95Ms);
            Assert.Equal(profileRuns.Count == 0 ? (double?)null
                : Math.Round(profileRuns.Sum(r => (double)r.ChunksEmbedded) / Math.Max(0.001, profileRuns.Sum(r => r.EmbedMs) / 1000.0), 2), profile.EmbeddingsPerSecond);
            if (projects.Length > 0) Assert.True(profile.Queries > 100);
        }
        Assert.Equal(2, report.Profiles.Count(p => p.Projects.Count > 0));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Indexing_analytics_read_the_newest_runs_of_each_kind_with_the_figures_of_the_whole_history(TestDatabase database)
    {
        var log = new CommandLog();
        await using var env = await CreateAsync(database, log);
        var random = new Random(3);
        var now = DateTimeOffset.UtcNow;
        var runs = new List<IndexRun>();
        foreach (var project in Projects)
        {
            for (var i = 0; i < RunsPerProject; i++)
            {
                // Distinct times (no ties in "newest"); queued and running runs at the newest end, rare kinds spread over the history.
                var queued = now.AddMinutes(-(i * 90 + random.Next(1, 90))).AddSeconds(-Array.IndexOf(Projects, project));
                var status = i switch
                {
                    0 => IndexRunStatus.Queued,
                    1 when project != "gamma" => IndexRunStatus.Running,
                    _ when i % 13 == 0 => IndexRunStatus.Failed,
                    _ when i % 17 == 0 => IndexRunStatus.Cancelled,
                    _ when i % 5 == 0 => IndexRunStatus.CompletedWithErrors,
                    _ => IndexRunStatus.Succeeded,
                };
                var finished = status is not (IndexRunStatus.Queued or IndexRunStatus.Running);
                runs.Add(new IndexRun
                {
                    ProjectId = project, Trigger = i % 3 == 0 ? IndexTrigger.Manual : IndexTrigger.Watch, Status = status, QueuedAt = queued,
                    FullRebuild = i % 37 == 5, StartedAt = status == IndexRunStatus.Queued ? null : queued.AddSeconds(random.Next(0, 30)),
                    FinishedAt = finished ? queued.AddSeconds(30 + random.Next(1, 900)) : null,
                    FilesDiscovered = random.Next(100, 2000), FilesAdded = i % 4 == 0 ? random.Next(1, 50) : 0, FilesChanged = i % 6 == 0 ? random.Next(1, 20) : 0,
                    FilesSkipped = random.Next(0, 9), FilesFailed = random.Next(0, 3),
                    ReadMs = i % 11 == 0 ? random.Next(1, 4000) : 0, BytesRead = i % 11 == 0 ? random.Next(1, 50_000_000) : 0,
                    EmbedMs = i % 29 == 0 ? random.Next(1, 60_000) : 0, ChunksEmbedded = i % 29 == 0 ? random.Next(1, 20_000) : 0,
                });
            }
        }
        await SaveAsync(env, [], runs);
        var options = new JsonSerializerOptions { WriteIndented = false };

        foreach (var history in new[] { 0, 10, 50 })
        {
            log.Start();
            var windowed = await env.WithScopeAsync(sp => sp.GetRequiredService<IndexingAnalyticsService>().GetManyAsync(TestEnvironment.Admin, null, history, Ct));
            var commands = log.Stop();
            var whole = await env.WithScopeAsync(sp => sp.GetRequiredService<IndexingAnalyticsService>()
                .GetManyAsync(TestEnvironment.Admin, null, history, wholeHistory: true, Ct));

            Assert.Equal(JsonSerializer.Serialize(whole, options), JsonSerializer.Serialize(windowed, options));
            Assert.Equal(Projects.Length, windowed.Count);
            Assert.All(windowed, p => Assert.Equal(history, p.History.Count));
            Assert.All(windowed, p => Assert.Equal(1, p.Freshness.QueuedRuns));
            Assert.Contains(windowed, p => p.Durations.LastFullRebuildSeconds is not null && p.Durations.EmbeddingsPerSecond is not null);

            // At most the newest runs of each kind per project, never the history.
            var read = commands.Where(c => c.Sql.Contains("ci_index_runs", StringComparison.Ordinal)).ToList();
            Assert.True(read.All(c => c.Rows <= Projects.Length * Math.Max(history, IndexingAnalyticsService.RecentRuns) + 1), string.Join("; ", read.Select(c => c.Rows)));
            Assert.True(read.Sum(c => c.Rows) < runs.Count / 2, $"{read.Sum(c => c.Rows)} rows");
        }
    }

    private static async Task<TestEnvironment> CreateAsync(TestDatabase database, CommandLog log)
    {
        var env = await TestEnvironment.CreateAsync(database: database,
            configureServices: s => s.ConfigureDbContext<ContextIndexDbContext>(o => o.AddInterceptors(log)));
        foreach (var id in Projects)
        {
            var dir = Directory.CreateDirectory(Path.Combine(env.Root, "sources", id)).FullName;
            await env.CreateProjectAsync(id, ("docs", dir, SourceKind.Documentation));
        }
        return env;
    }

    private static Task<int> SaveAsync(TestEnvironment env, List<UsageEvent> events, List<IndexRun> runs) => env.WithScopeAsync(sp =>
    {
        var db = sp.GetRequiredService<ContextIndexDbContext>();
        db.UsageEvents.AddRange(events);
        db.IndexRuns.AddRange(runs);
        return db.SaveChangesAsync(Ct);
    });

    /// <summary>Records each command with the number of rows its reader returned.</summary>
    private sealed class CommandLog : DbCommandInterceptor
    {
        private readonly List<(string Sql, int Rows)> commands = [];
        private volatile bool enabled;

        public void Start()
        {
            lock (commands) commands.Clear();
            enabled = true;
        }

        public List<(string Sql, int Rows)> Stop()
        {
            enabled = false;
            lock (commands) return [.. commands];
        }

        public override InterceptionResult DataReaderDisposing(DbCommand command, DataReaderDisposingEventData eventData, InterceptionResult result)
        {
            if (enabled) lock (commands) commands.Add((command.CommandText, eventData.ReadCount));
            return result;
        }
    }
}
