// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.CompilerServices;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// A fresh, empty PostgreSQL database per test class, created on the server named by the environment variable
/// <c>CONTEXTINDEX_TEST_POSTGRES</c> (a connection string; the user needs CREATEDB and must be able to enable pgvector)
/// and migrated with EF Core through <see cref="PostgreSqlProviderModule"/>. Dropped again afterwards.
/// </summary>
public sealed class PostgresTestDatabase : IAsyncLifetime
{
    public const string EnvironmentVariable = "CONTEXTINDEX_TEST_POSTGRES";
    public const string SkipReason = "Set " + EnvironmentVariable + " to a PostgreSQL (pgvector) connection string to run PostgreSQL tests.";

    private string? databaseName;

    public static string? ServerConnectionString
    {
        get
        {
            if (Environment.GetEnvironmentVariable(EnvironmentVariable) is not { Length: > 0 } value) return null;
            var settings = new NpgsqlConnectionStringBuilder(value);
            // Fresh fixtures open several pools during migration. On a shared runner their first handshake
            // can exceed the client default before a test reaches its concurrency assertions.
            if (!settings.ShouldSerialize(nameof(settings.Timeout))) settings.Timeout = 90;
            return settings.ConnectionString;
        }
    }

    public static bool IsConfigured => ServerConnectionString is not null;

    /// <summary>Connection string of the temporary database (null when not configured).</summary>
    public string? ConnectionString { get; private set; }

    public IReadOnlyList<string> PendingBeforeMigration { get; private set; } = [];
    public IReadOnlyList<string> AppliedMigrations { get; private set; } = [];

    public async ValueTask InitializeAsync()
    {
        if (ServerConnectionString is not { } server) return;
        databaseName = await PostgresTestServer.CreateDatabaseAsync(server, "test", TestContext.Current.CancellationToken);
        ConnectionString = new NpgsqlConnectionStringBuilder(server) { Database = databaseName }.ToString();
        try
        {
            await using var db = CreateDbContext();
            PendingBeforeMigration = (await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).ToList();
            await db.Database.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);
            AppliedMigrations = (await db.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken)).ToList();
        }
        catch
        {
            // A fixture that fails (or is cancelled) while it migrates is not disposed by every runner: the database goes with it.
            await DisposeAsync();
            throw;
        }
    }

    public ContextIndexDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new PostgreSqlProviderModule().ConfigureDbContext(options, ConnectionString ?? throw new InvalidOperationException(SkipReason));
        options.UseOpenIddict();
        options.ReplaceService<IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }

    public async Task<PostgresKnowledgeStore> CreateStoreAsync()
    {
        var store = new PostgresKnowledgeStore(ConnectionString ?? throw new InvalidOperationException(SkipReason));
        await store.InitializeAsync(CancellationToken.None);
        return store;
    }

    public async ValueTask DisposeAsync()
    {
        if (databaseName is null || ServerConnectionString is not { } server) return;
        var name = databaseName;
        databaseName = null;
        await PostgresTestServer.DropDatabaseAsync(server, name, ConnectionString);
    }
}

/// <summary>A fact that is skipped unless <c>CONTEXTINDEX_TEST_POSTGRES</c> is set.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = PostgresTestDatabase.SkipReason;
        SkipUnless = nameof(PostgresTestDatabase.IsConfigured);
        SkipType = typeof(PostgresTestDatabase);
    }
}
