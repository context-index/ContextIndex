// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Numerics.Tensors;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Success and failure paths of the Ollama and OpenAI-compatible embedding providers against a fake embedding server on a
/// loopback port: request shape (path, model, inputs, prefixes), response parsing and normalisation, dimension checks,
/// error handling, batching when a project is indexed and searched with such a profile, and the token counts (the server's usage
/// field, else the estimate).
/// </summary>
public sealed class HttpEmbeddingProviderTests
{
    /// <summary>A loopback HTTP server that records request bodies and answers like an embedding server.</summary>
    private sealed class FakeEmbeddingServer : IAsyncDisposable
    {
        private readonly WebApplication app;

        private FakeEmbeddingServer(WebApplication app) => this.app = app;

        public string BaseUrl { get; private set; } = "";
        public ConcurrentQueue<(string Method, string Path, JsonElement Body)> Requests { get; } = new();
        /// <summary>Creates the response for the inputs of one request; default: 8-dimensional unnormalised vectors.</summary>
        public Func<IReadOnlyList<string>, object>? Respond { get; set; }
        public int StatusCode { get; set; } = 200;

        public static async Task<FakeEmbeddingServer> StartAsync(bool openAi)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var app = builder.Build();
            var server = new FakeEmbeddingServer(app);
            app.Run(async context =>
            {
                using var body = await JsonDocument.ParseAsync(context.Request.Body);
                server.Requests.Enqueue((context.Request.Method, context.Request.Path.Value ?? "", body.RootElement.Clone()));
                if (server.StatusCode != 200)
                {
                    context.Response.StatusCode = server.StatusCode;
                    await context.Response.WriteAsync("""{"error":"model not loaded"}""");
                    return;
                }
                var inputs = body.RootElement.GetProperty("input").EnumerateArray().Select(e => e.GetString()!).ToList();
                var vectors = inputs.Select(Vector).ToList();
                object response = server.Respond?.Invoke(inputs) ?? (openAi
                    // Reverse order with explicit indexes: the client must sort by index.
                    ? new { data = vectors.Select((v, i) => new { index = i, embedding = v }).Reverse().ToArray(), model = "fake" }
                    : new { model = "fake", embeddings = vectors });
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(JsonSerializer.Serialize(response));
            });
            await app.StartAsync();
            server.BaseUrl = app.Urls.First().TrimEnd('/');
            return server;
        }

        /// <summary>Deterministic, unnormalised 8-dimensional vector derived from the text.</summary>
        public static float[] Vector(string text)
        {
            var vector = new float[8];
            foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', ':', '#'], StringSplitOptions.RemoveEmptyEntries))
                vector[(word.Length * 7 + word[0]) % 8] += 3;
            vector[7] += 1;
            return vector;
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static IEmbeddingProvider Create(TestEnvironment env, EmbeddingProfile profile) =>
        env.Services.GetServices<IEmbeddingProviderFactory>().Single(f => f.ProviderId == profile.Provider)
            .Create(profile, new EmbeddingProviderContext { ModelsDirectory = Path.Combine(env.DataDirectory, "models"), Services = env.Services });

    [Fact]
    public async Task Ollama_provider_sends_model_inputs_and_prefixes_and_normalises_the_vectors()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var server = await FakeEmbeddingServer.StartAsync(openAi: false);
        var provider = Create(env, new EmbeddingProfile
        {
            Id = "o", Provider = "ollama", Model = "bge-m3", Endpoint = server.BaseUrl, QueryPrefix = "query: ", PassagePrefix = "passage: ",
        });
        Assert.Equal(0, provider.Dimensions); // learned from the first response
        Assert.Equal("ollama:bge-m3@default", provider.ModelKey);

        var vectors = await provider.EmbedAsync(["Orders are archived nightly.", "Invoices"], EmbeddingPurpose.Passage, CancellationToken.None);
        Assert.Equal(2, vectors.Count);
        Assert.All(vectors, v => Assert.Equal(1f, TensorPrimitives.Norm(v), 3));
        Assert.Equal(8, provider.Dimensions);
        var expected = FakeEmbeddingServer.Vector("passage: Invoices");
        TensorPrimitives.Divide(expected, TensorPrimitives.Norm(expected), expected);
        Assert.Equal(expected, vectors[1], (a, b) => Math.Abs(a - b) < 1e-5);

        var (method, path, body) = Assert.Single(server.Requests);
        Assert.Equal("POST", method);
        Assert.Equal("/api/embed", path);
        Assert.Equal("bge-m3", body.GetProperty("model").GetString());
        Assert.True(body.GetProperty("truncate").GetBoolean());
        Assert.Equal(["passage: Orders are archived nightly.", "passage: Invoices"], body.GetProperty("input").EnumerateArray().Select(e => e.GetString()));

        await provider.EmbedAsync(["where are orders archived"], EmbeddingPurpose.Query, CancellationToken.None);
        Assert.Equal("query: where are orders archived", server.Requests.Last().Body.GetProperty("input")[0].GetString());

        var availability = await provider.CheckAvailabilityAsync(CancellationToken.None);
        Assert.True(availability.Available, availability.Message);
    }

