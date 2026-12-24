// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using EngineOnnx = ContextIndex.Engine.Embeddings.Onnx;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// The probe texts of the device check, embedded and compared by ContextIndex Engine (<c>OnnxEmbeddingSession.CheckDevice</c>). The engine only
/// measures: thresholds, policies, the stored probes and what they were measured with (driver, runtime, system, machine) stay in
/// <see cref="EmbeddingVectorGuard"/>. <c>ContextIndex:Embeddings:EngineDeviceCheck</c> = <c>false</c> brings the previous measurement back.
/// </summary>
internal static class EngineDeviceCheck
{
    /// <summary>
    /// The L2-normalized vector of every text alone, with the full size of the model, on a session that runs several texts at the same time (the
    /// CPU). Null when a text has no usable vector: the engine makes no record of such a device.
    /// </summary>
    internal static float[][]? Alone(LocalEmbeddingSession session, IReadOnlyList<string> texts, int maxTokens, int degree, CancellationToken stop)
    {
        // One check for each text: the engine computes the texts of one check one after the other, on one thread.
        var vectors = new float[]?[texts.Count];
        OnnxEmbeddingProvider.RunParallel(() => Parallel.For(0, texts.Count, new ParallelOptions { MaxDegreeOfParallelism = degree },
            i => vectors[i] = Vectors(session.CheckDevice([texts[i]], maxTokens, 1, stop))?[0]));
        return vectors.Contains(null) ? null : Array.ConvertAll(vectors, vector => vector!);
    }

    /// <summary>
    /// The vectors as in <see cref="Alone"/>, and the lowest cosine between a text alone and the same text in a padded batch of at most
    /// <paramref name="batchTokens"/> tokens (null: no two texts shared a batch). Null when a text has no usable vector.
    /// </summary>
    internal static (float[][] Vectors, double? BatchMinCosine)? AloneAndBatched(LocalEmbeddingSession session, IReadOnlyList<string> texts, int maxTokens,
        int batchTokens, CancellationToken stop)
    {
        var check = session.CheckDevice(texts, maxTokens, batchTokens, stop);
        return Vectors(check) is { } vectors ? (vectors, check.Batched is { } batched ? Math.Min(1, batched.Min) : null) : null;
    }

    /// <summary>The sessions return vectors that are not normalized (<see cref="LocalEmbeddingSession"/>); probes are stored normalized.</summary>
    private static float[][]? Vectors(EngineOnnx.EmbeddingDeviceCheck check) =>
        check.Current?.Vectors.Select(vector => EmbeddingPoolingMath.Finish(vector.ToArray(), vector.Length)).ToArray();
}
