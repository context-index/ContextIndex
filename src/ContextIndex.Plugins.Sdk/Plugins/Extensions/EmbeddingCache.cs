// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// A content-addressed embedding cache (extension point <c>embedding-cache</c>), consulted before passages are embedded: by the vector-space
/// identity of the model (<see cref="EmbeddingProfile.ModelKey"/>) and the SHA-256 of the text exactly as it is embedded. Hits are used as they
/// are; misses are embedded and offered to <see cref="StoreAsync"/>. The built-in level stays in place: within one database a text is embedded
/// once per model. A plugin can add a shared level (another server, a team cache). Queries (search input) never pass the cache.
/// </summary>
public interface IEmbeddingCacheProvider : IPluginExtension
{
    /// <summary>
    /// The cached vectors in the order of <paramref name="textHashes"/> (null for a miss). Called with a time limit; a slow or failing cache
    /// counts as a miss for the whole batch.
    /// </summary>
    Task<IReadOnlyList<float[]?>> LookupAsync(EmbeddingCacheKey key, IReadOnlyList<string> textHashes, CancellationToken cancellationToken);

    /// <summary>Offers vectors that were just computed. Failures are logged and ignored.</summary>
    Task StoreAsync(EmbeddingCacheKey key, IReadOnlyList<EmbeddingCacheEntry> entries, CancellationToken cancellationToken);
}

/// <summary>The vector space of cached vectors: model identity and dimensions (a vector of other dimensions is never used).</summary>
public sealed record EmbeddingCacheKey(string ModelKey, int Dimensions);

/// <summary>A vector and the SHA-256 (lower-case hex) of the text it was made from.</summary>
public sealed record EmbeddingCacheEntry(string TextHash, float[] Vector);