    [Theory]
    [InlineData("/v1")]
    [InlineData("")]
    [InlineData("/v1/")]
    public async Task OpenAi_compatible_provider_posts_to_v1_embeddings_and_orders_by_index(string suffix)
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var server = await FakeEmbeddingServer.StartAsync(openAi: true);
        var provider = Create(env, new EmbeddingProfile { Id = "x", Provider = "openai-compatible", Model = "nomic-embed-text", Endpoint = server.BaseUrl + suffix, Dimensions = 8 });
        var texts = new[] { "alpha beta", "gamma", "delta epsilon zeta" };
        var vectors = await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, CancellationToken.None);

        var (_, path, body) = Assert.Single(server.Requests);
        Assert.Equal("/v1/embeddings", path);
        Assert.Equal("nomic-embed-text", body.GetProperty("model").GetString());
        Assert.Equal(texts, body.GetProperty("input").EnumerateArray().Select(e => e.GetString()));
        for (var i = 0; i < texts.Length; i++)
        {
            var expected = FakeEmbeddingServer.Vector(texts[i]);
            TensorPrimitives.Divide(expected, TensorPrimitives.Norm(expected), expected);
            Assert.Equal(expected, vectors[i], (a, b) => Math.Abs(a - b) < 1e-5);
        }
    }

    [Theory]
    [InlineData("ollama")]
    [InlineData("openai-compatible")]
    public async Task Dimension_count_and_value_checks_reject_invalid_responses(string providerId)
    {
        await using var env = await TestEnvironment.CreateAsync();
        var openAi = providerId == "openai-compatible";
        await using var server = await FakeEmbeddingServer.StartAsync(openAi);
        object Wrap(IEnumerable<float[]> vectors) => openAi
            ? new { data = vectors.Select((v, i) => new { index = i, embedding = v }).ToArray() }
            : new { embeddings = vectors.ToArray() };

        // Configured dimension differs from the server's model.
        var configured = Create(env, new EmbeddingProfile { Id = "d", Provider = providerId, Model = "m", Endpoint = server.BaseUrl, Dimensions = 16 });
        var mismatch = await Assert.ThrowsAsync<InvalidDataException>(() => configured.EmbedAsync(["text"], EmbeddingPurpose.Passage, CancellationToken.None));
        Assert.Contains("Expected 16 dimensions, received 8", mismatch.Message);

        // The dimension learned from the first response is enforced afterwards.
        var learning = Create(env, new EmbeddingProfile { Id = "l", Provider = providerId, Model = "m", Endpoint = server.BaseUrl });
        await learning.EmbedAsync(["first"], EmbeddingPurpose.Passage, CancellationToken.None);
        server.Respond = inputs => Wrap(inputs.Select(_ => new float[12]).Select(v => { v[0] = 1; return v; }));
        await Assert.ThrowsAsync<InvalidDataException>(() => learning.EmbedAsync(["second"], EmbeddingPurpose.Passage, CancellationToken.None));

        var fresh = Create(env, new EmbeddingProfile { Id = "f", Provider = providerId, Model = "m", Endpoint = server.BaseUrl });
        server.Respond = inputs => Wrap(inputs.Take(1).Select(FakeEmbeddingServer.Vector)); // too few vectors
        Assert.Contains("unexpected number", (await Assert.ThrowsAsync<InvalidDataException>(() =>
            fresh.EmbedAsync(["a", "b"], EmbeddingPurpose.Passage, CancellationToken.None))).Message);
        server.Respond = inputs => Wrap(inputs.Select(_ => new float[] { 1, 2, 3 })); // fewer than 8 dimensions
        await Assert.ThrowsAsync<InvalidDataException>(() => fresh.EmbedAsync(["a"], EmbeddingPurpose.Passage, CancellationToken.None));
        server.Respond = _ => openAi ? """{"data":[{"index":0,"embedding":[1,2,3,4,5,6,7,"x"]}]}""" : """{"embeddings":[[1,2,3,4,5,6,7,"x"]]}""";
        await Assert.ThrowsAnyAsync<Exception>(() => fresh.EmbedAsync(["a"], EmbeddingPurpose.Passage, CancellationToken.None));
    }

    [Theory]
    [InlineData("ollama")]
    [InlineData("openai-compatible")]
    public async Task Server_errors_surface_as_http_errors_and_unavailability(string providerId)
    {
        await using var env = await TestEnvironment.CreateAsync();
        await using var server = await FakeEmbeddingServer.StartAsync(providerId == "openai-compatible");
        server.StatusCode = 500;
        var provider = Create(env, new EmbeddingProfile { Id = "e", Provider = providerId, Model = "missing-model", Endpoint = server.BaseUrl });
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.EmbedAsync(["text"], EmbeddingPurpose.Passage, CancellationToken.None));
        var availability = await provider.CheckAvailabilityAsync(CancellationToken.None);
        Assert.False(availability.Available);
        Assert.Contains("missing-model", availability.Message);

        // Nothing listens on this port any more: also unavailable, not an exception.
        var port = new Uri(server.BaseUrl).Port;
        await server.DisposeAsync();
        var offline = Create(env, new EmbeddingProfile { Id = "o", Provider = providerId, Model = "m", Endpoint = $"http://127.0.0.1:{port}" });
        Assert.False((await offline.CheckAvailabilityAsync(CancellationToken.None)).Available);
    }

    [Theory]
    [InlineData("ollama")]
    [InlineData("openai-compatible")]
    public async Task Indexing_and_search_with_an_http_profile_embed_in_batches(string providerId)
    {
        await using var server = await FakeEmbeddingServer.StartAsync(providerId == "openai-compatible");
        await using var env = await TestEnvironment.CreateAsync();
        using (var scope = env.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
            {
                Id = "http", Provider = providerId, Model = "fake-model", Endpoint = server.BaseUrl, BatchSize = 16,
                QueryPrefix = "query: ", PassagePrefix = "passage: ",
            });
        }
        var folder = Path.Combine(env.Root, "sources", "many");
        Directory.CreateDirectory(folder);
        for (var i = 0; i < 40; i++)
            await File.WriteAllTextAsync(Path.Combine(folder, $"note-{i:D2}.md"), $"# Note {i}\n\nTopic number {i} covers warehouse item {i * 7}.\n");
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = "http", Name = "http", IndexingMode = IndexingMode.Manual, EmbeddingProfileId = "http",
            Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
        }));

        var run = await env.IndexAsync("http");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        var stats = Assert.Single(await env.Services.GetRequiredService<IKnowledgeIndexReader>().GetStatisticsAsync(["http"], CancellationToken.None));
        Assert.Equal(stats.Chunks, run.ChunksEmbedded);
        Assert.Equal(stats.Chunks, stats.EmbeddedChunks);
        Assert.Equal(["ollama:fake-model@default".Replace("ollama", providerId, StringComparison.Ordinal)], stats.EmbeddingsByModel.Select(e => e.Key));

        var passages = server.Requests.Select(r => r.Body.GetProperty("input").EnumerateArray().Select(e => e.GetString()!).ToList())
            .Where(inputs => inputs.All(t => t.StartsWith("passage: ", StringComparison.Ordinal))).ToList();
        Assert.True(passages.Count >= 3, $"expected several batches, got {passages.Count}");
        Assert.All(passages, inputs => Assert.InRange(inputs.Count, 1, 16));
        var embedded = passages.Where(p => p.Count > 1 || !p[0].Contains("availability check", StringComparison.Ordinal)).ToList();
        Assert.Equal(stats.Chunks, embedded.Sum(p => p.Count));
        // The fake server returns no usage: the tokens are estimated from the inputs as sent (prefix included).
        Assert.Equal(embedded.SelectMany(p => p).Sum(t => (long)EmbeddingText.EstimateTokens(t)), run.TokensEmbedded);

        server.Requests.Clear();
        var search = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "warehouse item", Mode = SearchModes.Semantic, Projects = ["http"], IncludeRelatedEntities = false }, CancellationToken.None));
        Assert.Equal(SearchModes.Semantic, search.ModeUsed);
        Assert.Empty(search.Warnings);
        Assert.NotEmpty(search.Results);
        Assert.Contains(server.Requests, r => r.Body.GetProperty("input")[0].GetString() == "query: warehouse item");
    }
    private static object WithUsage(bool openAi, IReadOnlyList<string> inputs, object? usage) => openAi
        ? new { data = inputs.Select((t, i) => new { index = i, embedding = FakeEmbeddingServer.Vector(t) }).ToArray(), usage }
        : new { embeddings = inputs.Select(FakeEmbeddingServer.Vector).ToArray(), prompt_eval_count = usage };

    [Theory]
    [InlineData("ollama")]
    [InlineData("openai-compatible")]
    public async Task Http_providers_count_the_tokens_the_server_reports_and_estimate_without_a_usage_field(string providerId)
    {
        await using var env = await TestEnvironment.CreateAsync();
        var openAi = providerId == "openai-compatible";
        await using var server = await FakeEmbeddingServer.StartAsync(openAi);
        var provider = Assert.IsAssignableFrom<ITokenCountingEmbeddingProvider>(Create(env, new EmbeddingProfile
        {
            Id = "t", Provider = providerId, Model = "m", Endpoint = server.BaseUrl, PassagePrefix = "passage: ", QueryPrefix = "query: ",
        }));
        string[] texts = ["Orders are archived nightly.", "Invoices", new string('x', 9000)];

        // The server's usage of the request (Ollama prompt_eval_count, OpenAI usage.prompt_tokens).
        server.Respond = inputs => WithUsage(openAi, inputs, openAi ? new { prompt_tokens = 42, total_tokens = 42 } : 42);
        var reported = await provider.EmbedCountingTokensAsync(texts, EmbeddingPurpose.Passage, CancellationToken.None);
        Assert.Equal((EmbeddingTokenSource.Provider, 42L), (reported.TokenSource, reported.Tokens));
        Assert.Equal(3, reported.Vectors.Count);

        // No usage field: estimated from the inputs as sent (prefix included, long inputs cut at 8,000 characters).
        server.Respond = inputs => WithUsage(openAi, inputs, null);
        var estimated = await provider.EmbedCountingTokensAsync(texts, EmbeddingPurpose.Passage, CancellationToken.None);
        var sent = server.Requests.Last().Body.GetProperty("input").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Equal(8000 + "passage: ".Length, sent[2].Length);
        Assert.Equal(sent.Sum(t => (long)EmbeddingText.EstimateTokens(t)), estimated.Tokens);
        Assert.Equal((long)EmbeddingText.EstimateTokens("passage: Orders are archived nightly.") + EmbeddingText.EstimateTokens("passage: Invoices") + (8000 + 9) / 4,
            estimated.Tokens);
        Assert.Equal(EmbeddingTokenSource.Estimate, estimated.TokenSource);

        // Zero, negative or non-numeric usage counts as missing.
        server.Respond = inputs => WithUsage(openAi, inputs, openAi ? new { prompt_tokens = 0, total_tokens = 0 } : 0);
        Assert.Equal(EmbeddingTokenSource.Estimate, (await provider.EmbedCountingTokensAsync(["a"], EmbeddingPurpose.Query, CancellationToken.None)).TokenSource);
        server.Respond = inputs => WithUsage(openAi, inputs, openAi ? new { prompt_tokens = "many" } : "many");
        Assert.Equal(EmbeddingTokenSource.Estimate, (await provider.EmbedCountingTokensAsync(["a"], EmbeddingPurpose.Query, CancellationToken.None)).TokenSource);
        if (openAi)
        {
            // Servers that only fill total_tokens.
            server.Respond = inputs => WithUsage(openAi, inputs, new { prompt_tokens = 0, total_tokens = 17 });
            Assert.Equal(17, (await provider.EmbedCountingTokensAsync(["a"], EmbeddingPurpose.Query, CancellationToken.None)).Tokens);
        }

        // EmbedAsync returns the same vectors.
        server.Respond = inputs => WithUsage(openAi, inputs, null);
        var plain = await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, CancellationToken.None);
        for (var i = 0; i < texts.Length; i++) Assert.Equal(estimated.Vectors[i], plain[i]);
    }

    [Theory]
    [InlineData("ollama")]
    [InlineData("openai-compatible")]
    public async Task An_index_run_records_the_tokens_the_server_reports(string providerId)
    {
        var openAi = providerId == "openai-compatible";
        await using var server = await FakeEmbeddingServer.StartAsync(openAi);
        // Seven tokens per input, as the server's usage of each request.
        server.Respond = inputs => WithUsage(openAi, inputs, openAi ? new { prompt_tokens = 7 * inputs.Count, total_tokens = 7 * inputs.Count } : 7 * inputs.Count);
        await using var env = await TestEnvironment.CreateAsync();
        using (var scope = env.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
            {
                Id = "http", Provider = providerId, Model = "fake-model", Endpoint = server.BaseUrl, BatchSize = 16,
            });
        }
        var folder = Path.Combine(env.Root, "sources", "usage");
        Directory.CreateDirectory(folder);
        for (var i = 0; i < 30; i++)
            await File.WriteAllTextAsync(Path.Combine(folder, $"note-{i:D2}.md"), $"# Note {i}\n\nTopic {i} covers warehouse item {i * 7}.\n");
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = "usage", Name = "usage", IndexingMode = IndexingMode.Manual, EmbeddingProfileId = "http",
            Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
        }));

        var run = await env.IndexAsync("usage");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        Assert.True(run.ChunksEmbedded >= 30, $"{run.ChunksEmbedded} chunks");
        Assert.Equal(7L * run.ChunksEmbedded, run.TokensEmbedded);
    }
}
