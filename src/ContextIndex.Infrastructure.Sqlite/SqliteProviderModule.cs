// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Tools;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>SQLite: default, zero-configuration local provider.</summary>
public sealed class SqliteProviderModule : IDatabaseProviderModule
{
    static SqliteProviderModule()
    {
        // The first connection string initializes Microsoft.Data.Sqlite's process-wide pool pruning timer.
        // Give it a host-independent execution context without opening a database or clearing other hosts' pools.
        using var flow = ExecutionContext.SuppressFlow();
        using var connection = new SqliteConnection("Data Source=:memory:;Pooling=False");
    }

    public DatabaseProvider Provider => DatabaseProvider.Sqlite;
    public string DisplayName => "SQLite (local file)";

    public string? DefaultConnectionString(DataPaths paths) =>
        new SqliteConnectionStringBuilder { DataSource = paths.SqliteDatabaseFile, ForeignKeys = true }.ToString();

    public void ConfigureDbContext(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseSqlite(connectionString, o => o.MigrationsAssembly(typeof(SqliteProviderModule).Assembly.GetName().Name));

    public void AddKnowledgeStore(IServiceCollection services, string connectionString)
    {
        services.AddSingleton(_ => new SqliteKnowledgeStore(connectionString));
        services.AddSingleton(sp => new Storage.SharedKnowledgeStore(sp.GetRequiredService<SqliteKnowledgeStore>(), Provider));
    }

    public IKnowledgeStore CreateKnowledgeStore(string connectionString, string? schemaConnectionString, int? maxPoolSize) =>
        new SqliteKnowledgeStore(connectionString);

    /// <summary>
    /// SQLite is built in and managed; it has no external connector. Registers the in-memory search of the embedded documentation: every
    /// host (web, command line, stdio MCP) gets it, also when projects are stored in PostgreSQL.
    /// </summary>
    public void AddProviderServices(IServiceCollection services) =>
        services.TryAddSingleton<IDocumentationSearch, Documentation.ProductDocumentation>();

    public string? DatabaseFile(string connectionString)
    {
        var source = new SqliteConnectionStringBuilder(connectionString).DataSource;
        return string.IsNullOrEmpty(source) || source == ":memory:" || source.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? null : Path.GetFullPath(source);
    }

    public void ReleasePooledConnections(string connectionString)
    {
        // The store adds foreign keys and a timeout. The provider keys native pools by the full string.
        using var store = new SqliteConnection(SqliteKnowledgeStore.ConnectionSettings(connectionString).ToString());
        SqliteConnection.ClearPool(store);
        using var connection = new SqliteConnection(connectionString);
        SqliteConnection.ClearPool(connection);
    }

    public Task<IAsyncDisposable> AcquireSchemaLockAsync(string connectionString, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var file = DatabaseFile(connectionString);
        return file is null
            ? FileSchemaLock.AcquireInProcessAsync(connectionString, timeout, cancellationToken)
            : FileSchemaLock.AcquireAsync(file + ".schema.lock", timeout, cancellationToken);
    }

    public bool CanBackUpDatabase => true;

    public async Task BackUpDatabaseAsync(string connectionString, string targetFile, CancellationToken cancellationToken)
    {
        if (File.Exists(targetFile)) throw new IOException($"The backup file {targetFile} exists already.");
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder(connectionString) { Pooling = false }.ToString());
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        // VACUUM INTO writes a transactionally consistent, compacted copy (a read transaction: concurrent readers and the WAL are fine).
        command.CommandText = "VACUUM INTO $target";
        command.Parameters.AddWithValue("$target", targetFile);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> VerifyBackupAsync(string backupFile, CancellationToken cancellationToken)
    {
        if (!File.Exists(backupFile)) throw new InvalidDataException($"The backup file {backupFile} does not exist.");
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = backupFile, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(cancellationToken);
        await using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA integrity_check";
            var result = (await check.ExecuteScalarAsync(cancellationToken))?.ToString();
            if (!string.Equals(result, "ok", StringComparison.Ordinal))
                throw new InvalidDataException($"The backup {Path.GetFileName(backupFile)} failed the SQLite integrity check: {result}");
        }
        var migrations = new List<string>();
        await using var history = connection.CreateCommand();
        history.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsHistory'";
        if (await history.ExecuteScalarAsync(cancellationToken) is null) return migrations;
        history.CommandText = "SELECT MigrationId FROM \"__EFMigrationsHistory\" ORDER BY MigrationId";
        await using var reader = await history.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) migrations.Add(reader.GetString(0));
        return migrations;
    }

    public async Task<bool> ClearStaleMigrationLockAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsLock'";
        if (await command.ExecuteScalarAsync(cancellationToken) is null) return false;
        command.CommandText = "DELETE FROM \"__EFMigrationsLock\"";
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    /// <summary>A file directly in the data directory and a few settings only (<see cref="SqliteEnteredConnectionString"/>).</summary>
    public EnteredConnectionString CheckEnteredConnectionString(string connectionString, DataPaths paths) =>
        SqliteEnteredConnectionString.Check(connectionString, paths.DataDirectory);

    /// <summary>
    /// Opens the database file and checks the SQLite version and FTS5. Only a file directly in the data directory is opened, through the
    /// string rebuilt from the checked values; anything else is refused without touching the file system.
    /// </summary>
    public async Task<(bool Success, string Message)> TestConnectionAsync(string connectionString, DataPaths paths, CancellationToken cancellationToken)
    {
        var entered = CheckEnteredConnectionString(connectionString, paths);
        if (entered.ConnectionString is not { } checkedString) return (false, entered.Refusal ?? ServiceMessages.DbSqliteFileRefused);
        try
        {
            await using var connection = new SqliteConnection(checkedString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT sqlite_version(), (SELECT COUNT(*) FROM pragma_compile_options WHERE compile_options = 'ENABLE_FTS5')";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            var version = reader.GetString(0);
            var fts5 = reader.GetInt64(1) > 0;
            return fts5 ? (true, ServiceMessages.Format(ServiceMessages.DbSqliteReady, version)) : (false, ServiceMessages.Format(ServiceMessages.DbSqliteNoFts5, version));
        }
        catch (SqliteException ex)
        {
            return (false, ServiceMessages.Format(ServiceMessages.DbSqliteCannotOpen, ex.Message));
        }
        catch (ArgumentException ex)
        {
            // Malformed connection string (e.g. an unknown keyword).
            return (false, ServiceMessages.Format(ServiceMessages.DbConnectionStringInvalid, ex.Message));
        }
    }
}

/// <summary>Used by "dotnet ef migrations add" for the SQLite migrations assembly.</summary>
public sealed class SqliteDesignTimeFactory : IDesignTimeDbContextFactory<ContextIndexDbContext>
{
    public ContextIndexDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(options, "Data Source=design-time.db");
        options.UseOpenIddict();
        options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }
}
