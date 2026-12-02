// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Plugins.Data;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The plugin data store of plugin API 1.6 on SQLite and PostgreSQL, through the host services a plugin gets (<see cref="IPluginHost.DataStore"/>):
/// versioned JSON and binary entries per plugin and project, ETags for optimistic concurrency, prefix and tag queries in pages, isolation between
/// plugins and by the project access of the user a plugin acts for, quotas, retention (entry and collection time to live, the cleanup), the
/// licence gate (read-only after the subscription ended, still exportable), the administration (usage, export, delete, quota), the cleanup of a
/// deleted project's data and the audit of every write and delete (values as size and hash, never the content).
/// </summary>
public sealed class PluginDataStoreTests
{
    private const string Memory = "acme.memory";
    private const string Other = "acme.other";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class ManualTime(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Setup(TestEnvironment Env, ManualTime Time) : IAsyncDisposable
    {
        public PluginRuntime Runtime => Env.Services.GetRequiredService<PluginRuntime>();
        public PluginDataService Data => Env.Services.GetRequiredService<PluginDataService>();
        public IPluginDataStore Store(string pluginId) => ((IPluginHost)new PluginHostServices(Runtime, pluginId, "sha-" + pluginId)).DataStore;
        public async ValueTask DisposeAsync() => await Env.DisposeAsync();

        public async Task<List<AuditEvent>> AuditAsync(string action)
        {
            await using var scope = Env.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action)
                .OrderBy(a => a.Id).ToListAsync(Ct);
        }
    }

