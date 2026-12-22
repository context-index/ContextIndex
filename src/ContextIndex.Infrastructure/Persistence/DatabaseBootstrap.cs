// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>Implemented by each database provider assembly (SQLite, PostgreSQL).</summary>
public interface IDatabaseProviderModule
{
    DatabaseProvider Provider { get; }
    string DisplayName { get; }
    /// <summary>Default connection string when none is configured (SQLite: file in the data directory).</summary>
    string? DefaultConnectionString(DataPaths paths);
    void ConfigureDbContext(DbContextOptionsBuilder builder, string connectionString);
    /// <summary>Registers the knowledge store of the management database's shared knowledge tables (<see cref="Storage.SharedKnowledgeStore"/>).</summary>
    void AddKnowledgeStore(IServiceCollection services, string connectionString);
    /// <summary>Opens a project knowledge database (dedicated per project).</summary>
    Core.Storage.IKnowledgeStore CreateKnowledgeStore(string connectionString, string? schemaConnectionString, int? maxPoolSize);
    /// <summary>Provider services such as the external database connector (PostgreSQL).</summary>
    void AddProviderServices(IServiceCollection services);
    /// <summary>
    /// Validates that the server is reachable and has the required extensions. The string is checked with
    /// <see cref="CheckEnteredConnectionString"/> (SQLite: only a file directly in the data directory of <paramref name="paths"/>;
    /// PostgreSQL: one host and the documented keywords) and only the rebuilt string is opened; a refused string is reported, never opened.
    /// </summary>
    Task<(bool Success, string Message)> TestConnectionAsync(string connectionString, DataPaths paths, CancellationToken cancellationToken);

    /// <summary>
    /// The database creation privileges of the connection string's role (PostgreSQL: <c>rolcreatedb</c> and <c>rolsuper</c> of
    /// <c>pg_roles</c>, read-only), or null when the provider has no such privilege (SQLite) or the server cannot be reached.
    /// </summary>
    Task<DatabaseRolePrivileges?> GetRolePrivilegesAsync(string connectionString, CancellationToken cancellationToken) =>
        Task.FromResult<DatabaseRolePrivileges?>(null);

    /// <summary>
    /// Read-only facts about the server for the pgvector setup guide (version, operating system, superuser, pgvector status and
    /// template1), or null when the provider has no server (SQLite) or the server cannot be reached.
    /// </summary>
    Task<Storage.PostgresSetupFacts?> GetSetupFactsAsync(string connectionString, CancellationToken cancellationToken) =>
        Task.FromResult<Storage.PostgresSetupFacts?>(null);

