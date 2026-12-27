// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// Feature usage of the anonymous usage statistics (report schema 2): the allow-list (every page route, MCP tool and CLI command of this build
/// is on it, nothing else is counted), the in-memory counters (thread-safe, bounded), the atomic store, the feature section of the preview and
/// the sent report (taken once, resent unchanged on a retry, reset after delivery), the fallback to schema 1 for a receiver that refuses
/// schema 2, the "Include feature usage" switch, and the audit events of every change.
/// </summary>
public sealed partial class FeatureUsageTests
{
    private static readonly DateTimeOffset Hour10 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    // ------------------------------------------------------------------ allow-list and counters

    [Fact]
    public void The_allow_list_is_well_formed_and_matches_the_key_grammar()
    {
        Assert.Equal(FeatureUsageKeys.Categories.Order(StringComparer.Ordinal), FeatureUsageKeys.Allowed.Keys.Order(StringComparer.Ordinal));
        foreach (var (category, names) in FeatureUsageKeys.Allowed)
        {
            Assert.NotEmpty(names);
            foreach (var name in names)
            {
                var key = FeatureUsageKeys.Key(category, name);
                Assert.Matches(KeyGrammar(), key);
                Assert.True(FeatureUsageKeys.IsAllowed(key), key);
            }
        }
        Assert.Equal(["0", "1", "2-5", "6-20", "21-100", "101-500", "501+"], FeatureUsageKeys.Ranges);
        Assert.False(FeatureUsageKeys.IsAllowed("page:/projects/sentinel-project"));
        Assert.False(FeatureUsageKeys.IsAllowed("feature"));
        Assert.False(FeatureUsageKeys.IsAllowed("unknown:search.hybrid"));
        Assert.False(FeatureUsageKeys.IsAllowed(null));
        // The daily plugin API meter counts every revision up to the current one (plugin-api.1.0 ... plugin-api.1.<current>).
        for (var revision = 0; revision <= ContextIndex.Core.Plugins.PluginApiRevisions.Current; revision++)
            Assert.True(FeatureUsageKeys.IsAllowed(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, $"plugin-api.1.{revision}")), $"plugin-api.1.{revision}");
    }

    [Fact]
    public void Every_page_route_of_this_build_is_allow_listed_as_its_template()
    {
        Assert.Equal("/chat/{conversationid}", FeatureUsageKeys.PageTemplate("/chat/{ConversationId:guid}"));
        Assert.Equal("/documents/{id}", FeatureUsageKeys.PageTemplate("documents/{Id:long}"));
        Assert.Equal("/", FeatureUsageKeys.PageTemplate("/"));
        Assert.Null(FeatureUsageKeys.PageTemplate(" "));
        var templates = typeof(ContextIndex.Web.Components.Routes).Assembly.GetTypes()
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>()).Select(r => FeatureUsageKeys.PageTemplate(r.Template)!).ToHashSet(StringComparer.Ordinal);
        Assert.True(templates.Count > 40);
        var missing = templates.Where(t => !FeatureUsageKeys.IsAllowed(FeatureUsageKeys.Key(FeatureUsageKeys.Page, t))).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Add to src/ContextIndex.Core/Usage/feature-usage-keys.json (and the receiver's list): " + string.Join(", ", missing));
        // No page key that the app does not have (the list is generated from the routes, not guessed).
        Assert.Empty(FeatureUsageKeys.Allowed[FeatureUsageKeys.Page].Except(templates, StringComparer.Ordinal));
    }

    [Fact]
    public void Every_built_in_mcp_tool_and_cli_command_is_allow_listed()
    {
        var tools = typeof(ContextIndex.Mcp.KnowledgeTools).GetMethods().Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name).OfType<string>().ToHashSet();
        Assert.Equal(tools.Order(StringComparer.Ordinal), FeatureUsageKeys.Allowed[FeatureUsageKeys.Mcp].Order(StringComparer.Ordinal));
        // Every command and mode of the CLI's catalog (cli:projects.update.local, cli:projects.update.remote, ...).
        var commands = ContextIndex.Cli.Framework.CliApplication.UsageKeys().ToHashSet(StringComparer.Ordinal);
        var missing = commands.Except(FeatureUsageKeys.Allowed[FeatureUsageKeys.Cli], StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Add to the cli keys of feature-usage-keys.json (and the receiver's list): " + string.Join(", ", missing));
        Assert.Equal(commands.Order(StringComparer.Ordinal), FeatureUsageKeys.Allowed[FeatureUsageKeys.Cli].Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_literal_feature_key_the_code_counts_is_allow_listed()
    {
        // usage-statistics.last-sent.view and .sent-report.select were counted but lost from the list in a merge (2026-11-28).
        var src = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "src");
        var names = new[] { "*.razor", "*.cs" }.SelectMany(pattern => Directory.EnumerateFiles(src, pattern, SearchOption.AllDirectories))
            .SelectMany(file => CountFeatureCall().Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);
        Assert.True(names.Count > 30);
        var missing = names.Where(n => !FeatureUsageKeys.IsAllowed(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, n))).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Add to the feature keys of feature-usage-keys.json (and the receiver's list): " + string.Join(", ", missing));
    }

    // The receiver (contextindex-stats/receiver/src/feature-usage-keys.json) is not a copy of this list: it keeps every key of it, the same
    // settings, and the keys only it keeps (ReceiverOnlyKeys). Both lists are pinned as (version, number of keys, SHA-256 of the ordinal-sorted
    // lines "category:name" and "settings.<list>:<value>" joined by \n); the receiver's features.test.ts pins the same receiver triple.
    // When this test fails, sync: add the new keys (and settings) to the receiver's list and raise its version by one, set this list's version
    // to the receiver's, move a key removed here into ReceiverOnlyKeys (the receiver never drops one), then update the triples here and there.
    private const int KeyListVersion = 11;
    private static readonly (int Keys, string Sha256) AppKeyList = (2294, "7d585fa025f02b29e72cd61b0a4f6b9a11bd97c035c55f3539ab2a316c203df5");
    private static readonly (int Keys, string Sha256) ReceiverKeyList = (2331, "779a420dfe457f3180e88316bf276cc35d628ca3f88a19330412423923cee393");

    /// <summary>Keys only the receiver keeps: older clients still send them, this build no longer counts them.</summary>
    private static readonly string[] ReceiverOnlyKeys =
    [
        // CLI command names before the local and remote modes (retired 2026-11-25)
        "cli:backup", "cli:index", "cli:info", "cli:mcp", "cli:migrate", "cli:models", "cli:plugins", "cli:projects", "cli:reset-password",
        "cli:reset-sign-in-methods", "cli:search", "cli:setup-admin", "cli:setup-token", "cli:unlock",
        // plugin publisher CLI commands (retired 2026-11-30)
        "cli:plugins.policy.remote", "cli:plugins.publisher-add.remote", "cli:plugins.publisher-preview.remote", "cli:plugins.publisher-remove.remote",
        "cli:plugins.publishers.remote",
        // the host version lockstep of plugins (retired 2026-12-03)
        "feature:plugin-compatibility.blocked.host-version-mismatch", "feature:plugin-compatibility.dialog.host-version-mismatch",
        // keys synced to the receiver from a branch (2026-11-28) that never reached main
        "feature:plugins.upsell.qdrant.clicked", "feature:plugins.upsell.qdrant.comparison-shown", "feature:plugins.upsell.qdrant.dismissed",
        "feature:plugins.upsell.qdrant.opened", "feature:plugins.upsell.qdrant.shown",
        // project export and import: synced to the receiver from the beta.9 branch (2026-12-26), not in this build; remove them from here
        // when that branch is merged
        "cli:projects.export.local", "cli:projects.export.remote", "cli:projects.import-check.local", "cli:projects.import-check.remote",
        "cli:projects.import.local", "cli:projects.import.remote", "feature:project-export", "feature:project-import",
        "feature:project-import.failed", "feature:project-import.reembed", "page:/projects/new/import",
    ];

    [Fact]
    public void The_allow_list_and_the_receivers_list_are_pinned()
    {
        using var stream = typeof(FeatureUsageKeys).Assembly.GetManifestResourceStream("ContextIndex.Core.Usage.feature-usage-keys.json")!;
        using var file = JsonDocument.Parse(stream);
        var root = file.RootElement;
        var keys = root.GetProperty("keys").EnumerateObject().SelectMany(c => c.Value.EnumerateArray().Select(n => c.Name + ":" + n.GetString())).ToList();
        var settings = root.GetProperty("settings").EnumerateObject().SelectMany(l => l.Value.EnumerateArray().Select(v => $"settings.{l.Name}:{v.GetString()}")).ToList();
        Assert.Empty(ReceiverOnlyKeys.Intersect(keys, StringComparer.Ordinal));
        var receiverKeys = keys.Concat(ReceiverOnlyKeys).ToList();

        var app = (Version: root.GetProperty("version").GetInt32(), Keys: keys.Count, Sha256: Sha256Hex(keys.Concat(settings)));
        var receiver = (Keys: receiverKeys.Count, Sha256: Sha256Hex(receiverKeys.Concat(settings)));
        const string Sync = "feature-usage-keys.json changed: sync the receiver's list (see the comment above KeyListVersion), then update the pinned triples. ";
        Assert.True(app == (KeyListVersion, AppKeyList.Keys, AppKeyList.Sha256), Sync + $"This list is now {app}.");
        Assert.True(receiver == ReceiverKeyList, Sync + $"The receiver's list must then be {receiver}.");
    }

    [Fact]
    public void Usage_events_become_feature_keys_without_names_and_index_runs_count_by_trigger()
    {
        static string? Of(string channel, string operation, string? mode = null) =>
            FeatureUsageKeys.FromUsageEvent(new UsageEvent { Channel = channel, Operation = operation, Mode = mode, Detail = "sentinel query", ProjectId = "sentinel" });
        Assert.Equal("feature:search.hybrid", Of("ui", "search", "hybrid"));
        Assert.Equal("feature:search.none", Of("api", "search", "weird"));
        Assert.Equal("feature:quick-search", Of("ui", "quick_search"));
        Assert.Equal("feature:impact-analysis", Of("api", "analyze_impact"));
        Assert.Equal("feature:graph-explorer.cross-project", Of("ui", "graph_explorer_cross_project"));
        Assert.Equal("feature:knowledge-explorer.table", Of("ui", "get_table_details"));
        Assert.Equal("mcp:search_knowledge", Of("mcp", "tool:search_knowledge"));
        // An MCP tool's own search is counted once, as the tool; evaluation searches are not usage.
        Assert.Null(Of("mcp", "search", "hybrid"));
        Assert.Null(Of("evaluation", "search", "hybrid"));
        Assert.Null(Of("ui", "chat"));
        Assert.Equal("feature:chat.local", FeatureUsageKeys.Chat("local:sentinel-private-finetune"));
        Assert.Equal("feature:chat.remote", FeatureUsageKeys.Chat("openai:sentinel-model"));
        Assert.Equal("feature:index.watch", FeatureUsageKeys.IndexRun(IndexTrigger.Watch));
        foreach (var trigger in Enum.GetValues<IndexTrigger>()) Assert.True(FeatureUsageKeys.IsAllowed(FeatureUsageKeys.IndexRun(trigger)), trigger.ToString());
        Assert.Equal(["0", "1", "2-5", "6-20", "21-100", "101-500", "501+"],
            new long[] { 0, 1, 3, 20, 21, 500, 10_000 }.Select(FeatureUsageKeys.Range));
    }

    [Fact]
    public void The_counters_take_only_allow_listed_keys_stay_bounded_and_stop_while_off()
    {
        var counters = new FeatureUsageCounters();
        counters.Count(FeatureUsageKeys.Page, "/projects/{id}");
        counters.Count("page:/projects/sentinel-secret");
        counters.Count("feature:search.hybrid");
        counters.Count("feature:search.hybrid");
        Assert.True(counters.Add("feature:report.pdf", FeatureUsageKeys.MaxCount + 5));
        Assert.False(counters.Add("feature:report.pdf", 0));
        Assert.Equal(new Dictionary<string, long>
        {
            ["feature:report.pdf"] = FeatureUsageKeys.MaxCount, ["feature:search.hybrid"] = 2, ["page:/projects/{id}"] = 1,
        }, counters.Snapshot());

        counters.Enabled = false;
        Assert.Empty(counters.Snapshot());
        counters.Count("feature:search.hybrid");
        Assert.Empty(counters.Snapshot());
        counters.Enabled = true;

        // Every allow-listed key fits; the bound is a second line of defence.
        foreach (var (category, names) in FeatureUsageKeys.Allowed)
            foreach (var name in names) counters.Count(category, name);
        Assert.True(counters.Snapshot().Count <= FeatureUsageCounters.MaxKeys);
        var drained = counters.Drain();
        Assert.Equal(FeatureUsageKeys.Allowed.Values.Sum(v => v.Count), drained.Count);
        Assert.Empty(counters.Snapshot());
        counters.Restore(drained);
        Assert.Equal(drained.Count, counters.Snapshot().Count);
    }

    [Fact]
    public async Task Counting_is_thread_safe_and_a_drain_never_loses_a_concurrent_count()
    {
        var counters = new FeatureUsageCounters();
        const int threads = 8, perThread = 20_000;
        long drained = 0;
        using var stop = new CancellationTokenSource();
        var drainer = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested) Interlocked.Add(ref drained, counters.Drain().Values.Sum());
        }, TestContext.Current.CancellationToken);
        await Task.WhenAll(Enumerable.Range(0, threads).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < perThread; i++) counters.Count(i % 2 == 0 ? "feature:search.hybrid" : "api:search");
        }, TestContext.Current.CancellationToken)));
        await stop.CancelAsync();
        await drainer;
        drained += counters.Drain().Values.Sum();
        Assert.Equal(threads * perThread, drained);
    }

    // ------------------------------------------------------------------ store, preview and send

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Counts_are_stored_atomically_and_the_preview_shows_exactly_the_feature_section(TestDatabase database)
    {
        var (env, service, _, clock) = await UsageStatisticsServiceTests.CreateAsync(database);
        await using var _ = env;
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        var store = env.Services.GetRequiredService<FeatureUsageStore>();
        // Several processes (web host, CLI, stdio MCP) add to the same rows at the same time.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(async i =>
        {
            await env.WithScopeAsync(async sp =>
            {
                await FeatureUsageStore.AddAsync(sp.GetRequiredService<ContextIndexDbContext>(),
                    new Dictionary<string, long> { ["api:search"] = 1, ["page:/search"] = i + 1, ["page:/projects/sentinel"] = 9 }, CancellationToken.None);
                return 0;
            });
        }));
        counters.Count("feature:search.keyword");
        counters.Count("cli:index.local");
        clock.Set(Hour10.AddHours(2).AddMinutes(10));

        var json = await service.PreviewJsonAsync(CancellationToken.None);
        Assert.Empty(counters.Snapshot());
        using var preview = JsonDocument.Parse(json);
        var root = preview.RootElement;
        Assert.Equal(2, root.GetProperty("schema").GetInt32());
        var features = root.GetProperty("features");
        Assert.Equal(["from", "to", "counts", "settings"], features.EnumerateObject().Select(p => p.Name));
        Assert.Equal(new Dictionary<string, long> { ["api:search"] = 6, ["cli:index.local"] = 1, ["feature:search.keyword"] = 1, ["page:/search"] = 21 },
            features.GetProperty("counts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt64()));
        var settings = features.GetProperty("settings");
        Assert.False(settings.GetProperty("sso").GetBoolean());
        Assert.Equal(JsonValueKind.Array, settings.GetProperty("notificationChannels").ValueKind);
        Assert.Equal("0", settings.GetProperty("projects").GetString());
        Assert.Contains(settings.GetProperty("users").GetString(), FeatureUsageKeys.Ranges);
        Assert.Equal("0", settings.GetProperty("plugins").GetString());
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", features.GetProperty("from").GetString()!);
        Assert.DoesNotContain("sentinel", json, StringComparison.OrdinalIgnoreCase);
        // The preview moves nothing: the counts stay for the send.
        Assert.Equal(4, await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().FeatureUsage.CountAsync(f => f.Key != "page:/projects/sentinel")));
        Assert.Equal(0, await store.FlushAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_send_carries_the_feature_section_once_resets_the_counts_and_starts_the_next_period()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Count("page:/projects/{id}");
        counters.Count("feature:report.pdf");
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        var preview = Counts(JsonDocument.Parse(await service.PreviewJsonAsync(CancellationToken.None)).RootElement.GetProperty("features"));

        var status = await service.SendAsync(manual: true, "admin", null, UsageAuditChannels.Api, CancellationToken.None);
        Assert.Equal(UsageSendResults.Sent, status.LastResult);
        var first = Assert.Single(receiver.AcceptedReports);
        Assert.Equal(2, first.GetProperty("schema").GetInt32());
        Assert.Equal(preview, Counts(first.GetProperty("features")));
        Assert.Equal(new Dictionary<string, long> { ["feature:report.pdf"] = 1, ["page:/projects/{id}"] = 1 }, preview);
        Assert.Equal(0, await StoredKeysAsync(env));
        Assert.Equal(clock.GetUtcNow(), status.FeatureUsageSince);
        Assert.Equal(first.GetProperty("features").GetProperty("to").GetString(), Stamp(clock.GetUtcNow()));

        // The next period holds only what was counted since; a report without new counts still carries the (empty) section.
        counters.Count("page:/search");
        clock.Advance(TimeSpan.FromHours(2));
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        var second = receiver.AcceptedReports[1].GetProperty("features");
        Assert.Equal("""{"page:/search":1}""", second.GetProperty("counts").GetRawText());
        Assert.Equal(first.GetProperty("features").GetProperty("to").GetString(), second.GetProperty("from").GetString());

        var audit = await AuditAsync(env, "usage-statistics.sent");
        Assert.Contains(audit, a => a.Actor == "admin" && a.Success && a.Details!.StartsWith("channel: api; result: sent; batch ", StringComparison.Ordinal)
                                    && a.Details.Contains("schema 2, feature usage counts reset: 2 keys", StringComparison.Ordinal));
        Assert.Contains(await AuditAsync(env, "usage-statistics.registered"), a => a.Actor == "system" && a.Details!.Contains("receiver: usage.example.test", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_lost_answer_resends_exactly_the_same_feature_section()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Count("feature:chat.local");
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        receiver.LoseNextAnswer = true;
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        counters.Count("feature:chat.remote");
        clock.Advance(TimeSpan.FromMinutes(30));
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        var reports = receiver.Requests.Where(r => r.Path == "/v1/report").Select(r => JsonDocument.Parse(r.Body).RootElement).ToList();
        Assert.Equal(reports[0].GetProperty("batchId").GetString(), reports[1].GetProperty("batchId").GetString());
        Assert.Equal(reports[0].GetProperty("features").GetRawText(), reports[1].GetProperty("features").GetRawText());
        // The count added meanwhile was not lost: it waits for the next new report.
        Assert.Equal(1, await StoredKeysAsync(env));
        Assert.Contains("feature:chat.remote", await service.PreviewJsonAsync(CancellationToken.None), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_receiver_that_knows_only_schema_1_gets_the_same_report_without_feature_usage()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        receiver.SchemaOneOnly = true;
        counters.Count("feature:search.hybrid");
        clock.Set(Hour10.AddHours(2).AddMinutes(10));

        var status = await service.SendAsync(manual: false, "system", null, CancellationToken.None);
        Assert.Equal(UsageSendResults.Sent, status.LastResult);
        Assert.Equal(0, status.PendingBuckets);
        var requests = receiver.Requests.Where(r => r.Path == "/v1/report").Select(r => JsonDocument.Parse(r.Body).RootElement).ToList();
        Assert.Equal([2, 1], requests.Select(r => r.GetProperty("schema").GetInt32()));
        Assert.False(requests[1].TryGetProperty("features", out JsonElement _));
        Assert.Equal(requests[0].GetProperty("batchId").GetString(), requests[1].GetProperty("batchId").GetString());
        Assert.Equal(requests[0].GetProperty("buckets").GetRawText(), requests[1].GetProperty("buckets").GetRawText());
        Assert.Equal(clock.GetUtcNow() + UsageStatisticsService.FeatureRetryAfter, status.FeatureUsageRefusedUntil);
        Assert.Contains(await AuditAsync(env, "usage-statistics.sent"), a => a.Actor == "system" && a.Details!.Contains("the receiver refused schema 2", StringComparison.Ordinal));

        // Meanwhile reports go as schema 1 at once (one request), and the preview says so.
        counters.Count("feature:search.keyword");
        clock.Advance(TimeSpan.FromHours(2));
        using (var preview = JsonDocument.Parse(await service.PreviewJsonAsync(CancellationToken.None)))
            Assert.Equal(1, preview.RootElement.GetProperty("schema").GetInt32());
        var before = receiver.Reports;
        await service.SendAsync(manual: false, "system", null, CancellationToken.None);
        Assert.Equal(before + 1, receiver.Reports);

        // After FeatureRetryAfter schema 2 is tried again: an upgraded receiver gets the counts collected meanwhile.
        receiver.SchemaOneOnly = false;
        clock.Advance(UsageStatisticsService.FeatureRetryAfter + TimeSpan.FromHours(1));
        await service.SendAsync(manual: false, "system", null, CancellationToken.None);
        // A week of hours goes in several reports; the first new one carries the feature section.
        var last = Assert.Single(receiver.AcceptedReports.Skip(2), r => r.GetProperty("schema").GetInt32() == 2);
        Assert.Equal(1, last.GetProperty("features").GetProperty("counts").GetProperty("feature:search.keyword").GetInt64());
    }

    [Fact]
    public async Task Include_feature_usage_off_sends_schema_1_discards_the_counts_and_is_audited_with_old_and_new_value()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Count("page:/search");
        await env.Services.GetRequiredService<FeatureUsageStore>().FlushAsync(CancellationToken.None);
        counters.Count("page:/reports");

        var status = await service.SetFeatureUsageAsync(false, "admin", "admin-id", UsageAuditChannels.Ui, CancellationToken.None);
        Assert.False(status.FeatureUsage);
        Assert.True(status.Enabled);
        Assert.Null(status.FeatureUsageSince);
        Assert.Equal(0, await StoredKeysAsync(env));
        Assert.False(counters.Enabled);
        counters.Count("page:/search");
        Assert.Empty(counters.Snapshot());
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        var json = await service.PreviewJsonAsync(CancellationToken.None);
        using (var preview = JsonDocument.Parse(json))
        {
            Assert.Equal(1, preview.RootElement.GetProperty("schema").GetInt32());
            Assert.False(preview.RootElement.TryGetProperty("features", out JsonElement _));
        }
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        Assert.Equal(1, receiver.AcceptedReports.Single().GetProperty("schema").GetInt32());

        await service.SetFeatureUsageAsync(true, "admin", "admin-id", UsageAuditChannels.Api, CancellationToken.None);
        Assert.True(counters.Enabled);
        var off = Assert.Single(await AuditAsync(env, "usage-statistics.feature-usage-disabled"));
        Assert.Equal(("admin", "admin-id", "usage-statistics"), (off.Actor, off.ActorId, off.Target));
        Assert.Equal("channel: ui; FeatureUsage: true → false; feature usage counts discarded: 2 keys", off.Details);
        Assert.Equal("channel: api; FeatureUsage: false → true", Assert.Single(await AuditAsync(env, "usage-statistics.feature-usage-enabled")).Details);
        Assert.True((await service.GetSettingsAsync(CancellationToken.None)).FeatureUsage);
    }

    [Fact]
    public async Task Turning_statistics_off_and_deleting_the_local_statistics_reset_the_feature_counts_with_audit_events()
    {
        var (env, service, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        counters.Count("api:search");
        await env.Services.GetRequiredService<FeatureUsageStore>().FlushAsync(CancellationToken.None);
        await service.SetEnabledAsync(false, "admin", null, UsageAuditChannels.Ui, CancellationToken.None);
        Assert.Equal(0, await StoredKeysAsync(env));
        // Feature usage itself stays chosen; it applies again once statistics are on.
        Assert.True((await service.GetSettingsAsync(CancellationToken.None)).FeatureUsage);
        Assert.Equal("channel: ui; Enabled: true → false; feature usage counts discarded: 1 keys",
            Assert.Single(await AuditAsync(env, "usage-statistics.disabled")).Details);

        await service.SetEnabledAsync(true, "admin", null, UsageAuditChannels.Setup, CancellationToken.None);
        Assert.Contains(await AuditAsync(env, "usage-statistics.enabled"), a => a.Details == "channel: setup; Enabled: false → true");
        counters.Count("api:search");
        await env.Services.GetRequiredService<FeatureUsageStore>().FlushAsync(CancellationToken.None);
        await service.DeleteLocalDataAsync("admin", null, UsageAuditChannels.Api, CancellationToken.None);
        Assert.Equal(0, await StoredKeysAsync(env));
        Assert.Equal("channel: api; 0 buckets; feature usage counts discarded: 1 keys; sent reports deleted: 0", Assert.Single(await AuditAsync(env, "usage-statistics.deleted")).Details);
    }

    [Fact]
    public async Task Failed_and_successful_background_sends_and_pruning_are_audited_as_system_actions()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        receiver.ReportFailures.Enqueue(System.Net.HttpStatusCode.InternalServerError);
        await service.SendAsync(manual: false, "system", null, CancellationToken.None);
        var failed = Assert.Single(await AuditAsync(env, "usage-statistics.send-failed"));
        Assert.Equal("system", failed.Actor);
        Assert.False(failed.Success);
        Assert.StartsWith("channel: system; result: failed:test-failure; batch ", failed.Details, StringComparison.Ordinal);
        Assert.EndsWith("buckets kept", failed.Details, StringComparison.Ordinal);

        await service.SendAsync(manual: false, "system", null, CancellationToken.None);
        Assert.Contains(await AuditAsync(env, "usage-statistics.sent"), a => a.Actor == "system" && a.Success);
        // A background send without anything new changes nothing and is not recorded.
        var sent = (await AuditAsync(env, "usage-statistics.sent")).Count;
        await service.SendAsync(manual: false, "system", null, CancellationToken.None);
        Assert.Equal(sent, (await AuditAsync(env, "usage-statistics.sent")).Count);

        clock.Advance(TimeSpan.FromDays(service.Options.RetentionDays + 1));
        await service.SealAsync(CancellationToken.None);
        Assert.True(await service.PruneAsync(CancellationToken.None) > 0);
        Assert.Contains(await AuditAsync(env, "usage-statistics.pruned"), a => a.Actor == "system" && a.Details!.StartsWith("channel: system; ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Index_runs_and_usage_events_are_counted_through_the_registered_services()
    {
        var (env, _, _, _) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        env.Services.GetRequiredService<IUsageRecorder>().Record(new UsageEvent { Channel = "ui", Operation = "search", Mode = "semantic" });
        foreach (var handler in env.Services.GetServices<ContextIndex.Core.Events.IDomainEventHandler<ContextIndex.Core.Events.IndexRunCompleted>>())
            await handler.HandleAsync(new ContextIndex.Core.Events.IndexRunCompleted(new IndexRun { Trigger = IndexTrigger.Schedule }), CancellationToken.None);
        var snapshot = counters.Snapshot();
        Assert.Equal(1, snapshot["feature:search.semantic"]);
        Assert.Equal(1, snapshot["feature:index.schedule"]);
    }

    private static Dictionary<string, long> Counts(JsonElement features) =>
        features.GetProperty("counts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt64());

    private static string Stamp(DateTimeOffset value) => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    private static Task<int> StoredKeysAsync(TestEnvironment env) =>
        env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().FeatureUsage.CountAsync());

    private static Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) => env.WithScopeAsync(async sp =>
        await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync());

    [GeneratedRegex(@"^(page|feature|mcp|api|cli|error|theme|language):[a-z0-9/{}._-]{1,100}$")]
    private static partial Regex KeyGrammar();

    [GeneratedRegex("""CountFeature\("([^"{}]+)"\)""")]
    private static partial Regex CountFeatureCall();

    private static string Sha256Hex(IEnumerable<string> lines) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines.Order(StringComparer.Ordinal)))));
}
