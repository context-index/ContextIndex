// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// A test participant of project deletions: counts the calls, can hold a deletion between its steps (gate) and can fail it (the first n
/// attempts), so tests can cancel a request midway, send a second DELETE while one runs and make a deletion fail.
/// </summary>
public sealed class DeletionProbe : IProjectDeletionParticipant
{
    public ConcurrentDictionary<string, TaskCompletionSource> Gates { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, int> Calls { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, int> FailuresLeft { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, TaskCompletionSource> Reached { get; } = new(StringComparer.Ordinal);

    public TaskCompletionSource Hold(string projectId)
    {
        Reached[projectId] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return Gates[projectId] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public async Task OnProjectDeletingAsync(string projectId, CancellationToken cancellationToken)
    {
        Calls.AddOrUpdate(projectId, 1, (_, n) => n + 1);
        if (Reached.TryGetValue(projectId, out var reached)) reached.TrySetResult();
        if (FailuresLeft.TryGetValue(projectId, out var left) && left > 0)
        {
            FailuresLeft[projectId] = left - 1;
            throw new InvalidOperationException("Simulated failure of a deletion step.");
        }
        if (Gates.TryGetValue(projectId, out var gate)) await gate.Task.WaitAsync(TimeSpan.FromMinutes(2), cancellationToken);
    }

    public Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Project deletion: atomic outcome, not tied to the caller, resumable, idempotent; orphan detection and cleanup; provisioning never reuses a
/// leftover name. Project databases on SQLite and (with CONTEXTINDEX_TEST_POSTGRES) PostgreSQL.
/// </summary>
public sealed class ProjectDeletionTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    public static TheoryData<string> Providers => new() { ProjectStorageProviders.Sqlite, ProjectStorageProviders.PostgreSql };

    private static async Task<(TestEnvironment Env, DeletionProbe Probe)> CreateEnvironmentAsync(string provider)
    {
        if (provider == ProjectStorageProviders.PostgreSql) Assert.SkipWhen(!PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
        var probe = new DeletionProbe();
        var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddSingleton<IProjectDeletionParticipant>(probe));
        if (provider == ProjectStorageProviders.PostgreSql)
            await Performance.MultiProjectBenchmark.UsePostgresProjectStorageAsync(env, PostgresTestDatabase.ServerConnectionString!);
        return (env, probe);
    }

    private static Task<bool> ExistsAsync(TestEnvironment env, ProjectDatabase database) => env.WithScopeAsync(async sp =>
    {
        if (database.Provider == StorageProviderKind.Sqlite) return File.Exists(SqliteFile(env, database));
        var (connector, driver) = await sp.GetRequiredService<ProjectDatabaseLocator>().ConnectorAsync(database, Ct);
        return await driver.DatabaseExistsAsync(connector, database.Location, Ct);
    });

    /// <summary>Drops PostgreSQL project databases a failed test may leave on the shared test server.</summary>
    private static async Task DropLeftoversAsync(TestEnvironment env)
    {
        foreach (var database in await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().ProjectDatabases.AsNoTracking()
                     .Where(d => d.Provider == StorageProviderKind.PostgreSql).ToListAsync()))
        {
            try
            {
                await env.WithScopeAsync(async sp =>
                {
                    var (connector, driver) = await sp.GetRequiredService<ProjectDatabaseLocator>().ConnectorAsync(database, Ct);
                    await driver.DropDatabaseAsync(connector, database.Location, Ct);
                    return true;
                });
            }
            catch (Exception)
            {
                // Best effort.
            }
        }
    }

    private static Task<List<Core.Auditing.AuditEvent>> AuditAsync(TestEnvironment env, string target) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Target == target).OrderBy(a => a.Id).ToListAsync());

    private static Task<ProjectDeletionStatus> WaitAsync(TestEnvironment env, string id) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().WaitForDeletionAsync(id, TimeSpan.FromMinutes(2), Ct));

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Deleting_removes_the_databases_then_the_project_and_audits_one_outcome(string provider)
    {
        var (env, _) = await CreateEnvironmentAsync(provider);
        await using var _env = env;
        try
        {
            await CreateAndIndexAsync(env, "alpha", null);
            var database = Assert.Single(await DatabasesAsync(env, "alpha"));
            Assert.Equal(provider, ProjectStorageProviders.For(database.Provider));
            Assert.True(await ExistsAsync(env, database));

            await env.WithScopeAsync(async sp => { await sp.GetRequiredService<ProjectService>().DeleteAsync(Admin, "alpha", Ct); return true; });

            Assert.Empty(await env.WithScopeAsync(sp => sp.GetRequiredService<IProjectsDb>().Projects.Where(p => p.Id == "alpha").ToListAsync()));
            Assert.Equal(ProjectDatabaseStates.Deleted, Assert.Single(await DatabasesAsync(env, "alpha")).State);
            Assert.False(await ExistsAsync(env, database));
            if (database.Provider == StorageProviderKind.Sqlite)
                Assert.All(new[] { "-wal", "-shm", ".schema.lock" }, suffix => Assert.False(File.Exists(SqliteFile(env, database) + suffix), suffix));
            var status = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetDeletionAsync(Admin, "alpha", Ct));
            Assert.Equal(ProjectDeletionStates.Completed, status!.State);
            Assert.Contains(database.Location, status.Summary, StringComparison.Ordinal);

            var audit = await AuditAsync(env, "alpha");
            var deleted = Assert.Single(audit, a => a.Action == "project.deleted");
            Assert.True(deleted.Success);
            Assert.Contains("active → deleted", deleted.Details, StringComparison.Ordinal);
            Assert.Contains(database.Location, deleted.Details, StringComparison.Ordinal);
            Assert.Single(audit, a => a.Action == "project.deletion-requested");
            Assert.DoesNotContain(audit, a => a.Action == "project.storage.retired");
        }
        finally
        {
            await DropLeftoversAsync(env);
        }
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Cancelling_the_caller_midway_never_stops_the_deletion(string provider)
    {
        var (env, probe) = await CreateEnvironmentAsync(provider);
        await using var _env = env;
        try
        {
            await CreateAndIndexAsync(env, "alpha", null);
            var database = Assert.Single(await DatabasesAsync(env, "alpha"));
            var gate = probe.Hold("alpha");
            using var request = new CancellationTokenSource();
            // The caller (an HTTP request, a Blazor circuit, a CLI) goes away while the deletion is between two steps.
            var call = env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().DeleteAndWaitAsync(Admin, "alpha", Timeout.InfiniteTimeSpan, request.Token));
            await probe.Reached["alpha"].Task.WaitAsync(TimeSpan.FromMinutes(1));
            await request.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

            // Meanwhile the project is hidden, locked and its id reserved.
            Assert.Null(await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(Admin, "alpha", Ct)));
            Assert.DoesNotContain("alpha", await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAllIdsAsync(Ct)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(env, "alpha", null));
            await Assert.ThrowsAsync<InvalidOperationException>(() => env.Services.GetRequiredService<IIndexingCoordinator>()
                .EnqueueAsync("alpha", IndexTrigger.Manual, false, "test", Ct));

