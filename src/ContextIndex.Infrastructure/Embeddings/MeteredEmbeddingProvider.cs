// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Counts embeddings and times batches of a provider (contextindex.embeddings.*) and marks the profile as busy while a call runs
/// (<see cref="EmbeddingActivity"/>); everything else is passed through, including the token
/// count of the usage statistics (<see cref="EmbeddingTokenCount"/>: the inner provider's own count, else the estimate).
/// </summary>
internal sealed class MeteredEmbeddingProvider(IEmbeddingProvider inner, string? profileId = null, EmbeddingActivity? activity = null,
    Extensions.EmbeddingCacheGate? cache = null)
    : ITokenCountingEmbeddingProvider, IEmbeddingCapacity, IEmbeddingDevicePoolSource, IDisposable
{
    public IEmbeddingProvider Inner => inner;

    /// <summary>The provider behind the metrics decorator (code that needs the concrete provider type).</summary>
    public static IEmbeddingProvider? Unwrap(IEmbeddingProvider? provider) => provider is MeteredEmbeddingProvider metered ? metered.Inner : provider;
    public string ModelKey => inner.ModelKey;
    public int Dimensions => inner.Dimensions;
    public int PreferredBatchSize => inner.PreferredBatchSize;
    public int MaxConcurrentCalls => (inner as IEmbeddingCapacity)?.MaxConcurrentCalls ?? 1;
    public bool OnGpu => (inner as IEmbeddingCapacity)?.OnGpu ?? false;
    public int BatchTokens => (inner as IEmbeddingCapacity)?.BatchTokens ?? 0;

    public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => inner.CheckAvailabilityAsync(cancellationToken);

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
        Cached(purpose)
            ? (await EmbedCountingTokensAsync(inputs, purpose, cancellationToken)).Vectors
            : await MeasureAsync(inputs, purpose, () => inner.EmbedAsync(inputs, purpose, cancellationToken), cancellationToken);

    public Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
        Cached(purpose)
            // Passages through the embedding cache plugin (embedding-cache extension point): only the misses reach the model.
            ? cache!.EmbedAsync(inner.ModelKey, inner.Dimensions, inputs, misses =>
                MeasureAsync(misses, purpose, () => EmbeddingTokenCount.EmbedAsync(inner, misses, purpose, cancellationToken), cancellationToken), cancellationToken)
            : MeasureAsync(inputs, purpose, () => EmbeddingTokenCount.EmbedAsync(inner, inputs, purpose, cancellationToken), cancellationToken);

    private bool Cached(EmbeddingPurpose purpose) => purpose == EmbeddingPurpose.Passage && cache is { Active: true };

    private async Task<T> MeasureAsync<T>(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, Func<Task<T>> embed, CancellationToken cancellationToken)
    {
        // The live model cards: this profile is embedding now (a counter and a timestamp per call).
        using var running = profileId is not null ? activity?.Begin(profileId, purpose) : null;
        var started = Stopwatch.GetTimestamp();
        var success = false;
        try
        {
            var result = await embed();
            success = true;
            return result;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested || success)
                ProductMetrics.EmbeddingBatch(inner.ModelKey, purpose == EmbeddingPurpose.Query ? "query" : "passage", inputs.Count,
                    Stopwatch.GetElapsedTime(started).TotalSeconds, success);
        }
    }

    public bool SupportsDevicePools => inner is IEmbeddingDevicePoolSource { SupportsDevicePools: true };

    public string? OwnPoolDeviceId => (inner as IEmbeddingDevicePoolSource)?.OwnPoolDeviceId;

    public void ReleasePools() => (inner as IEmbeddingDevicePoolSource)?.ReleasePools();

    public Task<EmbeddingPoolCandidates> ListPoolDevicesAsync(CancellationToken cancellationToken) =>
        inner is IEmbeddingDevicePoolSource source ? source.ListPoolDevicesAsync(cancellationToken) : throw new NotSupportedException("The embedding provider has no device pools.");

    /// <summary>The inner provider's pool, each device metered and behind the embedding cache like the provider's own calls.</summary>
    public async Task<IEmbeddingDevicePool> OpenPoolAsync(IReadOnlyList<EmbeddingPoolDeviceUse> devices, CancellationToken cancellationToken)
    {
        if (inner is not IEmbeddingDevicePoolSource source) throw new NotSupportedException("The embedding provider has no device pools.");
        var pool = await source.OpenPoolAsync(devices, cancellationToken);
        return new MeteredPool(this, pool);
    }

    public void Dispose() => (inner as IDisposable)?.Dispose();

    private sealed class MeteredPool(MeteredEmbeddingProvider owner, IEmbeddingDevicePool pool) : IEmbeddingDevicePool
    {
        public IReadOnlyList<IEmbeddingDeviceExecutor> Executors { get; } = pool.Executors.Select(e => (IEmbeddingDeviceExecutor)new MeteredExecutor(owner, e)).ToList();
        public IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused => pool.Refused;
        public void Dispose() => pool.Dispose();
    }

    private sealed class MeteredExecutor(MeteredEmbeddingProvider owner, IEmbeddingDeviceExecutor executor) : IEmbeddingDeviceExecutor
    {
        public string Id => executor.Id;
        public string DeviceId => executor.DeviceId;
        public string PoolDeviceKind => executor.PoolDeviceKind;
        public EmbeddingExecutorCapacity Capacity => executor.Capacity;

        public Task<EmbeddingCallResult> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
            owner.EmbedOnDeviceAsync(executor, texts, cancellationToken);
    }

    private Task<EmbeddingCallResult> EmbedOnDeviceAsync(IEmbeddingDeviceExecutor executor, IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
        Cached(EmbeddingPurpose.Passage)
            ? cache!.EmbedAsync(inner.ModelKey, inner.Dimensions, texts, misses =>
                MeasureAsync(misses, EmbeddingPurpose.Passage, () => executor.EmbedPassagesAsync(misses, cancellationToken), cancellationToken), cancellationToken)
            : MeasureAsync(texts, EmbeddingPurpose.Passage, () => executor.EmbedPassagesAsync(texts, cancellationToken), cancellationToken);
}
