// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.PostgreSql;
using Npgsql;

namespace ContextIndex.IntegrationTests.Upgrades;

/// <summary>
/// PostgreSQL management databases: ContextIndex cannot back them up, so an existing database is upgraded only after the operator
/// confirmed a backup (<c>contextindex migrate --confirm-backup</c>) or opted in with <c>AutomaticUpgrade=Always</c>; the default web
/// host refuses and leaves the database untouched. Never claims a backup. Advisory lock serializes concurrent upgrades.
/// </summary>
public sealed class PostgresManagementUpgradeTests : IAsyncLifetime
{
    private readonly string root = TestPaths.NewTempDirectory("ci-pgupgrade-");
    private string? database;
    private string? connectionString;

    public async ValueTask InitializeAsync()
    {
        if (PostgresTestDatabase.ServerConnectionString is not { } server) return;
        database = "ci_upg_" + Guid.NewGuid().ToString("N")[..12];
        await using var admin = new NpgsqlConnection(server);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
        await create.ExecuteNonQueryAsync();
        connectionString = new NpgsqlConnectionStringBuilder(server) { Database = database }.ToString();
    }

    public async ValueTask DisposeAsync()
    {
        TestPaths.TryDeleteDirectory(root);
        if (database is null) return;
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(PostgresTestDatabase.ServerConnectionString!);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    private UpgradeTestHost Host(string? mode = null) => UpgradeTestHost.Create(Path.Combine(root, "data"), connectionString,
        mode is null ? null : new Dictionary<string, string?> { ["ContextIndex:Database:Migrations:AutomaticUpgrade"] = mode });

    private async Task<IReadOnlyList<string>> PopulatedAtPreviousMigrationAsync()
    {
        await using var setup = Host();
        var known = setup.KnownMigrations();
        await setup.MigrateToAsync(known[^2]);
        await setup.PopulateAsync();
        return known;
    }

    [PostgresFact]
    public async Task The_web_host_refuses_to_upgrade_a_populated_database_without_a_confirmed_backup()
    {
        var known = await PopulatedAtPreviousMigrationAsync();
        await using var host = Host();
        var error = await Assert.ThrowsAsync<SchemaMigrationRefusedException>(() => host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None));
        Assert.Contains("pg_dump", error.Message, StringComparison.Ordinal);
        Assert.Contains("--confirm-backup", error.Message, StringComparison.Ordinal);
        var refused = await Assert.ThrowsAsync<SchemaMigrationRefusedException>(() =>
            host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.MigrateCommand), CancellationToken.None));
        Assert.Contains("--confirm-backup", refused.Message, StringComparison.Ordinal);
        Assert.Equal(known[^2], (await host.AppliedMigrationsAsync())[^1]);
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());

        var result = await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.MigrateCommand, BackupConfirmed: true), CancellationToken.None);
        Assert.Null(result.Backup);
        Assert.Contains(result.Warnings, w => w.Contains("did not back up", StringComparison.Ordinal));
        Assert.Equal(known, await host.AppliedMigrationsAsync());
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());
        Assert.False(Directory.Exists(Path.Combine(root, "data", "backups", "management")));
    }

    [PostgresFact]
    public async Task The_first_start_of_a_version_installed_from_the_application_upgrades_after_the_confirmed_backup()
    {
        // The administrator confirmed the pg_dump backups when installing (Updates/Install): the web host request carries the confirmation.
        var known = await PopulatedAtPreviousMigrationAsync();
        await using var host = Host();
        var result = await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost, BackupConfirmed: true), CancellationToken.None);
        Assert.Null(result.Backup);
        Assert.Contains(result.Warnings, w => w.Contains("backup confirmed by the operator", StringComparison.Ordinal));
        Assert.Equal(known, await host.AppliedMigrationsAsync());
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());
    }

    [PostgresFact]
    public async Task Local_accounts_from_before_recovery_codes_save_a_set_at_their_next_sign_in()
    {
        // Populated at the migration before RecoveryCodes (not simply the previous one: later migrations follow it).
        await using (var setup = Host())
        {
            var known = setup.KnownMigrations();
            var index = known.ToList().FindIndex(m => m.EndsWith("_RecoveryCodes", StringComparison.Ordinal));
            Assert.True(index > 0);
            await setup.MigrateToAsync(known[index - 1]);
            await setup.PopulateAsync();
        }
        await using var host = Host();
        await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.MigrateCommand, BackupConfirmed: true), CancellationToken.None);
        Assert.True(await host.ScalarAsync<bool>("SELECT \"RecoveryCodesRequired\" FROM \"AspNetUsers\" WHERE \"UserName\" = 'alice'"));
        Assert.Equal(0L, await host.ScalarAsync<long>("SELECT COUNT(*) FROM ci_recovery_codes"));
    }

    [PostgresFact]
    public async Task AutomaticUpgrade_Always_lets_the_web_host_upgrade_and_concurrent_hosts_serialize()
    {
        var known = await PopulatedAtPreviousMigrationAsync();
        var hosts = Enumerable.Range(0, 3).Select(_ => Host("Always")).ToList();
        try
        {
            var results = await Task.WhenAll(hosts.Select(h => Task.Run(() => h.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None))));
            Assert.Single(results, r => r.AppliedNow.Count > 0);
            Assert.Equal(known, await hosts[0].AppliedMigrationsAsync());
            Assert.Equal((1L, 1L, 1L, 1L), await hosts[0].CountsAsync());
        }
        finally
        {
            foreach (var host in hosts) await host.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task A_new_postgres_database_is_initialized_and_a_newer_one_is_refused()
    {
        await using var host = Host();
        Assert.True((await host.Migrator.GetStatusAsync(CancellationToken.None)).IsNew);
        await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);
        await host.ExecuteAsync("INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('29991231000000_FromTheFuture', '99.0.0')");
        foreach (var owner in Enum.GetValues<SchemaOwner>())
            await Assert.ThrowsAsync<SchemaMigrationRefusedException>(() =>
                host.Migrator.EnsureAsync(new MigrationRequest(owner, BackupConfirmed: true), CancellationToken.None));
    }
}
