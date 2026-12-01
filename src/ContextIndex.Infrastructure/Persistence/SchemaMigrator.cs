// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ProductInfo = ContextIndex.Core.Versioning.ProductInfo;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>Which process asks for the schema (decides what it may change, see <see cref="SchemaMigrator"/>).</summary>
public enum SchemaOwner
{
    /// <summary>The web host: creates new databases and, per <see cref="AutomaticUpgradeMode"/>, upgrades existing ones.</summary>
    WebHost,
    /// <summary><c>contextindex migrate</c>: the administrator's explicit upgrade command.</summary>
    MigrateCommand,
    /// <summary>Ordinary CLI commands (index, search, projects, users, models, info): may create a NEW database, never upgrade.</summary>
    CliCommand,
    /// <summary>The local stdio MCP server: read-only; never creates or upgrades a schema.</summary>
    McpStdio,
}

/// <summary>Schema state of the management database compared with this build's migrations.</summary>
public sealed record SchemaStatus(
    DatabaseProvider Provider,
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> Pending,
    IReadOnlyList<string> Unknown,
    bool HasTables,
    string? LatestKnown)
{
    /// <summary>No migration applied and no tables: a database that ContextIndex has not initialized yet.</summary>
    public bool IsNew => Applied.Count == 0 && !HasTables;
    /// <summary>Migrations applied that this build does not know: written by a newer ContextIndex version (downgrade).</summary>
    public bool IsNewer => Unknown.Count > 0;
    /// <summary>Tables but no migration history: not a ContextIndex database (or an unsupported manual setup).</summary>
    public bool IsUnrecognized => Applied.Count == 0 && HasTables;
    public bool IsUpToDate => Pending.Count == 0 && Unknown.Count == 0 && !IsUnrecognized;
}

/// <param name="BackupConfirmed">The operator confirmed a current backup of the PostgreSQL database(s) (<c>--confirm-backup</c>).</param>
/// <param name="SkipBackup">SQLite: do not create the pre-upgrade backup (<c>--skip-backup</c>, explicit only).</param>
public sealed record MigrationRequest(SchemaOwner Owner, bool BackupConfirmed = false, bool SkipBackup = false);

public sealed record MigrationResult(SchemaStatus Before, IReadOnlyList<string> AppliedNow, BackupResult? Backup, IReadOnlyList<string> Warnings);

/// <summary>A schema change was refused by the migration policy; the message tells the operator what to do.</summary>
public sealed class SchemaMigrationRefusedException(string message) : InvalidOperationException(message);

