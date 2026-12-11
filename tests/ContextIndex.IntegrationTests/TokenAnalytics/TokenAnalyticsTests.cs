// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.TokenAnalytics;
using ContextIndex.IntegrationTests.Extensions;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.TokenAnalytics;

/// <summary>
/// The token analytics of the free core: one record per measured call with counts only (proved: no query, passage, file name or path is
/// stored, neither in the tables nor in the exports), the batched writer and its measured overhead, the daily rollup and the raw retention,
/// the summary (administrators: everything with filters; everyone else: the own usage), the audited CSV and JSON exports and deletions, the
/// switch to turn the collection off and the plugin API 1.6 reader of the <c>savings-report</c> point.
/// </summary>
public sealed class TokenAnalyticsTests(ITestOutputHelper output)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Appears in the query, the document text, the file name and the folder: it must never reach the token analytics.</summary>
    private const string Marker = "zebrafalcon7731";

    private static readonly AccessScope Alice = new()
    {
        IsAuthenticated = true, UserId = "alice-id", DisplayName = "alice", ReadableProjects = null, Channel = "ui",
    };

    private static async Task<(TestEnvironment Env, FakeExtensionResolver Resolver)> CreateAsync(TestDatabase database = TestDatabase.Sqlite)
    {
        var resolver = new FakeExtensionResolver();
        var env = await TestEnvironment.CreateAsync(database: database, configureServices: s => s.AddSingleton<IExtensionPointResolver>(resolver));
        return (env, resolver);
    }

    private static async Task IndexAsync(TestEnvironment env)
    {
        var folder = Path.Combine(env.Root, "sources", "folder-" + Marker);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, $"notes-{Marker}.md"),
            $"# Warehouse\n\nThe warehouse team ships the orders daily. Secret phrase {Marker} in the passage.\n\n## Returns\n\nReturns go back to the warehouse.\n", Ct);
        await env.CreateProjectAsync("alpha", ("docs", folder, SourceKind.Documentation));
        await env.IndexAsync("alpha");
    }

    private static Task<List<TokenUsageRecord>> RecordsAsync(TestEnvironment env) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().TokenUsage.AsNoTracking().OrderBy(r => r.Id).ToListAsync(Ct));

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_search_is_one_record_of_counts_and_no_content_reaches_the_tables_or_the_exports(TestDatabase database)
    {
        var (env, _) = await CreateAsync(database);
        await using (env)
        {
            await IndexAsync(env);
            var search = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = "warehouse " + Marker, Mode = "keyword", Projects = ["alpha"] }, Ct));
            Assert.NotEmpty(search.Results);
            var recorder = env.Services.GetRequiredService<TokenAnalyticsRecorder>();
            Assert.True(await recorder.FlushAsync(Ct) >= 1);

            var record = Assert.Single(await RecordsAsync(env));
            Assert.Equal("search-keyword", record.Operation);
            Assert.Equal("alpha", record.ProjectId);
            Assert.Equal("local", record.UserId);
            Assert.Equal(TokenClientKinds.Local, record.ClientKind);
            Assert.Equal(search.Results.Count, record.ResultCount);
            Assert.True(record.ReturnedTokens > 0);
            Assert.True(record.NaiveTokens >= record.ReturnedTokens);
            Assert.Equal(TokenEstimationMethods.WholeFiles, record.EstimationMethod);
            Assert.Equal(TokenEstimationMethods.WholeFilesVersion, record.EstimationVersion);
            Assert.Equal(TokenCountingMethods.Chars4, record.CountingMethod);
            Assert.Equal(DateOnly.FromDateTime(record.Timestamp.UtcDateTime).DayNumber, record.Day);

            // The schema itself holds no free text: every text column is an id, a name of a fixed set or a bounded label.
            string[] allowed = ["Channel", "Operation", "ProjectId", "UserId", "ClientKind", "ClientId", "ClientName", "EstimationMethod", "CountingMethod"];
            Assert.Equal(allowed.Order(), typeof(TokenUsageRecord).GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).Order());
            Assert.Equal(allowed.Except(["EstimationMethod"]).Order(),
                typeof(TokenUsageDaily).GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).Order());

            // Neither the marker of the query, the passage, the file name nor the folder is anywhere in the stored rows, the rollups or the exports.
            var service = env.Services.GetRequiredService<TokenAnalyticsService>();
            await env.WithScopeAsync(async sp =>
            {
                // Make yesterday's rollup contain today's record, so the rollup table is checked too.
                var db = sp.GetRequiredService<ContextIndexDbContext>();
                await db.TokenUsage.ExecuteUpdateAsync(u => u.SetProperty(r => r.Day, r => r.Day - 1), Ct);
                return 0;
            });
            await service.RollupAsync(Ct);
            var daily = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().TokenUsageDaily.AsNoTracking().ToListAsync(Ct));
            Assert.Single(daily);
            var stored = JsonSerializer.Serialize(new { records = await RecordsAsync(env), daily });
            var query = new TokenAnalyticsQuery { Range = "7d" };
            var exports = new List<string>();
            foreach (var kind in TokenAnalyticsExports.Kinds)
                foreach (var format in TokenAnalyticsExports.Formats)
                {
                    var export = await service.ExportAsync(TestEnvironment.Admin, query, kind, format, Ct);
                    Assert.Equal(1, export.Rows);
                    exports.Add(export.Content);
                }
            foreach (var text in exports.Prepend(stored))
            {
                Assert.DoesNotContain(Marker, text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("warehouse", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(".md", text, StringComparison.OrdinalIgnoreCase);
            }
            Assert.StartsWith("id,timestamp,channel,operation,project,user,client_kind,client_id,client_name,returned_tokens,naive_tokens,", exports[0], StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Records_carry_the_client_of_the_flow_the_chat_count_and_bounded_untrusted_labels()
    {
        var (env, _) = await CreateAsync();
        await using (env)
        {
            var meter = env.Services.GetRequiredService<ISavingsMeter>();
            using (TokenUsageClientContext.Begin(() => new TokenUsageClient(TokenClientKinds.McpClient, "claude-code", "Claude\u0007 Code é" + new string('x', 200))))
                meter.Record(new SavingsObservation("mcp", "get_document", "alpha", "alice-id", 120, null, 15, 1));
            using (TokenUsageClientContext.Begin(() => new TokenUsageClient(TokenClientKinds.ApiKey, "key-1")))
                meter.Record(new SavingsObservation("api", "GET /api/v1/projects/{projectId}/documents", "alpha", "alice-id", 40, null, 3));
            meter.Record(new SavingsObservation("chat", "answer", null, "alice-id", 900, null, 2500, 4, TokenCountingMethods.Model));
            meter.Record(new SavingsObservation("ui", "search-hybrid", "alpha", "alice-id", 10, 400, 30, 2, "made-up"));
            await env.Services.GetRequiredService<TokenAnalyticsRecorder>().FlushAsync(Ct);

            var records = await RecordsAsync(env);
            Assert.Equal(4, records.Count);
            var mcp = records[0];
            Assert.Equal((TokenClientKinds.McpClient, "claude-code"), (mcp.ClientKind, mcp.ClientId));
            Assert.Equal(TokenUsageRecord.ClientNameLength, mcp.ClientName!.Length);
            Assert.True(mcp.ClientName.All(c => c is >= ' ' and <= '~'));
            Assert.Equal((TokenEstimationMethods.None, 0), (mcp.EstimationMethod, mcp.EstimationVersion));
            Assert.Equal((TokenClientKinds.ApiKey, "key-1"), (records[1].ClientKind, records[1].ClientId));
            Assert.Equal((TokenClientKinds.Chat, TokenCountingMethods.Model, 4), (records[2].ClientKind, records[2].CountingMethod, records[2].ResultCount));
            // An unknown counting method is stored as the estimate, never as an actual count.
            Assert.Equal((TokenClientKinds.Ui, TokenCountingMethods.Chars4), (records[3].ClientKind, records[3].CountingMethod));

            var summary = await env.Services.GetRequiredService<TokenAnalyticsService>().SummaryAsync(TestEnvironment.Admin, new TokenAnalyticsQuery(), "ui", Ct);
            Assert.Equal(4, summary.Totals.Calls);
            Assert.Equal(1070, summary.Totals.ReturnedTokens);
            Assert.Equal((400, 1, 10, 390), (summary.Totals.NaiveTokens, summary.Totals.NaiveCalls, summary.Totals.NaiveReturnedTokens, summary.Totals.SavedTokens));
            Assert.Equal(3, summary.Totals.EstimatedCalls);
            Assert.Equal(["api", "chat", "mcp", "ui"], summary.ByChannel.Select(c => c.Channel));
            Assert.NotNull(summary.Overhead);
        }
    }

    [Fact]
    public async Task The_rollup_keeps_the_totals_after_the_raw_retention_and_the_summary_reads_both()
    {
        var (env, _) = await CreateAsync();
        await using (env)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            await env.WithScopeAsync(async sp =>
            {
                var db = sp.GetRequiredService<ContextIndexDbContext>();
                foreach (var (daysAgo, tokens) in new[] { (200, 100L), (200, 50L), (120, 70L), (3, 30L), (0, 5L) })
                {
                    var day = today.AddDays(-daysAgo);
                    db.TokenUsage.Add(new TokenUsageRecord
                    {
                        Timestamp = new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero), Day = day.DayNumber, Channel = "mcp", Operation = "search_knowledge",
                        ProjectId = "alpha", UserId = daysAgo == 3 ? "alice-id" : "bob-id", ClientKind = TokenClientKinds.ApiKey, ClientId = "key-1",
                        ReturnedTokens = tokens, NaiveTokens = tokens * 10, EstimationMethod = TokenEstimationMethods.WholeFiles,
                        EstimationVersion = 1, CountingMethod = TokenCountingMethods.Chars4, ResultCount = 2, DurationMs = 9,
                    });
                }
                await db.SaveChangesAsync(Ct);
                return 0;
            });
            var service = env.Services.GetRequiredService<TokenAnalyticsService>();
            // Raw records are never deleted before their day is rolled up.
            Assert.Equal(0, await service.PurgeAsync(Ct));
            Assert.Equal(3, await service.RollupAsync(Ct));
            Assert.Equal(3, await service.PurgeAsync(Ct)); // 90 days by default: the two records of 200 days ago and the one of 120 days ago
            var remaining = await RecordsAsync(env);
            Assert.Equal([30L, 5L], remaining.Select(r => r.ReturnedTokens));
            var rollups = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().TokenUsageDaily.AsNoTracking().OrderBy(d => d.Day).ToListAsync(Ct));
            Assert.Equal([(2L, 150L), (1L, 70L), (1L, 30L)], rollups.Select(d => (d.Calls, d.ReturnedTokens)));

            // The history since the installation: rollups for the old days, raw records for today.
            var all = await service.SummaryAsync(TestEnvironment.Admin, new TokenAnalyticsQuery { Range = "all" }, "api", Ct);
            Assert.Equal(today.AddDays(-200), all.OldestDay);
            Assert.Equal((5L, 255L, 2550L), (all.Totals.Calls, all.Totals.ReturnedTokens, all.Totals.NaiveTokens));
            Assert.Equal(4, all.ByDay.Count);
            // Rolling up again (the overlap days) does not count twice.
            await service.RollupAsync(Ct);
            Assert.Equal(255, (await service.SummaryAsync(TestEnvironment.Admin, new TokenAnalyticsQuery { Range = "all" }, "api", Ct)).Totals.ReturnedTokens);

            // Everyone else sees only the own usage, also when asking for another user.
            var own = await service.SummaryAsync(Alice, new TokenAnalyticsQuery { Range = "all", UserId = "bob-id" }, "ui", Ct);
            Assert.True(own.OwnOnly);
            Assert.Equal((1L, 30L), (own.Totals.Calls, own.Totals.ReturnedTokens));
            Assert.Null(own.Overhead);
            await Assert.ThrowsAsync<AccessDeniedException>(() => service.SummaryAsync(AccessScope.Anonymous, new TokenAnalyticsQuery(), "api", Ct));

            // The plugin reader: filters, paging and the daily totals of rolled-up and current days.
            var reader = service.Reader;
            var info = await reader.GetInfoAsync(Ct);
            Assert.Equal((true, 90, today.AddDays(-200), today.AddDays(-1)), (info.Enabled, info.RawRetentionDays, info.OldestDay, info.RolledUpThrough));
            var filter = new TokenAnalyticsFilter(today.AddDays(-365), today, Limit: 1);
            var first = Assert.Single(await reader.ReadRecordsAsync(filter, Ct));
            var second = Assert.Single(await reader.ReadRecordsAsync(filter with { AfterId = first.Id }, Ct));
            Assert.Equal([30L, 5L], new[] { first.ReturnedTokens, second.ReturnedTokens });
            Assert.Empty(await reader.ReadRecordsAsync(filter with { AfterId = second.Id }, Ct));
            var days = await reader.ReadDailyAsync(new TokenAnalyticsFilter(today.AddDays(-365), today, UserId: "bob-id"), Ct);
            Assert.Equal([150L, 70L, 5L], days.Select(d => d.ReturnedTokens));
            Assert.All(days, d => Assert.Equal(("key-1", "alpha"), (d.ClientId, d.ProjectId)));
            await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadRecordsAsync(new TokenAnalyticsFilter(today, today.AddDays(-1)), Ct));
        }
    }

    [Fact]
    public async Task Exports_and_deletions_are_for_administrators_and_audited_with_what_they_did()
    {
        var (env, _) = await CreateAsync();
        await using (env)
        {
            var meter = env.Services.GetRequiredService<ISavingsMeter>();
            for (var i = 0; i < 3; i++) meter.Record(new SavingsObservation("mcp", "get_document", "alpha", "alice-id", 10 + i, null, 1));
            var service = env.Services.GetRequiredService<TokenAnalyticsService>();
            await Assert.ThrowsAsync<AccessDeniedException>(() => service.ExportAsync(Alice, new TokenAnalyticsQuery(), "records", "csv", Ct));
            await Assert.ThrowsAsync<AccessDeniedException>(() => service.DeleteAsync(Alice, null, null, Ct));
            await Assert.ThrowsAsync<ArgumentException>(() => service.ExportAsync(TestEnvironment.Admin, new TokenAnalyticsQuery(), "records", "xml", Ct));
            await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteAsync(TestEnvironment.Admin, DateOnly.FromDateTime(DateTime.UtcNow), null, Ct));

            // The export flushes nothing itself, but the records written by the writer are there; JSON carries the same rows.
            await env.Services.GetRequiredService<TokenAnalyticsRecorder>().FlushAsync(Ct);
            var json = await service.ExportAsync(TestEnvironment.Admin, new TokenAnalyticsQuery { Range = "7d", ClientKind = TokenClientKinds.Session }, "records", "json", Ct);
            Assert.Equal(3, json.Rows);
            Assert.Equal("application/json", json.ContentType);
            Assert.Equal(3, JsonDocument.Parse(json.Content).RootElement.GetArrayLength());
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            // The deletion also removes what is still queued.
            meter.Record(new SavingsObservation("mcp", "get_document", "alpha", "alice-id", 99, null, 1));
            var deleted = await service.DeleteAsync(TestEnvironment.Admin, today, today, Ct);
            Assert.Equal((4, 0), (deleted.Records, deleted.DailyRows));
            Assert.Empty(await RecordsAsync(env));

            var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
                .Where(a => a.Action.StartsWith("token-analytics.")).OrderBy(a => a.Id).ToListAsync(Ct));
            Assert.Equal(["token-analytics.exported", "token-analytics.deleted"], audit.Select(a => a.Action));
            Assert.Contains("format=json kind=records", audit[0].Details, StringComparison.Ordinal);
            Assert.Contains("clientKind=session rows=3", audit[0].Details, StringComparison.Ordinal);
            Assert.Contains("records=4 rollups=0", audit[1].Details, StringComparison.Ordinal);
            Assert.All(audit, a => Assert.Equal("local-admin", a.Actor));
            Assert.Contains(AuditActions.All, a => a.Name == "token-analytics.exported");
        }
    }

    [Fact]
    public async Task Turning_the_collection_off_stops_new_records_and_the_csv_neutralizes_formulas()
    {
        var (env, _) = await CreateAsync();
        await using (env)
        {
            var settingsStore = env.Services.GetRequiredService<ISettingsStore>();
            var settings = await settingsStore.GetAsync(Ct);
            Assert.True(settings.TokenAnalyticsEnabled);
            Assert.Equal(90, settings.TokenAnalyticsRawRetentionDays);
            settings.TokenAnalyticsRawRetentionDays = 3;
            await Assert.ThrowsAnyAsync<Exception>(() => settingsStore.SaveAsync(settings, "admin", Ct));
            settings.TokenAnalyticsRawRetentionDays = 30;
            settings.TokenAnalyticsEnabled = false;
            await settingsStore.SaveAsync(settings, "admin", Ct);

            var recorder = env.Services.GetRequiredService<TokenAnalyticsRecorder>();
            var meter = env.Services.GetRequiredService<ISavingsMeter>();
            meter.Record(new SavingsObservation("mcp", "get_document", "alpha", "alice-id", 10, null, 1));
            // The writer reads the setting before it writes: what was queued is discarded, later calls are not even queued.
            Assert.Equal(0, await recorder.FlushAsync(Ct));
            Assert.False(recorder.Enabled);
            meter.Record(new SavingsObservation("mcp", "get_document", "alpha", "alice-id", 10, null, 1));
            Assert.Equal(0, recorder.Pending);
            Assert.Empty(await RecordsAsync(env));
            var summary = await env.Services.GetRequiredService<TokenAnalyticsService>().SummaryAsync(TestEnvironment.Admin, new TokenAnalyticsQuery(), "ui", Ct);
            Assert.False(summary.Enabled);
            Assert.Equal(30, summary.RawRetentionDays);

            var csv = TokenAnalyticsService.RecordsCsv([new TokenUsageRecordView(1, DateTimeOffset.UnixEpoch, "mcp", "=HYPERLINK(\"x\")", null, null, "mcp-client", "@cmd",
                "a,b", 1, null, "none", 0, "chars4", 0, 0)]);
            Assert.Contains(",\"'=HYPERLINK(\"\"x\"\")\",", csv, StringComparison.Ordinal);
            Assert.Contains(",'@cmd,\"a,b\",", csv, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_savings_report_plugin_gets_the_reader_once()
    {
        var (env, resolver) = await CreateAsync();
        await using (env)
        {
            var report = new TestSavingsReport();
            resolver.Add(PluginExtensionPoints.SavingsReport, report);
            var service = env.Services.GetRequiredService<TokenAnalyticsService>();
            service.AttachReaders();
            service.AttachReaders();
            var reader = Assert.Single(report.Readers);
            Assert.Same(service.Reader, reader);
            Assert.True((await reader.GetInfoAsync(Ct)).Enabled);
        }
    }

    [Fact]
    public async Task Recording_costs_microseconds_on_the_request_path_and_the_batches_are_written_off_it()
    {
        var (env, _) = await CreateAsync();
        await using (env)
        {
            var recorder = env.Services.GetRequiredService<TokenAnalyticsRecorder>();
            var observation = new SavingsObservation("mcp", "search_knowledge", "alpha", "alice-id", 1200, 30000, 12, 8);
            var client = new TokenUsageClient(TokenClientKinds.ApiKey, "key-1", "Claude Code");
            const int calls = 5000;
            for (var i = 0; i < 200; i++) recorder.Record(observation, client); // warm-up
            await recorder.FlushAsync(Ct);
            var started = Stopwatch.GetTimestamp();
            for (var i = 0; i < calls; i++) recorder.Record(observation, client);
            var perCall = Stopwatch.GetElapsedTime(started).TotalMicroseconds / calls;
            var flushStarted = Stopwatch.GetTimestamp();
            Assert.Equal(calls, await recorder.FlushAsync(Ct));
            var flush = Stopwatch.GetElapsedTime(flushStarted);
            var overhead = recorder.Overhead;
            output.WriteLine($"Record: {perCall:0.00} µs per call (measured by the recorder: {overhead.RecordMicroseconds:0.00} µs); " +
                             $"write: {calls} records in {flush.TotalMilliseconds:0} ms ({overhead.Batches} batches, {overhead.BatchMilliseconds:0.0} ms per batch)");
            Assert.Equal(calls + 200, overhead.Written);
            Assert.Equal(0, overhead.Dropped);
            Assert.True(overhead.Batches >= calls / TokenAnalyticsRecorder.BatchSize);
            // Generous bounds for a shared test machine: a call costs a few microseconds, a 500-record batch tens of milliseconds.
            Assert.True(perCall < 100, $"Recording took {perCall:0.0} µs per call.");
            Assert.True(overhead.BatchMilliseconds < 5000, $"A batch took {overhead.BatchMilliseconds:0} ms.");
        }
    }
}
