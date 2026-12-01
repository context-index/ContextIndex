// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using Dapper;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>
/// Version check and upgrades of SQLite knowledge databases (<c>kn_meta.schema_version</c>):
/// <list type="bullet">
/// <item>new database: the version-1 schema is created and the steps are applied (nothing to back up);</item>
/// <item>partially created version-1 schema (interrupted creation): repaired with the idempotent version-1 DDL;</item>
/// <item>newer version than this build, or invalid version metadata: refused (<see cref="KnowledgeSchemaException"/>), nothing is changed;</item>
/// <item>older version: upgraded only when the policy allows it, under a lock file next to the database, after a verified
/// VACUUM INTO backup (<c>&lt;directory&gt;/backups/</c>; skipped when every pending step only records the version), in one transaction
/// (an interrupted upgrade leaves the old version intact).</item>
/// </list>
/// </summary>
public sealed class SqliteKnowledgeSchemaManager
{
    public SqliteKnowledgeSchemaManager(IReadOnlyList<KnowledgeSchemaStep> steps)
    {
        for (var i = 0; i < steps.Count; i++)
            if (steps[i].FromVersion != i + 1) throw new ArgumentException("Knowledge schema steps must be contiguous, starting at version 1.", nameof(steps));
        Steps = steps;
    }

    public static SqliteKnowledgeSchemaManager Default { get; } = new(SqliteKnowledgeSchema.Steps);

    public IReadOnlyList<KnowledgeSchemaStep> Steps { get; }
    public int CurrentVersion => 1 + Steps.Count;

    /// <summary>Optional hook for tests: runs inside the upgrade transaction after the steps, before the commit.</summary>
    internal Action? BeforeCommitForTesting { get; set; }

