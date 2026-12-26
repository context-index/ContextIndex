// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.TokenAnalytics;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// The collector and sender against a real management database (SQLite, and PostgreSQL when configured): hourly buckets from the stored
/// telemetry, the preview without names, signed idempotent sends to a fake receiver, rows that are never selected again, disabling,
/// no receiver, tamper detection and pruning.
/// </summary>
public sealed class UsageStatisticsServiceTests
{
    // Values a report must never contain: names, paths, queries, user names and custom model names of the seeded data.
    private const string SentinelProject = "sentinel-proj-7f3a";
    private const string SentinelProjectName = "Sentinel Secret Project";
    private const string SentinelQuery = "sentinel query about salaries";
    private const string SentinelUser = "sentinel-user-91";
    private const string SentinelPath = "C:\\Users\\sentinel\\private";
    private const string SentinelModel = "sentinel-private-finetune";
    private static readonly string[] Sentinels = [SentinelProject, SentinelProjectName, SentinelQuery, SentinelUser, "sentinel", "salaries", SentinelModel];

    private static readonly DateTimeOffset Start = new(2026, 11, 20, 10, 20, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Hour10 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    internal static async Task<(TestEnvironment Env, UsageStatisticsService Service, FakeUsageReceiver Receiver, ManualTimeProvider Clock)> CreateAsync(
        TestDatabase database = TestDatabase.Sqlite, string? endpoint = FakeUsageReceiver.Endpoint)
    {
        var receiver = new FakeUsageReceiver();
        var env = await TestEnvironment.CreateAsync(database: database,
            settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:UsageStatistics:Endpoint"] = endpoint },
            configureServices: s => s.AddHttpClient(UsageReceiverClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => receiver));
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EPHEMERAL_KEYS") == "1")
        {
            // These tests reopen their throwaway key ring between calls. Seed it in the fixture's private
            // temp directory so Windows service accounts can exercise that path without their own DPAPI profile.
            var keys = env.Services.GetRequiredService<ContextIndex.Infrastructure.Configuration.DataPaths>().KeysDirectory;
            var provider = DataProtectionProvider.Create(new DirectoryInfo(keys), builder =>
                builder.SetApplicationName(ContextIndex.Infrastructure.Configuration.DataProtectionSetup.ApplicationName));
            provider.CreateProtector("test-fixture").Protect("initialize");
            (provider as IDisposable)?.Dispose();
        }
        var service = env.Services.GetRequiredService<UsageStatisticsService>();
        var clock = new ManualTimeProvider(Start);
        service.Clock = clock;
        await service.SetEnabledAsync(true, "test", null, CancellationToken.None);
        return (env, service, receiver, clock);
    }

    /// <summary>One of everything the collector reads, in the hour 10:00–11:00 (with sentinel names everywhere a name could leak).</summary>
    internal static async Task SeedHourAsync(TestEnvironment env, DateTimeOffset at)
    {
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            if (!await db.Projects.AnyAsync(p => p.Id == SentinelProject))
                db.Projects.Add(new Project { Id = SentinelProject, Name = SentinelProjectName, Description = SentinelPath });
            var hour = Resolution.Floor(at, Resolution.Hour);
            db.RequestMetrics.AddRange(
                new RequestMetric
                {
                    ResolutionMinutes = Resolution.Hour, BucketStart = hour, Instance = "host-a", Channel = "api", Operation = "GET /api/v1/projects/{projectId}/documents",
                    StatusCode = 200, Count = 7, ProjectId = SentinelProject, UserId = SentinelUser, ClientLabel = SentinelModel,
                },
                new RequestMetric { ResolutionMinutes = Resolution.Hour, BucketStart = hour, Instance = "host-b", Channel = "api", Operation = "GET /api/v1/search", StatusCode = 500, Count = 2, Failures = 2 },
                new RequestMetric { ResolutionMinutes = Resolution.Minute, BucketStart = hour, Instance = "host-a", Channel = "api", Operation = "GET /api/v1/search", StatusCode = 200, Count = 99 },
                new RequestMetric { ResolutionMinutes = Resolution.Hour, BucketStart = hour, Instance = "mcp", Channel = "mcp", Transport = "stdio", Operation = "search", StatusCode = 200, Count = 4, Failures = 1 },
                new RequestMetric { ResolutionMinutes = Resolution.Hour, BucketStart = hour, Instance = "host-a", Channel = "mcp-http", Operation = "POST /mcp", StatusCode = 401, Count = 3 });
            db.UsageEvents.AddRange(
                new UsageEvent { Timestamp = at, Channel = "api", Operation = "search", Mode = "hybrid", DurationMs = 80, ProjectId = SentinelProject, UserId = SentinelUser, Detail = SentinelQuery },
                new UsageEvent { Timestamp = at, Channel = "mcp", Operation = "search", Mode = "keyword", DurationMs = 3000 },
                new UsageEvent { Timestamp = at, Channel = "ui", Operation = "search", Mode = "semantic", Success = false, DurationMs = 10 },
                new UsageEvent { Timestamp = at, Channel = "evaluation", Operation = "search", Mode = "hybrid", DurationMs = 10 },
                new UsageEvent { Timestamp = at, Channel = "api", Operation = "get_document", ProjectId = SentinelProject });
            db.IndexRuns.Add(new IndexRun
            {
                ProjectId = SentinelProject, Trigger = IndexTrigger.Manual, Status = IndexRunStatus.Succeeded, RequestedBy = SentinelUser, StartedAt = at.AddSeconds(-90),
                FinishedAt = at, FilesAdded = 3, FilesChanged = 2, ChunksWritten = 40, ChunksEmbedded = 40, TokensEmbedded = 5_120, Error = SentinelPath, Summary = SentinelPath,
            });
            db.IndexRuns.Add(new IndexRun { ProjectId = SentinelProject, Trigger = IndexTrigger.Watch, Status = IndexRunStatus.Failed, StartedAt = at.AddSeconds(-1), FinishedAt = at });
            db.ChatUsage.AddRange(
                new ChatUsageRecord
                {
                    Timestamp = at, UserId = SentinelUser, Model = "local:qwen3-4b-q4km", NewConversation = true, ProjectSearch = true, CompletionTokens = 300,
                    PromptTokens = 1000, DurationMs = 11000, FirstTokenMs = 1000, ToolCalls = 2, WebSearches = 1,
                },
                new ChatUsageRecord { Timestamp = at, UserId = SentinelUser, Model = "local:" + SentinelModel, DocumentationOnly = true, Status = "error", CompletionTokens = 10, DurationMs = 100, FirstTokenMs = 50 });
            db.TokenUsage.AddRange(
                Measured("api", 300, 2_000), Measured("api", 100, null), Measured("chat", 900, null), Measured(SentinelModel, 5, null));
            TokenUsageRecord Measured(string channel, long returned, long? baseline) => new()
            {
                Timestamp = at, Day = DateOnly.FromDateTime(at.UtcDateTime).DayNumber, Channel = channel.Length <= 16 ? channel : channel[..16], Operation = "search",
                ProjectId = SentinelProject, UserId = SentinelUser, ClientName = SentinelModel, ReturnedTokens = returned, NaiveTokens = baseline,
            };
            db.ChatModelEvents.AddRange(
                new ChatModelEventRecord { At = at, Model = "local:qwen3-4b-q4km", Kind = ModelRuntimeEventKinds.AutoLoaded, Detail = "GPU NVIDIA GeForce RTX 4090, 36/36 layers, 2 parallel; load 800 ms", Actor = SentinelUser },
                new ChatModelEventRecord { At = at, Model = "local:" + SentinelModel, Kind = ModelRuntimeEventKinds.LoadFailed, Detail = SentinelPath },
                new ChatModelEventRecord { At = at, Model = "local:qwen3-4b-q4km", Kind = ModelRuntimeEventKinds.Ejected });
            db.AuditEvents.AddRange(
                new AuditEvent { Timestamp = at, Actor = SentinelUser, Action = UsageSourceReader.ModelInstalledAction, Target = "chat-model:qwen3-4b-q4km", Details = SentinelPath },
                new AuditEvent { Timestamp = at, Actor = SentinelUser, Action = UsageSourceReader.ModelInstalledAction, Target = "chat-model:" + SentinelModel });
            await db.SaveChangesAsync();
            return 0;
        });
    }

    private static async Task<List<UsageBucket>> BucketsAsync(TestEnvironment env) =>
        await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().UsageBuckets.AsNoTracking().OrderBy(b => b.Sequence).ToListAsync());

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Closed_hours_become_chained_buckets_of_counters_from_the_stored_telemetry(TestDatabase database)
    {
        var (env, service, _, clock) = await CreateAsync(database);
        await using var _ = env;
        await SeedHourAsync(env, Start);

        // The hour in progress is not sealed, nor the last one within the first five minutes after it ended.
        Assert.Equal(0, await service.SealAsync(CancellationToken.None));
        clock.Set(Hour10.AddHours(1).AddMinutes(3));
        Assert.Equal(0, await service.SealAsync(CancellationToken.None));
        clock.Set(Hour10.AddHours(1).AddMinutes(6));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));
        Assert.Equal(0, await service.SealAsync(CancellationToken.None));

        var bucket = Assert.Single(await BucketsAsync(env));
        Assert.Equal(Hour10, bucket.HourStart);
        Assert.Equal(1, bucket.Sequence);
        Assert.Equal(UsageHashChain.Genesis, bucket.PreviousHash);
        var counters = UsageHashChain.ParseCounters(bucket.Counters);
        var expected = new Dictionary<string, long>
        {
            ["api.requests{group=documents,status=2xx}"] = 7,
            ["api.requests{group=search,status=5xx}"] = 2,
            ["mcp.tool_calls{tool=search,transport=stdio}"] = 4,
            ["mcp.tool_errors{tool=search,transport=stdio}"] = 1,
            ["mcp.http_requests{status=4xx}"] = 3,
            ["search.requests{channel=api,mode=hybrid}"] = 1,
            ["search.requests{channel=mcp,mode=keyword}"] = 1,
            ["search.requests{channel=ui,mode=semantic}"] = 1,
            ["search.failures{channel=ui,mode=semantic}"] = 1,
            ["search.latency{le=100,mode=hybrid}"] = 1,
            ["search.latency{le=inf,mode=keyword}"] = 1,
            ["index.runs{trigger=manual}"] = 1,
            ["index.runs{trigger=watch}"] = 1,
            ["index.runs_failed"] = 1,
            ["index.duration_ms"] = 91_000,
            ["index.files_processed"] = 5,
            ["index.chunks_written"] = 40,
            ["embedding.chunks_embedded{model=custom}"] = 40,
            ["embedding.tokens_embedded{model=custom}"] = 5_120,
            ["chat.answers{model=qwen3-4b-q4km,status=complete}"] = 1,
            ["chat.answers{model=local-custom,status=error}"] = 1,
            ["chat.conversations{model=qwen3-4b-q4km}"] = 1,
            ["chat.tokens_generated{model=qwen3-4b-q4km}"] = 300,
            ["chat.tokens_generated{model=local-custom}"] = 10,
            ["chat.prompt_tokens{model=qwen3-4b-q4km}"] = 1000,
            ["chat.tokens_per_second{le=40,model=qwen3-4b-q4km}"] = 1,
            ["chat.tokens_per_second{le=inf,model=local-custom}"] = 1,
            ["chat.tools{kind=project_tools}"] = 2,
            ["chat.tools{kind=web_search}"] = 1,
            ["chat.tools{kind=project_search}"] = 1,
            ["chat.tools{kind=documentation_mode}"] = 1,
            ["ai.model_loads{device=vulkan-nvidia,model=qwen3-4b-q4km}"] = 1,
            ["ai.model_load_failures{model=local-custom}"] = 1,
            ["ai.model_downloads{model=qwen3-4b-q4km}"] = 1,
            ["ai.model_downloads{model=local-custom}"] = 1,
            ["analytics.calls{channel=api}"] = 2,
            ["analytics.calls{channel=chat}"] = 1,
            ["analytics.calls{channel=other}"] = 1,
            ["analytics.returned_tokens{channel=api}"] = 400,
            ["analytics.returned_tokens{channel=chat}"] = 900,
            ["analytics.returned_tokens{channel=other}"] = 5,
            ["analytics.baseline_tokens{channel=api}"] = 2_000,
            ["analytics.baseline_returned_tokens{channel=api}"] = 300,
        };
        Assert.Equal(expected.OrderBy(e => e.Key, StringComparer.Ordinal), counters.OrderBy(e => e.Key, StringComparer.Ordinal));
        Assert.All(counters.Keys, k => Assert.True(UsageMetrics.IsValidKey(k), k));

        // Later hours continue the chain (also hours without activity).
        clock.Set(Hour10.AddHours(4).AddMinutes(10));
        Assert.Equal(3, await service.SealAsync(CancellationToken.None));
        var rows = await BucketsAsync(env);
        Assert.Equal([1L, 2, 3, 4], rows.Select(r => r.Sequence));
        Assert.Equal("{}", rows[^1].Counters);
        Assert.True((await service.GetStatusAsync(CancellationToken.None)).ChainVerified);
    }

    [Fact]
    public async Task Embedding_tokens_are_reported_per_catalog_model_and_custom_or_remote_models_stay_anonymous()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        await env.WithScopeAsync(async sp =>
        {
            var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
            await profiles.SaveAsync(new EmbeddingProfile { Id = "catalog", DisplayName = "E5", Provider = "onnx", Model = "multilingual-e5-small" });
            await profiles.SaveAsync(new EmbeddingProfile { Id = "local-custom", DisplayName = SentinelModel, Provider = "onnx", Model = SentinelModel });
            await profiles.SaveAsync(new EmbeddingProfile
            {
                Id = "remote", DisplayName = SentinelModel, Provider = "openai-compatible", Model = "text-embedding-3-small", Endpoint = "http://127.0.0.1:1234",
            });
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            foreach (var (project, profile) in new[] { ("p-catalog", "catalog"), ("p-catalog-2", "catalog"), ("p-custom", "local-custom"), ("p-remote", "remote") })
            {
                db.Projects.Add(new Project { Id = project, Name = SentinelProjectName + project, EmbeddingProfileId = profile });
                db.IndexRuns.Add(new IndexRun
                {
                    ProjectId = project, Trigger = IndexTrigger.Watch, Status = IndexRunStatus.Succeeded, StartedAt = Start.AddSeconds(-5), FinishedAt = Start,
                    ChunksEmbedded = 10, TokensEmbedded = project == "p-remote" ? 1_000 : 2_048,
                });
            }
            // A run without embeddings (nothing changed) adds no counter.
            db.IndexRuns.Add(new IndexRun { ProjectId = "p-catalog", Trigger = IndexTrigger.Watch, Status = IndexRunStatus.Succeeded, StartedAt = Start, FinishedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });
        clock.Set(Hour10.AddHours(1).AddMinutes(10));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));

        var counters = UsageHashChain.ParseCounters(Assert.Single(await BucketsAsync(env)).Counters);
        Assert.Equal(4_096, counters["embedding.tokens_embedded{model=multilingual-e5-small}"]);
        Assert.Equal(20, counters["embedding.chunks_embedded{model=multilingual-e5-small}"]);
        Assert.Equal(2_048 + 1_000, counters["embedding.tokens_embedded{model=custom}"]);
        Assert.Equal(20, counters["embedding.chunks_embedded{model=custom}"]);
        Assert.Equal(["embedding.tokens_embedded{model=custom}", "embedding.tokens_embedded{model=multilingual-e5-small}"],
            counters.Keys.Where(k => k.StartsWith(UsageMetrics.EmbeddingTokens, StringComparison.Ordinal)).Order(StringComparer.Ordinal));

        // The preview shows exactly what the report sends.
        var preview = await service.PreviewJsonAsync(CancellationToken.None);
        await service.SendAsync(manual: true, "test", null, CancellationToken.None);
        var sent = System.Text.Encoding.UTF8.GetString(receiver.Requests.Single(r => r.Path == "/v1/report").Body);
        foreach (var text in new[] { preview, sent })
        {
            using var json = JsonDocument.Parse(text);
            var bucket = Assert.Single(json.RootElement.GetProperty("buckets").EnumerateArray());
            var reported = bucket.GetProperty("counters");
            Assert.Equal(4_096, reported.GetProperty("embedding.tokens_embedded{model=multilingual-e5-small}").GetInt64());
            Assert.Equal(3_048, reported.GetProperty("embedding.tokens_embedded{model=custom}").GetInt64());
            Assert.DoesNotContain("sentinel", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("text-embedding-3-small", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_preview_and_every_sent_report_contain_no_names_paths_queries_or_user_names()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        await SeedHourAsync(env, Start);
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        var preview = await service.PreviewJsonAsync(CancellationToken.None);
        await service.SendAsync(manual: true, "test", null, CancellationToken.None);
        var sent = System.Text.Encoding.UTF8.GetString(receiver.Requests.Single(r => r.Path == "/v1/report").Body);
        foreach (var text in new[] { preview, sent })
        {
            foreach (var sentinel in Sentinels) Assert.DoesNotContain(sentinel, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(env.DataDirectory, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Environment.MachineName, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
        }
        using var json = JsonDocument.Parse(preview);
        var root = json.RootElement;
        // Feature usage is included by default: schema 2 with the feature section.
        Assert.Equal(2, root.GetProperty("schema").GetInt32());
        Assert.Equal(JsonValueKind.Object, root.GetProperty("features").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("batchId").ValueKind);
        Assert.Equal(1, root.GetProperty("state").GetProperty("projects").GetInt32());
        Assert.Equal(1, root.GetProperty("state").GetProperty("projectsByDatabase").GetProperty("shared").GetInt32());
        Assert.Equal(2, root.GetProperty("buckets").GetArrayLength());
        Assert.True(root.GetProperty("chain").GetProperty("verified").GetBoolean());
        // Everything in the installation section is a class from a fixed list.
        var installation = root.GetProperty("installation");
        Assert.Contains(installation.GetProperty("os").GetString(), new[] { "windows", "linux", "macos", "other" });
        Assert.Matches("^(1-3|4-7|8-15|16-31|32-63|64\\+|unknown)$", installation.GetProperty("cpuCores").GetString()!);
        Assert.Matches(@"^(<4gb|4-7gb|8-15gb|16-31gb|32-63gb|64-127gb|128gb\+|unknown)$", installation.GetProperty("memory").GetString()!);
        Assert.DoesNotContain("+", installation.GetProperty("productVersion").GetString()!, StringComparison.Ordinal);
        // The receiver can recompute every hash from the JSON alone.
        string previous = UsageHashChain.Genesis;
        foreach (var bucket in root.GetProperty("buckets").EnumerateArray())
        {
            var counters = bucket.GetProperty("counters").EnumerateObject().Select(p => new KeyValuePair<string, long>(p.Name, p.Value.GetInt64())).ToList();
            Assert.Equal(previous, bucket.GetProperty("previousHash").GetString());
            Assert.Equal(bucket.GetProperty("hash").GetString(),
                UsageHashChain.Hash(bucket.GetProperty("sequence").GetInt64(), bucket.GetProperty("hour").GetString()!, previous, counters));
            previous = bucket.GetProperty("hash").GetString()!;
        }
    }

    [Fact]
    public async Task A_send_is_signed_marks_its_buckets_and_never_selects_them_again()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        await SeedHourAsync(env, Start);
        clock.Set(Hour10.AddHours(3).AddMinutes(10));

        var status = await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        Assert.Equal(1, receiver.Registrations);
        Assert.Equal(1, receiver.Reports);
        Assert.Equal(UsageSendResults.Sent, status.LastResult);
        Assert.Equal(3, status.SentBuckets);
        Assert.Equal(0, status.PendingBuckets);
        Assert.True(status.Registered);
        Assert.Equal("00000000-0000-4000-8000-000000000001", status.InstallationId);
        var report = Assert.Single(receiver.AcceptedReports);
        Assert.Equal(status.InstallationId, report.GetProperty("installationId").GetString());
        Assert.Equal(status.InstallationId, receiver.Requests.Single(r => r.Path == "/v1/report").Headers[UsageReportSigner.InstallationHeader]);
        var rows = await BucketsAsync(env);
        Assert.All(rows, r => Assert.NotNull(r.SentAt));
        Assert.All(rows, r => Assert.Equal(report.GetProperty("batchId").GetString(), r.BatchId));

        // Nothing new: no request at all. New hours go in a new report that continues the chain.
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        Assert.Equal(1, receiver.Reports);
        clock.Advance(TimeSpan.FromHours(2));
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        Assert.Equal(2, receiver.AcceptedReports.Count);
        var second = receiver.AcceptedReports[1].GetProperty("buckets");
        Assert.Equal(4, second[0].GetProperty("sequence").GetInt64());
        Assert.Equal(report.GetProperty("buckets")[2].GetProperty("hash").GetString(), second[0].GetProperty("previousHash").GetString());
        Assert.Equal(1, receiver.Registrations);
        Assert.Contains(await AuditActionsAsync(env), a => a == "usage-statistics.sent");
    }

    [Fact]
    public async Task The_first_send_registers_with_the_proof_of_work_and_later_sends_need_none()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        receiver.PowBits = 8;
        clock.Set(Hour10.AddHours(3).AddMinutes(10));
        Assert.Equal(UsageSendResults.Sent, (await service.SendAsync(manual: true, "admin", null, CancellationToken.None)).LastResult);
        Assert.Equal(["/v1/pow-challenge", "/v1/register", "/v1/report"], receiver.Requests.Select(r => r.Path));
        Assert.Empty(receiver.PowErrors);
        Assert.Contains(await AuditActionsAsync(env), a => a == "usage-statistics.registered");

        clock.Advance(TimeSpan.FromHours(2));
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        Assert.Equal(1, receiver.Registrations);
        Assert.Equal("/v1/report", receiver.Requests[^1].Path);
        Assert.Equal(4, receiver.Requests.Count);
    }

    [Fact]
    public async Task A_lost_answer_is_retried_with_the_same_batch_id_and_counted_once()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        receiver.LoseNextAnswer = true;
        var failed = await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        Assert.StartsWith(UsageSendResults.Failed, failed.LastResult, StringComparison.Ordinal);
        Assert.Equal(2, failed.PendingBuckets);
        Assert.True(failed.NextAttemptAt > clock.GetUtcNow() && failed.NextAttemptAt <= clock.GetUtcNow().AddMinutes(19));
        var batch = (await BucketsAsync(env)).Select(r => r.BatchId).Distinct().Single();
        Assert.NotNull(batch);

        // Meanwhile a new hour is sealed: the retry still sends exactly the pending batch first, then the new hour separately.
        clock.Advance(TimeSpan.FromHours(1));
        var retried = await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        Assert.Equal(UsageSendResults.Sent, retried.LastResult);
        Assert.Equal(0, retried.PendingBuckets);
        var reports = receiver.Requests.Where(r => r.Path == "/v1/report").Select(r => JsonDocument.Parse(r.Body).RootElement).ToList();
        Assert.Equal(3, reports.Count);
        Assert.Equal(batch, reports[0].GetProperty("batchId").GetString());
        Assert.Equal(batch, reports[1].GetProperty("batchId").GetString());
        Assert.NotEqual(batch, reports[2].GetProperty("batchId").GetString());
        Assert.Equal(2, receiver.AcceptedBatches.Count);
    }

    [Fact]
    public async Task Server_errors_and_rate_limits_keep_the_buckets_and_back_off()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        receiver.ReportFailures.Enqueue(HttpStatusCode.TooManyRequests);
        receiver.ReportFailures.Enqueue(HttpStatusCode.InternalServerError);
        var first = await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        var second = await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        Assert.Equal("failed:test-failure", second.LastResult);
        Assert.Equal(2, second.PendingBuckets);
        Assert.True(second.NextAttemptAt - clock.GetUtcNow() >= TimeSpan.FromMinutes(30), "the delay doubles");
        Assert.Equal(UsageSendResults.Sent, (await service.SendAsync(manual: true, "admin", null, CancellationToken.None)).LastResult);
        Assert.Equal(first.LastBatchId, (await service.GetStatusAsync(CancellationToken.None)).LastBatchId);
        Assert.Single(receiver.AcceptedBatches);
    }

    [Fact]
    public async Task When_connectivity_returns_the_pending_statistics_are_sent_at_once_only_if_enabled()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        // Offline: the scheduled send failed and backs off (the next attempt would be hours away).
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        receiver.ReportFailures.Enqueue(HttpStatusCode.ServiceUnavailable);
        var failed = await service.SendAsync(manual: false, "system", null, CancellationToken.None);
        Assert.Equal(2, failed.PendingBuckets);
        Assert.True(failed.NextAttemptAt > clock.GetUtcNow());

        // A free-licence renewal reached the ContextIndex Cloud: the pending buckets go now, before the back-off ends; the send is audited.
        Assert.Equal(UsageSendResults.Sent, await service.SendOnReconnectAsync("after 3 failed call(s)", CancellationToken.None));
        Assert.Equal(0, (await service.GetStatusAsync(CancellationToken.None)).PendingBuckets);
        Assert.Contains(await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "usage-statistics.sent").Select(a => a.Details).ToListAsync()), d => d!.Contains("channel: reconnect: after 3 failed call(s)", StringComparison.Ordinal));
        // Right after a successful send nothing more is attempted.
        var reports = receiver.Reports;
        Assert.Null(await service.SendOnReconnectAsync("again", CancellationToken.None));
        Assert.Equal(reports, receiver.Reports);

        // Turned off by the user: nothing is sent on a reconnect.
        await service.SetEnabledAsync(false, "admin", null, CancellationToken.None);
        clock.Set(clock.GetUtcNow().AddDays(2));
        Assert.Null(await service.SendOnReconnectAsync("after a month offline", CancellationToken.None));
        Assert.Equal(reports, receiver.Reports);
    }

    [Fact]
    public async Task Disabling_stops_collecting_and_sending_at_once()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        await service.SetEnabledAsync(false, "admin", null, CancellationToken.None);
        await SeedHourAsync(env, Start);
        clock.Set(Hour10.AddHours(5));
        Assert.Equal(0, await service.SealAsync(CancellationToken.None));
        var error = await Assert.ThrowsAsync<UsageStatisticsUnavailableException>(() => service.SendAsync(manual: true, "admin", null, CancellationToken.None));
        Assert.Equal("usage-statistics-disabled", error.Code);
        await new UsageStatisticsBackgroundService(service, clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<UsageStatisticsBackgroundService>.Instance)
            .TickAsync(CancellationToken.None);
        Assert.Empty(await BucketsAsync(env));
        Assert.Empty(receiver.Requests);
        Assert.Null((await service.GetStatusAsync(CancellationToken.None)).CollectingSince);

        // Enabling again starts with the current hour: the paused hours are never filled in.
        await service.SetEnabledAsync(true, "admin", null, CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromMinutes(10)));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));
        Assert.Equal(Hour10.AddHours(5), (await BucketsAsync(env)).Single().HourStart);
        Assert.Equal(["usage-statistics.enabled", "usage-statistics.disabled", "usage-statistics.enabled"], await AuditActionsAsync(env));
    }

    [Fact]
    public async Task Nothing_is_sent_while_no_receiver_is_configured_but_the_preview_works()
    {
        var (env, service, receiver, clock) = await CreateAsync(endpoint: "");
        await using var _ = env;
        await SeedHourAsync(env, Start);
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        var status = await service.GetStatusAsync(CancellationToken.None);
        Assert.False(status.EndpointConfigured);
        Assert.Equal("off", status.EndpointSource);
        Assert.Null(service.Endpoint);
        var error = await Assert.ThrowsAsync<UsageStatisticsUnavailableException>(() => service.SendAsync(manual: true, "admin", null, CancellationToken.None));
        Assert.Equal("usage-statistics-no-endpoint", error.Code);
        await new UsageStatisticsBackgroundService(service, clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<UsageStatisticsBackgroundService>.Instance)
            .TickAsync(CancellationToken.None);
        Assert.Empty(receiver.Requests);
        // Collected locally all the same, so the preview shows what would be sent.
        using var preview = JsonDocument.Parse(await service.PreviewJsonAsync(CancellationToken.None));
        Assert.Equal(2, preview.RootElement.GetProperty("buckets").GetArrayLength());
        Assert.Equal(2, (await service.GetStatusAsync(CancellationToken.None)).PendingBuckets);
        Assert.Null((await service.GetStatusAsync(CancellationToken.None)).NextAttemptAt);
    }

    [Fact]
    public async Task Edited_buckets_break_the_chain_and_are_not_sent_until_the_local_statistics_are_deleted()
    {
        var (env, service, receiver, clock) = await CreateAsync();
        await using var _ = env;
        await SeedHourAsync(env, Start);
        clock.Set(Hour10.AddHours(3).AddMinutes(10));
        Assert.Equal(3, await service.SealAsync(CancellationToken.None));
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            var row = await db.UsageBuckets.SingleAsync(b => b.Sequence == 1);
            row.Counters = row.Counters.Replace("\"api.requests{group=documents,status=2xx}\":7", "\"api.requests{group=documents,status=2xx}\":7000000", StringComparison.Ordinal);
            await db.SaveChangesAsync();
            return 0;
        });
        var status = await service.GetStatusAsync(CancellationToken.None);
        Assert.False(status.ChainVerified);
        Assert.Equal(1, status.ChainBrokenAtSequence);
        Assert.Equal(UsageSendResults.ChainBroken, (await service.SendAsync(manual: true, "admin", null, CancellationToken.None)).LastResult);
        Assert.Equal(0, receiver.Reports);
        using (var preview = JsonDocument.Parse(await service.PreviewJsonAsync(CancellationToken.None)))
            Assert.False(preview.RootElement.GetProperty("chain").GetProperty("verified").GetBoolean());

        // "Delete local statistics" starts a new chain; the sequence keeps counting (the receiver sees a restart, not replayed history).
        await service.DeleteLocalDataAsync("admin", null, CancellationToken.None);
        Assert.Empty(await BucketsAsync(env));
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(1, await service.SealAsync(CancellationToken.None));
        var restarted = Assert.Single(await BucketsAsync(env));
        Assert.Equal(4, restarted.Sequence);
        Assert.Equal(UsageHashChain.Genesis, restarted.PreviousHash);
        Assert.Equal(UsageSendResults.Sent, (await service.SendAsync(manual: true, "admin", null, CancellationToken.None)).LastResult);
        Assert.Contains("usage-statistics.deleted", await AuditActionsAsync(env));
    }

    [Fact]
    public async Task Sent_buckets_are_pruned_after_the_retention_and_the_rest_still_verifies()
    {
        var (env, service, _, clock) = await CreateAsync();
        await using var _ = env;
        clock.Set(Hour10.AddHours(3).AddMinutes(10));
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(2, await service.SealAsync(CancellationToken.None));
        // Within the retention nothing goes.
        Assert.Equal(0, await service.PruneAsync(CancellationToken.None));
        clock.Advance(TimeSpan.FromDays(service.Options.RetentionDays + 1));
        var sealedLater = await service.SealAsync(CancellationToken.None);
        Assert.True(sealedLater > 0);
        Assert.Equal(3, await service.PruneAsync(CancellationToken.None));
        var rows = await BucketsAsync(env);
        Assert.Equal(4, rows[0].Sequence);
        Assert.All(rows, r => Assert.Null(r.SentAt));
        Assert.True((await service.GetStatusAsync(CancellationToken.None)).ChainVerified);
    }

    private static Task<List<string>> AuditActionsAsync(TestEnvironment env) => env.WithScopeAsync(async sp =>
        await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action.StartsWith("usage-statistics.")).OrderBy(a => a.Id)
            .Select(a => a.Action).ToListAsync());
}
