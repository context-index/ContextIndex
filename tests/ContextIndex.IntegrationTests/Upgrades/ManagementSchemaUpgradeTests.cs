// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Upgrades;

/// <summary>
/// Upgrade safety of the SQLite management database: populated databases at every earlier migration upgrade with a verified backup,
/// upgrades are idempotent and serialized across processes, newer databases are refused, ordinary commands never upgrade, and an
/// interrupted upgrade (stale EF Core lock, failure after the backup) recovers.
/// </summary>
public sealed class ManagementSchemaUpgradeTests : IDisposable
{
    private readonly string root = TestPaths.NewTempDirectory("ci-upgrade-");
    private string Data => Path.Combine(root, "data");

    public void Dispose() => TestPaths.TryDeleteDirectory(root);

    public static TheoryData<string> EarlierMigrations()
    {
        var data = new TheoryData<string>();
        var directory = TestPaths.NewTempDirectory("ci-migrations-");
        try
        {
            using var host = UpgradeTestHost.Create(Path.Combine(directory, "data"));
            var known = host.KnownMigrations();
            // The second migration creates the shared knowledge tables that the populated fixture writes to.
            foreach (var migration in known.Skip(1).SkipLast(1)) data.Add(migration);
        }
        finally
        {
            TestPaths.TryDeleteDirectory(directory);
        }
        return data;
    }

    private static IReadOnlyList<string> Known()
    {
        var directory = TestPaths.NewTempDirectory("ci-migrations-");
        try
        {
            using var host = UpgradeTestHost.Create(Path.Combine(directory, "data"));
            return host.KnownMigrations();
        }
        finally
        {
            TestPaths.TryDeleteDirectory(directory);
        }
    }

    private async Task<UpgradeTestHost> PopulatedAtAsync(string migration, IReadOnlyDictionary<string, string?>? settings = null)
    {
        await using (var setup = UpgradeTestHost.Create(Data))
        {
            await setup.MigrateToAsync(migration);
            await setup.PopulateAsync();
        }
        return UpgradeTestHost.Create(Data, settings: settings);
    }

    private string[] Backups() => Directory.Exists(Path.Combine(Data, "backups"))
        ? Directory.GetDirectories(Path.Combine(Data, "backups")).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToArray()
        : [];

    [Theory]
    [MemberData(nameof(EarlierMigrations))]
    public async Task A_populated_database_of_an_earlier_schema_is_upgraded_with_a_verified_backup(string migration)
    {
        await using var host = await PopulatedAtAsync(migration);
        var before = await host.AppliedMigrationsAsync();
        Assert.Equal(migration, before[^1]);
        // A key ring and database.json exist, as on a real installation.
        DatabaseBootstrap.SaveSelection(host.Services.GetRequiredService<DataPaths>(), DatabaseProvider.Sqlite, $"Data Source={host.SqliteFile}", "test");

        var result = await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);

