// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.IntegrationTests.Upgrades;
using ContextIndex.Modules.ClientSync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The client agent tables (migration <c>ClientAgents</c>, both providers): created on an empty database and on a populated database of the
/// previous release, holding every entity, enforcing their unique keys, and removed with the project they belong to.
/// </summary>
public sealed class ClientSyncSchemaTests : IAsyncLifetime
{
    private static readonly string[] Tables =
        ["ci_agent_devices", "ci_agent_enrollment_codes", "ci_personal_projects", "ci_client_sources", "ci_client_sync_sessions", "ci_client_storage"];

    private readonly string root = TestPaths.NewTempDirectory("ci-clientsync-");
    private string? postgresDatabase;
    private string? postgresConnection;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        TestPaths.TryDeleteDirectory(root);
        if (postgresDatabase is not null)
            await PostgresTestServer.DropDatabaseAsync(PostgresTestDatabase.ServerConnectionString!, postgresDatabase, postgresConnection);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task An_empty_database_gets_the_tables_that_hold_every_entity_and_a_project_deletion_removes_its_rows(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var folderPath = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "app")).FullName;
        // A schema test: the rows are written directly. Ids starting with "u-" are reserved for PersonalProjectService (PersonalProjectAccessTests).
        var project = await env.CreateProjectAsync("laptop-app", ("app", folderPath, SourceKind.Code));
        var folderId = project.Folders.Single().Id;
        var device = new AgentDevice
        {
            OwnerUserId = "user-1", Name = "Laptop", Platform = "win-x64", OsDescription = "Windows 11", AgentVersion = "1.0.0", TokenPrefix = "cid_abcdefgh",
            TokenHash = new string('a', 64), LastSeenIp = "2001:db8::1",
        };
        var sessionId = Guid.NewGuid();
        using (var scope = env.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
            db.AgentDevices.Add(device);
            db.AgentEnrollmentCodes.Add(new AgentEnrollmentCode
            {
                OwnerUserId = "user-1", CodeHash = new string('b', 64), CreatedBy = "alice", ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(15),
                UsedAt = DateTimeOffset.UtcNow, UsedByDeviceId = device.Id,
            });
            db.PersonalProjects.Add(new PersonalProject { ProjectId = project.Id, OwnerUserId = "user-1", CreatedByDeviceId = device.Id });
            db.ClientSources.Add(new ClientSource
            {
                FolderId = folderId, ProjectId = project.Id, OwnerUserId = "user-1", DeviceId = device.Id, RootId = Guid.NewGuid(), DisplayName = "app",
                GitRemote = "https://git.example.org/app.git", Generation = 3, ManifestHash = new string('c', 64), FileCount = 120_000, TotalBytes = 3L * ClientAgentPolicy.GiB,
                LastCommitAt = DateTimeOffset.UtcNow,
            });
            db.ClientSyncSessions.Add(new ClientSyncSession
            {
                Id = sessionId, SourceId = folderId, DeviceId = device.Id, BaseGeneration = 2, Mode = ClientSyncSessionModes.Delta,
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(24), Added = 1, Changed = 2, Deleted = 3, Renamed = 4, MissingCount = 5, MissingBytes = 6, UploadedBytes = 7,
            });
            db.ClientStorage.Add(new ClientStorageUsage { OwnerUserId = "user-1", BlobCount = 10, RawBytes = 5L * ClientAgentPolicy.GiB, StoredBytes = 4L * ClientAgentPolicy.GiB });
            await db.SaveChangesAsync();
        }

        using (var scope = env.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
            var stored = await db.AgentDevices.AsNoTracking().SingleAsync(d => d.TokenPrefix == "cid_abcdefgh");
            Assert.Equal(device.Id, stored.Id);
            Assert.Equal("2001:db8::1", stored.LastSeenIp);
            Assert.Null(stored.RevokedAt);
            Assert.Equal(AgentEnrollmentMethods.Code, stored.EnrolledVia);
            var source = await db.ClientSources.AsNoTracking().SingleAsync(s => s.DeviceId == device.Id);
            Assert.Equal((3L, 120_000L, 3L * ClientAgentPolicy.GiB, ClientSourceStates.Active), (source.Generation, source.FileCount, source.TotalBytes, source.State));
            var session = await db.ClientSyncSessions.AsNoTracking().SingleAsync(s => s.SourceId == folderId && s.State == ClientSyncSessionStates.Open);
            Assert.Equal((1, 2, 3, 4, 5, 6L, 7L), (session.Added, session.Changed, session.Deleted, session.Renamed, session.MissingCount, session.MissingBytes, session.UploadedBytes));
            Assert.Equal(5L * ClientAgentPolicy.GiB, (await db.ClientStorage.AsNoTracking().SingleAsync()).RawBytes);
            Assert.Equal(device.Id, (await db.AgentEnrollmentCodes.AsNoTracking().SingleAsync()).UsedByDeviceId);
        }

        // Unique keys: a code hash is stored once; a device syncs a local folder (root id) once.
        using (var scope = env.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
            db.AgentEnrollmentCodes.Add(new AgentEnrollmentCode { OwnerUserId = "user-2", CodeHash = new string('b', 64), CreatedBy = "bob", ExpiresAt = DateTimeOffset.UtcNow });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        using (var scope = env.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var root = (await db.ClientSources.AsNoTracking().SingleAsync()).RootId;
            var second = new SourceFolder { ProjectId = project.Id, Name = "second", Path = "", GitMode = GitMode.ClientSync };
            db.SourceFolders.Add(second);
            await db.SaveChangesAsync();
            db.ClientSources.Add(new ClientSource { FolderId = second.Id, ProjectId = project.Id, OwnerUserId = "user-1", DeviceId = device.Id, RootId = root, DisplayName = "again" });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // The ClientSync Git mode is stored as text like the other modes.
        using (var scope = env.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            Assert.Equal(GitMode.ClientSync, (await db.SourceFolders.AsNoTracking().SingleAsync(f => f.Name == "second")).GitMode);
        }

        // Deleting the project row (what the project deletion does last) removes the ownership, the synced folders and their sessions in the database.
        using (var scope = env.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            await db.Projects.Where(p => p.Id == project.Id).ExecuteDeleteAsync();
            Assert.False(await db.PersonalProjects.AnyAsync());
            Assert.False(await db.ClientSources.AnyAsync());
            Assert.False(await db.ClientSyncSessions.AnyAsync());
            // Devices, codes and the storage account belong to the user, not to the project.
            Assert.True(await db.AgentDevices.AnyAsync());
            Assert.True(await db.AgentEnrollmentCodes.AnyAsync());
            Assert.True(await db.ClientStorage.AnyAsync());
        }
    }

    [Fact]
    public async Task A_populated_sqlite_database_of_the_previous_release_is_upgraded_and_keeps_its_data()
    {
        var data = Path.Combine(root, "data");
        string previous;
        await using (var setup = UpgradeTestHost.Create(data))
        {
            previous = PreviousMigration(setup.KnownMigrations());
            await setup.MigrateToAsync(previous);
            await setup.PopulateAsync();
            Assert.False(await TableExistsAsync(setup, "ci_agent_devices"));
        }
        await using var host = UpgradeTestHost.Create(data);
        var result = await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.MigrateCommand), CancellationToken.None);
        Assert.NotNull(result.Backup);
        await AssertUpgradedAsync(host);
    }

    [PostgresFact]
    public async Task A_populated_postgresql_database_of_the_previous_release_is_upgraded_and_keeps_its_data()
    {
        var server = PostgresTestDatabase.ServerConnectionString!;
        postgresDatabase = "ci_cs_" + Guid.NewGuid().ToString("N")[..12];
        await PostgresTestServer.CreateDatabaseAsync(server, postgresDatabase);
        postgresConnection = new NpgsqlConnectionStringBuilder(server) { Database = postgresDatabase }.ToString();
        var data = Path.Combine(root, "data");
        await using (var setup = UpgradeTestHost.Create(data, postgresConnection))
        {
            await setup.MigrateToAsync(PreviousMigration(setup.KnownMigrations()));
            await setup.PopulateAsync();
            Assert.False(await TableExistsAsync(setup, "ci_agent_devices"));
        }
        await using var host = UpgradeTestHost.Create(data, postgresConnection);
        await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.MigrateCommand, BackupConfirmed: true), CancellationToken.None);
        await AssertUpgradedAsync(host);
    }

    /// <summary>The migration before <c>ClientAgents</c>: the schema the previous release left behind.</summary>
    private static string PreviousMigration(IReadOnlyList<string> known)
    {
        var index = known.ToList().FindIndex(m => m.EndsWith("_ClientAgents", StringComparison.Ordinal));
        Assert.True(index > 0, "The ClientAgents migration is missing.");
        return known[index - 1];
    }

    private static async Task AssertUpgradedAsync(UpgradeTestHost host)
    {
        var applied = await host.AppliedMigrationsAsync();
        Assert.Equal(host.KnownMigrations(), applied);
        Assert.Contains(applied, m => m.EndsWith("_ClientAgents", StringComparison.Ordinal));
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());
        foreach (var table in Tables) Assert.True(await TableExistsAsync(host, table), table);
        // The existing project can become a personal project (the foreign key points at the kept project row).
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
        db.PersonalProjects.Add(new PersonalProject { ProjectId = "legacy", OwnerUserId = "u-1" });
        await db.SaveChangesAsync();
        Assert.Equal("u-1", (await db.PersonalProjects.AsNoTracking().SingleAsync()).OwnerUserId);
        // The client agent policy is not stored yet: the defaults apply, with the feature off.
        Assert.False((await ClientAgentPolicyService.ReadAsync(db, CancellationToken.None)).Enabled);
    }

    private static async Task<bool> TableExistsAsync(UpgradeTestHost host, string table) =>
        host.PostgresConnectionString is null
            ? await host.ScalarAsync<long>($"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{table}'") == 1
            : await host.ScalarAsync<long>($"SELECT COUNT(*) FROM information_schema.tables WHERE table_name = '{table}'") == 1;
}