    /// <summary>
    /// Serializes schema changes of the management database across processes and machines (SQLite: an exclusive lock file
    /// next to the database file; PostgreSQL: a session advisory lock). Throws <see cref="TimeoutException"/> after
    /// <paramref name="timeout"/>. Disposing releases the lock; the operating system / server releases it when the process dies.
    /// </summary>
    Task<IAsyncDisposable> AcquireSchemaLockAsync(string connectionString, TimeSpan timeout, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{DisplayName} does not support schema locks.");

    /// <summary>True when the provider can copy the database itself (SQLite). PostgreSQL databases need <c>pg_dump</c> by an operator.</summary>
    bool CanBackUpDatabase => false;

    /// <summary>The database file (SQLite), or null for server databases.</summary>
    string? DatabaseFile(string connectionString) => null;

    /// <summary>
    /// Closes the idle connections for this database connection string, so its
    /// database file can be deleted; connections in use are closed when they are returned. No-op for server databases.
    /// </summary>
    void ReleasePooledConnections(string connectionString)
    {
    }

    /// <summary>Writes a transactionally consistent copy of the database to <paramref name="targetFile"/> (SQLite: VACUUM INTO).</summary>
    Task BackUpDatabaseAsync(string connectionString, string targetFile, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{DisplayName} databases cannot be backed up by ContextIndex.");

    /// <summary>Checks a backup copy: integrity check and the migrations recorded in it. Returns the applied migrations.</summary>
    Task<IReadOnlyList<string>> VerifyBackupAsync(string backupFile, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{DisplayName} databases cannot be backed up by ContextIndex.");

    /// <summary>
    /// Removes a migration lock that EF Core left behind when a migration process was killed (SQLite keeps it in the table
    /// <c>__EFMigrationsLock</c>). Only called while <see cref="AcquireSchemaLockAsync"/> is held, so no live migration owns it.
    /// Returns true when a stale lock was removed.
    /// </summary>
    Task<bool> ClearStaleMigrationLockAsync(string connectionString, CancellationToken cancellationToken) => Task.FromResult(false);

    /// <summary>
    /// Checks a connection string an administrator entered for the management database (Administration → Database, its HTTP API and
    /// CLI) before it is tested or saved: the accepted string is rebuilt from the checked values, a refused one carries the reason (a
    /// service message). SQLite accepts only a file directly in the data directory and a few settings, PostgreSQL one host and the
    /// documented keywords; other providers: unchanged.
    /// </summary>
    EnteredConnectionString CheckEnteredConnectionString(string connectionString, DataPaths paths) => EnteredConnectionString.Accepted(connectionString);
}

/// <summary>The result of <see cref="IDatabaseProviderModule.CheckEnteredConnectionString"/>: the string to use, or why it was refused.</summary>
public sealed record EnteredConnectionString(string? ConnectionString, string? Refusal)
{
    public static EnteredConnectionString Accepted(string connectionString) => new(connectionString, null);
    public static EnteredConnectionString Refused(string reason) => new(null, reason);
}

/// <summary>Database creation privileges of a database role.</summary>
public sealed record DatabaseRolePrivileges(string Role, bool CreateDatabase, bool Superuser)
{
    /// <summary>The role may create databases (each project can get its own PostgreSQL database).</summary>
    public bool CanCreateDatabases => CreateDatabase || Superuser;
}

public sealed record EffectiveDatabase(DatabaseProvider Provider, string ConnectionString, string Source, bool LockedByConfiguration);

public sealed record DatabaseSelection(DatabaseProvider Provider, string? ProtectedConnectionString, DateTimeOffset SavedAt, string? SavedBy);

/// <summary>
/// Determines which database to use before the service container is built. Precedence: explicit configuration
/// (appsettings/environment) → the administrator's selection in <c>data/database.json</c> → SQLite default.
/// Switching providers takes effect after a restart and does NOT migrate indexed data (re-index instead).
/// </summary>
public static class DatabaseBootstrap
{
    private const string Purpose = "ContextIndex.DatabaseSelection.v1";

    /// <summary>The installation's key ring (same location and key encryption at rest as the hosts).</summary>
    public static IDataProtectionProvider CreateProtectionProvider(DataPaths paths, Configuration.DataProtectionOptions? protection = null) =>
        DataProtectionProvider.Create(new DirectoryInfo(paths.KeysDirectory), b => b.UseContextIndexKeyRing(paths.KeysDirectory, protection));

    public static EffectiveDatabase Resolve(ContextIndexOptions options, bool providerConfigured, DataPaths paths, IReadOnlyList<IDatabaseProviderModule> modules)
    {
        if (providerConfigured || !string.IsNullOrWhiteSpace(options.Database.ConnectionString))
        {
            var module = Module(modules, options.Database.Provider);
            var cs = options.Database.ConnectionString ?? module.DefaultConnectionString(paths)
                ?? throw new InvalidOperationException($"A connection string is required for {module.DisplayName} (ContextIndex__Database__ConnectionString).");
            return new EffectiveDatabase(options.Database.Provider, cs, "configuration", true);
        }
        var selection = ReadSelection(paths);
        if (selection is not null)
        {
            var module = Module(modules, selection.Provider);
            var cs = selection.ProtectedConnectionString is null ? module.DefaultConnectionString(paths)
                : CreateProtectionProvider(paths, options.DataProtection).CreateProtector(Purpose).Unprotect(selection.ProtectedConnectionString);
            if (cs is not null) return new EffectiveDatabase(selection.Provider, cs, "database.json", false);
        }
        var sqlite = Module(modules, DatabaseProvider.Sqlite);
        return new EffectiveDatabase(DatabaseProvider.Sqlite, sqlite.DefaultConnectionString(paths)!, "default", false);
    }

    public static DatabaseSelection? ReadSelection(DataPaths paths)
    {
        if (!File.Exists(paths.DatabaseBootstrapFile)) return null;
        return JsonSerializer.Deserialize<DatabaseSelection>(File.ReadAllText(paths.DatabaseBootstrapFile));
    }

    /// <summary>Persists the administrator's provider choice (connection string encrypted at rest). Requires a restart.</summary>
    public static void SaveSelection(DataPaths paths, DatabaseProvider provider, string? connectionString, string? savedBy,
        Configuration.DataProtectionOptions? protection = null)
    {
        var protectedCs = string.IsNullOrWhiteSpace(connectionString) ? null
            : CreateProtectionProvider(paths, protection).CreateProtector(Purpose).Protect(connectionString);
        var json = JsonSerializer.Serialize(new DatabaseSelection(provider, protectedCs, DateTimeOffset.UtcNow, savedBy), new JsonSerializerOptions { WriteIndented = true });
        var temp = paths.DatabaseBootstrapFile + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, paths.DatabaseBootstrapFile, overwrite: true);
    }

    public static IDatabaseProviderModule Module(IReadOnlyList<IDatabaseProviderModule> modules, DatabaseProvider provider) =>
        modules.FirstOrDefault(m => m.Provider == provider)
        ?? throw new InvalidOperationException($"The database provider '{provider}' is not available in this build.");

    /// <summary>Removes the password from a connection string for display.</summary>
    public static string Redact(string connectionString)
    {
        var parts = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(';', parts.Select(p =>
        {
            var idx = p.IndexOf('=');
            if (idx < 0) return p;
            var key = p[..idx].Trim();
            return key.Equals("password", StringComparison.OrdinalIgnoreCase) || key.Equals("pwd", StringComparison.OrdinalIgnoreCase)
                ? key + "=*****" : p;
        }));
    }
}
