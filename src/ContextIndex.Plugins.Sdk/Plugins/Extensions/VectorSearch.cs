// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Plugins;

/// <summary>
/// An alternative vector search backend (extension point <c>vector-search</c>, selectable per project): for example an ANN or exact search on
/// a GPU for very large indexes. The backend keeps its own index of the vectors the core stores (it reads them through
/// <see cref="IVectorSource"/>) and answers with text hashes; the core maps them to chunks, applies every search filter and merges the result
/// with the keyword search. While the backend is not <see cref="VectorBackendReadiness.Ready"/> for a project, or fails, the built-in search
/// answers.
/// </summary>
public interface IVectorSearchBackend : IPluginExtension
{
    /// <summary>Whether the backend can answer for the project and model now (called per search; keep it cheap).</summary>
    VectorBackendReadiness GetReadiness(VectorSearchTarget target);

    /// <summary>
    /// Builds or refreshes the backend's index of a project's vectors. Called in the background when the backend is selected, after indexing
    /// runs of the project, when vectors were removed, and once for every project of a selected backend after the web host has started (so a
    /// project indexed by another process, such as the CLI, while the server was down is synchronized). Must be cheap for an index that is
    /// already current.
    /// </summary>
    Task PrepareAsync(VectorSearchTarget target, IVectorSource vectors, CancellationToken cancellationToken);

    /// <summary>The nearest text hashes by cosine similarity (highest first), at most <see cref="VectorSearchQuery.Limit"/>.</summary>
    Task<IReadOnlyList<VectorSearchHit>> SearchAsync(VectorSearchQuery query, CancellationToken cancellationToken);
}

/// <summary>Whether a backend answers for a project.</summary>
public enum VectorBackendReadiness
{
    Ready,
    /// <summary>The index is being built: the built-in search answers meanwhile.</summary>
    Building,
    Unavailable,
}

/// <summary>A project's vectors of one model.</summary>
public sealed record VectorSearchTarget(string ProjectId, string ModelKey);

/// <summary>A search: the query vector (L2-normalized), the projects and how many hashes to return.</summary>
public sealed record VectorSearchQuery(string ModelKey, float[] Vector, IReadOnlyList<string> ProjectIds, int Limit);

/// <summary>A hit: the SHA-256 of the chunk text (several chunks may share it) and the cosine similarity.</summary>
public sealed record VectorSearchHit(string TextHash, double Score);

/// <summary>A stored vector (L2-normalized) and the hash of its text.</summary>
public sealed record StoredVector(string TextHash, float[] Vector);

/// <summary>Read access to the vectors the core stores.</summary>
public interface IVectorSource
{
    /// <summary>The distinct vectors of the model that chunks of the project use.</summary>
    IAsyncEnumerable<StoredVector> ReadAsync(VectorSearchTarget target, CancellationToken cancellationToken);
}
