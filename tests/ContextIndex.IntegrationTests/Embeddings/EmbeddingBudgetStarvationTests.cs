// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Tests.Shared;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Passage embedding waits for the indexing CPU budget without blocking a thread-pool thread (<see cref="IndexingBudgetStarvation"/>): with
/// more concurrent calls than pool threads and the only budget thread (two processors) handed to an asynchronous holder, every call still
/// finishes. Before the fix the ONNX provider acquired the budget synchronously per text (or waited for its workers) on the calling pool
/// thread, and these tests hung until the watchdog. Needs the real model: set CONTEXTINDEX_TEST_MODEL_DIR.
/// </summary>
[Collection(EmbeddingBudgetStarvationCollection.Name)]
public sealed class EmbeddingBudgetStarvationTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        IndexingCpuBudget.Configure(IndexingCpuBudget.DefaultPercent);
        IndexingCpuBudget.SetProcessorCountForTesting(null);
    }

    [Theory]
    [InlineData(1)] // one text at a time on the calling thread (two processors: the default)
    [InlineData(2)] // worker threads per call
    public async Task Passage_embedding_of_more_runs_than_pool_threads_finishes_while_the_budget_is_handed_to_an_asynchronous_holder(int parallelism)
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, ModelCatalog.ModelFileName)), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir!);
        using var provider = new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, parallelism,
            new ContextIndex.Infrastructure.Configuration.EmbeddingOptions { Acceleration = ContextIndex.Infrastructure.Configuration.EmbeddingAcceleration.Cpu });
        string[] passages = ["Orders are stored in the orders table.", "The invoice service sends a mail per invoice.", "Refunds need an approval."];
        // The model is loaded before the scenario (loading is not what is measured here), with the budget of the scenario (two processors).
        IndexingCpuBudget.SetProcessorCountForTesting(2);
        IndexingCpuBudget.Configure(50);
        Assert.Equal(passages.Length, (await provider.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct)).Count);

        await IndexingBudgetStarvation.AssertNoStarvationAsync(async token =>
        {
            var vectors = await provider.EmbedAsync(passages, EmbeddingPurpose.Passage, token);
            Assert.Equal(passages.Length, vectors.Count);
        }, Ct);
    }
}

/// <summary>The scenario caps the process's thread pool: it never runs in parallel with other tests.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EmbeddingBudgetStarvationCollection
{
    public const string Name = "Indexing CPU budget starvation (caps the thread pool, not parallel)";
}