/// <summary>
/// Owns schema migrations of the management database (docs/UPGRADING.md):
/// <list type="bullet">
/// <item>Downgrade protection: a database with migrations this build does not know is refused by every host.</item>
/// <item>Ownership: only the web host and <c>contextindex migrate</c> upgrade an existing database; ordinary CLI commands may only
/// create a new one; the stdio MCP server changes nothing.</item>
/// <item>Locking: the check, backup and migration run under a cross-process lock (SQLite lock file, PostgreSQL advisory lock); a
/// second process waits and then finds the schema current.</item>
/// <item>Backups: before an existing SQLite database is upgraded, a consistent copy (with key ring and <c>database.json</c>) is
/// written and verified; an upgrade without a verified backup does not run. PostgreSQL databases are upgraded only after the
/// operator confirmed a backup (<c>--confirm-backup</c>) or opted in with <see cref="AutomaticUpgradeMode.Always"/>.</item>
/// </list>
/// </summary>
public sealed class SchemaMigrator(IServiceScopeFactory scopes, IReadOnlyList<IDatabaseProviderModule> providers, EffectiveDatabase database,
    ContextIndexOptions options, InstallationBackupService backups, ILogger<SchemaMigrator> logger)
{
    private IDatabaseProviderModule Module => DatabaseBootstrap.Module(providers, database.Provider);

    /// <summary>Optional hook for tests: runs after the backup and before the migrations are applied.</summary>
    internal Func<CancellationToken, Task>? BeforeApplyForTesting { get; set; }

    public async Task<SchemaStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var known = db.Database.GetMigrations().ToList();
        var creator = db.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(cancellationToken))
            return new SchemaStatus(database.Provider, [], known, [], false, known.LastOrDefault());
        var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        var hasTables = applied.Count > 0 || await HasApplicationTablesAsync(db, cancellationToken);
        var knownSet = known.ToHashSet(StringComparer.Ordinal);
        var appliedSet = applied.ToHashSet(StringComparer.Ordinal);
        return new SchemaStatus(database.Provider, applied, known.Where(m => !appliedSet.Contains(m)).ToList(),
            applied.Where(m => !knownSet.Contains(m)).ToList(), hasTables, known.LastOrDefault());
    }

    /// <summary>Tables other than EF Core's own bookkeeping (a lock table can survive an interrupted first migration).</summary>
    private async Task<bool> HasApplicationTablesAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var sql = database.Provider == DatabaseProvider.PostgreSql
            ? "SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = current_schema()"
            : "SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
        var tables = await db.Database.SqlQueryRaw<string>(sql).ToListAsync(cancellationToken);
        return tables.Any(t => !t.StartsWith("__EFMigrations", StringComparison.Ordinal));
    }

    /// <summary>Brings the schema to this build's version as far as <paramref name="request"/>'s owner may, or explains why not.</summary>
    public async Task<MigrationResult> EnsureAsync(MigrationRequest request, CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(cancellationToken);
        if (status.IsUpToDate) return new MigrationResult(status, [], null, []);
        Validate(status, request);

        var module = Module;
        var timeout = TimeSpan.FromSeconds(Math.Clamp(options.Database.Migrations.LockTimeoutSeconds, 1, 3600));
        await using var schemaLock = await module.AcquireSchemaLockAsync(database.ConnectionString, timeout, cancellationToken);
        // Another process may have upgraded the schema while this one waited for the lock.
        status = await GetStatusAsync(cancellationToken);
        if (status.IsUpToDate) return new MigrationResult(status, [], null, []);
        Validate(status, request);

        var warnings = new List<string>();
        BackupResult? backup = null;
        if (!status.IsNew)
        {
            if (module.CanBackUpDatabase && module.DatabaseFile(database.ConnectionString) is not null)
            {
                if (request.SkipBackup)
                {
                    warnings.Add("The pre-upgrade backup was skipped (--skip-backup).");
                    logger.LogWarning("Upgrading the database without a backup (explicitly requested)");
                }
                else
                {
                    // A failed or unverifiable backup stops the upgrade (the exception propagates; nothing was changed).
                    backup = await backups.CreateAsync("pre-upgrade-" + ProductInfo.Current.Semantic.Core, status.Applied, [], cancellationToken);
                    logger.LogInformation("Verified pre-upgrade backup: {Directory}", backup.Directory);
                }
            }
            else
            {
                var message = "ContextIndex did not back up the PostgreSQL database before upgrading it" +
                              (request.BackupConfirmed ? " (backup confirmed by the operator)." : " (AutomaticUpgrade=Always: backups are the operator's responsibility).");
                warnings.Add(message);
                logger.LogWarning("{Message}", message);
            }
        }

        if (await module.ClearStaleMigrationLockAsync(database.ConnectionString, cancellationToken))
        {
            warnings.Add("Removed a stale EF Core migration lock left behind by an interrupted upgrade.");
            logger.LogWarning("Removed a stale EF Core migration lock (__EFMigrationsLock) left behind by an interrupted upgrade");
        }
        if (BeforeApplyForTesting is { } hook) await hook(cancellationToken);

        logger.LogInformation("Applying {Count} database migration(s): {Migrations}", status.Pending.Count, string.Join(", ", status.Pending));
        var migrationStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            await db.Database.MigrateAsync(cancellationToken);
        }
        }
        catch
        {
            ContextIndex.Core.Diagnostics.ProductMetrics.Migrations(0, System.Diagnostics.Stopwatch.GetElapsedTime(migrationStarted).TotalSeconds, success: false);
            throw;
        }
        ContextIndex.Core.Diagnostics.ProductMetrics.Migrations(status.Pending.Count, System.Diagnostics.Stopwatch.GetElapsedTime(migrationStarted).TotalSeconds, success: true);
        var after = await GetStatusAsync(cancellationToken);
        if (!after.IsUpToDate)
            throw new InvalidOperationException("The database schema is not current after applying the migrations (pending: " + string.Join(", ", after.Pending) + ").");
        return new MigrationResult(status, status.Pending, backup, warnings);
    }

    private void Validate(SchemaStatus status, MigrationRequest request)
    {
        var version = ProductInfo.Current.Version;
        if (status.IsNewer)
            throw new SchemaMigrationRefusedException(
                $"The management database was upgraded by a newer ContextIndex version: it contains migrations this version ({version}) does not know " +
                $"({string.Join(", ", status.Unknown)}). Downgrading is not supported. Install the newer version again, or restore the backup made " +
                "before the upgrade (see docs/UPGRADING.md, 'Rollback').");
        if (status.IsUnrecognized)
            throw new SchemaMigrationRefusedException(
                "The configured database contains tables but no ContextIndex migration history. Use an empty database or the database of a ContextIndex installation.");
        var postgres = database.Provider == DatabaseProvider.PostgreSql;
        var mode = options.Database.Migrations.AutomaticUpgrade;
        var pending = string.Join(", ", status.Pending);
        switch (request.Owner)
        {
            case SchemaOwner.McpStdio:
                throw new SchemaMigrationRefusedException(status.IsNew
                    ? "ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database."
                    : $"The database schema is older than this ContextIndex version ({version}; pending migrations: {pending}). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.");
            case SchemaOwner.CliCommand when !status.IsNew:
                throw new SchemaMigrationRefusedException(
                    $"The database schema is older than this ContextIndex version ({version}; pending migrations: {pending}). Ordinary commands never upgrade " +
                    "an existing database: run 'contextindex migrate' (or start the web host) first.");
            case SchemaOwner.WebHost when mode == AutomaticUpgradeMode.Never:
                throw new SchemaMigrationRefusedException(
                    $"The database schema needs {(status.IsNew ? "to be created" : "an upgrade")} (pending migrations: {pending}), and automatic migrations are disabled " +
                    "(ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.");
            // An administrator who installs a new version from the application confirms the PostgreSQL backup for its first start (Updates/Install).
            case SchemaOwner.WebHost when postgres && !status.IsNew && mode == AutomaticUpgradeMode.Safe && !request.BackupConfirmed:
                throw new SchemaMigrationRefusedException(
                    $"The PostgreSQL management database needs an upgrade to this ContextIndex version ({version}; pending migrations: {pending}). ContextIndex cannot " +
                    "back up PostgreSQL itself: back up the database (pg_dump -Fc), then run 'contextindex migrate --confirm-backup' (Docker: docker compose run --rm " +
                    "--entrypoint contextindex contextindex migrate --confirm-backup), or set ContextIndex:Database:Migrations:AutomaticUpgrade=Always if backups are " +
                    "guaranteed otherwise. The previous version keeps working with the unchanged database.");
            case SchemaOwner.MigrateCommand when postgres && !status.IsNew && !request.BackupConfirmed:
                throw new SchemaMigrationRefusedException(
                    $"Pending migrations: {pending}. ContextIndex cannot back up PostgreSQL databases. Back up the management database and the project databases " +
                    "(pg_dump -Fc), then repeat with --confirm-backup.");
        }
    }
}
