// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Engine.Embeddings.Onnx;
using EngineEmbeddings = ContextIndex.Engine.Embeddings;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>How the token states of a model become one sentence vector.</summary>
public enum EmbeddingPooling
{
    /// <summary>
    /// Not configured (custom models): the model's <c>sentence_embedding</c> output when it has one (sentence-transformers
    /// exports), otherwise <see cref="Mean"/>.
    /// </summary>
    Auto = 0,
    /// <summary>Average of all token states (multilingual-e5).</summary>
    Mean = 1,
    /// <summary>State of the first token, &lt;s&gt; / [CLS] (bge-m3, snowflake-arctic-embed).</summary>
    Cls = 2,
    /// <summary>State of the last real token, the appended end-of-text token (Qwen3-Embedding; causal attention).</summary>
    LastToken = 3,
    /// <summary>The model's own pooled output <c>sentence_embedding</c> (EmbeddingGemma: mean pooling and dense projections inside the graph).</summary>
    SentenceEmbedding = 4,
}

/// <summary>Pooling and normalization of model outputs, computed by ContextIndex Engine (<see cref="VectorPooling"/>).</summary>
public static class EmbeddingPoolingMath
{
    /// <summary>
    /// Pools the token states of row <paramref name="row"/> of a <c>[rows, paddedLength, dimensions]</c> output whose first
    /// <paramref name="tokens"/> positions are real tokens (right padding).
    /// </summary>
    public static float[] Pool(EmbeddingPooling pooling, ReadOnlySpan<float> hidden, int row, int paddedLength, int tokens, int dimensions) =>
        VectorPooling.Pool(ToEngine(pooling), hidden, row, paddedLength, tokens, dimensions);

    /// <summary>The pooling as the engine names it.</summary>
    internal static EngineEmbeddings.EmbeddingPooling ToEngine(EmbeddingPooling pooling) => pooling switch
    {
        EmbeddingPooling.Cls => EngineEmbeddings.EmbeddingPooling.Cls,
        EmbeddingPooling.LastToken => EngineEmbeddings.EmbeddingPooling.LastToken,
        EmbeddingPooling.SentenceEmbedding => EngineEmbeddings.EmbeddingPooling.Model,
        _ => EngineEmbeddings.EmbeddingPooling.Mean,
    };

    /// <summary>
    /// Keeps the first <paramref name="dimensions"/> components (Matryoshka truncation; 0 or the full size keeps all) and
    /// L2-normalizes the result. A vector without a direction (all zero, not finite) is returned as it is.
    /// </summary>
    public static float[] Finish(float[] vector, int dimensions)
    {
        var kept = dimensions > 0 && dimensions < vector.Length ? dimensions : vector.Length;
        return VectorPooling.Finish(vector, kept, EngineEmbeddings.EmbeddingNormalization.L2) ?? vector[..kept];
    }
}
