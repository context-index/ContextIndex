// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.Core.Indexing;

/// <summary>
/// What a local embedding provider can run at once (the built-in ONNX provider; for the indexing pipeline's consumer side). Calls of
/// <see cref="IEmbeddingProvider.EmbedAsync"/> are thread-safe: up to <see cref="MaxConcurrentCalls"/> concurrent passage calls keep every
/// session busy (on a GPU each session takes one batch at a time; more calls wait for a free session). Providers without this interface are
/// called one batch at a time.
/// </summary>
public interface IEmbeddingCapacity
{
    /// <summary>Concurrent passage calls that still add throughput (GPU: the sessions of all devices; CPU: 1, a call already uses every worker).</summary>
    int MaxConcurrentCalls { get; }

    /// <summary>The model runs on a GPU now (false: the CPU, or not loaded yet).</summary>
    bool OnGpu { get; }

    /// <summary>Padded tokens per GPU batch (the batch budget of the smallest device); 0 on the CPU.</summary>
    int BatchTokens { get; }
}

/// <summary>
/// Passages are not embedded now because the device at hand would produce other vectors than the ones in the profile's vector space
/// (fallback policy "pause", or a switch of the vector space in progress). Nothing is lost: the chunks stay pending and are embedded when the
/// device is back (a new indexing run is queued then). Queries are not affected.
/// </summary>
public sealed class EmbeddingPausedException(string message) : InvalidOperationException(message);

/// <summary>An administrator cancelled loading the local embedding model this call waited for (the next call loads it again).</summary>
public sealed class EmbeddingLoadCancelledException(string message) : InvalidOperationException(message);