    private static async Task<Setup> CreateAsync(TestDatabase database = TestDatabase.Sqlite, IReadOnlyDictionary<string, string?>? settings = null,
        DbCommandInterceptor? beforeDelete = null)
    {
        var time = new ManualTime(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero));
        var env = await TestEnvironment.CreateAsync(database: database, configureServices: s =>
        {
            s.AddSingleton<TimeProvider>(time);
            if (beforeDelete is not null) s.ConfigureDbContext<ContextIndexDbContext>(options => options.AddInterceptors(beforeDelete));
        }, settingsOverrides: settings);
        await env.CreateProjectAsync("advanced-calculator");
        await env.CreateProjectAsync("my-blog");
        return new Setup(env, time);
    }

    private static PluginDataKey Key(string key, string? project = null, string collection = "memory") => new(collection, key, project);

    public static TheoryData<TestDatabase> Databases => new() { TestDatabase.Sqlite, TestDatabase.PostgreSql };

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task Entries_are_versioned_with_etags_and_queried_by_prefix_tag_and_page(TestDatabase database)
    {
        await using var setup = await CreateAsync(database);
        var store = setup.Store(Memory);

        var first = await store.PutAsync(PluginDataWrite.Json(Key("agent/1/notes"), """{"text":"hello"}""") with { Tags = ["notes", "agent:1"] }, Ct);
        Assert.Equal(1, first.Version);
        Assert.Equal(PluginDataValueKind.Json, first.Kind);
        Assert.Equal(first.CreatedAt, first.UpdatedAt);
        Assert.Equal(["agent:1", "notes"], first.Tags);

        setup.Time.Now = setup.Time.Now.AddMinutes(5);
        var second = await store.PutAsync(PluginDataWrite.Json(Key("agent/1/notes"), new { text = "hello again" }) with { IfMatch = first.ETag }, Ct);
        Assert.Equal(2, second.Version);
        Assert.NotEqual(first.ETag, second.ETag);
        Assert.Equal(first.CreatedAt, second.CreatedAt);
        Assert.True(second.UpdatedAt > second.CreatedAt);
        Assert.Equal("hello again", second.Deserialize<JsonElement>().GetProperty("text").GetString());

        // A write based on the old version fails, so does creating an entry that exists.
        var conflict = await Assert.ThrowsAsync<PluginDataConflictException>(() => store.PutAsync(PluginDataWrite.Json(Key("agent/1/notes"), "1") with { IfMatch = first.ETag }, Ct));
        Assert.Equal(second.ETag, conflict.CurrentETag);
        await Assert.ThrowsAsync<PluginDataConflictException>(() => store.PutAsync(PluginDataWrite.Json(Key("agent/1/notes"), "1") with { OnlyIfAbsent = true }, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => store.PutAsync(PluginDataWrite.Json(Key("bad"), "{not json"), Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => store.PutAsync(PluginDataWrite.Json(Key("has space"), "1"), Ct));

        var bytes = new byte[] { 0, 1, 2, 255 };
        var binary = await store.PutAsync(PluginDataWrite.Binary(Key("agent/2/blob"), bytes, "application/octet-stream") with { Tags = ["blob"] }, Ct);
        Assert.Equal(PluginDataValueKind.Binary, binary.Kind);
        Assert.Equal(bytes, (await store.GetAsync(Key("agent/2/blob"), Ct))!.Value);
        for (var i = 0; i < 5; i++) await store.PutAsync(PluginDataWrite.Json(Key($"agent/3/item-{i}"), i.ToString()) with { Tags = ["items"] }, Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("other/1", collection: "baselines"), "true"), Ct);

        Assert.Equal(7, (await store.QueryAsync(new PluginDataQuery { Collection = "memory" }, Ct)).Entries.Count);
        Assert.Equal(["agent/3/item-0", "agent/3/item-1", "agent/3/item-2", "agent/3/item-3", "agent/3/item-4"],
            (await store.QueryAsync(new PluginDataQuery { KeyPrefix = "agent/3/" }, Ct)).Entries.Select(e => e.Key));
        Assert.Equal("agent/2/blob", Assert.Single((await store.QueryAsync(new PluginDataQuery { Tag = "blob" }, Ct)).Entries).Key);
        Assert.Equal("other/1", Assert.Single((await store.QueryAsync(new PluginDataQuery { Collection = "baselines" }, Ct)).Entries).Key);

        // Pages: the continuation token leads through every entry once; metadata-only results carry no value.
        var seen = new List<string>();
        string? after = null;
        do
        {
            var page = await store.QueryAsync(new PluginDataQuery { Tag = "items", Limit = 2, After = after, IncludeValues = false }, Ct);
            Assert.All(page.Entries, e => Assert.Null(e.Value));
            seen.AddRange(page.Entries.Select(e => e.Key));
            after = page.ContinuationToken;
        }
        while (after is not null);
        Assert.Equal(5, seen.Distinct().Count());

        Assert.True(await store.DeleteAsync(Key("agent/2/blob"), binary.ETag, Ct));
        Assert.False(await store.DeleteAsync(Key("agent/2/blob"), cancellationToken: Ct));
        Assert.Null(await store.GetAsync(Key("agent/2/blob"), Ct));

        var usage = await store.GetUsageAsync(Ct);
        Assert.Equal(7, usage.Entries);
        Assert.True(usage.Writable);
        Assert.Equal(256L * 1024 * 1024, usage.MaxBytes);
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task A_plugin_sees_only_its_own_data_and_a_user_view_respects_the_project_access(TestDatabase database)
    {
        await using var setup = await CreateAsync(database);
        var memory = setup.Store(Memory);
        var other = setup.Store(Other);
        await memory.PutAsync(PluginDataWrite.Json(Key("shared"), "\"memory\""), Ct);
        await memory.PutAsync(PluginDataWrite.Json(Key("calc", "advanced-calculator"), "1"), Ct);
        await memory.PutAsync(PluginDataWrite.Json(Key("blog", "my-blog"), "2"), Ct);
        await other.PutAsync(PluginDataWrite.Json(Key("shared"), "\"other\""), Ct);

        // Same key, other plugin: separate entries; the other plugin has no project entries.
        Assert.Equal("\"memory\"", (await memory.GetAsync(Key("shared"), Ct))!.Text);
        Assert.Equal("\"other\"", (await other.GetAsync(Key("shared"), Ct))!.Text);
        Assert.Null(await other.GetAsync(Key("calc", "advanced-calculator"), Ct));
        Assert.Empty((await other.QueryAsync(new PluginDataQuery { ProjectId = "advanced-calculator" }, Ct)).Entries);
        // Without a project only the plugin-wide entries; AllProjects adds every project.
        Assert.Equal(["shared"], (await memory.QueryAsync(new PluginDataQuery(), Ct)).Entries.Select(e => e.Key));
        Assert.Equal(3, (await memory.QueryAsync(new PluginDataQuery { AllProjects = true }, Ct)).Entries.Count);
        // A project that does not exist cannot get data.
        await Assert.ThrowsAsync<ArgumentException>(() => memory.PutAsync(PluginDataWrite.Json(Key("x", "no-such-project"), "1"), Ct));

        // A reader of advanced-calculator: reads it, not my-blog, writes nothing there (manage needed) unless the plugin allows read-level writes.
        var reader = memory.ForUser(new PluginDataUser("u1", "Reader", new HashSet<string> { "advanced-calculator" }, new HashSet<string>()));
        Assert.NotNull(await reader.GetAsync(Key("calc", "advanced-calculator"), Ct));
        await Assert.ThrowsAsync<PluginDataAccessDeniedException>(() => reader.GetAsync(Key("blog", "my-blog"), Ct));
        await Assert.ThrowsAsync<PluginDataAccessDeniedException>(() => reader.QueryAsync(new PluginDataQuery { ProjectId = "my-blog" }, Ct));
        Assert.Equal(["shared", "calc"], (await reader.QueryAsync(new PluginDataQuery { AllProjects = true }, Ct)).Entries.Select(e => e.Key));
        await Assert.ThrowsAsync<PluginDataAccessDeniedException>(() => reader.PutAsync(PluginDataWrite.Json(Key("calc", "advanced-calculator"), "3"), Ct));
        await Assert.ThrowsAsync<PluginDataAccessDeniedException>(() => reader.DeleteAsync(Key("calc", "advanced-calculator"), cancellationToken: Ct));
        var lenient = memory.ForUser(new PluginDataUser("u1", "Reader", new HashSet<string> { "advanced-calculator" }, new HashSet<string>()), requireManageForWrites: false);
        Assert.Equal(2, (await lenient.PutAsync(PluginDataWrite.Json(Key("calc", "advanced-calculator"), "3"), Ct)).Version);
        await Assert.ThrowsAsync<PluginDataAccessDeniedException>(() => lenient.PutAsync(PluginDataWrite.Json(Key("blog", "my-blog"), "3"), Ct));

        // The audit entry names the user the plugin acted for.
        var written = (await setup.AuditAsync("plugin.data.written")).Last();
        Assert.Equal("Reader", written.Actor);
        Assert.Equal("u1", written.ActorId);
        Assert.Contains("project: advanced-calculator", written.Details, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task An_expired_entry_reclaimed_by_another_writer_reports_a_store_conflict(TestDatabase database)
    {
        await using var setup = await CreateAsync(database, beforeDelete: new BeforePluginDataDelete("DELETE FROM ci_plugin_data"));
        var store = setup.Store(Memory);
        var write = PluginDataWrite.Json(Key("race"), "1") with { OnlyIfAbsent = true, TimeToLive = TimeSpan.FromMinutes(1) };
        await store.PutAsync(write, Ct);
        setup.Time.Now = setup.Time.Now.AddHours(1);

        await Assert.ThrowsAsync<PluginDataConflictException>(() => store.PutAsync(write, Ct));
        Assert.Single(await setup.AuditAsync("plugin.data.written"));
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task Conditional_delete_distinguishes_missing_stale_and_matching_entries(TestDatabase database)
    {
        await using var setup = await CreateAsync(database);
        var store = setup.Store(Memory);
        var key = Key("reclaimed");
        var write = PluginDataWrite.Json(key, "1");
        var original = await store.PutAsync(write, Ct);
        Assert.True(await store.DeleteAsync(key, original.ETag, Ct));
        Assert.False(await store.DeleteAsync(key, original.ETag, Ct));

        var replacement = await store.PutAsync(write, Ct);
        Assert.Equal(original.Version, replacement.Version);
        Assert.Equal(original.Sha256, replacement.Sha256);
        var conflict = await Assert.ThrowsAsync<PluginDataConflictException>(() => store.DeleteAsync(key, original.ETag, Ct));
        Assert.Equal(replacement.ETag, conflict.CurrentETag);
        Assert.Equal(replacement.ETag, (await store.GetAsync(key, Ct))?.ETag);
        Assert.Single(await setup.AuditAsync("plugin.data.deleted"));
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task Conditional_delete_preserves_a_version_written_after_selection(TestDatabase database)
    {
        var update = new BeforePluginDataDelete("""UPDATE ci_plugin_data SET "Version" = "Version" + 1""");
        await using var setup = await CreateAsync(database, beforeDelete: update);
        var store = setup.Store(Memory);
        var key = Key("updated");
        var original = await store.PutAsync(PluginDataWrite.Json(key, "1"), Ct);

        var conflict = await Assert.ThrowsAsync<PluginDataConflictException>(() => store.DeleteAsync(key, original.ETag, Ct));

        var current = Assert.IsType<PluginDataEntry>(await store.GetAsync(key, Ct));
        Assert.Equal(original.Version + 1, current.Version);
        Assert.Equal(current.ETag, conflict.CurrentETag);
        Assert.Empty(await setup.AuditAsync("plugin.data.deleted"));
        var usage = await store.GetUsageAsync(Ct);
        Assert.Equal(1, usage.Entries);
        Assert.Equal(original.Size, usage.Bytes);
        var counts = setup.Env.Services.GetRequiredService<FeatureUsageCounters>().Snapshot();
        Assert.Equal(1, counts[FeatureUsageKeys.Key(FeatureUsageKeys.Feature, "plugin-data.conflict")]);
        Assert.DoesNotContain(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, "plugin-data.deleted"), counts.Keys);
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task Two_independent_conditional_deletes_have_one_winner(TestDatabase database)
    {
        await using var setup = await CreateAsync(database, beforeDelete: new ConcurrentPluginDataDeletes());
        var firstWriter = setup.Store(Memory);
        var secondWriter = setup.Store(Memory);
        var key = Key("race");
        var original = await firstWriter.PutAsync(PluginDataWrite.Json(key, "1"), Ct);

        var results = await Task.WhenAll(firstWriter.DeleteAsync(key, original.ETag, Ct), secondWriter.DeleteAsync(key, original.ETag, Ct));

        Assert.Single(results, deleted => deleted);
        Assert.Null(await firstWriter.GetAsync(key, Ct));
        var usage = await firstWriter.GetUsageAsync(Ct);
        Assert.Equal(0, usage.Entries);
        Assert.Equal(0, usage.Bytes);
        Assert.Single(await setup.AuditAsync("plugin.data.deleted"));
        var counts = setup.Env.Services.GetRequiredService<FeatureUsageCounters>().Snapshot();
        Assert.Equal(1, counts[FeatureUsageKeys.Key(FeatureUsageKeys.Feature, "plugin-data.deleted")]);
        Assert.DoesNotContain(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, "plugin-data.conflict"), counts.Keys);
    }

    [Fact]
    public async Task Writes_and_deletes_are_audited_with_size_and_hash_but_never_the_content()
    {
        await using var setup = await CreateAsync();
        var store = setup.Store(Memory);
        const string first = """{"mode":"fast","note":"visible-text"}""";
        const string second = """{"mode":"slow","note":"visible-text"}""";
        await store.PutAsync(PluginDataWrite.Json(Key("settings"), first) with { Tags = ["a"] }, Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("settings"), second) with { Tags = ["a", "b"] }, Ct);
        await store.PutAsync(PluginDataWrite.Binary(Key("blob"), Encoding.UTF8.GetBytes("binary-secret")), Ct);
        await store.DeleteAsync(Key("blob"), cancellationToken: Ct);

        var written = await setup.AuditAsync("plugin.data.written");
        Assert.Equal(3, written.Count);
        Assert.All(written, a => Assert.Equal("plugin:" + Memory, a.Actor));
        var all = string.Join('\n', written.Select(a => a.Details));
        Assert.DoesNotContain("visible-text", all, StringComparison.Ordinal);
        Assert.DoesNotContain("fast", all, StringComparison.Ordinal);
        Assert.DoesNotContain("binary-secret", all, StringComparison.Ordinal);
        Assert.Contains("version: 1 → 2", written[1].Details, StringComparison.Ordinal);
        Assert.Contains(Sha(first), written[1].Details, StringComparison.Ordinal);
        Assert.Contains(Sha(second), written[1].Details, StringComparison.Ordinal);
        Assert.Contains($"json {Encoding.UTF8.GetByteCount(second)} B", written[1].Details, StringComparison.Ordinal);
        Assert.Contains("tags:", written[1].Details, StringComparison.Ordinal);
        Assert.Contains("value: (none) → binary", written[2].Details, StringComparison.Ordinal);
        var deleted = Assert.Single(await setup.AuditAsync("plugin.data.deleted"));
        Assert.Contains("version: 1 → (deleted)", deleted.Details, StringComparison.Ordinal);
        Assert.Contains(Sha("binary-secret") + " → (deleted)", deleted.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("binary-secret", deleted.Details, StringComparison.Ordinal);
        Assert.Equal($"plugin-data:{Memory}/-/memory/blob", deleted.Target);

        static string Sha(string text) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task Quotas_limit_entries_bytes_and_value_size_and_administrators_change_them(TestDatabase database)
    {
        await using var setup = await CreateAsync(database, new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:DataStore:DefaultMaxEntries"] = "3",
            ["ContextIndex:Plugins:DataStore:MaxValueKilobytes"] = "1",
        });
        var store = setup.Store(Memory);
        for (var i = 0; i < 3; i++) await store.PutAsync(PluginDataWrite.Json(Key("k" + i), "1"), Ct);
        await Assert.ThrowsAsync<PluginDataQuotaExceededException>(() => store.PutAsync(PluginDataWrite.Json(Key("k3"), "1"), Ct));
        // Replacing an entry needs no new room.
        await store.PutAsync(PluginDataWrite.Json(Key("k0"), "2"), Ct);
        await Assert.ThrowsAsync<PluginDataQuotaExceededException>(() => store.PutAsync(PluginDataWrite.Binary(Key("big"), new byte[2048]), Ct));

        var details = await setup.Data.SetQuotaAsync(TestEnvironment.Admin, Memory, new PluginDataQuotaRequest(1, 10), Ct);
        Assert.True(details.Summary.CustomQuota);
        Assert.Equal((1024L * 1024, 10L), (details.Summary.MaxBytes, details.Summary.MaxEntries));
        await store.PutAsync(PluginDataWrite.Json(Key("k3"), "1"), Ct);
        var audit = Assert.Single(await setup.AuditAsync("plugin.data.quota-changed"));
        Assert.Contains("maxEntries: 3 → 10", audit.Details, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ValidationException>(() => setup.Data.SetQuotaAsync(TestEnvironment.Admin, Memory, new PluginDataQuotaRequest(0, null), Ct));
        Assert.False((await setup.Data.SetQuotaAsync(TestEnvironment.Admin, Memory, new PluginDataQuotaRequest(null, null), Ct)).Summary.CustomQuota);
        await Assert.ThrowsAsync<AccessDeniedException>(() => setup.Data.SetQuotaAsync(AccessScope.LocalReader("mcp"), Memory, new PluginDataQuotaRequest(1, 1), Ct));
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task Expired_entries_disappear_and_the_cleanup_removes_and_audits_them(TestDatabase database)
    {
        await using var setup = await CreateAsync(database);
        var store = setup.Store(Memory);
        await store.PutAsync(PluginDataWrite.Json(Key("short"), "1") with { TimeToLive = TimeSpan.FromMinutes(10) }, Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("session", collection: "sessions"), "1"), Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("pinned", collection: "sessions"), "1") with { TimeToLive = TimeSpan.FromDays(30) }, Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("kept"), "1"), Ct);
        await store.SetCollectionRetentionAsync("sessions", TimeSpan.FromHours(1), Ct);
        Assert.Equal(setup.Time.Now.AddHours(1), (await store.GetAsync(Key("session", collection: "sessions"), Ct))!.ExpiresAt);
        Assert.Contains((await setup.AuditAsync("plugin.data.retention-changed")), a => a.Details!.Contains("timeToLive: (none) → 01:00:00", StringComparison.Ordinal));

        setup.Time.Now = setup.Time.Now.AddHours(2);
        Assert.Null(await store.GetAsync(Key("short"), Ct));
        Assert.Null(await store.GetAsync(Key("session", collection: "sessions"), Ct));
        Assert.NotNull(await store.GetAsync(Key("pinned", collection: "sessions"), Ct));
        Assert.Equal(["kept"], (await store.QueryAsync(new PluginDataQuery { Collection = "memory" }, Ct)).Entries.Select(e => e.Key));

        Assert.Equal(2, await setup.Data.PurgeExpiredAsync(Ct));
        Assert.Equal(2, (await store.GetUsageAsync(Ct)).Entries);
        var expired = Assert.Single(await setup.AuditAsync("plugin.data.expired"));
        Assert.Equal("system", expired.Actor);
        Assert.Contains("entries: 2", expired.Details, StringComparison.Ordinal);
        Assert.Equal(0, await setup.Data.PurgeExpiredAsync(Ct));
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task Purge_preserves_entries_whose_own_or_collection_expiry_changed(TestDatabase database)
    {
        // A later expiry is copied from a live entry so the same statement works for SQLite ticks and PostgreSQL timestamps.
        const string change = """
            UPDATE ci_plugin_data SET "ExpiresAt" = NULL, "TimeToLiveSeconds" = NULL WHERE "Key" = 'cleared';
            UPDATE ci_plugin_data SET "ExpiresAt" = (SELECT "ExpiresAt" FROM ci_plugin_data WHERE "Key" = 'future') WHERE "Key" = 'renewed';
            DELETE FROM ci_plugin_data_collections WHERE "Collection" = 'inherited';
            """;
        await using var setup = await CreateAsync(database, beforeDelete: new BeforePluginDataDelete(change));
        var store = setup.Store(Memory);
        foreach (var key in new[] { "cleared", "renewed", "expired", "future" })
            await store.PutAsync(PluginDataWrite.Json(Key(key), "1") with { TimeToLive = TimeSpan.FromHours(key == "future" ? 24 : 1) }, Ct);
        await store.SetCollectionRetentionAsync("inherited", TimeSpan.FromHours(1), Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("policy", collection: "inherited"), "1"), Ct);
        setup.Time.Now = setup.Time.Now.AddHours(2);

        Assert.Equal(1, await setup.Data.PurgeExpiredAsync(Ct));
        Assert.Equal(4, (await store.GetUsageAsync(Ct)).Entries);
        var audit = Assert.Single(await setup.AuditAsync("plugin.data.expired"));
        Assert.Contains("keys: -/memory/expired", audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("renewed", audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("cleared", audit.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("inherited", audit.Details, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Databases))]
    public async Task After_the_licence_ends_the_data_is_read_only_but_stays_readable_exportable_and_deletable(TestDatabase database)
    {
        await using var setup = await CreateAsync(database);
        var store = setup.Store(Memory);
        await store.PutAsync(PluginDataWrite.Json(Key("note", "advanced-calculator"), """{"n":1}"""), Ct);
        await store.PutAsync(PluginDataWrite.Binary(Key("blob"), [1, 2, 3]), Ct);
        // A licensed plugin (it checks its licence; plugins without a check and free plugins are never gated).
        setup.Runtime.RegisterLicensedPluginForTests("sha-" + Memory, Memory);
        setup.Runtime.RecordLicenseStatus(Memory, new PluginLicenseStatus(PluginLicenseStates.Valid, null, setup.Time.Now));
        await store.PutAsync(PluginDataWrite.Json(Key("while-valid"), "1"), Ct);

        setup.Runtime.RecordLicenseStatus(Memory, new PluginLicenseStatus(PluginLicenseStates.Expired, "Subscription ended.", setup.Time.Now));
        var refused = await Assert.ThrowsAsync<PluginDataReadOnlyException>(() => store.PutAsync(PluginDataWrite.Json(Key("after"), "1"), Ct));
        Assert.Contains("expired", refused.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<PluginDataReadOnlyException>(() => store.DeleteAsync(Key("blob"), cancellationToken: Ct));
        await Assert.ThrowsAsync<PluginDataReadOnlyException>(() => store.SetCollectionRetentionAsync("memory", TimeSpan.FromDays(1), Ct));
        Assert.NotNull(await store.GetAsync(Key("blob"), Ct));
        var usage = await store.GetUsageAsync(Ct);
        Assert.False(usage.Writable);
        Assert.NotNull(usage.ReadOnlyReason);

        var overview = await setup.Data.GetOverviewAsync(TestEnvironment.Admin, Ct);
        var summary = Assert.Single(overview.Plugins, p => p.PluginId == Memory);
        Assert.False(summary.Writable);
        Assert.Equal(PluginLicenseStates.Expired, summary.LicenseState);
        Assert.Equal((3L, 1), (summary.Entries, summary.Projects));

        var lines = (await setup.Data.ExportTextAsync(TestEnvironment.Admin, Memory, null, Ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lines.Length);
        using (var header = JsonDocument.Parse(lines[0]))
        {
            Assert.Equal(PluginDataService.ExportFormat, header.RootElement.GetProperty("format").GetString());
            Assert.Equal(3, header.RootElement.GetProperty("entries").GetInt64());
        }
        var entries = lines.Skip(1).Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList();
        Assert.Equal(1, entries.Single(e => e.GetProperty("key").GetString() == "note").GetProperty("json").GetProperty("n").GetInt32());
        Assert.Equal(Convert.ToBase64String([1, 2, 3]), entries.Single(e => e.GetProperty("key").GetString() == "blob").GetProperty("base64").GetString());
        var projectOnly = (await setup.Data.ExportTextAsync(TestEnvironment.Admin, Memory, "advanced-calculator", Ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, projectOnly.Length);
        Assert.Equal(2, (await setup.AuditAsync("plugin.data.exported")).Count);

        // The administrator deletes one project's data, then the rest, whatever the licence says.
        var project = await setup.Data.DeleteDataAsync(TestEnvironment.Admin, Memory, "advanced-calculator", Ct);
        Assert.Equal(1, project.Entries);
        Assert.Equal(2, (await setup.Data.DeleteDataAsync(TestEnvironment.Admin, Memory, null, Ct)).Entries);
        Assert.Equal(0, (await store.GetUsageAsync(Ct)).Entries);
        Assert.Equal(2, (await setup.AuditAsync("plugin.data.purged")).Count);
        await Assert.ThrowsAsync<AccessDeniedException>(() => setup.Data.DeleteDataAsync(AccessScope.LocalReader("mcp"), Memory, null, Ct));
    }

    [Fact]
    public async Task A_licensed_plugin_that_has_not_reported_its_licence_cannot_write_yet_and_a_free_plugin_can()
    {
        await using var setup = await CreateAsync();
        // A plugin without a licence check is never gated, whatever it reports.
        Assert.Null(setup.Data.ReadOnlyReason(Other));
        setup.Runtime.RecordLicenseStatus(Other, new PluginLicenseStatus(PluginLicenseStates.TrialEnded, null, setup.Time.Now));
        Assert.Null(setup.Data.ReadOnlyReason(Other));

        // A licensed plugin that has not reported its licence yet cannot write; in grace it can, after the trial it cannot.
        setup.Runtime.RegisterLicensedPluginForTests("sha-" + Memory, Memory);
        Assert.NotNull(setup.Data.ReadOnlyReason(Memory));
        await Assert.ThrowsAsync<PluginDataReadOnlyException>(() => setup.Store(Memory).PutAsync(PluginDataWrite.Json(Key("too-early"), "1"), Ct));
        setup.Runtime.RecordLicenseStatus(Memory, new PluginLicenseStatus(PluginLicenseStates.Grace, null, setup.Time.Now));
        await setup.Store(Memory).PutAsync(PluginDataWrite.Json(Key("in-grace"), "1"), Ct);
        setup.Runtime.RecordLicenseStatus(Memory, new PluginLicenseStatus(PluginLicenseStates.TrialEnded, null, setup.Time.Now));
        Assert.NotNull(setup.Data.ReadOnlyReason(Memory));

        // A free plugin with a licence guard (it may become paid later) writes without a licence.
        const string Free = "acme.free";
        setup.Runtime.RegisterLicensedPluginForTests("sha-" + Free, Free, free: true);
        setup.Runtime.RecordLicenseStatus(Free, new PluginLicenseStatus(PluginLicenseStates.Missing, null, setup.Time.Now));
        Assert.Null(setup.Data.ReadOnlyReason(Free));
        await setup.Store(Free).PutAsync(PluginDataWrite.Json(Key("free"), "1"), Ct);
    }

    [Fact]
    public async Task Deleting_a_project_removes_the_data_plugins_stored_for_it()
    {
        await using var setup = await CreateAsync();
        var store = setup.Store(Memory);
        await store.PutAsync(PluginDataWrite.Json(Key("calc", "advanced-calculator"), "1"), Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("blog", "my-blog"), "1"), Ct);
        await setup.Store(Other).PutAsync(PluginDataWrite.Json(Key("calc", "advanced-calculator"), "1"), Ct);
        await using (var scope = setup.Env.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ProjectService>().DeleteAsync(TestEnvironment.Admin, "advanced-calculator", Ct);

        Assert.Equal(["blog"], (await store.QueryAsync(new PluginDataQuery { AllProjects = true }, Ct)).Entries.Select(e => e.Key));
        Assert.Empty((await setup.Store(Other).QueryAsync(new PluginDataQuery { AllProjects = true }, Ct)).Entries);
        var purged = await setup.AuditAsync("plugin.data.purged");
        Assert.Equal(2, purged.Count);
        Assert.All(purged, a => Assert.Equal("system", a.Actor));
    }

    [Fact]
    public async Task Readers_list_and_export_only_entries_of_projects_they_may_read()
    {
        await using var setup = await CreateAsync();
        var store = setup.Store(Memory);
        await store.PutAsync(PluginDataWrite.Json(Key("wide"), "1"), Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("calc", "advanced-calculator"), """{"v":1}"""), Ct);
        await store.PutAsync(PluginDataWrite.Json(Key("blog", "my-blog"), "2"), Ct);
        var reader = new AccessScope
        {
            IsAuthenticated = true, UserId = "r1", DisplayName = "Reader", Channel = "mcp",
            ReadableProjects = new HashSet<string> { "advanced-calculator" }, ManageableProjects = new HashSet<string>(),
        };

        var overview = Assert.IsType<PluginDataReaderOverview>(await setup.Data.ListForReaderAsync(reader, null, new PluginDataListRequest(), Ct));
        Assert.Equal(1, Assert.Single(overview.Plugins).Entries);
        var list = Assert.IsType<PluginDataEntryList>(await setup.Data.ListForReaderAsync(reader, Memory, new PluginDataListRequest(PluginWide: true), Ct));
        Assert.Equal(["calc"], list.Entries.Select(e => e.Key));
        await Assert.ThrowsAsync<AccessDeniedException>(() => setup.Data.ListForReaderAsync(reader, Memory, new PluginDataListRequest("my-blog"), Ct));
        var export = await setup.Data.ExportForReaderAsync(reader, Memory, new PluginDataListRequest(), Ct);
        Assert.Equal(1, Assert.Single(export.Entries).Json!.Value.GetProperty("v").GetInt32());
        Assert.False(export.ValuesTruncated);
        var audit = Assert.Single(await setup.AuditAsync("plugin.data.exported"));
        Assert.Equal("Reader", audit.Actor);

        var admin = Assert.IsType<PluginDataEntryList>(await setup.Data.ListForReaderAsync(TestEnvironment.Admin, Memory, new PluginDataListRequest(), Ct));
        Assert.Equal(3, admin.Entries.Count);
        var details = await setup.Data.GetPluginAsync(TestEnvironment.Admin, Memory, Ct);
        Assert.Equal([null, "advanced-calculator", "my-blog"], details.Projects.Select(p => p.ProjectId));
        Assert.Equal("memory", Assert.Single(details.Collections).Collection);
    }

    [Fact]
    public async Task The_store_needs_a_started_host_and_validates_its_arguments()
    {
        var runtime = new PluginRuntime(new Infrastructure.Configuration.PluginOptions(), Path.GetTempPath(), Path.GetTempPath(), Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        IPluginHost host = new PluginHostServices(runtime, Memory, "sha");
        var store = host.DataStore;
        await Assert.ThrowsAsync<PluginHostUnavailableException>(() => store.GetAsync(Key("a"), Ct));
        Assert.Throws<ArgumentException>(() => new PluginDataKey("Upper", "k").Validate());
        Assert.Throws<ArgumentException>(() => new PluginDataKey("c", "k", "Bad Project").Validate());
        new PluginDataKey("memory", "agent/1:notes@v=2+x", "my-blog").Validate();
        Assert.Throws<ArgumentException>(() => PluginDataLimits.ValidateTimeToLive(TimeSpan.Zero));
        Assert.True(PluginSdk.ApiMinorVersion >= PluginApiRevisions.ConditionalDataDelete);
        Assert.Equal(Encoding.UTF8.GetBytes("[1,2]"), PluginDataWrite.Json(Key("a"), new[] { 1, 2 }).Value);
    }
}
