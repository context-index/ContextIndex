// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Identity;
using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ContextIndex.IntegrationTests.Upgrades;

/// <summary>
/// One "process" of an installation for upgrade tests: the composed services of a data directory (SQLite, or a PostgreSQL database)
/// WITHOUT the startup check, so tests decide which schema state exists before a migrator runs.
/// </summary>
internal sealed class UpgradeTestHost : IAsyncDisposable, IDisposable
{
    private UpgradeTestHost(string dataDirectory, ServiceProvider services, string? postgres)
    {
        DataDirectory = dataDirectory;
        Services = services;
        PostgresConnectionString = postgres;
    }

    public string DataDirectory { get; }
    public ServiceProvider Services { get; }
    public string? PostgresConnectionString { get; }
    public string SqliteFile => Path.Combine(DataDirectory, "contextindex.db");
    public SchemaMigrator Migrator => Services.GetRequiredService<SchemaMigrator>();

    public static UpgradeTestHost Create(string dataDirectory, string? postgresConnectionString = null, IReadOnlyDictionary<string, string?>? settings = null,
        ContextIndexHostKind host = ContextIndexHostKind.Cli)
    {
        var values = new Dictionary<string, string?> { ["ContextIndex:DataDirectory"] = dataDirectory };
        if (postgresConnectionString is not null)
        {
            values["ContextIndex:Database:Provider"] = "PostgreSql";
            values["ContextIndex:Database:ConnectionString"] = postgresConnectionString;
        }
        if (settings is not null) foreach (var (key, value) in settings) values[key] = value;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<ContextIndexDbContext>();
        services.AddContextIndex(configuration, [new SqliteProviderModule(), new Infrastructure.PostgreSql.PostgreSqlProviderModule()], host);
        services.AddBuiltInAnalyzers();
        services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
        return new UpgradeTestHost(dataDirectory, services.BuildServiceProvider(), postgresConnectionString);
    }

    /// <summary>All migrations of this build, oldest first.</summary>
    public IReadOnlyList<string> KnownMigrations()
    {
        using var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Database.GetMigrations().ToList();
    }

    /// <summary>Migrates to exactly <paramref name="target"/> (the schema an earlier release left behind).</summary>
    public async Task MigrateToAsync(string target)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        await db.GetService<IMigrator>().MigrateAsync(target);
    }

    /// <summary>
    /// Writes data that every schema version since the first migration can hold (a user, a project with a folder, settings, an
    /// indexed document in the shared knowledge tables), with plain SQL so it does not depend on the current EF model.
    /// </summary>
    public async Task PopulateAsync()
    {
        const string sql = """
            INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled",
                "LockoutEnabled", "AccessFailedCount", "IsEnabled", "DisplayName", "CreatedAt", "SecurityStamp")
            VALUES ('u-1', 'alice', 'ALICE', {false}, {false}, {false}, {true}, 0, {true}, 'Alice', {now}, 'stamp');
            INSERT INTO ci_projects ("Id", "Name", "Enabled", "IndexingMode", "CreatedAt", "UpdatedAt") VALUES ('legacy', 'Legacy project', {true}, 'Manual', {now}, {now});
            INSERT INTO ci_settings ("Key", "Value", "UpdatedAt") VALUES ('upgrade-test', '{"kept":true}', {now});
            INSERT INTO kn_documents (project_id, source_id, source_name, path, document_key, title, kind, content, content_hash, size_bytes,
                line_count, uncommitted, scope, analyzer_fingerprint, analysis_status, indexed_at)
            VALUES ('legacy', '00000000-0000-0000-0000-000000000001', 'docs', 'readme.md', 'legacy/docs/readme.md', 'Readme', 'markdown',
                'Legacy knowledge survives upgrades.', 'h1', 34, 1, {false}, 'Local', 'f', 'ok', 1);
            """;
        var postgres = PostgresConnectionString is not null;
        var text = sql.Replace("{false}", postgres ? "false" : "0", StringComparison.Ordinal).Replace("{true}", postgres ? "true" : "1", StringComparison.Ordinal)
            // SQLite stores DateTimeOffset as binary ticks (ValueConverter); any number is a valid value for the counts below.
            .Replace("{now}", postgres ? "now()" : "638712864000000000", StringComparison.Ordinal);
        await ExecuteAsync(text);
    }

    /// <summary>Row counts of the data written by <see cref="PopulateAsync"/>.</summary>
    public async Task<(long Users, long Projects, long Settings, long Documents)> CountsAsync() =>
        (await ScalarAsync<long>("SELECT COUNT(*) FROM \"AspNetUsers\" WHERE \"UserName\" = 'alice'"),
         await ScalarAsync<long>("SELECT COUNT(*) FROM ci_projects WHERE \"Id\" = 'legacy'"),
         await ScalarAsync<long>("SELECT COUNT(*) FROM ci_settings WHERE \"Key\" = 'upgrade-test'"),
         await ScalarAsync<long>("SELECT COUNT(*) FROM kn_documents WHERE project_id = 'legacy'"));

    public async Task<IReadOnlyList<string>> AppliedMigrationsAsync()
    {
        using var scope = Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Database.GetAppliedMigrationsAsync()).ToList();
    }

    public async Task ExecuteAsync(string sql)
    {
        if (PostgresConnectionString is { } pg)
        {
            await using var connection = new NpgsqlConnection(pg);
            await connection.ExecuteAsync(sql);
            return;
        }
        await using var sqlite = new SqliteConnection($"Data Source={SqliteFile};Pooling=False");
        await sqlite.ExecuteAsync(sql);
    }

    public async Task<T> ScalarAsync<T>(string sql)
    {
        if (PostgresConnectionString is { } pg)
        {
            await using var connection = new NpgsqlConnection(pg);
            return await connection.ExecuteScalarAsync<T>(sql) ?? throw new InvalidOperationException("No value.");
        }
        await using var sqlite = new SqliteConnection($"Data Source={SqliteFile};Pooling=False");
        return await sqlite.ExecuteScalarAsync<T>(sql) ?? throw new InvalidOperationException("No value.");
    }

    public void Dispose()
    {
        Services.Dispose();
        SqliteConnection.ClearAllPools();
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }
}
