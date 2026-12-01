// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Time and storage estimates for embedding chunks with catalog models (UI, API previews).</summary>
public static class EmbeddingEstimates
{
    /// <summary>Workers of the reference machine (24 logical processors, one worker per physical core).</summary>
    private const int ReferenceParallelism = ModelCatalog.ReferenceProcessorCount / 2;

    /// <summary>The catalog model of a profile that uses the built-in ONNX provider.</summary>
    public static CatalogModel? Catalog(EmbeddingProfile profile) =>
        string.Equals(profile.Provider, "onnx", StringComparison.OrdinalIgnoreCase) ? ModelCatalog.Find(profile.Model) : null;

    /// <summary>
    /// Expected passages per second on this machine: the throughput measured on the reference machine, scaled by the number of
    /// inference workers (one per physical core). A rough estimate: memory bandwidth, CPU generation and other load matter too.
    /// </summary>
    public static double ChunksPerSecond(CatalogModel model) =>
        model.ReferenceChunksPerSecond * OnnxEmbeddingProvider.DefaultParallelism / ReferenceParallelism;

    /// <summary>Estimated time to embed <paramref name="chunks"/> passages with the profile's model; null when unknown (server providers).</summary>
    public static TimeSpan? Duration(EmbeddingProfile profile, long chunks)
    {
        if (chunks <= 0) return TimeSpan.Zero;
        if (Catalog(profile) is not { ReferenceChunksPerSecond: > 0 } model) return null;
        return TimeSpan.FromSeconds(chunks / ChunksPerSecond(model));
    }

    /// <summary>
    /// Approximate storage of new vectors: 32-bit floats per dimension and chunk (indexes and row overhead come on top). Old
    /// vectors stay until the maintenance removes vectors that no profile uses.
    /// </summary>
    public static long VectorBytes(int dimensions, long chunks) => Math.Max(0, chunks) * Math.Max(0, dimensions) * sizeof(float);
}
