// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;
using static ContextIndex.IntegrationTests.Storage.StorageCleanupFileReleaseTests;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// Removing a SQLite project database while the server runs (Windows file semantics: a file with an open handle cannot be deleted). The
/// database is opened the normal way (indexed and searched through the store pool, vectors loaded) and nothing in the test releases it: the
/// storage cleanup and the project deletion release this process's handles themselves. A file that something else still holds open (here a
/// handle the test keeps, like another process would) is marked, reported as "deleted at the next start", audited, and removed by the startup
/// check once it is free.
/// </summary>
public sealed class StorageCleanupFileReleaseTests
{
    internal static readonly CancellationToken Ct = CancellationToken.None;

    private static async Task UseAsync(TestEnvironment env)
    {
        foreach (var mode in new[] { SearchModes.Keyword, SearchModes.Hybrid })
            await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(Admin,
                new SearchRequest { Query = "warehouse ledger orders", Mode = mode }, Ct));
    }

    internal static string[] GroupOf(string file) => SqliteDatabaseFiles.Files(file).Append(file + SqliteDatabaseFiles.PendingSuffix).ToArray();

    /// <summary>A handle like the one SQLite (or another process) holds: read and write sharing, no delete sharing.</summary>
    private static FileStream Hold(string file) => new(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

    private static Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync());

    internal static Task<StorageCleanupReport> ListAsync(TestEnvironment env) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().ListAsync(Admin, Ct));

    internal static Task<StorageCleanupResult> RemoveAsync(TestEnvironment env, string key) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().RemoveAsync(Admin, new StorageCleanupRequest([key], false, "REMOVE"), Ct));

    /// <summary>An indexed and searched project whose project row is gone (and, for a file without a row, whose database row was closed).</summary>
    internal static async Task<(ProjectDatabase Database, string File)> LeftoverAsync(TestEnvironment env, string kind)
    {
        await CreateAndIndexAsync(env, "alpha", null);
        await UseAsync(env);
        var database = Assert.Single(await DatabasesAsync(env, "alpha"));
        var file = SqliteFile(env, database);
        Assert.True(File.Exists(file));
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.Projects.Remove(await db.Projects.FirstAsync(p => p.Id == "alpha"));
            if (kind == StorageOrphanKinds.FileWithoutRow) (await db.ProjectDatabases.FirstAsync(d => d.Id == database.Id)).State = ProjectDatabaseStates.Deleted;
            return await db.SaveChangesAsync();
        });
        env.Services.GetRequiredService<StorageCatalog>().Invalidate();
        // Files written in the last minutes are not reported (a project may be being created right then).
        foreach (var path in SqliteDatabaseFiles.Existing(file)) File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
        return (database, file);
    }

    [Theory]
    [InlineData(StorageOrphanKinds.RowWithoutProject)]
    [InlineData(StorageOrphanKinds.FileWithoutRow)]
    public async Task A_leftover_database_that_was_open_is_removed_while_the_server_runs(string kind)
    {
        await using var env = await TestEnvironment.CreateAsync();
        var (_, file) = await LeftoverAsync(env, kind);

        var orphan = Assert.Single((await ListAsync(env)).Orphans);
        Assert.Equal(kind, orphan.Kind);
        Assert.False(orphan.DeletionPending);
        var result = await RemoveAsync(env, orphan.Key);

        Assert.Equal((1, 0, 0), (result.Removed, result.Scheduled, result.Failed));
        Assert.All(GroupOf(file), f => Assert.False(File.Exists(f), f));
        Assert.Single(await AuditAsync(env, "project.storage.orphan-removed"), a => a.Success && a.Target == "alpha");
        Assert.Empty((await ListAsync(env)).Orphans);
    }

    [Theory]
    [InlineData(StorageOrphanKinds.RowWithoutProject)]
    [InlineData(StorageOrphanKinds.FileWithoutRow)]
    public async Task A_file_still_in_use_is_deleted_at_the_next_start_and_both_steps_are_audited(string kind)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to delete a file that is open.");
        await using var env = await TestEnvironment.CreateAsync();
        var (database, file) = await LeftoverAsync(env, kind);
        var orphan = Assert.Single((await ListAsync(env)).Orphans);

        StorageCleanupResult result;
        using (Hold(file))
        {
            result = await RemoveAsync(env, orphan.Key);

            var outcome = Assert.Single(result.Outcomes);
            Assert.Equal(StorageCleanupOutcomes.Scheduled, outcome.Outcome);
            Assert.Equal((0, 1, 0), (result.Removed, result.Scheduled, result.Failed));
            Assert.Contains("next start", outcome.Error, StringComparison.Ordinal);
            Assert.True(File.Exists(file));
            Assert.True(File.Exists(file + SqliteDatabaseFiles.PendingSuffix));
            var marker = SqliteDatabaseFiles.ReadPending(file)!;
            Assert.Equal(database.Location, marker.Location);
            Assert.Equal(Admin.DisplayName, marker.RequestedBy);
            var scheduled = Assert.Single(await AuditAsync(env, ProjectStorageCleanupService.DeletionScheduledAction));
            Assert.True(scheduled.Success);
            Assert.Equal("alpha", scheduled.Target);
            Assert.Contains("deleted at the next start", scheduled.Details, StringComparison.Ordinal);
            Assert.Contains(database.Location, scheduled.Details, StringComparison.Ordinal);
            Assert.Empty(await AuditAsync(env, "project.storage.orphan-removed"));

            // The row is closed; the file stays listed, marked as deleted at the next start (also while it is recent).
            Assert.Equal(ProjectDatabaseStates.Deleted, Assert.Single(await DatabasesAsync(env, "alpha")).State);
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
            var listed = Assert.Single((await ListAsync(env)).Orphans);
            Assert.Equal(StorageOrphanKinds.FileWithoutRow, listed.Kind);
            Assert.True(listed.DeletionPending);

            // A start while the file is still held: it stays marked, the attempt is audited as failed.
            var early = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().CompletePendingDeletionsAsync(Ct));
            Assert.Equal((0, 1, 0), (early.Removed, early.StillInUse, early.Stale));
            Assert.True(File.Exists(file + SqliteDatabaseFiles.PendingSuffix));
            Assert.False(Assert.Single(await AuditAsync(env, ProjectStorageCleanupService.PendingDeletionAction)).Success);
        }

        // The next start (the holder is gone): the startup check deletes the files and the marker before anything else.
        await StorageSelfCheckService.RunAsync(env.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, Ct);
        Assert.All(GroupOf(file), f => Assert.False(File.Exists(f), f));
        var completed = (await AuditAsync(env, ProjectStorageCleanupService.PendingDeletionAction)).Last();
        Assert.True(completed.Success);
        Assert.Equal("alpha", completed.Target);
        Assert.Contains("removed at startup", completed.Details, StringComparison.Ordinal);
        Assert.Contains("marked", completed.Details, StringComparison.Ordinal);
        Assert.Empty((await ListAsync(env)).Orphans);
    }

    [Fact]
    public async Task A_project_deletion_completes_when_its_file_is_still_in_use_and_the_file_goes_at_the_next_start()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to delete a file that is open.");
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        await UseAsync(env);
        var database = Assert.Single(await DatabasesAsync(env, "alpha"));
        var file = SqliteFile(env, database);

        using (Hold(file))
        {
            var status = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().DeleteAndWaitAsync(Admin, "alpha", TimeSpan.FromMinutes(2), Ct));
            Assert.Equal(ProjectDeletionStates.Completed, status.State);
            Assert.Contains("deleted at the next start", status.Summary, StringComparison.Ordinal);
            var row = Assert.Single(await DatabasesAsync(env, "alpha"));
            Assert.Equal(ProjectDatabaseStates.Deleted, row.State);
            Assert.Equal(ProjectStorageProvisioner.DeletedProjectPendingReason, row.RetiredReason);
            Assert.True(SqliteDatabaseFiles.IsPending(file));
            Assert.Contains(await AuditAsync(env, ProjectStorageCleanupService.DeletionScheduledAction), a => a.Target == "alpha" && a.Details!.Contains(database.Location));
            Assert.True(Assert.Single(await AuditAsync(env, "project.deleted")).Success);
            Assert.True(Assert.Single((await ListAsync(env)).Orphans).DeletionPending);
        }

        await StorageSelfCheckService.RunAsync(env.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, Ct);
        Assert.All(GroupOf(file), f => Assert.False(File.Exists(f), f));
        Assert.True(Assert.Single(await AuditAsync(env, ProjectStorageCleanupService.PendingDeletionAction)).Success);
        // The id is free again and the new project gets a new file.
        await CreateAndIndexAsync(env, "alpha", null);
        Assert.NotEqual(database.Location, (await DatabasesAsync(env, "alpha")).Single(d => d.State == ProjectDatabaseStates.Active).Location);
    }

    [Fact]
    public async Task An_idle_server_releases_the_project_file_between_requests()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var database = Assert.Single(await DatabasesAsync(env, "alpha"));
        using (var lease = await env.Services.GetRequiredService<KnowledgeStorePool>().AcquireAsync(database, Ct))
            await lease.Store.GetGenerationAsync(Ct);
        var file = SqliteFile(env, database);
        // A separate CLI process cannot clear the web server's native pools. Even with its store cached,
        // the server must have closed the OS handle before the CLI starts removing the project.
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        var status = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().DeleteAndWaitAsync(Admin, "alpha", TimeSpan.FromMinutes(2), Ct));
        Assert.Equal(ProjectDeletionStates.Completed, status.State);
        Assert.All(GroupOf(file), path => Assert.False(File.Exists(path), path));
        Assert.True(Assert.Single(await AuditAsync(env, "project.deleted")).Success);
    }

    [Fact]
    public async Task An_interrupted_removal_leaves_its_marker_and_a_stale_marker_never_deletes_a_database_in_use()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var installation = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageSettings>().GetInstallationIdAsync(Ct));
        var directory = env.Services.GetRequiredService<ProjectDatabaseLocator>().SqliteDirectory;
        Directory.CreateDirectory(directory);
        // A removal stopped between writing its marker and deleting the files (a stop, a crash): the files are recent, the marker is the record.
        var ghost = Path.Combine(directory, DatabaseNames.SqliteFile(installation, "ghost", 1));
        await File.WriteAllTextAsync(ghost, "x");
        await File.WriteAllTextAsync(ghost + "-wal", "x");
        await File.WriteAllTextAsync(ghost + SqliteDatabaseFiles.PendingSuffix,
            """{"location":"ghost","requestedAt":"2026-11-28T10:00:00+00:00","requestedBy":"admin","reason":"Removed by the storage cleanup."}""");
        var listed = Assert.Single((await ListAsync(env)).Orphans);
        Assert.Equal(("ghost", true), (listed.ProjectId, listed.DeletionPending));

        // A marker next to the database of an existing project (stale): the database is kept, only the marker goes.
        await CreateAndIndexAsync(env, "alpha", null);
        var alpha = SqliteFile(env, Assert.Single(await DatabasesAsync(env, "alpha")));
        await File.WriteAllTextAsync(alpha + SqliteDatabaseFiles.PendingSuffix, "{}");

        var result = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().CompletePendingDeletionsAsync(Ct));
        Assert.Equal((1, 0, 1), (result.Removed, result.StillInUse, result.Stale));
        Assert.All(GroupOf(ghost), f => Assert.False(File.Exists(f), f));
        Assert.True(File.Exists(alpha));
        Assert.False(File.Exists(alpha + SqliteDatabaseFiles.PendingSuffix));
        var completed = Assert.Single(await AuditAsync(env, ProjectStorageCleanupService.PendingDeletionAction));
        Assert.Equal("ghost", completed.Target);
        Assert.Contains("admin", completed.Details, StringComparison.Ordinal);
        await UseAsync(env);
        Assert.Empty((await ListAsync(env)).Orphans);
    }
}

