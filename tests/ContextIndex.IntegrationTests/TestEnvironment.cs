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

/// <summary>A fully composed backend (SQLite) in a temporary data directory.</summary>
public sealed class TestEnvironment : IAsyncDisposable
{
    private TestEnvironment(string root, ServiceProvider services)
    {
        Root = root;
        Services = services;
    }

    public string Root { get; }
    public ServiceProvider Services { get; }
    public static AccessScope Admin => AccessScope.LocalAdministrator("test");

    public static async Task<TestEnvironment> CreateAsync(bool fakeEmbeddings = true, string? modelsDirectory = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "contextindex-it-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(root);
        var settings = new Dictionary<string, string?> { ["ContextIndex:DataDirectory"] = Path.Combine(root, "data") };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<ContextIndexDbContext>();
        services.AddContextIndex(configuration, [new SqliteProviderModule()], ContextIndexHostKind.Cli);
        services.AddBuiltInAnalyzers();
        if (fakeEmbeddings) services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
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
        return new TestEnvironment(root, provider);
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

    public async Task<IndexRun> IndexAsync(string projectId, bool full = false)
    {
        using var scope = Services.CreateScope();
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
        await Services.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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
