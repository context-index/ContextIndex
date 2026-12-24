// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Storage;

/// <summary>
/// What a derived search index of a knowledge database compares to know whether it is up to date, read in one query.
/// </summary>
/// <param name="Generation">The change counter: every write of documents or chunks raises it.</param>
/// <param name="LastVectorId">The highest id of a stored vector (ids are never reused).</param>
/// <param name="VectorRepair">Changes whenever stored vectors were deleted to be computed again (<see cref="KnowledgeIndexMeta.VectorRepair"/>).</param>
/// <param name="State">The state of the derived index (<see cref="KnowledgeIndexMeta.State"/>), or null.</param>
public sealed record KnowledgeIndexHead(long Generation, long LastVectorId, string? VectorRepair, string? State)
{
    /// <summary>Equal values mean: the same documents, chunks and vectors.</summary>
    public string Version => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Generation}.{LastVectorId}.{VectorRepair}");
}

/// <summary>Meta keys of the derived search index in a knowledge database.</summary>
public static class KnowledgeIndexMeta
{
    public const string State = "engine.index";
    public const string VectorRepair = "engine.index.repair";
}

/// <summary>A document as a derived index sees it. Chunk ids are never reused, so equal values mean the same chunks.</summary>
public sealed record IndexSourceDocument(long Id, Guid SourceId, string Kind, long FirstChunkId, long LastChunkId, long Chunks);

/// <summary>A chunk with its text for keyword search.</summary>
public sealed record IndexSourceChunk(long Id, long DocumentId, int StartLine, int EndLine, string? HeadingPath, string Text, string SearchText, string TextHash);

/// <summary>
/// Reads what a derived search index of one project is built from: documents, chunks and vectors, never source files. Implemented by both
/// knowledge stores.
/// </summary>
public interface IKnowledgeIndexSource
{
    Task<KnowledgeIndexHead> GetIndexHeadAsync(CancellationToken cancellationToken);

    /// <summary>The documents after <paramref name="afterId"/>, ordered by id.</summary>
    Task<IReadOnlyList<IndexSourceDocument>> ListIndexDocumentsAsync(string projectId, long afterId, int limit, CancellationToken cancellationToken);

    /// <summary>The next chunks after <paramref name="afterChunkId"/> of the documents, ordered by chunk id.</summary>
    Task<IReadOnlyList<IndexSourceChunk>> ReadIndexChunksAsync(IReadOnlyCollection<long> documentIds, long afterChunkId, int limit, CancellationToken cancellationToken);

    /// <summary>The model keys with stored vectors.</summary>
    Task<IReadOnlyList<string>> ListVectorModelsAsync(CancellationToken cancellationToken);

    /// <summary>The stored vectors of a model for chunk text hashes; a hash without a vector is missing.</summary>
    Task<IReadOnlyDictionary<string, float[]>> ReadIndexVectorsAsync(string modelKey, IReadOnlyCollection<string> textHashes, CancellationToken cancellationToken);

    /// <summary>The number of (chunk, model) pairs of the project that have a vector.</summary>
    Task<long> CountChunkVectorsAsync(string projectId, CancellationToken cancellationToken);
}
