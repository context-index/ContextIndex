// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Storage;
using Dapper;
using Npgsql;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>
/// Version check and upgrades of PostgreSQL knowledge databases (<c>kn_meta.schema_version</c>). Same rules as SQLite, except that
/// ContextIndex cannot back up a PostgreSQL database: an older schema is upgraded only with
/// <see cref="KnowledgeSchemaPolicy.AllowUpgradeWithoutBackup"/> (operator-confirmed backup), unless every pending step is one that cannot
/// lose data (<see cref="KnowledgeSchemaStep.RequiresBackup"/> false: indexes only). Upgrades run in one transaction under
/// a transaction-level advisory lock, so concurrent processes serialize and an interrupted upgrade leaves the old version intact.
/// </summary>
public sealed class PostgresKnowledgeSchemaManager
{
    /// <summary>Advisory lock key of knowledge schema upgrades ("CIXKNOWL").</summary>
    internal const long LockKey = 0x4349_584B_4E4F_574C;

    public PostgresKnowledgeSchemaManager(IReadOnlyList<KnowledgeSchemaStep> steps)
    {
        for (var i = 0; i < steps.Count; i++)
            if (steps[i].FromVersion != i + 1) throw new ArgumentException("Knowledge schema steps must be contiguous, starting at version 1.", nameof(steps));
        Steps = steps;
    }

    public static PostgresKnowledgeSchemaManager Default { get; } = new(PostgresKnowledgeSchema.Steps);

    public IReadOnlyList<KnowledgeSchemaStep> Steps { get; }
    public int CurrentVersion => 1 + Steps.Count;

    public async Task EnsureAsync(NpgsqlDataSource schemaSource, string label, KnowledgeSchemaPolicy policy, CancellationToken cancellationToken)
    {
        await using var connection = await schemaSource.OpenConnectionAsync(cancellationToken);
        var version = await ClassifyAsync(connection, null, label, cancellationToken);
        if (version is null or 1)
        {
            // New, partially created or version-1 database: the frozen version-1 DDL is idempotent and repairs missing objects.
            await using (var command = new NpgsqlCommand(PostgresKnowledgeSchema.V1, connection)) await command.ExecuteNonQueryAsync(cancellationToken);
            if (version is null && Steps.Count > 0)
            {
                await ApplyStepsAsync(connection, label, cancellationToken);
                return;
            }
            version = 1;
        }
        if (version == CurrentVersion) return;
        if (!policy.AllowUpgrade) throw new KnowledgeSchemaException(KnowledgeSchemaMessages.UpgradeNotAllowed(label, version.Value, CurrentVersion));
        // Steps that cannot lose data (indexes only) need no backup; any other pending step needs the operator's confirmation.
        var needsBackup = Steps.Skip(version.Value - 1).Any(s => s.RequiresBackup);
        if (needsBackup && !policy.AllowUpgradeWithoutBackup) throw new KnowledgeSchemaException(KnowledgeSchemaMessages.UpgradeNeedsBackup(label, version.Value, CurrentVersion));
        await ApplyStepsAsync(connection, label, cancellationToken);
    }

    private async Task<int?> ClassifyAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string label, CancellationToken cancellationToken)
    {
        var meta = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT to_regclass('kn_meta') IS NOT NULL", transaction: transaction, cancellationToken: cancellationToken));
        if (!meta)
        {
            var documents = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT to_regclass('kn_documents') IS NOT NULL", transaction: transaction, cancellationToken: cancellationToken));
            return documents ? 1 : null;
        }
        var raw = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT value FROM kn_meta WHERE key = 'schema_version'", transaction: transaction, cancellationToken: cancellationToken));
        if (raw is null) return 1;
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new KnowledgeSchemaException(KnowledgeSchemaMessages.Invalid(label, raw));
        if (version > CurrentVersion) throw new KnowledgeSchemaException(KnowledgeSchemaMessages.Newer(label, version, CurrentVersion));
        return version;
    }

    private async Task ApplyStepsAsync(NpgsqlConnection connection, string label, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(@key)", new { key = LockKey }, transaction, cancellationToken: cancellationToken));
            // Re-read under the lock: another process may have upgraded the database meanwhile.
            var version = await ClassifyAsync(connection, transaction, label, cancellationToken) ?? 1;
            for (; version < CurrentVersion; version++)
                await connection.ExecuteAsync(new CommandDefinition(Steps[version - 1].Sql, transaction: transaction, cancellationToken: cancellationToken));
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO kn_meta(key, value) VALUES ('schema_version', @value) ON CONFLICT (key) DO UPDATE SET value = excluded.value",
                new { value = CurrentVersion.ToString(CultureInfo.InvariantCulture) }, transaction, cancellationToken: cancellationToken));
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not KnowledgeSchemaException)
        {
            throw new KnowledgeSchemaException($"Upgrading the knowledge database {label} failed ({ex.GetType().Name}); it was left at its previous schema version.");
        }
    }
}