/// <summary>
/// Which native SQLite handles stay pooled. These tests compare native handles, so they run alone: other tests clear every SQLite pool of the
/// process when their environment ends (<see cref="SqliteConnection.ClearAllPools"/>), which would close a handle under a running test.
/// </summary>
[Collection(SqliteNativePoolCollection.Name)]
public sealed class SqliteNativePoolTests
{
    [Fact]
    public async Task Reads_reuse_the_configured_native_handle_until_the_operation_ends()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAndIndexAsync(env, "alpha", null);
        var database = Assert.Single(await DatabasesAsync(env, "alpha"));
        var file = SqliteFile(env, database);
        var pool = env.Services.GetRequiredService<KnowledgeStorePool>();
        var settings = SqliteKnowledgeStore.ConnectionSettings(ProjectDatabaseLocator.SqliteConnectionString(file));
        IKnowledgeStore cached;
        using (pool.BeginOperation())
        {
            using (var lease = await pool.AcquireAsync(database, Ct))
            {
                cached = lease.Store;
                await cached.GetGenerationAsync(Ct);
            }

            // A second borrower sees the PRAGMA installed by the store on this native handle.
            using var probe = new SqliteConnection(settings.ToString());
            probe.Open();
            using var command = probe.CreateCommand();
            command.CommandText = "PRAGMA temp_store";
            Assert.Equal(2L, command.ExecuteScalar());
        }
        // A vector/statistics worker may finish after its caller. It must not repopulate the idle pool.
        await cached.GetGenerationAsync(Ct);
        using var exclusive = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public async Task Leftover_cleanup_drains_only_the_target_files_native_pool()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var (_, file) = await LeftoverAsync(env, StorageOrphanKinds.FileWithoutRow);
        var other = Path.Combine(env.Root, "other.db");
        var pool = env.Services.GetRequiredService<KnowledgeStorePool>();
        await pool.CloseFileAsync(file);

        // Simulate a pooled connection with no cached store entry, using the store's exact pool key.
        using var orphan = new SqliteConnection(SqliteKnowledgeStore.ConnectionSettings(ProjectDatabaseLocator.SqliteConnectionString(file)).ToString());
        orphan.Open();
        orphan.Close();
        using var unrelated = new SqliteConnection(ProjectDatabaseLocator.SqliteConnectionString(other));
        try
        {
            unrelated.Open();
            var handle = unrelated.Handle;
            unrelated.Close();
            var row = Assert.Single((await ListAsync(env)).Orphans);
            await RemoveAsync(env, row.Key);
            Assert.All(GroupOf(file), path => Assert.False(File.Exists(path), path));
            unrelated.Open();
            Assert.Same(handle, unrelated.Handle);
        }
        finally
        {
            SqliteConnection.ClearPool(unrelated);
        }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SqliteNativePoolCollection
{
    public const string Name = "SQLite native pools";
}
