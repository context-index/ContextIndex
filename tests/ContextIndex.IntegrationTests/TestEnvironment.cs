// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Analyzers;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests;

/// <summary>Database provider of a <see cref="TestEnvironment"/>.</summary>
public enum TestDatabase { Sqlite, PostgreSql }

/// <summary>
/// A fully composed backend in a temporary data directory: SQLite by default, or a fresh PostgreSQL database
/// (created on the server named by <c>CONTEXTINDEX_TEST_POSTGRES</c> and dropped on dispose).
/// </summary>
public sealed class TestEnvironment : IAsyncDisposable
{
    private readonly string? postgresDatabase;

    private TestEnvironment(string root, ServiceProvider services, TestDatabase database, string? postgresDatabase)
    {
        Root = root;
        Services = services;
        Database = database;
        this.postgresDatabase = postgresDatabase;
    }

    public string Root { get; }
    /// <summary>The composed services (released on disposal, so a test class that outlives its test does not keep them).</summary>
    public ServiceProvider Services { get; private set; }
    public TestDatabase Database { get; }
    public string DataDirectory => Path.Combine(Root, "data");
    public static AccessScope Admin => AccessScope.LocalAdministrator("test");

    /// <summary>Skips the calling test when <paramref name="database"/> is PostgreSQL and no test server is configured.</summary>
    public static void SkipUnlessAvailable(TestDatabase database) =>
        Assert.SkipWhen(database == TestDatabase.PostgreSql && !PostgreSql.PostgresTestDatabase.IsConfigured, PostgreSql.PostgresTestDatabase.SkipReason);

    public static async Task<TestEnvironment> CreateAsync(bool fakeEmbeddings = true, string? modelsDirectory = null,
        TestDatabase database = TestDatabase.Sqlite, Action<IServiceCollection>? configureServices = null,
        IReadOnlyDictionary<string, string?>? settingsOverrides = null, string? environmentName = null)
    {
        SkipUnlessAvailable(database);
        var root = Path.Combine(Path.GetTempPath(), "contextindex-it-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(root);
        var settings = new Dictionary<string, string?>
        {
            ["ContextIndex:DataDirectory"] = Path.Combine(root, "data"),
            // Tests never send usage statistics to a real receiver (tests that send configure a fake one).
            ["ContextIndex:UsageStatistics:Endpoint"] = "",
        };
        string? postgresDatabase = null;
        if (database == TestDatabase.PostgreSql)
        {
            var server = PostgreSql.PostgresTestDatabase.ServerConnectionString!;
            postgresDatabase = await PostgreSql.PostgresTestServer.CreateDatabaseAsync(server, "env");
            settings["ContextIndex:Database:Provider"] = "PostgreSql";
            settings["ContextIndex:Database:ConnectionString"] = new Npgsql.NpgsqlConnectionStringBuilder(server) { Database = postgresDatabase }.ToString();
        }
        try
        {
            return await ComposeAsync(root, settings, database, postgresDatabase, fakeEmbeddings, modelsDirectory, configureServices, settingsOverrides,
                environmentName);
        }
        catch
        {
            // A host that fails (or is cancelled) while it starts is never disposed by the test: its database and folder go with it.
            if (postgresDatabase is not null)
                await PostgreSql.PostgresTestServer.DropDatabaseAsync(PostgreSql.PostgresTestDatabase.ServerConnectionString!, postgresDatabase);
            TestPaths.TryDeleteDirectory(root);
            throw;
        }
    }

    private static async Task<TestEnvironment> ComposeAsync(string root, Dictionary<string, string?> settings, TestDatabase database, string? postgresDatabase,
        bool fakeEmbeddings, string? modelsDirectory, Action<IServiceCollection>? configureServices, IReadOnlyDictionary<string, string?>? settingsOverrides,
        string? environmentName)
    {
        if (settingsOverrides is not null) foreach (var (key, value) in settingsOverrides) settings[key] = value;
        if (string.IsNullOrWhiteSpace(settings.GetValueOrDefault("ContextIndex:DataProtection:CertificatePath")))
            TestKeyProtection.Configure(root, (key, value) => settings[key] = value);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<ContextIndexDbContext>();
        services.AddContextIndex(configuration, [new SqliteProviderModule(), new Infrastructure.PostgreSql.PostgreSqlProviderModule()],
            ContextIndexHostKind.Cli, environmentName: environmentName);
        services.AddBuiltInAnalyzers();
        if (fakeEmbeddings) services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EPHEMERAL_KEYS") == "1")
            services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        configureServices?.Invoke(services);
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        Hosting.HostTracker.Track(provider);
        try
        {
            await provider.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);
            if (fakeEmbeddings)
            {
                using var scope = provider.CreateScope();
                var profiles = scope.ServiceProvider.GetRequiredService<Core.Settings.IEmbeddingProfileStore>();
                var profile = (await profiles.GetDefaultAsync())!;
                profile.Provider = HashEmbeddingProviderFactory.Id;
                profile.Model = "hash-test";
                profile.Dimensions = 64;
                await profiles.SaveAsync(profile);
            }
            return new TestEnvironment(root, provider, database, postgresDatabase);
        }
        catch
        {
            await provider.DisposeAsync();
            throw;
        }
    }