        Assert.Equal(host.KnownMigrations().Except(before), result.AppliedNow);
        Assert.Equal(host.KnownMigrations(), await host.AppliedMigrationsAsync());
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());
        var backup = Assert.IsType<BackupResult>(result.Backup);
        Assert.True(backup.Manifest.IncludesManagementDatabase);
        Assert.Equal(before, backup.Manifest.AppliedMigrations);
        Assert.Contains(backup.Manifest.Files, f => f.Path == "management/contextindex.db");
        Assert.Contains(backup.Manifest.Files, f => f.Path == "database.json");
        Assert.Contains(backup.Manifest.Files, f => f.Path.StartsWith("keys/", StringComparison.Ordinal));
        // The backup still verifies independently (hashes, integrity check, recorded migration history).
        var verified = await host.Services.GetRequiredService<InstallationBackupService>().VerifyAsync(backup.Directory, CancellationToken.None);
        Assert.Equal(before, verified.AppliedMigrations);
        Assert.DoesNotContain(Backups(), b => b.EndsWith(".partial", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Upgrading_twice_changes_nothing_and_makes_no_second_backup()
    {
        var known = Known();
        await using var host = await PopulatedAtAsync(known[^2]);
        await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);
        var second = await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);
        Assert.Empty(second.AppliedNow);
        Assert.Null(second.Backup);
        Assert.Single(Backups());
        // Every other host accepts the current schema as well.
        foreach (var owner in Enum.GetValues<SchemaOwner>())
            Assert.Empty((await host.Migrator.EnsureAsync(new MigrationRequest(owner), CancellationToken.None)).AppliedNow);
    }

    [Fact]
    public async Task Local_accounts_from_before_recovery_codes_save_a_set_at_their_next_sign_in()
    {
        var known = Known();
        await using var host = await PopulatedAtAsync(known[known.ToList().FindIndex(m => m.EndsWith("_RecoveryCodes", StringComparison.Ordinal)) - 1]);
        await host.ExecuteAsync("""
            INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled",
                "AccessFailedCount", "DisplayName", "IsEnabled", "CreatedAt", "ExternalProvider", "ExternalSubject")
            VALUES ('ext-user', 'ext-bob', 'EXT-BOB', 0, 0, 0, 1, 0, 'Bob', 1, 0, 'oidc|https://idp.example', 'bob')
            """);
        await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);
        Assert.Equal(1L, await host.ScalarAsync<long>("SELECT \"RecoveryCodesRequired\" FROM \"AspNetUsers\" WHERE \"UserName\" = 'alice'"));
        Assert.Equal(0L, await host.ScalarAsync<long>("SELECT \"RecoveryCodesRequired\" FROM \"AspNetUsers\" WHERE \"UserName\" = 'ext-bob'"));
        Assert.Equal(0L, await host.ScalarAsync<long>("SELECT COUNT(*) FROM ci_recovery_codes"));
    }

    [Fact]
    public async Task A_new_database_is_created_without_a_backup_by_the_web_host_and_by_ordinary_commands()
    {
        await using (var web = UpgradeTestHost.Create(Path.Combine(root, "web")))
        {
            var result = await web.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);
            Assert.Null(result.Backup);
            Assert.Equal(web.KnownMigrations(), result.AppliedNow);
        }
        await using var cli = UpgradeTestHost.Create(Path.Combine(root, "cli"));
        Assert.Equal(cli.KnownMigrations(), (await cli.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.CliCommand), CancellationToken.None)).AppliedNow);
    }

    [Fact]
    public async Task Ordinary_commands_and_the_stdio_mcp_server_never_create_or_upgrade_unexpectedly()
    {
        await using (var fresh = UpgradeTestHost.Create(Path.Combine(root, "fresh")))
        {
            var error = await Assert.ThrowsAsync<SchemaMigrationRefusedException>(() =>
                fresh.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.McpStdio), CancellationToken.None));
            Assert.Contains("never creates or changes", error.Message, StringComparison.Ordinal);
            Assert.True((await fresh.Migrator.GetStatusAsync(CancellationToken.None)).IsNew);
        }

        var known = Known();
        await using var host = await PopulatedAtAsync(known[^2]);
        foreach (var owner in new[] { SchemaOwner.CliCommand, SchemaOwner.McpStdio })
        {
            var error = await Assert.ThrowsAsync<SchemaMigrationRefusedException>(() =>
                host.Migrator.EnsureAsync(new MigrationRequest(owner), CancellationToken.None));
            Assert.Contains("contextindex migrate", error.Message, StringComparison.Ordinal);
        }
        Assert.Equal(known[^2], (await host.AppliedMigrationsAsync())[^1]);
        Assert.Empty(Backups());
    }

    [Fact]
    public async Task AutomaticUpgrade_Never_leaves_every_schema_change_to_the_migrate_command()
    {
        var settings = new Dictionary<string, string?> { ["ContextIndex:Database:Migrations:AutomaticUpgrade"] = "Never" };
        await using var host = UpgradeTestHost.Create(Data, settings: settings);
        var error = await Assert.ThrowsAsync<SchemaMigrationRefusedException>(() =>
            host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None));
        Assert.Contains("AutomaticUpgrade=Never", error.Message, StringComparison.Ordinal);
        var result = await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.MigrateCommand), CancellationToken.None);
        Assert.Equal(host.KnownMigrations(), result.AppliedNow);
    }

    [Fact]
    public async Task A_database_written_by_a_newer_version_is_refused_by_every_host_and_left_unchanged()
    {
        await using var host = UpgradeTestHost.Create(Data);
        await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);
        await host.PopulateAsync();
        await host.ExecuteAsync("INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('29991231000000_FromTheFuture', '99.0.0')");

        foreach (var owner in Enum.GetValues<SchemaOwner>())
        {
            var error = await Assert.ThrowsAsync<SchemaMigrationRefusedException>(() =>
                host.Migrator.EnsureAsync(new MigrationRequest(owner, BackupConfirmed: true), CancellationToken.None));
            Assert.Contains("newer ContextIndex version", error.Message, StringComparison.Ordinal);
            Assert.Contains("29991231000000_FromTheFuture", error.Message, StringComparison.Ordinal);
        }
        var status = await host.Migrator.GetStatusAsync(CancellationToken.None);
        Assert.True(status.IsNewer);
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());
        Assert.Empty(Backups());
    }

    [Fact]
    public async Task Concurrent_processes_apply_the_migrations_exactly_once()
    {
        var known = Known();
        await using (var setup = UpgradeTestHost.Create(Data))
        {
            await setup.MigrateToAsync(known[1]);
            await setup.PopulateAsync();
        }
        // Separate service providers stand for separate processes on the same data directory (lock file and SQLite file are shared).
        var hosts = Enumerable.Range(0, 4).Select(_ => UpgradeTestHost.Create(Data)).ToList();
        try
        {
            var results = await Task.WhenAll(hosts.Select(h => Task.Run(() => h.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None))));
            Assert.Single(results, r => r.AppliedNow.Count > 0);
            Assert.Equal(known.Skip(2), results.Single(r => r.AppliedNow.Count > 0).AppliedNow);
            Assert.Equal(known, await hosts[0].AppliedMigrationsAsync());
            Assert.Single(Backups());
        }
        finally
        {
            foreach (var host in hosts) await host.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_held_schema_lock_makes_other_processes_wait_and_then_give_up()
    {
        var settings = new Dictionary<string, string?> { ["ContextIndex:Database:Migrations:LockTimeoutSeconds"] = "1" };
        await using var host = UpgradeTestHost.Create(Data, settings: settings);
        await using (await FileSchemaLock.AcquireAsync(host.SqliteFile + ".schema.lock", TimeSpan.FromSeconds(5), CancellationToken.None))
        {
            var error = await Assert.ThrowsAsync<TimeoutException>(() => host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None));
            Assert.Contains("Another ContextIndex process", error.Message, StringComparison.Ordinal);
        }
        Assert.NotEmpty((await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None)).AppliedNow);
    }

    [Fact]
    public async Task An_upgrade_interrupted_after_the_backup_leaves_the_old_schema_and_recovers_on_the_next_start()
    {
        var known = Known();
        await using var host = await PopulatedAtAsync(known[^2]);
        host.Migrator.BeforeApplyForTesting = _ => throw new IOException("simulated crash");
        await Assert.ThrowsAsync<IOException>(() => host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None));
        Assert.Equal(known[^2], (await host.AppliedMigrationsAsync())[^1]);
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());

        // A process killed during EF Core's migration leaves its lock row behind; the next start removes it (the schema lock proves
        // that no other migration runs) instead of waiting forever.
        await host.ExecuteAsync("CREATE TABLE IF NOT EXISTS \"__EFMigrationsLock\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK___EFMigrationsLock\" PRIMARY KEY, \"Timestamp\" TEXT NOT NULL); " +
                                "INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2026-01-01T00:00:00Z')");
        host.Migrator.BeforeApplyForTesting = null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var result = await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), timeout.Token);
        Assert.Contains(result.Warnings, w => w.Contains("stale", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(known, await host.AppliedMigrationsAsync());
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());
        Assert.Equal(2, Backups().Length);
    }

    [Fact]
    public async Task No_upgrade_runs_without_a_backup_that_could_be_written()
    {
        var known = Known();
        var blocker = Path.Combine(root, "not-a-directory");
        await File.WriteAllTextAsync(blocker, "a file where the backup directory should be");
        await using var host = await PopulatedAtAsync(known[^2], new Dictionary<string, string?> { ["ContextIndex:Database:Migrations:BackupDirectory"] = blocker });
        await Assert.ThrowsAnyAsync<IOException>(() => host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None));
        Assert.Equal(known[^2], (await host.AppliedMigrationsAsync())[^1]);
        // Explicitly skipping the backup is possible for the migrate command only when asked for.
        var result = await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.MigrateCommand, SkipBackup: true), CancellationToken.None);
        Assert.Null(result.Backup);
        Assert.Contains(result.Warnings, w => w.Contains("skipped", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_backup_restores_database_key_ring_and_database_json_and_detects_tampering()
    {
        var host = UpgradeTestHost.Create(Data);
        await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);
        await host.PopulateAsync();
        var paths = host.Services.GetRequiredService<DataPaths>();
        // database.json holds a connection string encrypted with the key ring: it is only usable together with the same keys.
        DatabaseBootstrap.SaveSelection(paths, DatabaseProvider.Sqlite, $"Data Source={host.SqliteFile}", "test");
        var backups = host.Services.GetRequiredService<InstallationBackupService>();
        var backup = await backups.CreateAsync("manual", await host.AppliedMigrationsAsync(), [], CancellationToken.None);

        // Disaster: data deleted, key ring and database.json lost.
        await host.ExecuteAsync("DELETE FROM ci_projects; DELETE FROM kn_documents;");
        Directory.Delete(paths.KeysDirectory, recursive: true);
        File.Delete(paths.DatabaseBootstrapFile);
        await host.DisposeAsync();

        // Documented restore (docs/UPGRADING.md): with every process stopped, copy the files back.
        File.Copy(Path.Combine(backup.Directory, "management", "contextindex.db"), host.SqliteFile, overwrite: true);
        foreach (var suffix in new[] { "-wal", "-shm" }) File.Delete(host.SqliteFile + suffix);
        CopyDirectory(Path.Combine(backup.Directory, "keys"), paths.KeysDirectory);
        File.Copy(Path.Combine(backup.Directory, "database.json"), paths.DatabaseBootstrapFile);

        await using var restored = UpgradeTestHost.Create(Data);
        Assert.Equal((1L, 1L, 1L, 1L), await restored.CountsAsync());
        var selection = DatabaseBootstrap.Resolve(new ContextIndexOptions { DataDirectory = Data }, false, new DataPaths(Data),
            [new Infrastructure.Sqlite.SqliteProviderModule()]);
        Assert.Equal("database.json", selection.Source);
        Assert.Contains("contextindex.db", selection.ConnectionString, StringComparison.Ordinal);

        // A modified backup no longer verifies.
        await File.AppendAllTextAsync(Path.Combine(backup.Directory, "database.json"), " ");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => backups.VerifyAsync(backup.Directory, CancellationToken.None));
        Assert.Contains("database.json", error.Message, StringComparison.Ordinal);
        var manifest = JsonSerializer.Deserialize<JsonElement>(await File.ReadAllTextAsync(Path.Combine(backup.Directory, "manifest.json")));
        Assert.True(manifest.GetProperty("includesManagementDatabase").GetBoolean());
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }
}
