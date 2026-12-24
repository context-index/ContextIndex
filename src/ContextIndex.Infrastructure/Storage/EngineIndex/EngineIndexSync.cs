// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Storage;
using ContextIndex.Engine;
using ContextIndex.Engine.Storage;
using ContextIndex.Infrastructure.Persistence;
using EngineDocumentListQuery = ContextIndex.Engine.DocumentListQuery;

namespace ContextIndex.Infrastructure.Storage.EngineIndex;

/// <param name="Changed">Documents written or deleted.</param>
/// <param name="Version">The knowledge version the index has now (<see cref="KnowledgeIndexHead.Version"/>).</param>
public sealed record EngineIndexSyncResult(int Changed, long Vectors, string Version);

/// <param name="Documents">Documents written so far.</param>
/// <param name="Total">Documents to write.</param>
public sealed record EngineIndexProgress(int Documents, int Total, bool CopyingVectors);

/// <summary>
/// Copies a project's stored documents, chunks and vectors into an engine index: everything into a new one, only the differences into an
/// existing one. It reads the knowledge tables and never writes them, reads no source file and computes no vector.
/// </summary>
/// <remarks>
/// The mapping: the collection is the project, the document key is the id of the stored document, and the ordinal of a chunk is its id, so a hit
/// leads back to the product's ids without a lookup table. Chunk ids are never reused: a document whose first id, last id and number of chunks
/// are the same has the same chunks (<see cref="Token"/>).
/// </remarks>
internal static class EngineIndexSync
{
    /// <summary>Meta key of the engine index: the knowledge version it was last brought to.</summary>
    internal const string VersionKey = "product.version";
    /// <summary>Meta key of the engine index: the vector repair it includes.</summary>
    internal const string RepairKey = "product.vector-repair";

    private const int DocumentPage = 2000;
    private const int BatchDocuments = 100;
    private const int BatchChunks = 500;
    /// <summary>A document with more chunks is written as a stream (bounded memory).</summary>
    private const int StreamedChunks = 2000;
    /// <summary>Knowledge that changes while it is copied is copied again this often.</summary>
    private const int MaxPasses = 5;

