// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Numerics.Tensors;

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

/// <summary>Pooling and normalization of model outputs.</summary>
public static class EmbeddingPoolingMath
{
    /// <summary>
    /// Pools the token states of row <paramref name="row"/> of a <c>[rows, paddedLength, dimensions]</c> output whose first
    /// <paramref name="tokens"/> positions are real tokens (right padding).
    /// </summary>
    public static float[] Pool(EmbeddingPooling pooling, ReadOnlySpan<float> hidden, int row, int paddedLength, int tokens, int dimensions)
    {
        var offset = row * paddedLength * dimensions;
        var vector = new float[dimensions];
        switch (pooling)
        {
            case EmbeddingPooling.Cls:
                hidden.Slice(offset, dimensions).CopyTo(vector);
                break;
            case EmbeddingPooling.LastToken:
                hidden.Slice(offset + (tokens - 1) * dimensions, dimensions).CopyTo(vector);
                break;
            default:
                for (var t = 0; t < tokens; t++) TensorPrimitives.Add(vector, hidden.Slice(offset + t * dimensions, dimensions), vector);
                TensorPrimitives.Divide(vector, tokens, vector);
                break;
        }
        return vector;
    }

    /// <summary>
    /// Keeps the first <paramref name="dimensions"/> components (Matryoshka truncation; 0 or the full size keeps all) and
    /// L2-normalizes the result.
    /// </summary>
    public static float[] Finish(float[] vector, int dimensions)
    {
        if (dimensions > 0 && dimensions < vector.Length) vector = vector[..dimensions];
        var norm = TensorPrimitives.Norm(vector);
        if (norm > 0) TensorPrimitives.Divide(vector, norm, vector);
        return vector;
    }
}
