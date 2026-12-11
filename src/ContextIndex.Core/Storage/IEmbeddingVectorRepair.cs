// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Storage;

/// <summary>
/// Deletes chosen vectors of a model key (the vector-space guard's repair: vectors embedded on a fallback device whose vectors differ are
/// deleted when the original device is back, so the next indexing run embeds them again there). Implemented by the knowledge stores.
/// </summary>
public interface IEmbeddingVectorRepair
{
    /// <summary>Deletes the vectors of <paramref name="modelKey"/> with these text hashes; returns how many were deleted.</summary>
    Task<int> DeleteEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> textHashes, CancellationToken cancellationToken);
}
