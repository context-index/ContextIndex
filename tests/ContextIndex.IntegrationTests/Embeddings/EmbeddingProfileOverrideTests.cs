// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Deterministic hashing embeddings with a configurable dimension and provider id; records every embedded text per model
/// key and purpose so tests can prove which vector space was used for which project.
/// </summary>
public sealed class RecordingHashEmbeddingFactory(string providerId, int dimensions) : IEmbeddingProviderFactory
{
    public string ProviderId => providerId;
    public string DisplayName => $"Hash embeddings ({dimensions} dims, tests)";
    public ConcurrentQueue<(string ModelKey, EmbeddingPurpose Purpose, string Text)> Calls { get; } = new();

    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new Provider(this, profile.ModelKey, dimensions);

    private sealed class Provider(RecordingHashEmbeddingFactory owner, string modelKey, int dimensions) : IEmbeddingProvider
    {
        public string ModelKey => modelKey;
        public int Dimensions => dimensions;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            var result = new List<float[]>();
            foreach (var text in inputs)
            {
                owner.Calls.Enqueue((modelKey, purpose, text));
                var vector = new float[dimensions];
                foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', '(', ')', ':', ';', '#'], StringSplitOptions.RemoveEmptyEntries))
                    vector[SHA256.HashData(Encoding.UTF8.GetBytes(word))[0] % dimensions] += 1;
                var norm = MathF.Sqrt(vector.Sum(v => v * v));
                if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
                result.Add(vector);
            }
            return Task.FromResult<IReadOnlyList<float[]>>(result);
        }
    }
}

/// <summary>
/// Per-project embedding profile override: a project with a non-default profile (different provider, model key and
/// dimension) is embedded and searched with its own model, vectors are stored per model key, and cross-project search over
/// projects with different models embeds the query once per model and fuses the results without mixing vector spaces.
/// </summary>
public sealed class EmbeddingProfileOverrideTests
{

    private const string SmallKey = "hash-small:small-model@default";

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Projects_with_different_profiles_use_separate_vector_spaces(TestDatabase database)
    {
        var small = new RecordingHashEmbeddingFactory("hash-small", 32);
        await using var env = await TestEnvironment.CreateAsync(database: database,
            configureServices: s => s.AddSingleton<IEmbeddingProviderFactory>(small));
        using (var scope = env.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
            {
                Id = "small", DisplayName = "Small test model", Provider = "hash-small", Model = "small-model", Dimensions = 32,
            });
        }

