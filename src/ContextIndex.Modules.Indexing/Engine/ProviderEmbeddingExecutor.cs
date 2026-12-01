// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Modules.Indexing.Engine;

/// <summary>
/// The built-in executor: any <see cref="IEmbeddingProvider"/> as one executor that the indexer keeps up to
/// <see cref="EmbeddingExecutorCapacity.MaxConcurrentBatches"/> calls in flight on. Providers are thread-safe (the local ONNX provider shares its
/// sessions between concurrent calls), so a second call in flight tokenizes and prepares the next batch while the device computes the current
/// one, and the CPU path never idles at the end of a call (its workers still take one CPU budget permit per text).
/// </summary>
public sealed class ProviderEmbeddingExecutor(IEmbeddingProvider provider, int concurrentBatches, string id = "default") : IEmbeddingExecutor
{
    public string Id { get; } = id;

    public IEmbeddingProvider Provider => provider;

    public EmbeddingExecutorCapacity Capacity
    {
        get
        {
            var device = provider as IEmbeddingDeviceInfo;
            var kind = device?.DeviceKind ?? (provider is IEmbeddingCapacity capacity
                ? capacity.OnGpu ? EmbeddingDeviceKinds.Gpu : EmbeddingDeviceKinds.Cpu
                : EmbeddingDeviceKinds.Unknown);
            return new EmbeddingExecutorCapacity(Math.Max(1, concurrentBatches), provider.PreferredBatchSize, kind, device?.DeviceName,
                Sessions: Math.Max(1, concurrentBatches));
        }
    }

    public Task<EmbeddingCallResult> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
        EmbeddingTokenCount.EmbedAsync(provider, texts, EmbeddingPurpose.Passage, cancellationToken);
}

/// <summary>
/// The built-in executor factory (priority 0, accepts every provider): one executor with the configured or automatic number of batches in
/// flight. Automatic: what the provider reports it can run at once (<see cref="IEmbeddingCapacity.MaxConcurrentCalls"/>: the sessions of
/// its session pool on all devices, sized by the provider from free video memory; 1 on the CPU, where one call already uses every worker),
/// within the administrator's minimum and maximum. A fixed number applies as it is (calls beyond the provider's sessions wait for a free
/// session). Providers without that interface (servers, plugins) are always called one batch at a time. The session pool itself is
/// configured with the model's hardware settings. Factories with a higher priority may create several executors (devices, replicas).
/// </summary>
public sealed class ProviderEmbeddingExecutorFactory : IEmbeddingExecutorFactory
{
    /// <summary>Upper bound of batches in flight per executor (the same as the plugin API limit).</summary>
    internal const int MaxBatchesInFlight = 16;

    public int Priority => 0;

    public IReadOnlyList<IEmbeddingExecutor>? TryCreate(IEmbeddingProvider provider, EmbeddingSessionPoolOptions options)
    {
        // Providers without a capacity (servers, plugins) are called one batch at a time (the provider contract).
        if (provider is not IEmbeddingCapacity capacity) return [new ProviderEmbeddingExecutor(provider, 1)];
        var batches = options.SessionsPerDevice is { } fixedCount
            ? Math.Clamp(fixedCount, 1, MaxBatchesInFlight)
            : options.Resolve(Math.Max(1, capacity.MaxConcurrentCalls));
        return [new ProviderEmbeddingExecutor(provider, batches)];
    }

    /// <summary>
    /// What "automatic" resolves to for a provider now (shown next to the settings): its sessions (<see cref="IEmbeddingCapacity.MaxConcurrentCalls"/>,
    /// 1 until a GPU model is loaded) within the bounds; 1 for providers without a capacity and without a provider.
    /// </summary>
    public static int AutomaticBatches(IEmbeddingProvider? provider, EmbeddingSessionPoolOptions? bounds = null) =>
        provider is IEmbeddingCapacity capacity ? (bounds ?? new EmbeddingSessionPoolOptions()).Resolve(Math.Max(1, capacity.MaxConcurrentCalls)) : 1;

    /// <summary>What the model computes at once now (its sessions; 1 for providers without a capacity), for the warning next to a fixed number.</summary>
    public static int ModelSessions(IEmbeddingProvider? provider) => provider is IEmbeddingCapacity capacity ? Math.Max(1, capacity.MaxConcurrentCalls) : 1;

    /// <summary>The GC's view of the memory still available to the process (physical memory or the container limit, minus what is in use).</summary>
    public static long AvailableMemoryBytes()
    {
        // Measured at the last garbage collection: the machine's (or container's) memory load against its limit.
        var info = GC.GetGCMemoryInfo();
        return Math.Max(0, info.TotalAvailableMemoryBytes - info.MemoryLoadBytes);
    }
}
