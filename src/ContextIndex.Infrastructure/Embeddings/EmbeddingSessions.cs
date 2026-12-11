// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Npu;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// How many ONNX Runtime sessions a local model gets on a GPU. Each session holds its own copy of the weights in video memory and about as much
/// host memory; several sessions let the CPU prepare and pool batches while the GPU computes others. Measured on an RTX 5080 Laptop GPU
/// (DirectML, inference only, dotnet/runtime chunk lengths): multilingual-e5-small fp16 343 / 516 / 591 chunks/s and EmbeddingGemma fp32
/// 27 / 50 / 64 chunks/s with 1 / 2 / 4 sessions.
/// </summary>
public static class EmbeddingSessionPolicy
{
    /// <summary>Sessions before session counts were configurable, and the automatic count of a discrete GPU with too little memory for more.</summary>
    public const int DefaultSessions = 2;
    public const int MaxSessions = 4;
    /// <summary>Models up to this size get four sessions automatically (where memory allows); larger ones two.</summary>
    public const long SmallModelBytes = 512L << 20;

    public static bool IsValid(int? sessions) => sessions is null or >= 1 and <= MaxSessions;

    /// <summary>
    /// The sessions on <paramref name="gpu"/>: the administrators' count, else automatic - 1 on an integrated GPU (its batches are small anyway
    /// and it shares the system memory), else 4 for models up to 512 MB when four copies of the weights take at most a quarter of the GPU's memory and their host
    /// memory (measured: about twice the weights per session) at most a quarter of this machine's memory, else 2 (1 when two copies take more than half of the GPU's memory). The memory left next to the chat models is checked when the model loads.
    /// </summary>
    public static int Sessions(EmbeddingGpu gpu, long modelBytes, int? configured = null, long? physicalMemoryBytes = null)
    {
        if (configured is { } own && IsValid(own)) return own;
        if (!gpu.DiscreteLike) return 1;
        if (modelBytes <= 0) return DefaultSessions;
        var ram = physicalMemoryBytes ?? PhysicalMemory();
        // Large models (EmbeddingGemma fp32: 37 / 74 / 73 chunks/s with 1 / 2 / 4 sessions) saturate the GPU with two sessions; small ones
        // (multilingual-e5-small fp16: 229 / 451 chunks/s with 2 / 4) gain up to four.
        if (modelBytes <= SmallModelBytes)
        {
            var bytes = MaxSessions * modelBytes;
            if ((gpu.UsableMemoryBytes <= 0 || bytes <= gpu.UsableMemoryBytes / 4) && (ram <= 0 || 2 * bytes <= ram / 4)) return MaxSessions;
        }
        return gpu.UsableMemoryBytes > 0 && DefaultSessions * modelBytes > gpu.UsableMemoryBytes / 2 ? 1 : DefaultSessions;
    }

    private static long PhysicalMemory()
    {
        try { return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return 0; }
    }
}

/// <summary>
/// The GPU sessions of a loaded model, across its devices (one device in the core; several with an <c>embedding-placement</c> plugin's replicas):
/// a session is leased by one batch at a time, so concurrent calls (indexing runs, search queries, several feeders of the indexing pipeline)
/// share the sessions fairly and never run two batches on one session at once. Thread-safe.
/// </summary>
public sealed class EmbeddingSessionPool : IDisposable
{
    private readonly SemaphoreSlim free;
    private readonly System.Collections.Concurrent.ConcurrentQueue<EmbeddingSessionLease> idle = new();

    public EmbeddingSessionPool(IReadOnlyList<EmbeddingGpuReplica> replicas)
    {
        Replicas = replicas;
        // An NPU runs one call at a time: its replica is one lease, whatever the number of its shapes' sessions.
        foreach (var replica in replicas)
            foreach (var session in replica.NpuShapes is null ? replica.Sessions : replica.Sessions.Take(1)) idle.Enqueue(new EmbeddingSessionLease(replica, session));
        Count = idle.Count;
        free = new SemaphoreSlim(Count, Count);
    }

    public IReadOnlyList<EmbeddingGpuReplica> Replicas { get; }

    /// <summary>Sessions over all devices.</summary>
    public int Count { get; }

    /// <summary>The smallest batch budget of the devices (integrated GPUs take small batches).</summary>
    public int BatchTokens => Replicas.Min(r => r.BatchTokens);

    /// <summary>Waits for a free session.</summary>
    public EmbeddingSessionLease Rent(CancellationToken cancellationToken)
    {
        free.Wait(cancellationToken);
        if (idle.TryDequeue(out var lease)) return lease;
        free.Release();
        throw new InvalidOperationException("The session pool is inconsistent.");
    }

    public void Return(EmbeddingSessionLease lease)
    {
        idle.Enqueue(lease);
        free.Release();
    }

    public void Dispose()
    {
        foreach (var replica in Replicas)
            foreach (var session in replica.Sessions) session.Dispose();
        free.Dispose();
    }
}

/// <summary>A device's sessions of a model: its batch budget and whether it embeds batch-independently (else one text per call).</summary>
/// <param name="NpuShapes">On an NPU: the compiled shapes, one session each (<see cref="Sessions"/> in the same order).</param>
public sealed record EmbeddingGpuReplica(EmbeddingGpu Gpu, InferenceSession[] Sessions, int BatchTokens, bool BatchIndependent, IReadOnlyList<NpuShape>? NpuShapes = null)
{
    /// <summary>The acceleration pack's provider the sessions use (<c>cuda</c>, <c>tensorrt-rtx</c>), null for the built-in one.</summary>
    public string? Provider { get; init; }

    /// <summary>The session of an NPU shape.</summary>
    public InferenceSession SessionOf(NpuShape shape)
    {
        for (var i = 0; i < NpuShapes!.Count; i++)
            if (NpuShapes[i] == shape) return Sessions[i];
        throw new InvalidOperationException($"No NPU session for the shape {shape}.");
    }
}

/// <summary>One session of the pool, leased to one batch.</summary>
public sealed record EmbeddingSessionLease(EmbeddingGpuReplica Replica, InferenceSession Session);
