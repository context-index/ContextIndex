// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The local provider reports the throughput of real passage calls (indexing) to the planner: one sample per call of at least eight texts,
/// with the device it ran on, the CPU threads, the texts, their tokens and the time; queries and small calls are not measured. Needs
/// CONTEXTINDEX_TEST_MODEL_DIR (a folder with model.onnx and tokenizer.json).
/// </summary>
public sealed class EmbeddingSpeedRecordingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class RecordingPlanner : IEmbeddingDevicePlanner
    {
        public List<EmbeddingSpeedSample> Samples { get; } = [];
        public long Version => 0;

        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Cpu, Reason = EmbeddingHardwareReasons.ChosenCpu });

        public void Measured(EmbeddingProfile profile, EmbeddingSpeedSample sample)
        {
            lock (Samples) Samples.Add(sample);
        }
    }

    [Fact]
    public async Task Passage_calls_report_their_throughput_and_queries_do_not()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        var planner = new RecordingPlanner();
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir!);
        using var provider = new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, OnnxEmbeddingProvider.DefaultParallelism,
            new EmbeddingOptions { Acceleration = EmbeddingAcceleration.Cpu }, planner: planner);
        var passages = OnnxEmbeddingEquivalenceTests.Passages().Take(12).ToList();
        Assert.True(passages.Count >= OnnxEmbeddingProvider.MinMeasuredInputs);

        await provider.EmbedAsync(["which tables does the order service write to"], EmbeddingPurpose.Query, Ct);
        await provider.EmbedAsync(passages.Take(OnnxEmbeddingProvider.MinMeasuredInputs - 1).ToList(), EmbeddingPurpose.Passage, Ct);
        Assert.Empty(planner.Samples);

        var counted = await provider.EmbedCountingTokensAsync(passages, EmbeddingPurpose.Passage, Ct);
        var sample = Assert.Single(planner.Samples);
        Assert.Equal(profile.Model, sample.Model);
        Assert.Null(sample.Gpu);
        Assert.Equal(passages.Count, sample.Chunks);
        Assert.Equal(counted.Tokens, sample.Tokens);
        Assert.Equal(Math.Min(OnnxEmbeddingProvider.DefaultParallelism, IndexingCpuBudget.MaxThreads), sample.Threads);
        Assert.True(sample.Seconds is > 0 and < 120, $"{sample.Seconds} s");
    }
}
