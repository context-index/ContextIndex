// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>Per-project SQLite databases, isolation, compatibility mode, fallback confirmation and project deletion.</summary>
public sealed class ProjectStorageTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task New_projects_get_their_own_sqlite_database_and_their_knowledge_stays_in_it()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        await CreateAndIndexAsync(env, "beta", null);

        var alpha = Assert.Single(await DatabasesAsync(env, "alpha"));
        var beta = Assert.Single(await DatabasesAsync(env, "beta"));
        Assert.Equal(ProjectDatabaseStates.Active, alpha.State);
        Assert.Equal(StorageProviderKind.Sqlite, alpha.Provider);
        Assert.NotEqual(alpha.Slot, beta.Slot);
        // The file name derives from the project id and a hash, never from unchecked input.
        Assert.Matches("^alpha-[0-9a-f]{8}\\.db$", alpha.Location);
        Assert.Equal(Path.Combine(env.DataDirectory, "projects"), Path.GetDirectoryName(SqliteFile(env, alpha)));

        // Each database contains only its own project; the shared tables of the management database stay empty.
        Assert.Equal(0, await ScalarAsync(SqliteFile(env, alpha), "SELECT COUNT(*) FROM kn_documents WHERE project_id <> 'alpha'"));
        Assert.True(await ScalarAsync(SqliteFile(env, alpha), "SELECT COUNT(*) FROM kn_documents") > 0);
        Assert.True(await ScalarAsync(SqliteFile(env, beta), "SELECT COUNT(*) FROM kn_chunks WHERE project_id = 'beta'") > 0);
        Assert.Equal(0, await ScalarAsync(Path.Combine(env.DataDirectory, "contextindex.db"), "SELECT COUNT(*) FROM kn_documents"));
        Assert.Equal("wal", (await env.WithScopeAsync(async _ =>
        {
            await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={SqliteFile(env, alpha)};Pooling=False");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode";
            return (string)(await command.ExecuteScalarAsync())!;
        })).ToLowerInvariant());

        var info = await StorageOf(env, "alpha");
        Assert.Equal(ProjectStorageLabels.Sqlite, info.Label);
        Assert.Equal(StorageLayout.Dedicated, info.Layout);
        Assert.Equal("sqlite", (await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndex.Modules.Knowledge.Projects.ProjectInfoService>()
            .GetAsync(Admin, "alpha", Ct))).Storage);
    }

    [Fact]
    public async Task Knowledge_ids_carry_the_storage_slot_and_resolve_only_in_the_projects_database()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var slot = Assert.Single(await DatabasesAsync(env, "alpha")).Slot;
        var reader = env.Services.GetRequiredService<IKnowledgeIndexReader>();
        var documents = await reader.ListDocumentsAsync(new DocumentListQuery { ProjectIds = ["alpha"] }, Ct);
        Assert.NotEmpty(documents);
        Assert.All(documents, d => Assert.Equal(slot, KnowledgeIds.SlotOf(d.Id)));
        // JSON clients (JavaScript) represent ids exactly.
        Assert.All(documents, d => Assert.True(d.Id < 1L << 53));

        var content = await env.WithScopeAsync(sp => sp.GetRequiredService<DocumentService>().GetAsync(Admin, documents[0].Id, null, null, null, null, 50, false, Ct));
        Assert.Equal("alpha", content.Document.ProjectId);
        // An id of an unknown slot resolves to nothing instead of another database's row.
        Assert.Null(await reader.GetDocumentAsync(KnowledgeIds.Encode(KnowledgeIds.MaxSlot, KnowledgeIds.LocalOf(documents[0].Id)), false, Ct));
        Assert.Null(await reader.GetDocumentAsync(KnowledgeIds.LocalOf(documents[0].Id), false, Ct));
    }

    [Fact]
    public async Task Shared_compatibility_mode_is_only_available_when_enabled()
    {
        await using (var strict = await TestEnvironment.CreateAsync())
        {
            await Assert.ThrowsAsync<ArgumentException>(() => CreateAsync(strict, "legacy", new ProjectStorageRequest { Provider = "shared" }));
            Assert.Empty(await strict.WithScopeAsync(sp => sp.GetRequiredService<IProjectsDb>().Projects.ToListAsync()));
        }

        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:Storage:AllowSharedStorage"] = "true" });
        await CreateAndIndexAsync(env, "legacy", new ProjectStorageRequest { Provider = "shared" });
        Assert.Empty(await DatabasesAsync(env, "legacy"));
        Assert.Equal(ProjectStorageLabels.SharedSqlite, (await StorageOf(env, "legacy")).Label);
        Assert.True(await ScalarAsync(Path.Combine(env.DataDirectory, "contextindex.db"), "SELECT COUNT(*) FROM kn_documents WHERE project_id = 'legacy'") > 0);
    }

    [Fact]
    public async Task PostgreSql_without_a_connector_offers_sqlite_only_after_an_explicit_confirmation()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var error = await Assert.ThrowsAsync<StorageProvisioningUnavailableException>(() =>
            CreateAsync(env, "orders", new ProjectStorageRequest { Provider = "postgresql" }));
        Assert.Equal(StorageProviderKind.Sqlite, error.FallbackProvider);
        Assert.Contains(error.Reasons, r => r.Contains("No PostgreSQL connection", StringComparison.Ordinal));
        // Nothing was created and nothing switched silently.
        Assert.Empty(await env.WithScopeAsync(sp => sp.GetRequiredService<IProjectsDb>().Projects.ToListAsync()));
        Assert.Empty(await DatabasesAsync(env, "orders"));

        // A fallback is never accepted for another provider.
        await Assert.ThrowsAsync<ArgumentException>(() => CreateAsync(env, "orders",
            new ProjectStorageRequest { Provider = "postgresql", FallbackConfirmed = true }));

        await CreateAndIndexAsync(env, "orders", new ProjectStorageRequest
        {
            Provider = "sqlite", FallbackConfirmed = true, FallbackReason = string.Join(" ", error.Reasons),
        });
        var database = Assert.Single(await DatabasesAsync(env, "orders"));
        Assert.Equal(StorageProviderKind.Sqlite, database.Provider);
        Assert.Contains("No PostgreSQL connection", database.FallbackReason);
        Assert.Contains("No PostgreSQL connection", (await StorageOf(env, "orders")).FallbackReason);
        var actions = await AuditActionsAsync(env, "orders");
        Assert.Contains("project.storage.fallback-confirmed", actions);
        Assert.Contains("project.storage.provisioned", actions);
        Assert.Contains("project.created", actions);
    }

    [Fact]
    public async Task Deleting_a_project_removes_its_database_and_a_new_project_with_the_same_id_gets_a_new_one()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var database = Assert.Single(await DatabasesAsync(env, "alpha"));
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<ProjectService>().DeleteAsync(Admin, "alpha", Ct);
            return true;
        });
        // The deletion removes the project's database (a deleted project has no page to remove it from later).
        Assert.Equal(ProjectDatabaseStates.Deleted, Assert.Single(await DatabasesAsync(env, "alpha")).State);
        Assert.False(File.Exists(SqliteFile(env, database)));

        // A new project with the same id gets a new database under a new name.
        await CreateAndIndexAsync(env, "alpha", null);
        var databases = await DatabasesAsync(env, "alpha");
        Assert.Equal(2, databases.Count);
        Assert.NotEqual(databases[0].Location, databases[1].Location);
    }

    [Fact]
    public async Task A_retired_database_is_removed_only_by_an_explicit_confirmed_administrator_action()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var database = Assert.Single(await DatabasesAsync(env, "alpha"));
        // A database replaced by a change of database is retired and kept (for a rollback).
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            (await db.ProjectDatabases.FirstAsync(d => d.Id == database.Id)).State = ProjectDatabaseStates.Retired;
            return await db.SaveChangesAsync();
        });
        await Assert.ThrowsAsync<ArgumentException>(() => env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<StorageJobService>().DeleteDatabaseAsync(Admin, database.Id, "wrong", Ct);
            return true;
        }));
        Assert.True(File.Exists(SqliteFile(env, database)));
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<StorageJobService>().DeleteDatabaseAsync(Admin, database.Id, "Project alpha", Ct);
            return true;
        });
        Assert.False(File.Exists(SqliteFile(env, database)));
        Assert.Equal(ProjectDatabaseStates.Deleted, Assert.Single(await DatabasesAsync(env, "alpha")).State);
    }

    [Fact]
    public async Task Readers_only_see_the_provider_label_and_cannot_manage_storage()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var reader = Reader("alpha");
        var info = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndex.Modules.Knowledge.Projects.ProjectInfoService>().GetAsync(reader, "alpha", Ct));
        Assert.Equal("sqlite", info.Storage);
        await Assert.ThrowsAsync<NotFoundException>(() => env.WithScopeAsync(sp =>
            sp.GetRequiredService<ProjectStorageStatusService>().GetAsync(reader, "alpha", false, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => env.WithScopeAsync(sp =>
            sp.GetRequiredService<StorageJobService>().PlanAsync(reader, "alpha", "sqlite", "copy", Ct)));
        // Administrators see the location; an API key never manages storage, even an administrator's.
        var status = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageStatusService>().GetAsync(Admin, "alpha", true, Ct));
        Assert.True(status.Healthy);
        Assert.NotNull(status.Location);
        Assert.True(status.SizeBytes > 0);
        await Assert.ThrowsAsync<AccessDeniedException>(() => env.WithScopeAsync(sp =>
            sp.GetRequiredService<StorageJobService>().PlanAsync(Admin with { ApiKeyId = "key" }, "alpha", "sqlite", "copy", Ct)));
    }

    [Fact]
    public async Task Federated_search_reports_projects_whose_database_fails_and_answers_from_the_others()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        await CreateAndIndexAsync(env, "beta", null);
        await CreateAndIndexAsync(env, "gamma", null);
        var beta = Assert.Single(await DatabasesAsync(env, "beta"));
        await env.Services.GetRequiredService<KnowledgeStorePool>().CloseAsync(beta.Id);
        // A damaged database file (opening it fails; it is never silently replaced by another database).
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "-wal", "-shm" }) File.Delete(SqliteFile(env, beta) + suffix);
        await File.WriteAllBytesAsync(SqliteFile(env, beta), Enumerable.Repeat((byte)0x5A, 8192).ToArray());

        foreach (var mode in new[] { SearchModes.Keyword, SearchModes.Hybrid })
        {
            var response = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
                new SearchRequest { Query = "warehouse ledger", Mode = mode, PageSize = 30 }, Ct));
            Assert.True(response.Partial);
            Assert.Equal("beta", Assert.Single(response.FailedProjects).ProjectId);
            Assert.Equal(["alpha", "gamma"], response.Results.Select(r => r.ProjectId).Distinct().Order());
            Assert.Equal("failed", response.Projects.Single(p => p.Id == "beta").Status);
            Assert.Contains(response.Warnings, w => w.Contains("beta", StringComparison.Ordinal));
        }

        // Authorization is checked per project: a reader of alpha never reaches gamma, even when asking for all projects.
        var reader = Reader("alpha");
        var own = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(reader,
            new SearchRequest { Query = "warehouse ledger", Mode = SearchModes.Keyword, PageSize = 30 }, Ct));
        Assert.Equal(["alpha"], own.Projects.Select(p => p.Id));
        Assert.All(own.Results, r => Assert.Equal("alpha", r.ProjectId));
        await Assert.ThrowsAsync<NotFoundException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(reader,
            new SearchRequest { Query = "warehouse", Projects = ["alpha", "gamma"] }, Ct)));
    }

    [Fact]
    public async Task Identical_passages_of_different_projects_can_be_collapsed_into_one_result()
    {
        await using var env = await TestEnvironment.CreateAsync();
        const string shared = "# Vendored\n\nThe vendored retry helper backs off exponentially before calling the payment gateway.\n";
        await CreateAndIndexAsync(env, "one", null, WriteDocs(env, "one", sharedText: shared));
        await CreateAndIndexAsync(env, "two", null, WriteDocs(env, "two", sharedText: shared));
        async Task<SearchResponse> Search(bool collapse) => await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
            new SearchRequest { Query = "vendored retry helper", Mode = SearchModes.Keyword, Projects = ["one", "two"], CollapseDuplicates = collapse }, Ct));
        // By default both projects report their copy (existing clients see unchanged results).
        Assert.Equal(2, (await Search(false)).Results.Count(r => r.Path == "shared.md"));
        var collapsed = await Search(true);
        var result = Assert.Single(collapsed.Results, r => r.Path == "shared.md");
        var other = Assert.Single(result.AlsoFoundIn);
        Assert.NotEqual(result.ProjectId, other.ProjectId);
        Assert.Equal("shared.md", other.Path);
    }

    [Fact]
    public async Task Cross_project_search_pages_through_results_of_several_databases()
    {
        await using var env = await TestEnvironment.CreateAsync();
        foreach (var id in new[] { "p1", "p2", "p3" }) await CreateAndIndexAsync(env, id, null, WriteDocs(env, id, files: 6));
        async Task<SearchResponse> Page(int page) => await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
            new SearchRequest { Query = "courier service", Mode = SearchModes.Keyword, PageSize = 5, Page = page }, Ct));
        var first = await Page(1);
        Assert.True(first.TotalResults >= 15, first.TotalResults.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(first.HasMore);
        var all = new List<SearchResultItem>();
        for (var page = 1; page <= (first.TotalResults + 4) / 5; page++) all.AddRange((await Page(page)).Results);
        Assert.Equal(first.TotalResults, all.Count);
        Assert.Equal(all.Count, all.Select(r => r.DocumentId).Distinct().Count());
        Assert.Equal(["p1", "p2", "p3"], all.Select(r => r.ProjectId).Distinct().Order());
        // Scores are normalized to the best result and never increase from page to page.
        var scores = all.Select(r => r.Score).ToList();
        Assert.Equal(scores.OrderByDescending(s => s), scores);
    }

    [Fact]
    public async Task Listing_projects_uses_split_queries_without_ef_core_warnings()
    {
        var logs = new LogCapture();
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddLogging(b => b.AddProvider(logs)));
        await CreateAndIndexAsync(env, "alpha", null);
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<ContextIndex.Modules.Knowledge.Projects.ProjectInfoService>().ListAsync(Admin, Ct);
            await sp.GetRequiredService<ContextIndex.Modules.Knowledge.Projects.ProjectInfoService>().GetAsync(Admin, "alpha", Ct);
            await sp.GetRequiredService<ProjectService>().ListAsync(Admin, Ct);
            return await sp.GetRequiredService<ProjectService>().GetAsync(Admin, "alpha", Ct);
        });
        Assert.DoesNotContain("QuerySplittingBehavior", logs.AllText);
    }

    [Fact]
    public async Task Inactive_project_databases_are_closed_and_the_number_of_open_databases_is_bounded()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:Storage:MaxOpenDatabases"] = "2" });
        foreach (var id in new[] { "p1", "p2", "p3", "p4" }) await CreateAndIndexAsync(env, id, null);
        var pool = env.Services.GetRequiredService<KnowledgeStorePool>();
        foreach (var id in new[] { "p1", "p2", "p3", "p4" })
        {
            await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin, new SearchRequest { Query = id + "zeta1", Projects = [id] }, Ct));
            Assert.InRange(pool.OpenCount, 1, 2);
        }
        // A search across all projects opens them as needed and stays bounded afterwards.
        var all = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
            new SearchRequest { Query = "warehouse ledger", Mode = SearchModes.Keyword, PageSize = 20 }, Ct));
        Assert.Equal(4, all.Results.Select(r => r.ProjectId).Distinct().Count());
        await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin, new SearchRequest { Query = "p1zeta1", Projects = ["p1"] }, Ct));
        Assert.InRange(pool.OpenCount, 1, 2);
        await pool.SweepAsync();
        Assert.InRange(pool.OpenCount, 0, 2);
    }
}