    /// <summary>Copies a folder of the repository's examples into the temporary root.</summary>
    public string CopyExamples(string name)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "examples", name);
        var target = Path.Combine(Root, "sources", name);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
        return target;
    }

    public async Task<Project> CreateProjectAsync(string id, params (string Name, string Path, SourceKind Kind)[] folders)
    {
        using var scope = Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ProjectService>();
        return await service.CreateAsync(Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual,
            Folders = folders.Select(f => new SourceFolder { Name = f.Name, Path = f.Path, Kind = f.Kind, GitMode = GitMode.Auto }).ToList(),
        });
    }

    public Task<IndexRun> IndexAsync(string projectId, bool full = false) => IndexAsync(Services, projectId, full);

    /// <summary>Runs the indexing pipeline in-process for a project of any composed host (CLI-style, no queue).</summary>
    public static async Task<IndexRun> IndexAsync(IServiceProvider services, string projectId, bool full = false)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var run = new IndexRun { ProjectId = projectId, Trigger = IndexTrigger.Manual, FullRebuild = full, Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow };
        db.IndexRuns.Add(run);
        await db.SaveChangesAsync();
        await scope.ServiceProvider.GetRequiredService<IndexingPipeline>().ExecuteAsync(run, CancellationToken.None);
        run.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return run;
    }

    public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    public async ValueTask DisposeAsync()
    {
        if (Services is { } services)
        {
            await DropPostgresProjectDatabasesAsync();
            await services.DisposeAsync();
        }
        Services = null!;
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (postgresDatabase is not null && PostgreSql.PostgresTestDatabase.ServerConnectionString is { } server)
            await PostgreSql.PostgresTestServer.DropDatabaseAsync(server, postgresDatabase);
        TestPaths.TryDeleteDirectory(Root);
    }

    /// <summary>
    /// Drops the PostgreSQL project databases this environment provisioned (<c>ci_&lt;project&gt;_&lt;hash&gt;</c>, on the connector's server).
    /// They are not part of the environment's own database, so dropping that one left them behind on the test server; idempotent, and a
    /// failure (the server is gone, a test dropped the connector) does not fail the test.
    /// </summary>
    public async Task DropPostgresProjectDatabasesAsync()
    {
        try
        {
            using var scope = Services.CreateScope();
            var sp = scope.ServiceProvider;
            var databases = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                sp.GetRequiredService<ContextIndexDbContext>().ProjectDatabases
                    .Where(d => d.Provider == ContextIndex.Core.Storage.StorageProviderKind.PostgreSql));
            if (databases.Count == 0) return;
            var connectors = sp.GetRequiredService<ContextIndex.Infrastructure.Storage.DatabaseConnectorService>();
            var driver = connectors.Driver(ContextIndex.Infrastructure.Storage.ConnectorTypes.PostgreSql);
            var pool = Services.GetRequiredService<ContextIndex.Infrastructure.Storage.KnowledgeStorePool>();
            foreach (var database in databases)
            {
                var settings = database.ConnectorId is { } id
                    ? await connectors.GetSettingsAsync(id, CancellationToken.None)
                    : await connectors.GetSettingsAsync(ContextIndex.Infrastructure.Storage.ConnectorTypes.PostgreSql, CancellationToken.None);
                if (settings is null) continue;
                await pool.CloseAsync(database.Id);
                await driver.DropDatabaseAsync(settings, database.Location, CancellationToken.None);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.WriteLine($"Test environment: could not drop its PostgreSQL project databases ({ex.GetType().Name}: {ex.Message}).");
        }
    }
}

/// <summary>
/// Deterministic bag-of-words hashing embeddings for tests only (not a semantic model): texts sharing words get
/// similar vectors, which is enough to verify the vector pipeline end to end without model files.
/// </summary>
public sealed class HashEmbeddingProviderFactory : IEmbeddingProviderFactory
{
    public const string Id = "hash-test";
    public string ProviderId => Id;
    public string DisplayName => "Hash embeddings (tests)";
    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new Provider(profile);

    private sealed class Provider(EmbeddingProfile profile) : IEmbeddingProvider
    {
        public string ModelKey => profile.ModelKey;
        public int Dimensions => 64;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            var result = inputs.Select(text =>
            {
                var vector = new float[64];
                foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', '(', ')', ':', ';'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var hash = SHA256.HashData(Encoding.UTF8.GetBytes(word));
                    vector[hash[0] % 64] += 1;
                }
                var norm = MathF.Sqrt(vector.Sum(v => v * v));
                if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
                return vector;
            }).ToList();
            return Task.FromResult<IReadOnlyList<float[]>>(result);
        }
    }
}