        // Identical text in both projects: the same chunk hashes get one vector per model key.
        var shared = "# Shipping\n\nParcel labels are printed by the warehouse shipping service.\n";
        var alpha = Write(env, "alpha", ("shipping.md", shared), ("billing.md", "# Billing\n\nInvoices are sent monthly by the billing department.\n"));
        var beta = Write(env, "beta", ("shipping.md", shared), ("returns.md", "# Returns\n\nCustomers return parcels with a printed return label.\n"));
        await CreateAsync(env, "alpha", alpha, profile: null);
        await CreateAsync(env, "beta", beta, profile: "small");
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("alpha")).Status);
        var betaRun = await env.IndexAsync("beta");
        Assert.Equal(IndexRunStatus.Succeeded, betaRun.Status);
        Assert.True(betaRun.ChunksEmbedded > 0);

        var reader = env.Services.GetRequiredService<IKnowledgeIndexReader>();
        var defaultKey = (await env.WithScopeAsync(sp => sp.GetRequiredService<IEmbeddingProfileStore>().GetDefaultAsync()))!.ModelKey;
        Assert.StartsWith("hash-test:", defaultKey);
        var stats = (await reader.GetStatisticsAsync(["alpha", "beta"], CancellationToken.None)).ToDictionary(s => s.ProjectId);
        // Vectors are content-addressed per (text hash, model key) inside a project database: each project has a vector of its
        // own model for every chunk. Projects have separate databases, so the other project's model leaves no vectors here.
        long Count(ProjectKnowledgeStatistics s, string key) => s.EmbeddingsByModel.SingleOrDefault(e => e.Key == key)?.Count ?? 0;
        Assert.Equal(stats["alpha"].Chunks, Count(stats["alpha"], defaultKey));
        Assert.Equal(stats["beta"].Chunks, Count(stats["beta"], SmallKey));
        Assert.Equal(0, Count(stats["alpha"], SmallKey));
        Assert.Equal(0, Count(stats["beta"], defaultKey));
        Assert.Equal(stats["beta"].Chunks, stats["beta"].EmbeddedChunks);
        Assert.All(small.Calls, c => Assert.Equal(SmallKey, c.ModelKey));
        Assert.DoesNotContain(small.Calls, c => c.Text.Contains("Invoices", StringComparison.Ordinal)); // alpha-only text never reached beta's model

        // Vector search runs in one model's space: a 32-dimensional query only meets 32-dimensional vectors of that model key.
        var smallQuery = (await env.Services.GetRequiredService<IEmbeddingService>().GetProviderAsync("small", CancellationToken.None))!;
        var queryVector = (await smallQuery.EmbedAsync(["parcel labels"], EmbeddingPurpose.Query, CancellationToken.None))[0];
        Assert.Equal(32, queryVector.Length);
        var inBeta = await reader.VectorSearchAsync(new VectorSearchRequest(SmallKey, queryVector, new KnowledgeFilter { ProjectIds = ["beta"] }, 10), CancellationToken.None);
        Assert.NotEmpty(inBeta);
        var inAlpha = await reader.VectorSearchAsync(new VectorSearchRequest(SmallKey, queryVector, new KnowledgeFilter { ProjectIds = ["alpha"] }, 10), CancellationToken.None);
        // Searching the small model's space in alpha only reaches the text alpha shares with beta (never billing.md).
        var alphaDocuments = await reader.GetDocumentsAsync(inAlpha.Select(c => c.DocumentId).Distinct().ToList(), CancellationToken.None);
        Assert.All(alphaDocuments, d => Assert.Equal("shipping.md", d.Path));

        // Semantic search on beta uses beta's profile.
        small.Calls.Clear();
        var betaSearch = await SearchAsync(env, new SearchRequest { Query = "printed return label", Mode = SearchModes.Semantic, Projects = ["beta"] });
        Assert.Equal(SearchModes.Semantic, betaSearch.ModeUsed);
        Assert.Empty(betaSearch.Warnings);
        Assert.Equal("returns.md", betaSearch.Results[0].Path);
        Assert.Contains(small.Calls, c => c.Purpose == EmbeddingPurpose.Query && c.Text.Contains("printed return label", StringComparison.Ordinal));

        // Cross-project search: one query embedding per model, results from both projects fused.
        small.Calls.Clear();
        var both = await SearchAsync(env, new SearchRequest { Query = "parcel shipping labels", Mode = SearchModes.Semantic, GroupByDocument = false });
        Assert.Empty(both.Warnings);
        Assert.Equal(["alpha", "beta"], both.Results.Select(r => r.ProjectId).Distinct().Order(StringComparer.Ordinal));
        Assert.Single(small.Calls, c => c.Purpose == EmbeddingPurpose.Query);
        var hybrid = await SearchAsync(env, new SearchRequest { Query = "parcel shipping labels", GroupByDocument = false });
        Assert.Equal(SearchModes.Hybrid, hybrid.ModeUsed);
        Assert.Contains(hybrid.Results, r => r.ProjectId == "alpha" && r.Path == "shipping.md");
        Assert.Contains(hybrid.Results, r => r.ProjectId == "beta" && r.Path == "shipping.md");

        // Re-indexing one project never prunes the other model's vectors.
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("alpha", full: true)).Status);
        stats = (await reader.GetStatisticsAsync(["alpha", "beta"], CancellationToken.None)).ToDictionary(s => s.ProjectId);
        Assert.Equal(stats["beta"].Chunks, Count(stats["beta"], SmallKey));
        Assert.Equal(stats["beta"].Chunks, stats["beta"].EmbeddedChunks);
    }

    private static string Write(TestEnvironment env, string name, params (string Path, string Content)[] files)
    {
        var folder = Path.Combine(env.Root, "sources", name);
        foreach (var (path, content) in files)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, path), content);
        }
        return folder;
    }

    private static Task<Project> CreateAsync(TestEnvironment env, string id, string folder, string? profile) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual, EmbeddingProfileId = profile,
            Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
        }));

    private static Task<SearchResponse> SearchAsync(TestEnvironment env, SearchRequest request) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin, request with { IncludeRelatedEntities = false }, CancellationToken.None));
}
