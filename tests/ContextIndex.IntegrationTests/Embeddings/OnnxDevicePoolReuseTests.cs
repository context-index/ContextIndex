// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Device pools of the local ONNX runtime across indexing runs (P-25): the provider names the device of its own sessions (the stage starts
/// there before the pool is open), keeps a pool for the next stage of the same devices, and frees it when other devices are asked for, when
/// no pool is planned any more and when the model is unloaded; the kept pool does not count as a call on the model (idle unload). Needs the
/// real model: set CONTEXTINDEX_TEST_MODEL_DIR.
/// </summary>
public sealed class OnnxDevicePoolReuseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string RequireModel()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        return dir!;
    }

    [Fact]
    public async Task A_pool_is_kept_for_the_next_stage_of_the_same_devices_and_freed_when_released_or_unloaded()
    {
        var dir = RequireModel();
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        using var provider = new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, parallelism: 2);
        IEmbeddingDevicePoolSource source = provider;
        Assert.Null(source.OwnPoolDeviceId);
        await provider.EmbedAsync(["warm up"], EmbeddingPurpose.Query, Ct);
        Assert.Equal(OnnxEmbeddingProvider.PoolCpuId, source.OwnPoolDeviceId);

        EmbeddingPoolDeviceUse[] twoThreads = [new(OnnxEmbeddingProvider.PoolCpuId, null, 2)];
        var first = await provider.OpenPoolAsync(twoThreads, Ct);
        var vectors = await Assert.Single(first.Executors).EmbedPassagesAsync(["kept pools"], Ct);
        Assert.Single(vectors.Vectors);
        first.Dispose();
        // Kept: its hold on the model's sessions is not a call (the idle unload still sees the model idle).
        Assert.False(provider.Residency.InUse);

        var second = await provider.OpenPoolAsync(twoThreads, Ct);
        Assert.Same(first, second);
        Assert.Equal(vectors.Vectors[0], (await second.Executors[0].EmbedPassagesAsync(["kept pools"], Ct)).Vectors[0]);
        second.Dispose();

        // Other threads: a new pool (the kept one is freed).
        EmbeddingPoolDeviceUse[] oneThread = [new(OnnxEmbeddingProvider.PoolCpuId, null, 1)];
        var third = await provider.OpenPoolAsync(oneThread, Ct);
        Assert.NotSame(first, third);
        third.Dispose();

        // No pool planned any more: the kept pool is freed.
        source.ReleasePools();
        var fourth = await provider.OpenPoolAsync(oneThread, Ct);
        Assert.NotSame(third, fourth);
        fourth.Dispose();

        // The model is unloaded with its kept pool; the next pool is opened again.
        Assert.True(provider.Unload());
        Assert.Null(source.OwnPoolDeviceId);
        var fifth = await provider.OpenPoolAsync(oneThread, Ct);
        Assert.NotSame(fourth, fifth);
        Assert.Single((await fifth.Executors[0].EmbedPassagesAsync(["after the unload"], Ct)).Vectors);
        fifth.Dispose();
    }
}
