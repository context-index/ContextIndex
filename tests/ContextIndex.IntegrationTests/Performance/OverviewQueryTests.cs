// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Data.Common;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// The overview (home page) aggregates usage and indexing history in the database: a bounded number of commands, each
/// returning a few rows however long the history is (it used to load up to 200,000 usage events and every index run, three
/// times), with the same figures as the in-memory computation over all events.
/// </summary>
public sealed class OverviewQueryTests
{
    private const int Events = 4000;
    private const int Runs = 400;
    private static readonly string[] Projects = ["alpha", "beta", "gamma"];
    private static readonly string[] Channels = ["mcp", "mcp", "ui", "api", "cli"];
    private static readonly string[] Operations = ["search", "search", "tool:search_knowledge", "tool:get_entity", "tool:analyze_impact", "get_document"];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Overview_reads_aggregates_not_history_and_matches_the_in_memory_figures(TestDatabase database)
    {
        var log = new CommandLog();
        await using var env = await TestEnvironment.CreateAsync(database: database,
            configureServices: s => s.ConfigureDbContext<ContextIndexDbContext>(o => o.AddInterceptors(log)));
        foreach (var id in Projects)
        {
            var dir = Directory.CreateDirectory(Path.Combine(env.Root, "sources", id)).FullName;
            await env.CreateProjectAsync(id, ("docs", dir, SourceKind.Documentation));
        }
        var (events, runs) = await SeedAsync(env);
        var reader = new AccessScope { IsAuthenticated = true, UserId = "user-1", DisplayName = "reader", ReadableProjects = new HashSet<string> { "alpha" } };

        foreach (var scope in new[] { TestEnvironment.Admin, reader })
        {
            log.Start();
            var (overview, reports, status, recent) = await env.WithScopeAsync(async sp =>
            {
                var statistics = sp.GetRequiredService<StatisticsService>();
                var indexStatus = sp.GetRequiredService<IndexStatusService>();
                return (await statistics.GetAsync(scope, null, 30, includeUsageBreakdown: false, Ct),
                        await statistics.GetAsync(scope, null, 30, Ct),
                        await indexStatus.GetAsync(scope, null, 0, Ct),
                        await indexStatus.GetRunsAsync(scope, null, 24, Ct));
            });
            var commands = log.Stop();

            // Shape: few commands; usage is only ever read as aggregates (GROUP BY / COUNT), and no command reads more than a few
            // dozen rows of the usage or run history.
            Assert.True(commands.Count <= 40, $"{commands.Count} commands");
            var usageCommands = commands.Where(c => c.Sql.Contains("ci_usage_events", StringComparison.Ordinal)).ToList();
            Assert.Equal(2 + 3, usageCommands.Count); // overview: latency histogram + MCP count; reports: histogram + channel/operation + days
            foreach (var command in usageCommands)
            {
                Assert.True(command.Sql.Contains("GROUP BY", StringComparison.OrdinalIgnoreCase) || command.Sql.Contains("COUNT(*)", StringComparison.OrdinalIgnoreCase), command.Sql);
                Assert.True(command.Rows <= 100, $"{command.Rows} rows: {command.Sql}");
            }
            foreach (var command in commands.Where(c => c.Sql.Contains("ci_index_runs", StringComparison.Ordinal)))
                Assert.True(command.Rows <= 30, $"{command.Rows} rows: {command.Sql}");
            Assert.True(commands.Where(c => c.Sql.Contains("ci_index_runs", StringComparison.Ordinal)).Sum(c => c.Rows) < Runs / 4);

            // Figures: identical to the previous in-memory aggregation over every event of the period.
            var visible = scope.IsAdministrator
                ? events
                : events.Where(e => (e.ProjectId is not null && scope.CanRead(e.ProjectId)) || e.UserId == scope.UserId).ToList();
            var period = visible.Where(e => e.Timestamp >= DateTimeOffset.UtcNow.AddDays(-30)).ToList();
            var searches = period.Where(e => e.Operation == "search").ToList();
            var durations = searches.Select(s => s.DurationMs).Order().ToArray();
            var mcp = period.Where(e => e.Channel == "mcp" && e.Operation.StartsWith("tool:", StringComparison.Ordinal)).ToList();
            foreach (var stats in new[] { overview, reports })
            {
                Assert.Equal(searches.Count, stats.SearchRequests);
                Assert.Equal(Math.Round(searches.Average(s => s.DurationMs), 1), stats.SearchAverageMs);
                Assert.Equal(durations[Math.Min(durations.Length - 1, (int)Math.Ceiling(durations.Length * 0.95) - 1)], stats.SearchP95Ms);
                Assert.Equal(mcp.Count, stats.McpRequests);

                var readable = Projects.Where(scope.CanRead).ToList();
                var visibleRuns = runs.Where(r => readable.Contains(r.ProjectId)).ToList();
                var periodRuns = visibleRuns.Where(r => r.QueuedAt >= DateTimeOffset.UtcNow.AddDays(-30)).ToList();
                Assert.Equal(periodRuns.Count, stats.RunsInPeriod);
                Assert.Equal(periodRuns.Count(r => r.Status == IndexRunStatus.Failed), stats.FailedRunsInPeriod);
                Assert.Equal(periodRuns.GroupBy(r => r.Status.ToString()).ToDictionary(g => g.Key, g => (long)g.Count()), stats.RunsByStatus.ToDictionary(c => c.Name, c => c.Count));
                foreach (var row in stats.PerProject)
                {
                    var projectRuns = visibleRuns.Where(r => r.ProjectId == row.ProjectId).ToList();
                    var lastOk = projectRuns.Where(r => r.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors).Max(r => r.FinishedAt);
                    var last = projectRuns.Where(r => r.FinishedAt is not null).MaxBy(r => r.FinishedAt);
                    Assert.Equal(lastOk?.ToUnixTimeMilliseconds(), row.LastSuccessfulIndex?.ToUnixTimeMilliseconds());
                    Assert.Equal(last?.Status.ToString(), row.LastRunStatus);
                    Assert.Equal(projectRuns.Count(r => r.Status == IndexRunStatus.Failed && r.QueuedAt >= DateTimeOffset.UtcNow.AddDays(-30)), row.FailedRuns);
                }
                Assert.Equal(readable.Count, stats.PerProject.Count);
            }
            // The breakdown is computed for reports only (the overview does not show it).
            Assert.Empty(overview.SearchesPerDay);
            Assert.Empty(overview.McpByOperation);
            Assert.Empty(overview.RequestsByChannel);
            Assert.Equal(mcp.GroupBy(e => e.Operation[5..]).ToDictionary(g => g.Key, g => (long)g.Count()), reports.McpByOperation.ToDictionary(c => c.Name, c => c.Count));
            Assert.Equal(period.GroupBy(e => e.Channel).ToDictionary(g => g.Key, g => (long)g.Count()), reports.RequestsByChannel.ToDictionary(c => c.Name, c => c.Count));
            Assert.True(reports.RequestsByChannel.Zip(reports.RequestsByChannel.Skip(1)).All(p => p.First.Count >= p.Second.Count));
            var expectedDays = searches.GroupBy(s => DateOnly.FromDateTime(s.Timestamp.UtcDateTime)).OrderBy(g => g.Key)
                .Select(g => new DailyPoint(g.Key, g.Count(), Math.Round(g.Average(x => x.DurationMs), 1))).ToList();
            Assert.Equal(expectedDays, reports.SearchesPerDay);

            // Index status: the latest completed / successful run per project, queued counts and the newest runs.
            var readableRuns = runs.Where(r => scope.CanRead(r.ProjectId)).ToList();
            foreach (var project in status.Projects)
            {
                var projectRuns = readableRuns.Where(r => r.ProjectId == project.ProjectId).OrderByDescending(r => r.QueuedAt).ToList();
                Assert.Equal(projectRuns.FirstOrDefault(r => r.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running))?.Id, project.LastRun?.Id);
                Assert.Equal(projectRuns.FirstOrDefault(r => r.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors)?.Id, project.LastSuccessfulRun?.Id);
                Assert.Equal(projectRuns.Count(r => r.Status == IndexRunStatus.Queued), project.QueuedRuns);
            }
            Assert.Equal(readableRuns.OrderByDescending(r => r.QueuedAt).Take(24).Select(r => r.Id), recent.Select(r => r.Id));
        }
    }

    /// <summary>
    /// A project is indexed, one of its files changes and is indexed, then the schedule runs 24 times without a change (12 hours with the
    /// default interval): the runs the overview's chart reads are still the two that changed files. The newest 24 runs of any kind are not.
    /// </summary>
    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Runs_that_changed_files_stay_readable_behind_scheduled_runs_without_changes(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var dir = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "alpha")).FullName;
        await File.WriteAllTextAsync(Path.Combine(dir, "a.md"), "# A\n\nFirst text.\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(dir, "b.md"), "# B\n\nSecond text.\n", Ct);
        await env.CreateProjectAsync("alpha", ("docs", dir, SourceKind.Documentation));
        var first = await env.IndexAsync("alpha");
        await File.WriteAllTextAsync(Path.Combine(dir, "a.md"), "# A\n\nChanged text, longer than before.\n", Ct);
        var second = await env.IndexAsync("alpha");
        for (var i = 0; i < 24; i++) await env.IndexAsync("alpha");
        Assert.Equal((2, 0), (first.FilesAdded, first.FilesChanged));
        Assert.Equal((0, 1), (second.FilesAdded, second.FilesChanged));

        var (newest, changes, finished) = await env.WithScopeAsync(async sp =>
        {
            var status = sp.GetRequiredService<IndexStatusService>();
            return (await status.GetRunsAsync(TestEnvironment.Admin, null, 24, Ct),
                    await status.GetRunsAsync(TestEnvironment.Admin, null, 24, Ct, filter: IndexRunFilter.WithFileChanges),
                    await status.GetRunsAsync(TestEnvironment.Admin, null, 6, Ct, filter: IndexRunFilter.Finished));
        });
        Assert.All(newest, r => Assert.Equal(0, r.FilesAdded + r.FilesChanged + r.FilesDeleted + r.FilesRenamed + r.FilesFailed));
        Assert.Equal([second.Id, first.Id], changes.Select(r => r.Id));
        Assert.Equal(newest.Take(6).Select(r => r.Id), finished.Select(r => r.Id));
    }

    /// <summary>What counts as a run with file changes: any changed or failed file, and a running run; never a queued one or one without a change.</summary>
    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Run_filters_read_the_runs_they_name(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        foreach (var id in new[] { "alpha", "beta" })
            await env.CreateProjectAsync(id, ("docs", Directory.CreateDirectory(Path.Combine(env.Root, "sources", id)).FullName, SourceKind.Documentation));
        var minutes = 0;
        IndexRun Run(IndexRunStatus status, string project = "alpha")
        {
            var queued = DateTimeOffset.UtcNow.AddMinutes(-++minutes);
            var ended = status is not (IndexRunStatus.Queued or IndexRunStatus.Running or IndexRunStatus.Paused);
            return new IndexRun { ProjectId = project, Status = status, QueuedAt = queued, FinishedAt = ended ? queued.AddSeconds(1) : null, FilesUnchanged = 9 };
        }
        IndexRun With(IndexRun run, Action<IndexRun> change) { change(run); return run; }
        var queued = Run(IndexRunStatus.Queued);
        var running = Run(IndexRunStatus.Running);
        var added = With(Run(IndexRunStatus.Succeeded), r => r.FilesAdded = 1);
        var changed = With(Run(IndexRunStatus.Succeeded), r => r.FilesChanged = 1);
        var deleted = With(Run(IndexRunStatus.Succeeded), r => r.FilesDeleted = 1);
        var renamed = With(Run(IndexRunStatus.Cancelled), r => r.FilesRenamed = 1);
        var failedFile = With(Run(IndexRunStatus.CompletedWithErrors), r => r.FilesFailed = 1);
        var nothing = Run(IndexRunStatus.Succeeded);
        var failed = Run(IndexRunStatus.Failed);
        var other = With(Run(IndexRunStatus.Succeeded, "beta"), r => r.FilesChanged = 4);
        var reader = new AccessScope { IsAuthenticated = true, UserId = "user-1", DisplayName = "reader", ReadableProjects = new HashSet<string> { "alpha" } };
        var (changes, finished, readable) = await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IIndexingDb>();
            db.IndexRuns.AddRange(queued, running, added, changed, deleted, renamed, failedFile, nothing, failed, other);
            await db.SaveChangesAsync(Ct);
            var status = sp.GetRequiredService<IndexStatusService>();
            return (await status.GetRunsAsync(TestEnvironment.Admin, null, 50, Ct, filter: IndexRunFilter.WithFileChanges),
                    await status.GetRunsAsync(TestEnvironment.Admin, null, 50, Ct, filter: IndexRunFilter.Finished),
                    await status.GetRunsAsync(reader, null, 50, Ct, filter: IndexRunFilter.WithFileChanges));
        });
        Assert.Equal(new[] { running, added, changed, deleted, renamed, failedFile, other }.Select(r => r.Id), changes.Select(r => r.Id));
        Assert.Equal(new[] { added, changed, deleted, renamed, failedFile, nothing, failed, other }.Select(r => r.Id), finished.Select(r => r.Id));
        Assert.Equal(new[] { running, added, changed, deleted, renamed, failedFile }.Select(r => r.Id), readable.Select(r => r.Id));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Utc_day_number_is_translated_for_the_provider(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var instants = new List<DateTimeOffset>
        {
            new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), new(2026, 3, 1, 23, 59, 59, 999, TimeSpan.Zero), new(1999, 12, 31, 12, 0, 0, TimeSpan.Zero),
        };
        // SQLite keeps the offset (PostgreSQL only accepts UTC): the day is the UTC day either way.
        if (database == TestDatabase.Sqlite)
            instants.AddRange([new DateTimeOffset(2026, 3, 1, 22, 30, 0, TimeSpan.FromHours(-8)), new DateTimeOffset(2026, 3, 2, 1, 15, 0, TimeSpan.FromHours(5.5))]);
        var days = await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IReportsDb>();
            db.UsageEvents.AddRange(instants.Select((t, i) => new UsageEvent { Timestamp = t, Channel = "test", Operation = "day", DurationMs = i }));
            await db.SaveChangesAsync(Ct);
            return await db.UsageEvents.AsNoTracking().Where(u => u.Operation == "day").OrderBy(u => u.DurationMs)
                .Select(u => UsageDbFunctions.UtcDayNumber(u.Timestamp)).ToListAsync(Ct);
        });
        Assert.Equal(instants.Select(t => DateOnly.FromDateTime(t.UtcDateTime).DayNumber), days);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Ordinal_prefix_test_is_case_sensitive_and_exact(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        string[] operations = ["tool:search_knowledge", "tool:", "TOOL:get_entity", "Tool:x", "tool", "toolbox", "tool;x", "tool9", "search", "xtool:a", "tool:ü"];
        var (constant, parameter) = await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IReportsDb>();
            db.UsageEvents.AddRange(operations.Select(o => new UsageEvent { Channel = "prefix", Operation = o }));
            await db.SaveChangesAsync(Ct);
            var rows = db.UsageEvents.AsNoTracking().Where(u => u.Channel == "prefix");
            var prefix = "tool:";
            return (await rows.Where(u => UsageDbFunctions.StartsWithOrdinal(u.Operation, "tool:")).Select(u => u.Operation).OrderBy(o => o).ToListAsync(Ct),
                    await rows.Where(u => UsageDbFunctions.StartsWithOrdinal(u.Operation, prefix)).Select(u => u.Operation).OrderBy(o => o).ToListAsync(Ct));
        });
        var expected = operations.Where(o => o.StartsWith("tool:", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(expected, constant.Order(StringComparer.Ordinal));
        Assert.Equal(expected, parameter.Order(StringComparer.Ordinal));
    }

    private static async Task<(List<UsageEvent> Events, List<IndexRun> Runs)> SeedAsync(TestEnvironment env)
    {
        var random = new Random(7);
        var now = DateTimeOffset.UtcNow;
        // Whole minutes and nothing within a day of the period boundary: the expected figures never depend on timing.
        DateTimeOffset Age(int minDays, int maxDays) => now.AddMinutes(-random.Next(minDays * 1440, maxDays * 1440));
        var events = Enumerable.Range(0, Events).Select(i => new UsageEvent
        {
            Timestamp = i % 5 == 0 ? Age(31, 80) : Age(0, 29),
            Channel = Channels[random.Next(Channels.Length)],
            Operation = Operations[random.Next(Operations.Length)],
            ProjectId = random.Next(8) == 0 ? null : Projects[random.Next(Projects.Length)],
            UserId = $"user-{random.Next(4)}",
            DurationMs = random.Next(10) == 0 ? random.Next(200, 230) : random.Next(1, 40),
        }).ToList();
        var runs = Enumerable.Range(0, Runs).Select(i =>
        {
            // Distinct times (no ties in "latest run"), spread over ~55 days.
            var queued = now.AddMinutes(-(i * 200 + random.Next(1, 200)));
            var status = (i % 11) switch
            {
                0 => IndexRunStatus.Failed, 1 => IndexRunStatus.CompletedWithErrors, 2 => IndexRunStatus.Cancelled,
                3 when i % 3 == 0 => IndexRunStatus.Queued, _ => IndexRunStatus.Succeeded,
            };
            return new IndexRun
            {
                ProjectId = Projects[i % Projects.Length], Trigger = IndexTrigger.Watch, Status = status, QueuedAt = queued,
                StartedAt = status == IndexRunStatus.Queued ? null : queued.AddSeconds(1),
                FinishedAt = status == IndexRunStatus.Queued ? null : queued.AddSeconds(2 + random.Next(600)),
            };
        }).ToList();
        await env.WithScopeAsync(async sp =>
        {
            sp.GetRequiredService<IReportsDb>().UsageEvents.AddRange(events);
            sp.GetRequiredService<IIndexingDb>().IndexRuns.AddRange(runs);
            return await sp.GetRequiredService<ContextIndexDbContext>().SaveChangesAsync(Ct);
        });
        return (events, runs);
    }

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