    /// <summary>Reads the schema version: null for a database without knowledge tables (new).</summary>
    public static async Task<(bool Exists, string? Raw)> ReadVersionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var meta = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'kn_meta'", cancellationToken: cancellationToken));
        var documents = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'kn_documents'", cancellationToken: cancellationToken));
        if (meta == 0) return (documents > 0, null);
        var raw = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT value FROM kn_meta WHERE key = 'schema_version'", cancellationToken: cancellationToken));
        return (true, raw);
    }

    public async Task EnsureAsync(string connectionString, string? databaseFile, KnowledgeSchemaPolicy policy, CancellationToken cancellationToken)
    {
        var label = databaseFile is null ? "(in memory)" : Path.GetFileName(databaseFile);
        await using (var connection = new SqliteConnection(connectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition("PRAGMA journal_mode=WAL;", cancellationToken: cancellationToken));
            var version = await ClassifyAsync(connection, label, cancellationToken);
            if (version is null or 1)
            {
                // New, partially created or version-1 database: the frozen version-1 DDL is idempotent and repairs missing objects.
                await connection.ExecuteAsync(new CommandDefinition(SqliteKnowledgeSchema.V1, cancellationToken: cancellationToken));
                if (version is null && Steps.Count > 0)
                {
                    // A new database has nothing to lose: apply the steps without a backup.
                    await ApplyStepsAsync(connection, 1, label, cancellationToken);
                    return;
                }
                version = 1;
            }
            if (version == CurrentVersion) return;
            if (!policy.AllowUpgrade) throw new KnowledgeSchemaException(KnowledgeSchemaMessages.UpgradeNotAllowed(label, version.Value, CurrentVersion));
        }

        // Upgrade an existing database: lock, re-check, back up, upgrade in one transaction.
        var lockKey = databaseFile is null ? null : databaseFile + ".schema.lock";
        await using var schemaLock = lockKey is null
            ? await FileSchemaLock.AcquireInProcessAsync(connectionString, TimeSpan.FromMinutes(2), cancellationToken)
            : await FileSchemaLock.AcquireAsync(lockKey, TimeSpan.FromMinutes(2), cancellationToken);
        await using var upgrade = new SqliteConnection(connectionString);
        await upgrade.OpenAsync(cancellationToken);
        var current = await ClassifyAsync(upgrade, label, cancellationToken) ?? 1;
        if (current == CurrentVersion) return;
        // Steps that only record a new version modify nothing a backup would protect.
        var needsBackup = Steps.Skip(current - 1).Any(s => s.RequiresBackup);
        if (databaseFile is not null && needsBackup) await BackUpAsync(upgrade, databaseFile, current, cancellationToken);
        await ApplyStepsAsync(upgrade, current, label, cancellationToken);
    }

    /// <summary>The version of an existing knowledge schema, null for a new database; throws for newer or invalid versions.</summary>
    private async Task<int?> ClassifyAsync(SqliteConnection connection, string label, CancellationToken cancellationToken)
    {
        var (exists, raw) = await ReadVersionAsync(connection, cancellationToken);
        if (!exists) return null;
        // kn_meta is created last by the version-1 DDL: tables without it are an interrupted creation of version 1.
        if (raw is null) return 1;
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new KnowledgeSchemaException(KnowledgeSchemaMessages.Invalid(label, raw));
        if (version > CurrentVersion) throw new KnowledgeSchemaException(KnowledgeSchemaMessages.Newer(label, version, CurrentVersion));
        return version;
    }

    private async Task ApplyStepsAsync(SqliteConnection connection, int fromVersion, string label, CancellationToken cancellationToken)
    {
        // BEGIN IMMEDIATE takes the write lock first, so a concurrent writer cannot interleave with the upgrade.
        await connection.ExecuteAsync(new CommandDefinition("BEGIN IMMEDIATE", cancellationToken: cancellationToken));
        try
        {
            var raw = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                "SELECT value FROM kn_meta WHERE key = 'schema_version'", cancellationToken: cancellationToken));
            var version = int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : fromVersion;
            for (; version < CurrentVersion; version++)
                await connection.ExecuteAsync(new CommandDefinition(Steps[version - 1].Sql, cancellationToken: cancellationToken));
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO kn_meta(key, value) VALUES ('schema_version', @value) ON CONFLICT(key) DO UPDATE SET value = excluded.value",
                new { value = CurrentVersion.ToString(CultureInfo.InvariantCulture) }, cancellationToken: cancellationToken));
            BeforeCommitForTesting?.Invoke();
            await connection.ExecuteAsync(new CommandDefinition("COMMIT", cancellationToken: CancellationToken.None));
        }
        catch (Exception ex)
        {
            await connection.ExecuteAsync(new CommandDefinition("ROLLBACK", cancellationToken: CancellationToken.None));
            if (ex is OperationCanceledException) throw;
            throw new KnowledgeSchemaException($"Upgrading the knowledge database {label} failed ({ex.GetType().Name}); it was left at its previous schema version.");
        }
    }

    private static async Task BackUpAsync(SqliteConnection connection, string databaseFile, int version, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetDirectoryName(databaseFile)!, "backups");
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(databaseFile)}.v{version}.{DateTimeOffset.UtcNow:yyyyMMdd'T'HHmmss'Z'}.db");
        for (var i = 2; File.Exists(target); i++) target = Path.ChangeExtension(target, null) + $"-{i}.db";
        await connection.ExecuteAsync(new CommandDefinition("VACUUM INTO @target", new { target }, cancellationToken: cancellationToken));
        await using var check = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = target, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await check.OpenAsync(cancellationToken);
        var result = await check.ExecuteScalarAsync<string>(new CommandDefinition("PRAGMA integrity_check", cancellationToken: cancellationToken));
        var copied = await check.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT value FROM kn_meta WHERE key = 'schema_version'", cancellationToken: cancellationToken));
        if (result != "ok" || copied != version.ToString(CultureInfo.InvariantCulture))
            throw new KnowledgeSchemaException($"The backup of {Path.GetFileName(databaseFile)} could not be verified; the database was not upgraded.");
    }
}
