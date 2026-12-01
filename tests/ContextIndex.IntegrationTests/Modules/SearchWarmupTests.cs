// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Search;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Modules;

/// <summary>
/// The startup warm-up of the first search (<see cref="SearchWarmupService"/>): it runs after the host started, records no usage,
/// loads only installed local models and only with enough free memory, and can be limited or switched off.
/// </summary>
public sealed class SearchWarmupTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Warm_up_searches_every_enabled_project_without_recording_usage_and_skips_models_that_are_not_installed()
    {
        await using var host = new Host();
        await host.InitializeDatabaseAsync();
        var warmup = host.Services.GetRequiredService<SearchWarmupService>();
        // The host started without projects: the background warm-up ran after the start and found nothing to prepare.
        var atStartup = await WaitForResultAsync(warmup);
        Assert.Equal((0, 0, 0), (atStartup.Projects, atStartup.Models, atStartup.SkippedModels));

        await host.CreateIndexedProjectAsync("warm-a", new Dictionary<string, string> { ["readme.md"] = "# Orders\nThe order service stores the orders." });
        await host.CreateIndexedProjectAsync("warm-b", new Dictionary<string, string> { ["notes.md"] = "# Invoices\nThe invoice job runs nightly." });
        var recorded = host.Usage.Count;

        // The default profile's local ONNX model is not installed in the test data directory: it is skipped, never downloaded.
        var auto = await warmup.WarmUpAsync(SearchWarmUpMode.Auto, Ct);
        Assert.Equal((2, 0, 1, 0), (auto.Projects, auto.Models, auto.SkippedModels, auto.VectorCaches));
        var keyword = await warmup.WarmUpAsync(SearchWarmUpMode.Keyword, Ct);
        Assert.Equal((2, 0, 0), (keyword.Projects, keyword.Models, keyword.SkippedModels));
        Assert.Equal(recorded, host.Usage.Count);

        // A user's search is recorded as before.
        using (var scope = host.Services.CreateScope())
        {
            var response = await scope.ServiceProvider.GetRequiredService<SearchService>().SearchAsync(WebTestFactory.Admin,
                new SearchRequest { Query = "orders", Mode = SearchModes.Keyword }, Ct);
            Assert.NotEmpty(response.Results);
        }
        Assert.Equal(recorded + 1, host.Usage.Count);
    }

    [Fact]
    public async Task Warm_up_can_be_switched_off()
    {
        await using var host = new Host(SearchWarmUpMode.Off);
        await host.InitializeDatabaseAsync();
        var warmup = host.Services.GetRequiredService<SearchWarmupService>();
        var lifetime = host.Services.GetRequiredService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>();
        Assert.True(lifetime.ApplicationStarted.IsCancellationRequested);
        Assert.Null(warmup.LastResult);
        Assert.Equal(SearchWarmUpMode.Off, host.Services.GetRequiredService<ContextIndexOptions>().Search.WarmUp);
    }

    /// <summary>The installed default model (<c>CONTEXTINDEX_TEST_MODELS_ROOT</c>, as the catalog inference tests) is loaded with the vectors.</summary>
    [Fact]
    public async Task Warm_up_loads_an_installed_local_model_and_its_vectors_only_with_enough_free_memory()
    {
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        var model = ContextIndex.Infrastructure.Embeddings.ModelCatalog.Find(ContextIndex.Infrastructure.Embeddings.ModelCatalog.DefaultModelId)!;
        Assert.SkipWhen(root is null || !model.Files.All(f => File.Exists(Path.Combine(root, model.Id, f.LocalName))),
            "Set CONTEXTINDEX_TEST_MODELS_ROOT to a models folder with the default model.");
        await using var host = new Host();
        var target = Path.Combine(host.DataDirectory, "models", model.Id);
        Directory.CreateDirectory(target);
        foreach (var file in model.Files) File.Copy(Path.Combine(root!, model.Id, file.LocalName), Path.Combine(target, file.LocalName));
        await host.InitializeDatabaseAsync();
        await host.CreateIndexedProjectAsync("warm-model", new Dictionary<string, string> { ["readme.md"] = "# Orders\nThe order service stores the orders." });
        var warmup = host.Services.GetRequiredService<SearchWarmupService>();

        warmup.Memory = () => (2L << 30, 0);
        var small = await warmup.WarmUpAsync(SearchWarmUpMode.Auto, Ct);
        Assert.Equal((1, 0, 1, 0), (small.Projects, small.Models, small.SkippedModels, small.VectorCaches));

        warmup.Memory = () => (16L << 30, 4L << 30);
        var large = await warmup.WarmUpAsync(SearchWarmUpMode.Auto, Ct);
        Assert.Equal((1, 1, 0, 1), (large.Projects, large.Models, large.SkippedModels, large.VectorCaches));
        var provider = await host.Services.GetRequiredService<ContextIndex.Core.Settings.IEmbeddingService>().GetProviderForProjectAsync("warm-model", Ct);
        Assert.NotEqual("not loaded", Assert.IsType<ContextIndex.Infrastructure.Embeddings.OnnxEmbeddingProvider>(Assert.IsType<ContextIndex.Infrastructure.Embeddings.MeteredEmbeddingProvider>(provider).Inner).ExecutionStatus);
    }

    [Theory]
    [InlineData(2L << 30, 0L, false)]           // less than 4 GiB in all: never ahead of time
    [InlineData(16L << 30, 0L, true)]           // memory load unknown (no garbage collection yet): the total decides
    [InlineData(16L << 30, 4L << 30, true)]
    [InlineData(16L << 30, (15L << 30) + (1L << 29), false)]
    [InlineData(8L << 30, (8L << 30) - (1300L << 20), true)]  // 1.3 GiB free: 1 GiB reserve + twice a 130 MB model
    [InlineData(8L << 30, (8L << 30) - (1200L << 20), false)]
    public void Models_and_vectors_are_only_loaded_ahead_of_time_with_enough_free_memory(long total, long used, bool expected)
    {
        var service = new SearchWarmupService(null!, null!, new ContextIndexOptions(), null!, NullLogger<SearchWarmupService>.Instance)
        {
            Memory = () => (total, used),
        };
        Assert.Equal(expected, service.EnoughMemory(2 * (130L << 20)));
    }

    private static async Task<SearchWarmupResult> WaitForResultAsync(SearchWarmupService warmup)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (warmup.LastResult is null && DateTime.UtcNow < deadline) await Task.Delay(50, Ct);
        return warmup.LastResult ?? throw new TimeoutException("The warm-up did not finish.");
    }

    private sealed class Host(SearchWarmUpMode mode = SearchWarmUpMode.Auto) : WebTestFactory
    {
        public CountingUsage Usage { get; } = new();

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:Search:WarmUp"] = mode.ToString() };

        protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IUsageRecorder>(Usage);
    }

    private sealed class CountingUsage : IUsageRecorder
    {
        private int count;
        public int Count => Volatile.Read(ref count);
        public void Record(UsageEvent usageEvent) => Interlocked.Increment(ref count);
    }
}
