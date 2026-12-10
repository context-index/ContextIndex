// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.IntegrationTests.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ContextIndex.IntegrationTests.Upgrades;

/// <summary>
/// The update check is on by default on new installations (<see cref="UpdateSettings.Enabled"/>), but an upgrade never turns it on: the
/// migration <c>UpdateCheckDefaultOn</c> writes the old default ("off") for an existing installation (a user or a project, no stored
/// update settings), keeps a stored choice, and writes nothing for a new database.
/// </summary>
public sealed class UpdateCheckDefaultMigrationTests : IAsyncLifetime
{
    private const string Migration = "UpdateCheckDefaultOn";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string root = TestPaths.NewTempDirectory("ci-upd-default-");
    private string? database;
    private string? postgres;

    private string Data => Path.Combine(root, "data");

    public async ValueTask InitializeAsync()
    {
        if (PostgresTestDatabase.ServerConnectionString is not { } server) return;
        database = "ci_upd_" + Guid.NewGuid().ToString("N")[..12];
        await using var admin = new NpgsqlConnection(server);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
        await create.ExecuteNonQueryAsync();
        postgres = new NpgsqlConnectionStringBuilder(server) { Database = database }.ToString();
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

    /// <summary>A database at the migration before <see cref="Migration"/>, optionally populated and with stored update settings, then upgraded.</summary>
    private async Task<UpgradeTestHost> UpgradedAsync(bool populated, string? storedSettings = null, string? connectionString = null)
    {
        await using (var setup = UpgradeTestHost.Create(Data, connectionString))
        {
            var known = setup.KnownMigrations();
            var at = known.ToList().FindIndex(m => m.EndsWith("_" + Migration, StringComparison.Ordinal));
            Assert.True(at > 0, $"The migration {Migration} is missing.");
            await setup.MigrateToAsync(known[at - 1]);
            if (populated) await setup.PopulateAsync();
            if (storedSettings is not null)
                await setup.ExecuteAsync($"INSERT INTO ci_settings (\"Key\", \"Value\", \"UpdatedAt\") VALUES ('updates', '{storedSettings}', " +
                                         (connectionString is null ? "638712864000000000" : "now()") + ");");
        }
        var host = UpgradeTestHost.Create(Data, connectionString);
        await host.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.MigrateCommand, BackupConfirmed: true), CancellationToken.None);
        Assert.Contains(await host.AppliedMigrationsAsync(), m => m.EndsWith("_" + Migration, StringComparison.Ordinal));
        return host;
    }

    private static async Task<SettingEntryRow?> StoredAsync(UpgradeTestHost host)
    {
        using var scope = host.Services.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Settings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == "updates", TestContext.Current.CancellationToken);
        return row is null ? null : new SettingEntryRow(JsonSerializer.Deserialize<UpdateSettings>(row.Value, Json)!, row.UpdatedAt, row.UpdatedBy);
    }

    private sealed record SettingEntryRow(UpdateSettings Settings, DateTimeOffset UpdatedAt, string? UpdatedBy);

    [Fact]
    public void A_new_installation_checks_by_default_on_the_stable_channel_with_notifications()
    {
        var defaults = new UpdateSettings();
        Assert.True(defaults.Enabled);
        Assert.Equal(UpdateChannels.Stable, defaults.Channel);
        Assert.True(defaults.Notify);
        Assert.Equal(24, defaults.IntervalHours);
        // A stored value without the property (never written by ContextIndex, but possible by hand) also gets the new default.
        Assert.True(JsonSerializer.Deserialize<UpdateSettings>("{}", Json)!.Enabled);
    }

    [Fact]
    public async Task An_existing_installation_that_never_saved_the_update_settings_keeps_the_check_off()
    {
        await using var host = await UpgradedAsync(populated: true);
        var stored = await StoredAsync(host);
        Assert.NotNull(stored);
        Assert.False(stored.Settings.Enabled);
        Assert.True(stored.Settings.Notify);
        Assert.Equal(UpdateChannels.Stable, stored.Settings.Channel);
        Assert.Equal(24, stored.Settings.IntervalHours);
        Assert.Equal("upgrade", stored.UpdatedBy);
        // The SQL writes EF Core's binary DateTimeOffset: it reads back as the time of the upgrade.
        Assert.InRange(stored.UpdatedAt, DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal((1L, 1L, 1L, 1L), await host.CountsAsync());
    }

    [Theory]
    [InlineData("""{"enabled":true,"channel":"prerelease","intervalHours":12,"notify":false}""", true)]
    [InlineData("""{"enabled":false,"channel":"stable","intervalHours":48,"notify":true}""", false)]
    public async Task A_stored_choice_is_never_changed(string json, bool enabled)
    {
        await using var host = await UpgradedAsync(populated: true, storedSettings: json);
        var stored = await StoredAsync(host);
        Assert.NotNull(stored);
        Assert.Equal(enabled, stored.Settings.Enabled);
        Assert.Equal(JsonSerializer.Deserialize<UpdateSettings>(json, Json), stored.Settings);
        Assert.Null(stored.UpdatedBy);
    }

    [Fact]
    public async Task A_new_database_gets_no_stored_setting_and_uses_the_new_default()
    {
        // Created at the previous migration but never used (no user, no project), as by a first start of the previous version.
        await using (var host = await UpgradedAsync(populated: false))
            Assert.Null(await StoredAsync(host));

        // A database created by this version runs every migration before the first-run setup: nothing is written either.
        TestPaths.TryDeleteDirectory(Data);
        await using var fresh = UpgradeTestHost.Create(Path.Combine(root, "fresh"));
        await fresh.Migrator.EnsureAsync(new MigrationRequest(SchemaOwner.WebHost), CancellationToken.None);
        Assert.Null(await StoredAsync(fresh));
    }

    [PostgresFact]
    public async Task PostgreSql_keeps_the_check_off_for_existing_installations_and_keeps_stored_choices()
    {
        await using (var host = await UpgradedAsync(populated: true, connectionString: postgres))
        {
            var stored = await StoredAsync(host);
            Assert.NotNull(stored);
            Assert.False(stored.Settings.Enabled);
            Assert.Equal("upgrade", stored.UpdatedBy);
            Assert.InRange(stored.UpdatedAt, DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow.AddMinutes(1));
        }
    }
}
