// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Engine.Storage;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.EngineIndex.EngineIndexTestSupport;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.EngineIndex;

/// <summary>
/// The search index of ContextIndex Engine beside a project's own tables: rebuild, comparison, switch, way back, and what happens when a rebuild
/// fails, the project changes or the index is damaged.
/// </summary>
public sealed class EngineIndexLifecycleTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Rebuild_confirm_and_revert_leave_the_tables_of_the_project_as_they_are()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        await CreateAndIndexAsync(env, "alpha", null);
        var database = await DatabaseAsync(env, "alpha");
        var tables = await FingerprintAsync(env, database);
        var before = await SearchAsync(env, "alphazeta1 warehouse", SearchModes.Hybrid, "alpha");
        Assert.NotEmpty(before.Results);
        Assert.Equal(EngineIndexStates.None, (await ViewAsync(env, "alpha")).State);

        // The rebuild: compared, but no search uses it.
        var job = await RebuildAsync(env, "alpha");
        Assert.True(job.Status == StorageJobStatuses.Succeeded, $"{job.Status}: {job.Error}");
        Assert.Equal(["documents", "chunks", "vectors", "content", "keyword-search", "vector-search"], job.Validation!.Checks.Select(c => c.Name));
        Assert.All(job.Validation.Checks, c => Assert.True(c.Passed, $"{c.Name}: {c.Detail}"));
        var ready = await ViewAsync(env, "alpha");
        Assert.Equal(EngineIndexStates.Ready, ready.State);
        Assert.Null(ready.Active);
        Assert.True(ready.Candidate is { Usable: true, UpToDate: true, Documents: > 0, Chunks: > 0, Vectors: > 0, SizeBytes: > 0 });
        var (waiting, unused) = await CountAsync(env, () => SearchAsync(env, "warehouse ledger", SearchModes.Hybrid, "alpha"));
        Assert.NotEmpty(waiting.Results);
        Assert.Equal(0, unused);

        // The switch.
        var active = await ServiceAsync(env, s => s.ConfirmAsync(Admin, "alpha", Ct));
        Assert.Equal(EngineIndexStates.Active, active.State);
        Assert.Equal(ready.Candidate!.Build, active.Active!.Build);
        Assert.NotNull(active.Active.ConfirmedAt);
        Assert.Null(active.Candidate);
        var (after, used) = await CountAsync(env, () => SearchAsync(env, "alphazeta1 warehouse orders", SearchModes.Hybrid, "alpha"));
        Assert.True(used >= 2, $"The keyword and the vector search use the index, not {used} searches.");
        Assert.Equal(before.Results[0].Path, after.Results[0].Path);
        Assert.Equal([active.Active.Build], Files(env, database));

        // The way back: at once, with the same tables.
        var reverted = await ServiceAsync(env, s => s.RevertAsync(Admin, "alpha", Ct));
        Assert.Equal(EngineIndexStates.None, reverted.State);
        Assert.Empty(Files(env, database));
        var (back, none) = await CountAsync(env, () => SearchAsync(env, "alphazeta1 warehouse parcels", SearchModes.Hybrid, "alpha"));
        Assert.Equal(0, none);
        Assert.Equal(before.Results[0].Path, back.Results[0].Path);
        Assert.Equal(tables, await FingerprintAsync(env, database));

        var actions = await AuditActionsAsync(env, "alpha");
        foreach (var action in new[] { "rebuild-started", "built", "confirmed", "reverted" }) Assert.Contains("project.storage.engine-index-" + action, actions);
        Assert.Equal(ServiceMessages.EngineIndexNothingToRevert,
            (await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceAsync(env, s => s.RevertAsync(Admin, "alpha", Ct)))).Message);
    }

    [Fact]
    public async Task A_failure_in_the_middle_of_a_rebuild_changes_nothing_that_is_in_use()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        // More than one batch of documents.
        await CreateAndIndexAsync(env, "alpha", null, WriteDocs(env, "alpha", files: 260));
        var database = await DatabaseAsync(env, "alpha");
        var active = (await ActivateAsync(env, "alpha")).Active!;
        var tables = await FingerprintAsync(env, database);

        var written = 0;
        var error = await Assert.ThrowsAsync<IOException>(() => Indexes(env).RebuildAsync(database, async progress =>
        {
            written = progress.Documents;
            Assert.True(progress.Documents < progress.Total, "The failure comes before the last batch.");
            Assert.Equal(2, Files(env, database).Count);
            // The index in use answers while the other one is being written.
            // "alphazeta7" also matches as a prefix of "alphazeta70".."alphazeta79" (German compounds): 11 tied documents, so the
            // page must be wide enough to keep page7.md whichever one the tie-break order puts last.
            var (result, used) = await CountAsync(env, () => SearchAsync(env, "alphazeta7", SearchModes.Keyword, 20, "alpha"));
            Assert.Contains(result.Results, r => r.Path.EndsWith("page7.md", StringComparison.Ordinal));
            Assert.Equal(1, used);
            throw new IOException("disk full");
        }, null, Ct));
        Assert.Equal("disk full", error.Message);
        Assert.True(written > 0);

        Assert.Equal([active.Build], Files(env, database));
        var view = await ViewAsync(env, "alpha");
        Assert.Equal(EngineIndexStates.Active, view.State);
        Assert.Equal(active.Build, view.Active!.Build);
        Assert.True(view.Active is { Usable: true, UpToDate: true });
        Assert.Null(view.Candidate);
        Assert.Equal(tables, await FingerprintAsync(env, database));
        // Same 11-way tie as above ("alphazeta8" and "alphazeta80".."alphazeta89"): PageSize = 10 is one short.
        var (after, engine) = await CountAsync(env, () => SearchAsync(env, "alphazeta8", SearchModes.Keyword, 20, "alpha"));
        Assert.Contains(after.Results, r => r.Path.EndsWith("page8.md", StringComparison.Ordinal));
        Assert.Equal(1, engine);
    }

    [Fact]
    public async Task A_failed_job_is_reported_and_leaves_no_index()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        await CreateAndIndexAsync(env, "alpha", null);
        var database = await DatabaseAsync(env, "alpha");
        // A stored vector of the wrong length: found after the documents were copied.
        await env.Services.GetRequiredService<KnowledgeStorePool>().CloseAsync(database.Id);
        await ExecuteAsync(SqliteFile(env, database), "UPDATE kn_embeddings SET vector = x'0000803F' WHERE id = (SELECT MIN(id) FROM kn_embeddings)");

        var job = await RebuildAsync(env, "alpha");

        Assert.Equal(StorageJobStatuses.RolledBack, job.Status);
        Assert.NotEmpty(job.Error!);
        Assert.Empty(Files(env, database));
        Assert.Equal(EngineIndexStates.None, (await ViewAsync(env, "alpha")).State);
        Assert.Contains("project.storage.engine-index-failed", await AuditActionsAsync(env, "alpha"));
        Assert.NotEmpty((await SearchAsync(env, "alphazeta1", SearchModes.Keyword, "alpha")).Results);
        Assert.Equal(ServiceMessages.EngineIndexNothingToConfirm,
            (await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceAsync(env, s => s.ConfirmAsync(Admin, "alpha", Ct)))).Message);
    }

    [Fact]
    public async Task An_index_that_differs_from_the_tables_is_never_offered()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        await CreateAndIndexAsync(env, "alpha", null);
        var database = await DatabaseAsync(env, "alpha");

        var error = await Assert.ThrowsAsync<EngineIndexValidationException>(() => Indexes(env).RebuildAsync(database, null, async () =>
        {
            // One document disappears between the copy and the comparison.
            await using var knowledge = new SqliteKnowledgeStore($"Data Source={SqliteFile(env, database)}");
            await using var engine = knowledge.CreateEngineStore(Assert.Single(Files(env, database)));
            await engine.OpenAsync(StoreOpenMode.ReadWrite, StoreUpgradePolicy.NoUpgrades, Ct);
            var document = (await engine.ListDocumentsAsync(new ContextIndex.Engine.DocumentListQuery("alpha") { Limit = 1 }, Ct)).Items.Single();
            await engine.DeleteDocumentsAsync("alpha", document.SourceId, [document.Key], Ct);
        }, Ct));

        Assert.Contains(error.Checks, c => c is { Name: "documents", Passed: false });
        Assert.Empty(Files(env, database));
        Assert.Equal(EngineIndexStates.None, (await ViewAsync(env, "alpha")).State);
    }

    [Fact]
    public async Task Changes_after_the_switch_are_found_at_once_and_copied_afterwards()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        var folder = WriteDocs(env, "alpha");
        await CreateAndIndexAsync(env, "alpha", null, folder);
        var database = await DatabaseAsync(env, "alpha");
        await ActivateAsync(env, "alpha");

        File.WriteAllText(Path.Combine(folder, "page0.md"), "# Changed\n\nThe quokkaword replaces everything on this page.\n");
        File.Delete(Path.Combine(folder, "page1.md"));
        File.WriteAllText(Path.Combine(folder, "page9.md"), "# New\n\nThe wombatword is new.\n");
        await env.IndexAsync("alpha");

        // Before the copy the tables answer: nothing old, nothing missing.
        Assert.False((await ViewAsync(env, "alpha")).Active!.UpToDate);
        var (fresh, none) = await CountAsync(env, () => SearchAsync(env, "quokkaword", SearchModes.Keyword, "alpha"));
        Assert.Single(fresh.Results);
        Assert.Equal(0, none);

        Assert.True(await Indexes(env).CatchUpAsync(database, Ct));
        var view = (await ViewAsync(env, "alpha")).Active!;
        Assert.True(view.UpToDate);
        Assert.Equal(await ScalarAsync(SqliteFile(env, database), "SELECT COUNT(*) FROM kn_documents"), view.Documents);
        Assert.Equal(await ScalarAsync(SqliteFile(env, database), "SELECT COUNT(*) FROM kn_chunks"), view.Chunks);
        foreach (var (query, hits) in new[] { ("quokkaword page", 1), ("wombatword", 1), ("alphazeta1", 0), ("alphazeta0", 0), ("alphazeta2", 1) })
        {
            var (result, used) = await CountAsync(env, () => SearchAsync(env, query, SearchModes.Keyword, "alpha"));
            Assert.True(hits == 0 ? result.Results.Count == 0 : result.Results.Count >= hits, $"{query}: {result.Results.Count}");
            Assert.True(used >= 1, query);
        }
    }

    [Fact]
    public async Task Replaced_vectors_are_copied_again()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        await CreateAndIndexAsync(env, "alpha", null);
        var database = await DatabaseAsync(env, "alpha");
        await ActivateAsync(env, "alpha");
        var file = SqliteFile(env, database);
        string model;
        IReadOnlyList<string> hashes;
        using (var lease = await env.Services.GetRequiredService<KnowledgeStorePool>().AcquireAsync(database, Ct))
        {
            var source = (IKnowledgeIndexSource)lease.Store;
            model = Assert.Single(await source.ListVectorModelsAsync(Ct));
            var documents = await source.ListIndexDocumentsAsync("alpha", 0, 10, Ct);
            hashes = (await source.ReadIndexChunksAsync([.. documents.Select(d => d.Id)], 0, 100, Ct)).Select(c => c.TextHash).Distinct().ToList();
        }

        var removed = await env.Services.GetRequiredService<KnowledgeStoreRouter>().DeleteEmbeddingsAsync(model, [hashes[0]], Ct);
        Assert.Equal(1, removed);
        Assert.False((await ViewAsync(env, "alpha")).Active!.UpToDate);
        await env.IndexAsync("alpha", full: true);
        Assert.True(await Indexes(env).CatchUpAsync(database, Ct));
        var view = (await ViewAsync(env, "alpha")).Active!;
        Assert.True(view.UpToDate);
        Assert.Equal(await ScalarAsync(file, "SELECT COUNT(*) FROM kn_chunks c JOIN kn_embeddings e ON e.text_hash = c.text_hash"), view.Vectors);
    }

    [Fact]
    public async Task A_missing_index_is_answered_by_the_tables_and_can_be_built_again()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        await CreateAndIndexAsync(env, "alpha", null);
        var database = await DatabaseAsync(env, "alpha");
        var active = (await ActivateAsync(env, "alpha")).Active!;
        await env.Services.GetRequiredService<KnowledgeStorePool>().CloseAsync(database.Id);
        Assert.True(await EngineIndexFiles.DeleteAsync(SqliteFile(env, database), active.Build, Ct));

        var (result, used) = await CountAsync(env, () => SearchAsync(env, "alphazeta1", SearchModes.Keyword, "alpha"));
        Assert.NotEmpty(result.Results);
        Assert.Equal(0, used);
        Assert.False((await ViewAsync(env, "alpha")).Active!.Usable);
        // Opening never creates an empty index in its place.
        Assert.Empty(Files(env, database));

        var again = (await ActivateAsync(env, "alpha")).Active!;
        Assert.NotEqual(active.Build, again.Build);
        Assert.Equal([again.Build], Files(env, database));
    }

    [Fact]
    public async Task Without_the_setting_nothing_can_be_started_and_an_index_is_not_used()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var view = await ViewAsync(env, "alpha");
        Assert.False(view.Enabled);
        Assert.True(view.Supported);
        Assert.Equal(ServiceMessages.EngineIndexDisabled,
            (await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceAsync(env, s => s.RebuildAsync(Admin, "alpha", Ct)))).Message);
        Assert.Equal(ServiceMessages.EngineIndexDisabled,
            (await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceAsync(env, s => s.ConfirmAsync(Admin, "alpha", Ct)))).Message);

        // Switched off after the confirmation: the tables answer; the way back still works.
        var options = env.Services.GetRequiredService<Infrastructure.Configuration.ContextIndexOptions>().Storage;
        options.EngineIndex = true;
        await ActivateAsync(env, "alpha");
        options.EngineIndex = false;
        var (result, used) = await CountAsync(env, () => SearchAsync(env, "alphazeta1", SearchModes.Keyword, "alpha"));
        Assert.NotEmpty(result.Results);
        Assert.Equal(0, used);
        Assert.Equal(EngineIndexStates.None, (await ServiceAsync(env, s => s.RevertAsync(Admin, "alpha", Ct))).State);
    }

    [Fact]
    public async Task Only_administrators_and_projects_with_an_own_database()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled(("ContextIndex:Storage:AllowSharedStorage", "true")));
        await CreateAndIndexAsync(env, "legacy", new ProjectStorageRequest { Provider = "shared" });
        Assert.False((await ViewAsync(env, "legacy")).Supported);
        Assert.Equal(ServiceMessages.EngineIndexSharedDatabase,
            (await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceAsync(env, s => s.RebuildAsync(Admin, "legacy", Ct)))).Message);

        var reader = Reader("legacy");
        await Assert.ThrowsAnyAsync<Exception>(() => ServiceAsync(env, s => s.GetAsync(reader, "legacy", Ct)));
        await Assert.ThrowsAnyAsync<Exception>(() => ServiceAsync(env, s => s.RebuildAsync(reader, "legacy", Ct)));
        await Assert.ThrowsAnyAsync<Exception>(() => ServiceAsync(env, s => s.RevertAsync(reader, "legacy", Ct)));
        await Assert.ThrowsAsync<Core.Security.NotFoundException>(() => ServiceAsync(env, s => s.GetAsync(Admin, "unknown", Ct)));
    }

    [Fact]
    public async Task Deleting_the_project_deletes_its_index()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        await CreateAndIndexAsync(env, "alpha", null);
        var database = await DatabaseAsync(env, "alpha");
        await ActivateAsync(env, "alpha");
        Assert.NotEmpty((await SearchAsync(env, "alphazeta1", SearchModes.Keyword, "alpha")).Results);
        Assert.Single(Files(env, database));

        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<ProjectService>().DeleteAsync(Admin, "alpha", Ct);
            return true;
        });
        Assert.Empty(Files(env, database));
    }

    [Fact]
    public void Stored_state_never_becomes_a_path_unchecked()
    {
        foreach (var build in new[] { "../../etc", "0a1b2c3", "0A1B2C3D", "0a1b2c3d4", "0a1b2c3/", "" }) Assert.Null(EngineIndexBuild.Parse(build));
        Assert.Equal("0a1b2c3d", EngineIndexBuild.Parse("0a1b2c3d"));
        Assert.Throws<ArgumentException>(() => EngineIndexFiles.FileOf("alpha.db", "..\\..\\x"));
        Assert.Equal(EngineIndexState.None, EngineIndexState.Parse("{\"active\":{\"build\":\"../x\",\"instanceId\":\"a\",\"validatedAt\":\"2026-01-01T00:00:00Z\"}}"));
        Assert.Equal(EngineIndexState.None, EngineIndexState.Parse("not json"));
        var state = new EngineIndexState(new EngineIndexBuildState("0a1b2c3d", "i", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch), null);
        Assert.Equal(state, EngineIndexState.Parse(state.Serialize()));
    }

    [Fact]
    public void Orphaned_index_files_are_deleted_at_the_start_and_others_kept()
    {
        var folder = Directory.CreateTempSubdirectory("contextindex-engine-orphans-").FullName;
        try
        {
            foreach (var name in new[] { "alpha-3f2a9c1b.db", "alpha-3f2a9c1b.engine-0a1b2c3d.db", "beta-3f2a9c1c.engine-0a1b2c3e.db", "beta-3f2a9c1c.engine-0a1b2c3e.db-wal", "notes.engine-x.db" })
                File.WriteAllText(Path.Combine(folder, name), "x");
            Assert.Equal(1, EngineIndexFiles.DeleteOrphans(folder));
            Assert.Equal(["alpha-3f2a9c1b.db", "alpha-3f2a9c1b.engine-0a1b2c3d.db", "notes.engine-x.db"], Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }
        finally
        {
            TestPaths.TryDeleteDirectory(folder);
        }
    }
}
