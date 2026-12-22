// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.IntegrationTests.Indexing;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>Upgrading shared projects, migrations (copy and reindex), double confirmation, validation, rollback and revert.</summary>
public sealed class StorageMigrationTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly Dictionary<string, string?> Compatibility = new() { ["ContextIndex:Storage:AllowSharedStorage"] = "true" };

    private static Task<SearchResponse> SearchAsync(TestEnvironment env, string query, params string[] projects) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
            new SearchRequest { Query = query, Mode = SearchModes.Keyword, Projects = projects, PageSize = 20 }, Ct));

    [Fact]
    public async Task A_shared_project_is_upgraded_to_its_own_database_by_copying_without_data_loss()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Compatibility);
        await CreateAndIndexAsync(env, "legacy", new ProjectStorageRequest { Provider = "shared" });
        var shared = env.Services.GetRequiredService<SharedKnowledgeStore>().Store;
        var before = await shared.CountProjectAsync("legacy", Ct);
        Assert.True(before.Documents > 0 && before.Chunks > 0 && before.EmbeddingsByModel.Count > 0);
        var hitsBefore = (await SearchAsync(env, "legacyzeta1", "legacy")).Results.Select(r => r.Path).ToList();

        var plan = await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().PlanAsync(Admin, "legacy", "sqlite", "copy", Ct));
        Assert.True(plan.CanStart, string.Join(" ", plan.Blockers));
        Assert.Equal(ProjectStorageLabels.SharedSqlite, plan.Current.Label);
        Assert.Equal(before.Documents, plan.Source.Documents);
        Assert.True(plan.EstimatedBytes > 0 && plan.FreeBytes > plan.EstimatedBytes && plan.EstimatedSeconds > 0);
        Assert.Contains(plan.Warnings, w => w.Contains("kept unchanged", StringComparison.Ordinal));

        var job = await ChangeAsync(env, "legacy", "sqlite", StorageJobMethods.Copy);
        Assert.True(job.Status == StorageJobStatuses.Succeeded, $"{job.Status}: {job.Error}");
        Assert.Equal(100, job.Progress);
        Assert.NotNull(job.Validation);
        Assert.True(job.Validation!.Passed);
        Assert.Contains(job.Validation.Checks, c => c.Name == "search" && c.Passed);
        Assert.Equal(before.Documents, job.Validation.Target.Documents);
        Assert.Equal(before.Relations, job.Validation.Target.Relations);
        Assert.Equal(before.EmbeddingsByModel, job.Validation.Target.EmbeddingsByModel);

        var database = Assert.Single(await DatabasesAsync(env, "legacy"));
        Assert.Equal(ProjectDatabaseStates.Active, database.State);
        Assert.Equal(ProjectStorageLabels.Sqlite, (await StorageOf(env, "legacy")).Label);
        // Identifiers are preserved inside the new database (only the slot changes).
        var local = await ScalarAsync(SqliteFile(env, database), "SELECT MIN(id) FROM kn_documents");
        Assert.Equal(local, await ScalarAsync(Path.Combine(env.DataDirectory, "contextindex.db"), "SELECT MIN(id) FROM kn_documents WHERE project_id = 'legacy'"));
        // The original rows are kept (not deleted automatically) but no longer served.
        Assert.Equal(before.Documents, (await shared.CountProjectAsync("legacy", Ct)).Documents);
        Assert.Equal(hitsBefore, (await SearchAsync(env, "legacyzeta1", "legacy")).Results.Select(r => r.Path).ToList());
        Assert.All((await SearchAsync(env, "warehouse", "legacy")).Results, r => Assert.Equal(database.Slot, KnowledgeIds.SlotOf(r.DocumentId)));

        var actions = await AuditActionsAsync(env, "legacy");
        Assert.Contains("project.storage.change-started", actions);
        Assert.Contains("project.storage.changed", actions);

        // Indexing continues in the new database.
        var run = await env.IndexAsync("legacy");
        Assert.Equal(ContextIndex.Core.Indexing.IndexRunStatus.Succeeded, run.Status);
        Assert.Equal(before.Documents, (await env.Services.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync(["legacy"], Ct))[0].Documents);

        // Rollback after success: back to the shared database, then remove the shared copy only on request.
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<StorageJobService>().RevertAsync(Admin, "legacy", null, "Project legacy", Ct);
            return true;
        });
        Assert.Equal(ProjectStorageLabels.SharedSqlite, (await StorageOf(env, "legacy")).Label);
        Assert.Equal(ProjectDatabaseStates.Retired, Assert.Single(await DatabasesAsync(env, "legacy")).State);
        Assert.Equal(hitsBefore, (await SearchAsync(env, "legacyzeta1", "legacy")).Results.Select(r => r.Path).ToList());
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<StorageJobService>().RevertAsync(Admin, "legacy", database.Id, "Project legacy", Ct);
            return true;
        });
        Assert.Equal(ProjectStorageLabels.Sqlite, (await StorageOf(env, "legacy")).Label);
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<StorageJobService>().PurgeSharedCopyAsync(Admin, "legacy", "Project legacy", Ct);
            return true;
        });
        Assert.Equal(0, (await shared.CountProjectAsync("legacy", Ct)).Documents);
        Assert.NotEmpty((await SearchAsync(env, "legacyzeta1", "legacy")).Results);
    }

    [Fact]
    public async Task Reindexing_rebuilds_the_project_into_a_new_database_and_keeps_the_previous_one()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var original = Assert.Single(await DatabasesAsync(env, "alpha"));
        var job = await ChangeAsync(env, "alpha", "sqlite", StorageJobMethods.Reindex);
        Assert.True(job.Status == StorageJobStatuses.Succeeded, $"{job.Status}: {job.Error}");
        Assert.Contains(job.Validation!.Checks, c => c.Name == "indexing-run" && c.Passed);
        var databases = await DatabasesAsync(env, "alpha");
        Assert.Equal(2, databases.Count);
        Assert.Equal(ProjectDatabaseStates.Retired, databases.Single(d => d.Id == original.Id).State);
        Assert.Equal(ProjectDatabaseStates.Active, databases.Single(d => d.Id != original.Id).State);
        Assert.True(File.Exists(SqliteFile(env, original)));
        Assert.NotEmpty((await SearchAsync(env, "alphazeta2", "alpha")).Results);
    }

    /// <summary>The indexing run of a database change that fails with an exception ends too (it stayed "Running" until the next start).</summary>
    [Fact]
    public async Task A_reindexing_that_throws_rolls_back_and_ends_its_run()
    {
        var tracker = new ThrowingProgressTracker { Armed = false };
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddSingleton<IIndexProgressTracker>(tracker));
        await CreateAndIndexAsync(env, "alpha", null);
        tracker.Armed = true;
        var job = await ChangeAsync(env, "alpha", "sqlite", StorageJobMethods.Reindex);
        Assert.Equal(StorageJobStatuses.RolledBack, job.Status);
        var run = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking()
            .SingleAsync(r => r.Trigger == IndexTrigger.StorageMigration, Ct));
        Assert.Equal((IndexRunStatus.Failed, "simulated: the progress tracker failed"), (run.Status, run.Error));
        Assert.NotNull(run.FinishedAt);
        Assert.NotEmpty((await SearchAsync(env, "alphazeta2", "alpha")).Results);
    }

    [Fact]
    public async Task Both_confirmations_and_administrator_permission_are_required()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        Task Start(AccessScope scope, StorageChangeRequest request) => env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<StorageJobService>().StartAsync(scope, "alpha", request, Ct);
            return true;
        });
        await Assert.ThrowsAsync<ArgumentException>(() => Start(Admin, new StorageChangeRequest
            { TargetProvider = "sqlite", Method = "copy", Confirmed = false, ConfirmProjectName = "Project alpha" }));
        await Assert.ThrowsAsync<ArgumentException>(() => Start(Admin, new StorageChangeRequest
            { TargetProvider = "sqlite", Method = "copy", Confirmed = true, ConfirmProjectName = "project alpha" }));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Start(Reader("alpha") with { ManageableProjects = new HashSet<string> { "alpha" } },
            new StorageChangeRequest { TargetProvider = "sqlite", Method = "copy", Confirmed = true, ConfirmProjectName = "Project alpha" }));
        await Assert.ThrowsAsync<ArgumentException>(() => Start(Admin, new StorageChangeRequest
            { TargetProvider = "oracle", Method = "copy", Confirmed = true, ConfirmProjectName = "Project alpha" }));
        Assert.Single(await DatabasesAsync(env, "alpha"));

        // One open change per project: a second request is refused and leaves no database behind.
        var first = await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().StartAsync(Admin, "alpha",
            new StorageChangeRequest { TargetProvider = "sqlite", Method = "copy", Confirmed = true, ConfirmProjectName = "Project alpha" }, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Start(Admin, new StorageChangeRequest
            { TargetProvider = "sqlite", Method = "reindex", Confirmed = true, ConfirmProjectName = "Project alpha" }));
        Assert.Equal(2, (await DatabasesAsync(env, "alpha")).Count(d => d.State != ProjectDatabaseStates.Failed));
        await env.Services.GetRequiredService<StorageJobRunner>().RunAsync(first.Id, Ct);
    }

    [Fact]
    public async Task A_failed_change_rolls_back_and_the_project_keeps_its_original_database()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var original = Assert.Single(await DatabasesAsync(env, "alpha"));
        var job = await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().StartAsync(Admin, "alpha",
            new StorageChangeRequest { TargetProvider = "sqlite", Method = "copy", Confirmed = true, ConfirmProjectName = "Project alpha" }, Ct));
        // Corrupt the new database before the job runs: it is not empty any more, so validation of the copy cannot succeed.
        var target = (await DatabasesAsync(env, "alpha")).Single(d => d.Id == job.TargetStorageId);
        await ExecuteAsync(SqliteFile(env, target), """
            INSERT INTO kn_documents (project_id, source_id, source_name, path, document_key, title, kind, content, content_hash, size_bytes, line_count,
                scope, analyzer_fingerprint, analysis_status, indexed_at)
            VALUES ('alpha', 'x', 'docs', 'intruder.md', 'doc', 'Intruder', 'markdown', 'x', 'h', 1, 1, 'Local', 'f', 'ok', 0)
            """);
        await env.Services.GetRequiredService<StorageJobRunner>().RunAsync(job.Id, Ct);

        var result = await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().GetJobAsync(Admin, job.Id, Ct));
        Assert.Equal(StorageJobStatuses.RolledBack, result.Status);
        Assert.Contains("not empty", result.Error);
        var databases = await DatabasesAsync(env, "alpha");
        Assert.Equal(ProjectDatabaseStates.Active, databases.Single(d => d.Id == original.Id).State);
        Assert.Equal(ProjectDatabaseStates.Failed, databases.Single(d => d.Id == target.Id).State);
        Assert.False(File.Exists(SqliteFile(env, target)));
        Assert.Contains("project.storage.change-failed", await AuditActionsAsync(env, "alpha"));
        Assert.NotEmpty((await SearchAsync(env, "alphazeta1", "alpha")).Results);
        // The project can be changed again afterwards.
        Assert.Equal(StorageJobStatuses.Succeeded, (await ChangeAsync(env, "alpha", "sqlite", StorageJobMethods.Copy)).Status);
    }

    [Fact]
    public async Task Indexing_waits_while_a_change_holds_the_project()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        using (var lease = ContextIndex.Modules.Indexing.Coordination.ProjectIndexLease.TryAcquire(env.Services.GetRequiredService<ContextIndex.Core.Settings.IDataPaths>(), "alpha"))
        {
            Assert.NotNull(lease);
            // While indexing (or another change) holds the project, the change job waits instead of running concurrently.
            var job = await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().StartAsync(Admin, "alpha",
                new StorageChangeRequest { TargetProvider = "sqlite", Method = "copy", Confirmed = true, ConfirmProjectName = "Project alpha" }, Ct));
            // Cancelled once the job is seen waiting (a fixed timer could fire before the job got that far on a loaded machine).
            using var stop = new CancellationTokenSource();
            var running = env.Services.GetRequiredService<StorageJobRunner>().RunAsync(job.Id, stop.Token);
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while ((await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().GetJobAsync(Admin, job.Id, Ct))).Phase != "waiting")
            {
                Assert.False(running.IsCompleted, "The change job ended without waiting for the project.");
                Assert.True(DateTime.UtcNow < deadline, "The change job did not start waiting for the project.");
                await Task.Delay(50, Ct);
            }
            await stop.CancelAsync();
            await running;
            var waited = await env.WithScopeAsync(sp => sp.GetRequiredService<StorageJobService>().GetJobAsync(Admin, job.Id, Ct));
            // It never started copying; cancelling the wait rolled the prepared database back.
            Assert.Equal(StorageJobStatuses.RolledBack, waited.Status);
            Assert.Null(waited.StartedAt);
        }
        Assert.Equal(ProjectStorageLabels.Sqlite, (await StorageOf(env, "alpha")).Label);
        Assert.Single(await DatabasesAsync(env, "alpha"), d => d.State == ProjectDatabaseStates.Active);
    }

    [Fact]
    public async Task Impact_analysis_and_linking_work_across_project_databases()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Compatibility);
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));
        // Every shop project has its own database; the impact of the shared table spans them.
        foreach (var project in new[] { "shop-db", "shop-backend", "shop-mobile", "shop-docs" })
            Assert.Equal(ProjectStorageLabels.Sqlite, (await StorageOf(env, project)).Label);
        var impact = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(Admin,
            new ImpactRequest { Key = "table:sales.orders", Depth = 4, IncludeInferred = true, MaxNodes = 300 }, Ct));
        Assert.Contains("shop-backend", impact.AffectedProjects);
        Assert.Contains("shop-docs", impact.AffectedProjects);
        var endpoints = await env.WithScopeAsync(async sp => (await sp.GetRequiredService<GraphService>().FindEntitiesAsync(Admin,
            new EntitySearchRequest { Kinds = ["endpoint"], PageSize = 50 }, Ct)).Items.Select(e => e.Key + "@" + string.Join(",", e.Projects)).ToList());
        Assert.Contains("endpoint:post /api/orders/{id}/close@shop-backend,shop-mobile", endpoints);
    }
}
