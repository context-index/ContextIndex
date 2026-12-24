// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.InteropServices;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Cli;

/// <summary>Version, schema migration and backup commands (docs/UPGRADING.md).</summary>
public static class AdminCommands
{
    public static int PrintVersion(TextWriter output, bool verbose)
    {
        var build = ProductInfo.Current;
        if (!verbose)
        {
            output.WriteLine(build.Version);
            return 0;
        }
        output.WriteLine(build.Describe());
        output.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription} ({ProductInfo.RuntimeIdentifier})");
        output.WriteLine($"Plugin API: {Core.Plugins.PluginSdk.ApiVersion}");
        return 0;
    }

    /// <summary><c>migrate status</c>, or <c>migrate [--confirm-backup] [--skip-backup]</c>.</summary>
    public static async Task<int> MigrateAsync(IServiceProvider services, ParsedCommand parsed)
    {
        var migrator = services.GetRequiredService<SchemaMigrator>();
        if (parsed.Arguments.FirstOrDefault() == "status" || parsed.Has("status")) return await StatusAsync(services, migrator);
        var initializer = services.GetRequiredService<DatabaseInitializer>();
        var request = new MigrationRequest(SchemaOwner.MigrateCommand, BackupConfirmed: parsed.Has("confirm-backup"), SkipBackup: parsed.Has("skip-backup"));
        var result = await initializer.InitializeAsync(SchemaOwner.MigrateCommand, CancellationToken.None, request);
        if (result.Backup is { } backup) Console.WriteLine($"Verified backup: {backup.Directory}");
        foreach (var warning in result.Warnings) Console.Error.WriteLine("warning: " + warning);
        Console.WriteLine(result.AppliedNow.Count == 0
            ? "The management database is up to date."
            : $"Applied {result.AppliedNow.Count} migration(s): {string.Join(", ", result.AppliedNow)}");

        // Project knowledge databases: checked, and upgraded where needed (SQLite with a verified backup of each file).
        var policy = new KnowledgeSchemaPolicy(AllowUpgrade: true, AllowUpgradeWithoutBackup: request.BackupConfirmed);
        var failures = 0;
        foreach (var (row, message) in await UpgradeProjectDatabasesAsync(services, policy))
        {
            if (message is null) continue;
            failures++;
            Console.Error.WriteLine($"error: project '{row.ProjectId}' ({row.Provider}): {message}");
        }
        if (failures > 0)
        {
            Console.Error.WriteLine($"{failures} project database(s) could not be checked or upgraded; the projects stay unavailable until this is fixed.");
            return 1;
        }
        Console.WriteLine("All project databases are at knowledge schema version " + KnowledgeSchemaVersion.Current + ".");
        return 0;
    }

    private static async Task<int> StatusAsync(IServiceProvider services, SchemaMigrator migrator)
    {
        var status = await migrator.GetStatusAsync(CancellationToken.None);
        Console.WriteLine($"ContextIndex {ProductInfo.Current.Version}");
        Console.WriteLine($"Management database ({status.Provider}): {(status.IsNew ? "new (not initialized)" : status.IsNewer ? "NEWER than this version" : status.IsUpToDate ? "up to date" : "upgrade required")}");
        Console.WriteLine($"  applied migrations: {status.Applied.Count}, latest known: {status.LatestKnown}");
        if (status.Pending.Count > 0) Console.WriteLine("  pending: " + string.Join(", ", status.Pending));
        if (status.Unknown.Count > 0) Console.WriteLine("  unknown (from a newer version): " + string.Join(", ", status.Unknown));
        if (status.IsUpToDate)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var rows = await db.ProjectDatabases.AsNoTracking().Where(d => d.State == ProjectDatabaseStates.Active).OrderBy(d => d.ProjectId).ToListAsync();
            Console.WriteLine($"Project databases: {rows.Count} active, knowledge schema version of this build: {KnowledgeSchemaVersion.Current}");
            foreach (var row in rows.Where(r => r.SchemaVersion != KnowledgeSchemaVersion.Current))
                Console.WriteLine($"  {row.ProjectId} ({row.Provider}): recorded schema version {row.SchemaVersion}");
        }
        return status.IsNewer ? 2 : 0;
    }

    private static async Task<List<(ProjectDatabase Row, string? Error)>> UpgradeProjectDatabasesAsync(IServiceProvider services, KnowledgeSchemaPolicy policy)
    {
        var results = new List<(ProjectDatabase, string?)>();
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var locator = services.GetRequiredService<ProjectDatabaseLocator>();
        var rows = await db.ProjectDatabases.Where(d => d.State == ProjectDatabaseStates.Active).OrderBy(d => d.ProjectId).ToListAsync();
        foreach (var row in rows)
        {
            try
            {
                await using var store = await locator.CreateStoreAsync(row, CancellationToken.None);
                await store.EnsureSchemaAsync(policy, CancellationToken.None);
                if (row.SchemaVersion != KnowledgeSchemaVersion.Current)
                {
                    row.SchemaVersion = KnowledgeSchemaVersion.Current;
                    await db.SaveChangesAsync();
                }
                results.Add((row, null));
            }
            catch (Exception ex) when (ex is KnowledgeSchemaException or ProjectStorageUnavailableException or InvalidOperationException or IOException
                                           or System.Data.Common.DbException or TimeoutException)
            {
                results.Add((row, ex.Message));
            }
        }
        return results;
    }

    /// <summary><c>backup [--output dir] [--management-only]</c> or <c>backup verify &lt;dir&gt;</c>.</summary>
    public static async Task<int> BackupAsync(IServiceProvider services, ParsedCommand parsed)
    {
        var backups = services.GetRequiredService<InstallationBackupService>();
        if (parsed.Arguments.FirstOrDefault() == "verify")
        {
            var directory = parsed.Arguments.ElementAtOrDefault(1) ?? throw new ArgumentException("Usage: contextindex backup verify <backup-directory>");
            var manifest = await backups.VerifyAsync(Path.GetFullPath(directory), CancellationToken.None);
            Console.WriteLine($"Backup verified: {manifest.Files.Count} file(s), created {manifest.CreatedAt:u} by ContextIndex {manifest.ProductVersion} ({manifest.Reason}).");
            foreach (var note in manifest.Notes) Console.WriteLine("note: " + note);
            return 0;
        }
        var migrator = services.GetRequiredService<SchemaMigrator>();
        var status = await migrator.GetStatusAsync(CancellationToken.None);
        var projectFiles = new List<string>();
        if (!parsed.Has("management-only"))
        {
            var directory = services.GetRequiredService<ProjectDatabaseLocator>().SqliteDirectory;
            if (Directory.Exists(directory)) projectFiles.AddRange(Directory.EnumerateFiles(directory, "*.db", SearchOption.TopDirectoryOnly)
                .Where(f => !Infrastructure.Storage.EngineIndex.EngineIndexFiles.IsEngineFile(f))); // derived data: rebuilt from the project database
        }
        var options = services.GetRequiredService<ContextIndexOptions>();
        if (parsed.Value("output") is { } output) options.Database.Migrations.BackupDirectory = output;
        var result = await backups.CreateAsync("manual", status.Applied, projectFiles, CancellationToken.None);
        await AuditBackupAsync(services, result);
        Console.WriteLine($"Backup created and verified: {result.Directory}");
        Console.WriteLine($"  {result.Manifest.Files.Count} file(s); management database included: {(result.Manifest.IncludesManagementDatabase ? "yes" : "no")}; " +
                          $"SQLite project databases: {projectFiles.Count}");
        foreach (var note in result.Manifest.Notes) Console.WriteLine("note: " + note);
        Console.WriteLine("The backup contains the Data Protection key ring (secrets): store it as securely as the data directory.");
        return 0;
    }

    /// <summary>Audits a manual backup (cli:&lt;user&gt;); a database that cannot record it (older schema) only gets a warning.</summary>
    private static async Task AuditBackupAsync(IServiceProvider services, BackupResult result)
    {
        try
        {
            using var scope = services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<Core.Auditing.IAuditLog>().WriteAsync(new Core.Auditing.AuditEvent
            {
                Action = "backup.created", Target = Path.GetFileName(result.Directory),
                Details = $"reason: {result.Manifest.Reason}; files: {result.Manifest.Files.Count}; directory: {result.Directory}",
            });
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            Console.Error.WriteLine("warning: the backup could not be recorded in the audit log: " + ex.Message);
        }
    }
}
