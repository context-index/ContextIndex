// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Engine.Storage;
using ContextIndex.Engine.Store.PostgreSql;
using ContextIndex.Engine.Store.Sqlite;
using ContextIndex.Engine.Testing;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using ContextIndex.IntegrationTests.PostgreSql;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace ContextIndex.IntegrationTests.EngineIndex;

/// <summary>The engine's search index stores exactly as the product creates them: files beside a SQLite project database.</summary>
public sealed class EngineIndexSqliteFactory : IStoreFactory
{
    private readonly string directory = Directory.CreateTempSubdirectory("contextindex-engine-index-").FullName;
    private readonly string database;
    private readonly SqliteKnowledgeStore knowledge;

    public EngineIndexSqliteFactory()
    {
        database = Path.Combine(directory, "alpha-3f2a9c1b.db");
        knowledge = new SqliteKnowledgeStore($"Data Source={database}");
    }

    internal static string BuildOf(string storage) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(storage)))[..EngineIndexBuild.Length];

    public IndexStoreBase Create(string storage) => knowledge.CreateEngineStore(BuildOf(storage));

    public async ValueTask<bool> MarkSchemaOutdatedAsync(string storage, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = EngineIndexFiles.FileOf(database, BuildOf(storage)), Pooling = false }.ToString());
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        // -1, never SchemaVersion - 1: the engine can upgrade some older, still-convertible schema versions in place
        // (SqliteSchema.UpdateIfOlderAsync), so "current minus one" can land exactly on a version that is no longer
        // truly outdated. -1 can never coincide with a real, convertible version (the engine's own contract tests use
        // the same convention).
        command.CommandText = "PRAGMA user_version = -1;";
        await command.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        await knowledge.DisposeAsync();
        SqliteConnection.ClearAllPools();
        TestPaths.TryDeleteDirectory(directory);
    }
}

/// <summary>The same for PostgreSQL: schemas of the project database. Skipped without <c>CONTEXTINDEX_TEST_POSTGRES</c>.</summary>
public sealed class EngineIndexPostgresFactory : IStoreFactory
{
    private readonly Lock gate = new();
    private string? database;
    private PostgresKnowledgeStore? knowledge;

    public IndexStoreBase Create(string storage)
    {
        Assert.SkipUnless(PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
        lock (gate)
        {
            if (knowledge is null)
            {
                var server = PostgresTestDatabase.ServerConnectionString!;
                database = Task.Run(() => PostgresTestServer.CreateDatabaseAsync(server, "engine")).GetAwaiter().GetResult();
                knowledge = new PostgresKnowledgeStore(new NpgsqlConnectionStringBuilder(server) { Database = database }.ToString());
                // Enables pgvector.
                Task.Run(() => knowledge.InitializeAsync(CancellationToken.None)).GetAwaiter().GetResult();
            }
            return knowledge.CreateEngineStore(EngineIndexSqliteFactory.BuildOf(storage));
        }
    }

    public async ValueTask<bool> MarkSchemaOutdatedAsync(string storage, CancellationToken cancellationToken)
    {
        await using var source = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(PostgresTestDatabase.ServerConnectionString!) { Database = database }.ToString());
        await using var command = source.CreateCommand(
            $"UPDATE engine_{EngineIndexSqliteFactory.BuildOf(storage)}.store_props SET value = '{PostgreSqlIndexStore.SchemaVersion - 1}' WHERE name = 'schema_version'");
        await command.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (knowledge is not null) await knowledge.DisposeAsync();
        if (database is not null) await PostgresTestServer.DropDatabaseAsync(PostgresTestDatabase.ServerConnectionString!, database);
    }
}

public sealed class EngineIndexSqliteRequiredContractTests : RequiredStoreContractTests<EngineIndexSqliteFactory>;

[Collection(Modules.PerformanceCollection.Name)]
public sealed class EngineIndexSqliteOptionalContractTests : OptionalStoreContractTests<EngineIndexSqliteFactory>;

public sealed class EngineIndexSqliteFactContractTests : FactStoreContractTests<EngineIndexSqliteFactory>;

public sealed class EngineIndexPostgresRequiredContractTests : RequiredStoreContractTests<EngineIndexPostgresFactory>;

[Collection(Modules.PerformanceCollection.Name)]
public sealed class EngineIndexPostgresOptionalContractTests : OptionalStoreContractTests<EngineIndexPostgresFactory>;

public sealed class EngineIndexPostgresFactContractTests : FactStoreContractTests<EngineIndexPostgresFactory>;
