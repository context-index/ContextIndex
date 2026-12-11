// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>
/// Startup check of the databases: management schema (<see cref="SchemaMigrator"/>, with the owner's migration rights), the
/// knowledge schema of the shared tables, and the role seed. Project databases are checked when they are first opened.
/// </summary>
public sealed class DatabaseInitializer(IServiceScopeFactory scopeFactory, SchemaMigrator migrator, ILogger<DatabaseInitializer> logger)
{
    /// <summary>Web host semantics (creates new databases, upgrades per <c>AutomaticUpgradeMode</c>).</summary>
    public Task InitializeAsync(CancellationToken cancellationToken) => InitializeAsync(SchemaOwner.WebHost, cancellationToken);

    public async Task<MigrationResult> InitializeAsync(SchemaOwner owner, CancellationToken cancellationToken, MigrationRequest? request = null)
    {
        var result = await migrator.EnsureAsync(request ?? new MigrationRequest(owner), cancellationToken);
        if (owner == SchemaOwner.WebHost && result.AppliedNow.Count == 0)
            Core.Diagnostics.ProductMetrics.Migrations(0, 0, success: true);
        foreach (var warning in result.Warnings) logger.LogWarning("{Warning}", warning);
        using var scope = scopeFactory.CreateScope();
        var policy = owner == SchemaOwner.MigrateCommand
            ? new KnowledgeSchemaPolicy(AllowUpgrade: true, AllowUpgradeWithoutBackup: request?.BackupConfirmed == true)
            : scope.ServiceProvider.GetService<KnowledgeSchemaPolicy>() ?? KnowledgeSchemaPolicy.NoUpgrades;
        await scope.ServiceProvider.GetRequiredService<IKnowledgeSchemaInitializer>().EnsureSchemaAsync(policy, cancellationToken);
        if (owner == SchemaOwner.McpStdio) return result;
        await AuditAsync(scope, result);
        var setup = scope.ServiceProvider.GetService<SetupService>();
        if (setup is not null)
        {
            // The first-run setup token is shown by the web host once it listens (SetupTokenAnnouncer) and by `contextindex setup-token --new`.
            await setup.EnsureRolesAsync();
        }
        return result;
    }

    /// <summary>Audits a schema upgrade (or the creation of a new database) and the backup made before it; never fails the startup.</summary>
    private async Task AuditAsync(IServiceScope scope, MigrationResult result)
    {
        if (result.AppliedNow.Count == 0 && result.Backup is null) return;
        if (scope.ServiceProvider.GetService<Core.Auditing.IAuditLog>() is not { } audit) return;
        try
        {
            if (result.Backup is { } backup)
                await audit.WriteAsync(new Core.Auditing.AuditEvent
                {
                    Action = "backup.created", Target = Path.GetFileName(backup.Directory),
                    Details = $"reason: {backup.Manifest.Reason}; files: {backup.Manifest.Files.Count}; directory: {backup.Directory}",
                }, CancellationToken.None);
            // A new database is not an upgrade (the first-run setup that follows is audited).
            if (result.AppliedNow.Count > 0 && !result.Before.IsNew)
                await audit.WriteAsync(new Core.Auditing.AuditEvent
                {
                    Action = "database.schema-upgraded", Target = result.Before.Provider.ToString(),
                    Details = $"migrations: {result.AppliedNow.Count}; latest: {result.AppliedNow[^1]}",
                }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The schema upgrade could not be audited");
        }
    }
}