            gate.SetResult();
            var status = await WaitAsync(env, "alpha");
            Assert.Equal(ProjectDeletionStates.Completed, status.State);
            Assert.False(await ExistsAsync(env, database));
            Assert.Empty(await env.WithScopeAsync(sp => sp.GetRequiredService<IProjectsDb>().Projects.Where(p => p.Id == "alpha").ToListAsync()));
            var deleted = Assert.Single(await AuditAsync(env, "alpha"), a => a.Action == "project.deleted");
            Assert.True(deleted.Success);
        }
        finally
        {
            await DropLeftoversAsync(env);
        }
    }

    [Fact]
    public async Task A_second_delete_joins_the_running_deletion_and_nothing_runs_twice()
    {
        var (env, probe) = await CreateEnvironmentAsync(ProjectStorageProviders.Sqlite);
        await using var _env = env;
        await CreateAndIndexAsync(env, "alpha", null);
        var gate = probe.Hold("alpha");
        var first = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().RequestDeletionAsync(Admin, "alpha", Ct));
        await probe.Reached["alpha"].Task.WaitAsync(TimeSpan.FromMinutes(1));
        var second = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().RequestDeletionAsync(Admin, "alpha", Ct));
        Assert.Equal(first.RequestedAt, second.RequestedAt, TimeSpan.FromMilliseconds(1));
        Assert.Equal(ProjectDeletionStates.Running, second.State);
        gate.SetResult();
        Assert.Equal(ProjectDeletionStates.Completed, (await WaitAsync(env, "alpha")).State);
        // A request after the end finds nothing to delete.
        await Assert.ThrowsAsync<Core.Security.NotFoundException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().RequestDeletionAsync(Admin, "alpha", Ct)));

        Assert.Equal(1, probe.Calls["alpha"]);
        var audit = await AuditAsync(env, "alpha");
        Assert.Single(audit, a => a.Action == "project.deleted");
        Assert.Equal(2, audit.Count(a => a.Action == "project.deletion-requested"));
        Assert.Contains("joined", audit.Last(a => a.Action == "project.deletion-requested").Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_cancels_queued_runs_and_refuses_new_ones()
    {
        var (env, probe) = await CreateEnvironmentAsync(ProjectStorageProviders.Sqlite);
        await using var _env = env;
        await CreateAndIndexAsync(env, "alpha", null);
        var coordinator = env.Services.GetRequiredService<IIndexingCoordinator>();
        // No worker in this host: the run stays queued, like a run waiting behind others on a server.
        var queued = await coordinator.EnqueueAsync("alpha", IndexTrigger.Manual, false, "test", Ct);
        var gate = probe.Hold("alpha");
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().RequestDeletionAsync(Admin, "alpha", Ct));
        await probe.Reached["alpha"].Task.WaitAsync(TimeSpan.FromMinutes(1));
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.EnqueueAsync("alpha", IndexTrigger.Manual, false, "test", Ct));
        Assert.Contains("is being deleted", refused.Message, StringComparison.Ordinal);
        gate.SetResult();
        Assert.Equal(ProjectDeletionStates.Completed, (await WaitAsync(env, "alpha")).State);
        // The run history of the project is removed with it (the indexing participant), the queued run never ran.
        Assert.Empty(await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndex.Modules.Indexing.IIndexingDb>().IndexRuns.Where(r => r.Id == queued.Id).ToListAsync()));
    }

    [Fact]
    public async Task A_failed_deletion_keeps_the_project_hidden_blocks_its_id_and_succeeds_on_retry_with_a_fresh_database()
    {
        var (env, probe) = await CreateEnvironmentAsync(ProjectStorageProviders.Sqlite);
        await using var _env = env;
        await CreateAndIndexAsync(env, "alpha", null);
        var old = Assert.Single(await DatabasesAsync(env, "alpha"));
        probe.FailuresLeft["alpha"] = 1;

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<ProjectService>().DeleteAsync(Admin, "alpha", Ct);
            return true;
        }));
        Assert.Contains("Simulated failure", failure.Message, StringComparison.Ordinal);
        var failed = (await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetDeletionAsync(Admin, "alpha", Ct)))!;
        Assert.Equal(ProjectDeletionStates.Failed, failed.State);
        var audit = await AuditAsync(env, "alpha");
        Assert.False(Assert.Single(audit, a => a.Action == "project.deleted").Success);
        Assert.Null(await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(Admin, "alpha", Ct)));
        Assert.Contains(failed, await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().ListUnfinishedDeletionsAsync(Admin, Ct)));
        var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(env, "alpha", null));
        Assert.Contains("can be used again", blocked.Message, StringComparison.Ordinal);

        // The retry (deleting again) completes.
        await env.WithScopeAsync(async sp => { await sp.GetRequiredService<ProjectService>().DeleteAsync(Admin, "alpha", Ct); return true; });
        Assert.False(File.Exists(SqliteFile(env, old)));

        // A file is already where the next generation of 'alpha' would be created: provisioning never reuses it.
        var installation = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageSettings>().GetInstallationIdAsync(Ct));
        var squatter = Path.Combine(env.Services.GetRequiredService<ProjectDatabaseLocator>().SqliteDirectory, DatabaseNames.SqliteFile(installation, "alpha", 2));
        await File.WriteAllTextAsync(squatter, "not a database");
        await CreateAndIndexAsync(env, "alpha", null);
        var fresh = (await DatabasesAsync(env, "alpha")).Single(d => d.State == ProjectDatabaseStates.Active);
        Assert.NotEqual(old.Location, fresh.Location);
        Assert.NotEqual(Path.GetFileName(squatter), fresh.Location);
        Assert.Equal("not a database", await File.ReadAllTextAsync(squatter));
        Assert.Equal(DatabaseNames.SqliteFile(installation, "alpha", 3), fresh.Location);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Orphans_of_the_old_bug_are_listed_removed_and_audited_and_foreign_files_are_never_touched(string provider)
    {
        var (env, _) = await CreateEnvironmentAsync(provider);
        await using var _env = env;
        try
        {
            await CreateAndIndexAsync(env, "alpha", null);
            await CreateAndIndexAsync(env, "beta", null);
            var alpha = Assert.Single(await DatabasesAsync(env, "alpha"));
            var beta = Assert.Single(await DatabasesAsync(env, "beta"));
            // The bug of earlier versions: the project row is gone, its database row is still active and its database still exists.
            await env.WithScopeAsync(async sp =>
            {
                var db = sp.GetRequiredService<ContextIndexDbContext>();
                db.Projects.Remove(await db.Projects.FirstAsync(p => p.Id == "alpha"));
                // beta: its row was closed but its database survived (a database without a row).
                db.Projects.Remove(await db.Projects.FirstAsync(p => p.Id == "beta"));
                (await db.ProjectDatabases.FirstAsync(d => d.Id == beta.Id)).State = ProjectDatabaseStates.Deleted;
                return await db.SaveChangesAsync();
            });
            // Both databases stay open in this process (store pool, pooled connections): the cleanup releases them itself.
            env.Services.GetRequiredService<StorageCatalog>().Invalidate();
            if (beta.Provider == StorageProviderKind.Sqlite)
            {
                // Files written in the last minutes are not reported (a project may be being created right then).
                foreach (var file in new[] { "", "-wal", "-shm" }.Select(s => SqliteFile(env, beta) + s).Where(File.Exists))
                    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
            }

            var directory = env.Services.GetRequiredService<ProjectDatabaseLocator>().SqliteDirectory;
            Directory.CreateDirectory(directory);
            // Files that are not this installation's: a look-alike name with another hash, and an unrelated file. Never listed, never removed.
            var foreign = Path.Combine(directory, "gamma-0123abcd.db");
            var unrelated = Path.Combine(directory, "notes.txt");
            await File.WriteAllTextAsync(foreign, "x");
            await File.WriteAllTextAsync(unrelated, "x");

            var report = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().ListAsync(Admin, Ct));
            var rowOrphan = Assert.Single(report.Orphans, o => o.Kind == StorageOrphanKinds.RowWithoutProject);
            Assert.Equal(alpha.Location, rowOrphan.Location);
            Assert.True(rowOrphan.Exists);
            var withoutRow = Assert.Single(report.Orphans, o => o.Kind != StorageOrphanKinds.RowWithoutProject);
            Assert.Equal(beta.Location, withoutRow.Location);
            Assert.Equal("beta", withoutRow.ProjectId);
            Assert.True(report.Unrecognized >= 1);
            Assert.DoesNotContain(report.Orphans, o => o.Location == Path.GetFileName(foreign));

            // The leftover active database blocks a new project with the same id (it would serve the old knowledge).
            var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(env, "alpha", null));
            Assert.Contains("Storage cleanup", blocked.Message, StringComparison.Ordinal);

            // The startup self-check notifies the administrators.
            await StorageSelfCheckService.RunAsync(env.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, Ct);
            Assert.True(await env.WithScopeAsync(sp => sp.GetRequiredService<IMonitoringDb>().Notifications
                .AnyAsync(n => n.Kind == NotificationKinds.StorageCleanupNeeded && n.ResolvedAt == null)));

            var cleanup = (StorageCleanupRequest request) => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().RemoveAsync(Admin, request, Ct));
            await Assert.ThrowsAsync<ArgumentException>(() => cleanup(new StorageCleanupRequest(null, true, "remove")));
            await Assert.ThrowsAsync<ArgumentException>(() => cleanup(new StorageCleanupRequest(["sqlite:" + Path.GetFileName(foreign)], false, "REMOVE")));
            var result = await cleanup(new StorageCleanupRequest(null, true, "REMOVE"));
            Assert.Equal(2, result.Removed);
            Assert.Equal(0, result.Failed);

            Assert.False(await ExistsAsync(env, alpha));
            Assert.False(await ExistsAsync(env, beta));
            Assert.Equal(ProjectDatabaseStates.Deleted, Assert.Single(await DatabasesAsync(env, "alpha")).State);
            Assert.True(File.Exists(foreign));
            Assert.True(File.Exists(unrelated));
            Assert.Single(await AuditAsync(env, "alpha"), a => a.Action == "project.storage.orphan-removed" && a.Success);
            Assert.Single(await AuditAsync(env, "beta"), a => a.Action == "project.storage.orphan-removed" && a.Success);
            Assert.Empty((await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().ListAsync(Admin, Ct))).Orphans);

            await StorageSelfCheckService.RunAsync(env.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, Ct);
            Assert.False(await env.WithScopeAsync(sp => sp.GetRequiredService<IMonitoringDb>().Notifications
                .AnyAsync(n => n.Kind == NotificationKinds.StorageCleanupNeeded && n.ResolvedAt == null)));
            // The id is free again.
            await CreateAndIndexAsync(env, "alpha", null);
        }
        finally
        {
            await DropLeftoversAsync(env);
        }
    }

    [Fact]
    public async Task A_file_of_this_installation_without_a_row_is_an_orphan_and_readers_cannot_list_or_remove()
    {
        var (env, _) = await CreateEnvironmentAsync(ProjectStorageProviders.Sqlite);
        await using var _env = env;
        var installation = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageSettings>().GetInstallationIdAsync(Ct));
        var directory = env.Services.GetRequiredService<ProjectDatabaseLocator>().SqliteDirectory;
        Directory.CreateDirectory(directory);
        var ghost = Path.Combine(directory, DatabaseNames.SqliteFile(installation, "ghost", 1));
        await File.WriteAllTextAsync(ghost, "x");
        await File.WriteAllTextAsync(ghost + "-wal", "x");
        // A file written just now may belong to a project being created: it is only reported when it is older.
        Assert.Empty((await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().ListAsync(Admin, Ct))).Orphans);
        File.SetLastWriteTimeUtc(ghost, DateTime.UtcNow.AddHours(-1));
        File.SetLastWriteTimeUtc(ghost + "-wal", DateTime.UtcNow.AddHours(-1));

        var orphan = Assert.Single((await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().ListAsync(Admin, Ct))).Orphans);
        Assert.Equal(StorageOrphanKinds.FileWithoutRow, orphan.Kind);
        Assert.Equal("ghost", orphan.ProjectId);
        await Assert.ThrowsAsync<Core.Security.AccessDeniedException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().ListAsync(Reader(), Ct)));
        await Assert.ThrowsAsync<Core.Security.AccessDeniedException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>()
            .RemoveAsync(Reader(), new StorageCleanupRequest([orphan.Key], false, "REMOVE"), Ct)));

        var result = await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectStorageCleanupService>().RemoveAsync(Admin, new StorageCleanupRequest([orphan.Key], false, "REMOVE"), Ct));
        Assert.Equal(1, result.Removed);
        Assert.False(File.Exists(ghost));
        Assert.False(File.Exists(ghost + "-wal"));
    }

    [Fact]
    public async Task An_interrupted_deletion_is_resumed_at_startup()
    {
        var (env, _) = await CreateEnvironmentAsync(ProjectStorageProviders.Sqlite);
        await using var _env = env;
        await CreateAndIndexAsync(env, "alpha", null);
        var database = Assert.Single(await DatabasesAsync(env, "alpha"));
        // The state a stop leaves behind: the journal says running, its databases are retired, nothing else happened yet.
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.ProjectDeletions.Add(new ProjectDeletion
            {
                ProjectId = "alpha", ProjectName = "Project alpha", State = ProjectDeletionStates.Running, RequestedBy = "admin", Attempts = 1,
                RequestedAt = DateTimeOffset.UtcNow.AddMinutes(-5), StartedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            });
            (await db.ProjectDatabases.FirstAsync(d => d.Id == database.Id)).State = ProjectDatabaseStates.Retired;
            return await db.SaveChangesAsync();
        });
        env.Services.GetRequiredService<StorageCatalog>().Invalidate();

        await StorageSelfCheckService.RunAsync(env.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, Ct);
        var status = await WaitAsync(env, "alpha");
        Assert.Equal(ProjectDeletionStates.Completed, status.State);
        Assert.Equal(2, status.Attempts);
        Assert.False(File.Exists(SqliteFile(env, database)));
        Assert.Empty(await env.WithScopeAsync(sp => sp.GetRequiredService<IProjectsDb>().Projects.Where(p => p.Id == "alpha").ToListAsync()));
        var deleted = Assert.Single(await AuditAsync(env, "alpha"), a => a.Action == "project.deleted");
        Assert.Equal("admin", deleted.Actor);
        Assert.Contains("resumed", deleted.Details, StringComparison.Ordinal);
    }
}