    /// <summary>Brings the index to the state of the knowledge tables. Null when these changed during every pass.</summary>
    public static async Task<EngineIndexSyncResult?> RunAsync(IKnowledgeIndexSource source, IndexStoreBase engine, string projectId,
        Func<EngineIndexProgress, Task>? progress, CancellationToken cancellationToken)
    {
        var changed = 0;
        long vectors = 0;
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            var head = await source.GetIndexHeadAsync(cancellationToken);
            var repair = head.VectorRepair ?? "";
            if (!string.Equals(await engine.GetMetaAsync(RepairKey, cancellationToken) ?? "", repair, StringComparison.Ordinal))
            {
                // Stored vectors were replaced. New chunk ids in the index make every open vector cache load the new ones.
                await engine.DeleteCollectionAsync(projectId, cancellationToken);
                await engine.SetMetaAsync(RepairKey, repair, cancellationToken);
            }
            changed += await CopyDocumentsAsync(source, engine, projectId, progress, cancellationToken);
            if (progress is not null) await progress(new EngineIndexProgress(changed, changed, CopyingVectors: true));
            vectors += await CopyVectorsAsync(source, engine, projectId, cancellationToken);
            var after = await source.GetIndexHeadAsync(cancellationToken);
            if (!string.Equals(after.Version, head.Version, StringComparison.Ordinal)) continue;
            await engine.SetMetaAsync(VersionKey, head.Version, cancellationToken);
            return new EngineIndexSyncResult(changed, vectors, head.Version);
        }
        return null;
    }

    internal static string Token(IndexSourceDocument document) =>
        string.Create(CultureInfo.InvariantCulture, $"{document.FirstChunkId}-{document.LastChunkId}-{document.Chunks}");

    internal static string Key(long documentId) => documentId.ToString(CultureInfo.InvariantCulture);

    internal static async Task<List<IndexSourceDocument>> ListSourceAsync(IKnowledgeIndexSource source, string projectId, CancellationToken cancellationToken)
    {
        var documents = new List<IndexSourceDocument>();
        while (true)
        {
            var page = await source.ListIndexDocumentsAsync(projectId, documents.Count == 0 ? 0 : documents[^1].Id, DocumentPage, cancellationToken);
            documents.AddRange(page);
            if (page.Count < DocumentPage) return documents;
        }
    }

    internal static async Task<Dictionary<string, StoredDocument>> ListEngineAsync(IndexStoreBase engine, string projectId, CancellationToken cancellationToken)
    {
        var documents = new Dictionary<string, StoredDocument>(StringComparer.Ordinal);
        long? after = null;
        do
        {
            var page = await engine.ListDocumentsAsync(new EngineDocumentListQuery(projectId) { AfterId = after, Limit = DocumentPage }, cancellationToken);
            foreach (var document in page.Items) documents[document.Key] = document;
            after = page.NextCursor;
        }
        while (after is not null);
        return documents;
    }

    internal static bool IsSame(IndexSourceDocument document, StoredDocument? stored) =>
        stored is not null && stored.ChangeToken == Token(document) && stored.SourceId == document.SourceId && stored.Kind == document.Kind && stored.ChunkCount == document.Chunks;

    private static async Task<int> CopyDocumentsAsync(IKnowledgeIndexSource source, IndexStoreBase engine, string projectId,
        Func<EngineIndexProgress, Task>? progress, CancellationToken cancellationToken)
    {
        var documents = await ListSourceAsync(source, projectId, cancellationToken);
        var stored = await ListEngineAsync(engine, projectId, cancellationToken);
        var keep = documents.Where(d => stored.TryGetValue(Key(d.Id), out var s) && s.SourceId == d.SourceId).Select(d => Key(d.Id)).ToHashSet(StringComparer.Ordinal);
        var gone = stored.Values.Where(s => !keep.Contains(s.Key)).ToList();
        foreach (var group in gone.GroupBy(s => s.SourceId))
        {
            foreach (var keys in group.Select(s => s.Key).Chunk(DocumentPage))
                await engine.DeleteDocumentsAsync(projectId, group.Key, keys, cancellationToken);
        }
        var changed = documents.Where(d => !IsSame(d, stored.GetValueOrDefault(Key(d.Id)))).ToList();
        var written = 0;
        foreach (var batch in Batches(changed))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = batch is [{ Chunks: > StreamedChunks } large]
                ? await engine.UpsertStreamedDocumentAsync(Document(projectId, large, []), StreamAsync(source, large.Id, cancellationToken), cancellationToken)
                : await engine.UpsertDocumentsAsync(await ReadAsync(source, projectId, batch, cancellationToken), cancellationToken);
            if (result.Rejected.Count > 0)
                throw new InvalidOperationException($"ContextIndex Engine refused document {result.Rejected[0].Key}: {result.Rejected[0].Reason.Code}.");
            written += batch.Count;
            if (progress is not null) await progress(new EngineIndexProgress(written, changed.Count, CopyingVectors: false));
        }
        return written + gone.Count;
    }

    private static IEnumerable<IReadOnlyList<IndexSourceDocument>> Batches(IEnumerable<IndexSourceDocument> documents)
    {
        var batch = new List<IndexSourceDocument>();
        long chunks = 0;
        foreach (var document in documents)
        {
            if (batch.Count > 0 && (batch.Count == BatchDocuments || chunks + document.Chunks > BatchChunks))
            {
                yield return batch;
                batch = [];
                chunks = 0;
            }
            batch.Add(document);
            chunks += document.Chunks;
        }
        if (batch.Count > 0) yield return batch;
    }

    private static async Task<IReadOnlyList<IndexDocument>> ReadAsync(IKnowledgeIndexSource source, string projectId, IReadOnlyList<IndexSourceDocument> documents,
        CancellationToken cancellationToken)
    {
        var chunks = (await source.ReadIndexChunksAsync(documents.Select(d => d.Id).ToList(), 0, StreamedChunks + 1, cancellationToken)).ToLookup(c => c.DocumentId);
        return documents.Select(d => Document(projectId, d, chunks[d.Id].Select(Chunk).ToList())).ToList();
    }

    private static async IAsyncEnumerable<DocumentChunk> StreamAsync(IKnowledgeIndexSource source, long documentId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long after = 0;
        while (true)
        {
            var page = await source.ReadIndexChunksAsync([documentId], after, BatchChunks, cancellationToken);
            foreach (var chunk in page) yield return Chunk(chunk);
            if (page.Count < BatchChunks) yield break;
            after = page[^1].Id;
        }
    }

    private static IndexDocument Document(string projectId, IndexSourceDocument document, IReadOnlyList<DocumentChunk> chunks) => new()
    {
        CollectionId = projectId,
        SourceId = document.SourceId,
        Key = Key(document.Id),
        Kind = document.Kind,
        ChangeToken = Token(document),
        ContentHash = Token(document),
        Chunks = chunks,
    };

    /// <summary>
    /// The keyword text is split and folded here exactly like FTS5 does it for the product's own table. The engine keeps marks that the product
    /// drops ("Müller", "muller"), and both engines then index the same words.
    /// </summary>
    private static DocumentChunk Chunk(IndexSourceChunk chunk) =>
        new(checked((int)chunk.Id), chunk.Text, string.Join(' ', KeywordTokenizer.Tokenize(chunk.SearchText)), chunk.TextHash)
        {
            Lines = chunk.StartLine >= 1 && chunk.EndLine >= chunk.StartLine ? new LineRange(chunk.StartLine, chunk.EndLine) : null,
            HeadingPath = string.IsNullOrEmpty(chunk.HeadingPath) ? null : [chunk.HeadingPath],
        };

    private static async Task<long> CopyVectorsAsync(IKnowledgeIndexSource source, IndexStoreBase engine, string projectId, CancellationToken cancellationToken)
    {
        var models = await source.ListVectorModelsAsync(cancellationToken);
        await engine.PruneEmbeddingsAsync(models.ToList(), cancellationToken);
        long copied = 0;
        foreach (var model in models)
        {
            long? after = null;
            long added = 0;
            do
            {
                var page = await engine.GetPendingEmbeddingsPageAsync(projectId, model, after, BatchChunks, cancellationToken);
                var vectors = await source.ReadIndexVectorsAsync(model, page.Items.Select(i => i.TextHash).ToHashSet(StringComparer.Ordinal), cancellationToken);
                var found = page.Items.Where(i => vectors.ContainsKey(i.TextHash)).Select(i => new ChunkEmbedding(i.ChunkId, vectors[i.TextHash])).ToList();
                if (found.Count > 0) await engine.StoreEmbeddingsAsync(projectId, model, found, cancellationToken);
                added += found.Count;
                after = page.NextCursor;
            }
            while (after is not null);
            // Builds or extends the approximate index of the server (PostgreSQL) and optimises the keyword index (SQLite) after a larger copy.
            if (added >= DocumentPage) await engine.MaintainVectorIndexAsync(projectId, model, cancellationToken);
            copied += added;
        }
        return copied;
    }
}
