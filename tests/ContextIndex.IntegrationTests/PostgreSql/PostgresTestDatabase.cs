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

    public static string? ServerConnectionString =>
        Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } value ? value : null;

    public static bool IsConfigured => ServerConnectionString is not null;

    /// <summary>Connection string of the temporary database (null when not configured).</summary>
    public string? ConnectionString { get; private set; }

    public IReadOnlyList<string> PendingBeforeMigration { get; private set; } = [];
    public IReadOnlyList<string> AppliedMigrations { get; private set; } = [];

    public async ValueTask InitializeAsync()
    {
        if (ServerConnectionString is not { } server) return;
        databaseName = "ci_test_" + Guid.NewGuid().ToString("N")[..12];
        await using (var admin = new NpgsqlConnection(server))
        {
            await admin.OpenAsync(TestContext.Current.CancellationToken);
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin);
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        ConnectionString = new NpgsqlConnectionStringBuilder(server) { Database = databaseName }.ToString();

        await using var db = CreateDbContext();
        PendingBeforeMigration = (await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).ToList();
        await db.Database.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);
        AppliedMigrations = (await db.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken)).ToList();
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
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(server);
        await admin.OpenAsync(CancellationToken.None);
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync(CancellationToken.None);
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
