// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using System.Globalization;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// The knowledge index as the application modules see it: one logical store that routes every call to the database of the
/// projects involved. Project-scoped calls go to the project's active database; id-scoped calls are routed by the storage slot
/// encoded in the id (<see cref="KnowledgeIds"/>); multi-project reads fan out to the databases of the projects with bounded
/// concurrency and merge the results. Rankings of different databases are merged by rank (reciprocal-rank fusion), never by
/// comparing raw BM25/ts_rank or vector scores of different engines. Rows are only returned from a project's active database.
/// </summary>
public sealed partial class KnowledgeStoreRouter(
    SharedKnowledgeStore shared,
    StorageCatalog catalog,
    KnowledgeStorePool pool,
    ContextIndexOptions options,
    ProjectDatabaseLocator locator,
    KeyDigestCache digests,
    ILogger<KnowledgeStoreRouter> logger,
    KnowledgeWriteMeter? writes = null,
    EngineIndex.EngineIndexes? engine = null) : IKnowledgeIndexWriter, IKnowledgeIndexReader, IKnowledgeSchemaInitializer, IVectorIndexMaintenance, IKnowledgeStoreOperations
{
    public IDisposable BeginOperation() => pool.BeginOperation();

    private const int RrfK = 60;

    private ProjectStorageOptions Storage => options.Storage;

    // ------------------------------------------------------------------ routing helpers

    /// <summary>A database and the projects of a request that live in it.</summary>
    private sealed record Group(int Slot, ProjectDatabase? Database, List<string> Projects);

    private sealed class Handle(IKnowledgeStore store, StoreLease? lease) : IDisposable
    {
        public IKnowledgeStore Store { get; } = store;
        public void Dispose() => lease?.Dispose();
    }

    private async Task<Handle> OpenAsync(ProjectDatabase? database, CancellationToken cancellationToken)
    {
        if (database is null) return new Handle(shared.Store, null);
        try
        {
            var lease = await pool.AcquireAsync(database, cancellationToken);
            return new Handle(lease.Store, lease);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ProjectStorageUnavailableException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The {Provider} knowledge database of project {Project} could not be opened", database.Provider, database.ProjectId);
            throw new ProjectStorageUnavailableException(
                ServiceMessages.Format(ServiceMessages.StorageDatabaseUnavailable, ProviderName(database.Provider), database.ProjectId), database.ProjectId);
        }
    }

    private async Task<(Handle Handle, int Slot)> OpenProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        if (route.UnavailableReason is { } reason) throw new ProjectStorageUnavailableException(reason, projectId);
        return (await OpenAsync(route.Database, cancellationToken), route.Slot);
    }

    private async Task<(Handle? Handle, int Slot)> OpenSlotAsync(int slot, CancellationToken cancellationToken)
    {
        if (slot == 0) return (new Handle(shared.Store, null), 0);
        var database = await catalog.BySlotAsync(slot, cancellationToken);
        return database is null ? (null, slot) : (await OpenAsync(database, cancellationToken), slot);
    }

    private async Task<List<Group>> GroupAsync(IEnumerable<string> projectIds, PartialFailureCollector? failures, CancellationToken cancellationToken)
    {
        var groups = new Dictionary<int, Group>();
        foreach (var projectId in projectIds.Distinct(StringComparer.Ordinal))
        {
            var route = await catalog.RouteAsync(projectId, cancellationToken);
            if (route.UnavailableReason is { } reason)
            {
                if (failures is null) throw new ProjectStorageUnavailableException(reason, projectId);
                failures.Add([projectId], reason);
                continue;
            }
            if (!groups.TryGetValue(route.Slot, out var group)) groups[route.Slot] = group = new Group(route.Slot, route.Database, []);
            group.Projects.Add(projectId);
        }
        return groups.Values.OrderBy(g => g.Slot).ToList();
    }

    /// <summary>
    /// Runs <paramref name="query"/> per database with bounded concurrency. With a failure collector, failing or slow
    /// databases are reported (per project) and skipped; without one, the first failure is thrown.
    /// </summary>
    private async Task<List<(Group Group, T Result)>> FanOutAsync<T>(IEnumerable<string> projectIds, PartialFailureCollector? failures,
        Func<IKnowledgeStore, Group, CancellationToken, Task<T>> query, CancellationToken cancellationToken, Func<Group, bool>? skip = null)
    {
        var groups = await GroupAsync(projectIds, failures, cancellationToken);
        if (skip is not null) groups = groups.Where(g => !skip(g)).ToList();
        return await FanOutAsync(groups, failures, query, cancellationToken);
    }

    private async Task<List<(Group Group, T Result)>> FanOutAsync<T>(List<Group> groups, PartialFailureCollector? failures,
        Func<IKnowledgeStore, Group, CancellationToken, Task<T>> query, CancellationToken cancellationToken)
    {
        if (groups.Count == 0) return [];
        if (groups.Count == 1 && failures is null)
        {
            using var handle = await OpenAsync(groups[0].Database, cancellationToken);
            return [(groups[0], await query(handle.Store, groups[0], cancellationToken))];
        }
        var results = new (Group, T)?[groups.Count];
        using var throttle = new SemaphoreSlim(Math.Clamp(Storage.FederatedQueryConcurrency, 1, 64));
        var tasks = groups.Select(async (group, index) =>
        {
            await throttle.WaitAsync(cancellationToken);
            try
            {
                if (failures is null)
                {
                    using var handle = await OpenAsync(group.Database, cancellationToken);
                    results[index] = (group, await query(handle.Store, group, cancellationToken));
                    return;
                }
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(Storage.ProjectQueryTimeoutSeconds, 1, 3600)));
                try
                {
                    using var handle = await OpenAsync(group.Database, timeout.Token);
                    results[index] = (group, await query(handle.Store, group, timeout.Token));
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    failures.Add(group.Projects, ServiceMessages.Format(ServiceMessages.StorageQueryTimeout, Storage.ProjectQueryTimeoutSeconds));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Federated read failed for projects {Projects}", string.Join(", ", group.Projects));
                    failures.Add(group.Projects, ex is ProjectStorageUnavailableException ? ex.Message : ServiceMessages.StorageQueryError);
                }
            }
            finally
            {
                throttle.Release();
            }
        }).ToList();
        await Task.WhenAll(tasks);
        return results.Where(r => r.HasValue).Select(r => r!.Value).ToList();
    }

    /// <summary>Groups global ids by slot and decodes them.</summary>
    private static Dictionary<int, List<long>> BySlot(IEnumerable<long> ids)
    {
        var result = new Dictionary<int, List<long>>();
        foreach (var id in ids)
        {
            var slot = KnowledgeIds.SlotOf(id);
            if (slot < 0) continue;
            if (!result.TryGetValue(slot, out var list)) result[slot] = list = [];
            list.Add(KnowledgeIds.LocalOf(id));
        }
        return result;
    }

    /// <summary>True when <paramref name="projectId"/> is currently served by <paramref name="slot"/> (stale copies in other databases are hidden).</summary>
    private async ValueTask<bool> OwnsAsync(int slot, string projectId, CancellationToken cancellationToken)
    {
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        return route.UnavailableReason is null && route.Slot == slot;
    }

    private async Task<List<T>> OwnedAsync<T>(int slot, IEnumerable<T> rows, Func<T, string> project, CancellationToken cancellationToken)
    {
        var result = new List<T>();
        var owned = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var id = project(row);
            if (!owned.TryGetValue(id, out var ok)) owned[id] = ok = await OwnsAsync(slot, id, cancellationToken);
            if (ok) result.Add(row);
        }
        return result;
    }

    private static string ProviderName(StorageProviderKind provider) => provider == StorageProviderKind.PostgreSql ? "PostgreSQL" : "SQLite";

    /// <summary>
    /// Merges per-database rankings into one list of the best <paramref name="limit"/> hits. Lists whose scores are comparable
    /// (<paramref name="lists"/> entries with the same scale: the same full-text engine, or cosine similarity of the same embedding
    /// model) are merged by score; lists of different scales are fused by rank (reciprocal-rank fusion), so BM25 of SQLite FTS5
    /// is never compared with PostgreSQL's IDF-weighted ts_rank. Keyword lists of several databases of one engine are only
    /// comparable after <see cref="RescoreWithCorpusStatistics"/> (corpus-wide IDF).
    /// </summary>
    internal static List<ChunkScore> Merge(IReadOnlyList<(string Scale, IReadOnlyList<ChunkScore> Hits)> lists, int limit)
    {
        if (lists.Count == 1) return lists[0].Hits.Take(limit).ToList();
        var byScale = lists.GroupBy(l => l.Scale, StringComparer.Ordinal)
            .Select(g => g.SelectMany(l => l.Hits).OrderByDescending(h => h.Score).ThenBy(h => h.ChunkId).Take(limit).ToList())
            .ToList();
        if (byScale.Count == 1) return byScale[0];
        var merged = new List<(ChunkScore Hit, double Score, int List, int Rank)>();
        for (var l = 0; l < byScale.Count; l++)
            for (var rank = 0; rank < byScale[l].Count; rank++)
                merged.Add((byScale[l][rank], 1.0 / (RrfK + rank + 1), l, rank));
        return merged.OrderByDescending(m => m.Score).ThenBy(m => m.Rank).ThenBy(m => m.List).Take(limit)
            .Select(m => m.Hit with { Score = m.Score }).ToList();
    }

    /// <summary>
    /// Re-scores the keyword hits of several databases of one engine with corpus-wide statistics: the IDF of every query term
    /// from the rows of all databases together (FTS5's formula; PostgreSQL uses the same weighting), multiplied with the
    /// term-frequency factor each database computed for its hits, re-normalized from the database's average chunk length to the
    /// corpus-wide one when the databases report lengths. The scores are then those of one index over all of them. Without
    /// this, a term that is common in a small project (low IDF there) but rare overall made the small project's best matches
    /// lose against weak matches of a large project.
    /// </summary>
    internal static List<IReadOnlyList<ChunkScore>> RescoreWithCorpusStatistics(IReadOnlyList<KeywordCorpusResult> results)
    {
        var rows = results.Sum(r => r.Rows);
        var terms = results.Count == 0 ? 0 : results.Max(r => r.TermRows.Count);
        var idf = new double[terms];
        for (var t = 0; t < terms; t++)
        {
            var term = t;
            idf[t] = KeywordCorpusResult.Bm25Idf(rows, results.Sum(r => term < r.TermRows.Count ? r.TermRows[term] : 0));
        }
        var withLengths = results.Count > 0 && rows > 0 && results.All(r => r.TotalLength > 0 && r.Normalization != KeywordLengthNormalization.None);
        var globalAverage = withLengths ? results.Sum(r => r.TotalLength) / rows : 0;
        return results.Select(r =>
            {
                var localAverage = r.Rows > 0 ? r.TotalLength / r.Rows : 0;
                return (IReadOnlyList<ChunkScore>)r.Hits
                    .Select(h => h.Hit with
                    {
                        Score = h.TermWeights.Select((w, t) => t >= terms ? 0
                            : idf[t] * (withLengths ? KeywordCorpusResult.Renormalize(r.Normalization, w, h.Length, localAverage, globalAverage) : w)).Sum(),
                    })
                    .OrderByDescending(h => h.Score).ThenBy(h => h.ChunkId).ToList();
            })
            .ToList();
    }

    private string EngineOf(Group group) => ProjectStorageProviders.For(group.Database?.Provider ?? shared.ProviderKind);

    // ------------------------------------------------------------------ schema

    /// <summary>Initializes the shared knowledge tables; project databases are checked when they are opened.</summary>
    public Task InitializeAsync(CancellationToken cancellationToken) => shared.Store.InitializeAsync(cancellationToken);

    /// <summary>Checks (and, when the policy allows, upgrades) the shared knowledge tables of the management database.</summary>
    public Task EnsureSchemaAsync(KnowledgeSchemaPolicy policy, CancellationToken cancellationToken) => shared.Store.EnsureSchemaAsync(policy, cancellationToken);

    // ------------------------------------------------------------------ writes

    public async Task<IReadOnlyList<StoredDocumentState>> GetDocumentStatesAsync(string projectId, Guid sourceId, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
            return (await handle.Store.GetDocumentStatesAsync(projectId, sourceId, cancellationToken))
                .Select(s => s with { Id = KnowledgeIds.Encode(slot, s.Id) }).ToList();
    }

    public async Task<long> UpsertDocumentAsync(DocumentWrite document, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(document.ProjectId, cancellationToken);
        using (handle)
        {
            long? existing = document.ExistingId is { } id && KnowledgeIds.SlotOf(id) == slot ? KnowledgeIds.LocalOf(id) : null;
            var write = existing == document.ExistingId ? document : CopyWithExistingId(document, existing);
            digests.Invalidate(slot);
            var stored = KnowledgeIds.Encode(slot, await handle.Store.UpsertDocumentAsync(write, cancellationToken));
            writes?.RecordDocument(document);
            return stored;
        }
    }

    /// <summary>A streamed large file of a project (its chunks arrive in batches), in the project's database.</summary>
    public async Task<long> UpsertStreamedDocumentAsync(DocumentWrite document, IAsyncEnumerable<IReadOnlyList<ChunkWrite>> chunks, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(document.ProjectId, cancellationToken);
        using (handle)
        {
            long? existing = document.ExistingId is { } id && KnowledgeIds.SlotOf(id) == slot ? KnowledgeIds.LocalOf(id) : null;
            var write = existing == document.ExistingId ? document : CopyWithExistingId(document, existing);
            digests.Invalidate(slot);
            var stored = KnowledgeIds.Encode(slot, await handle.Store.UpsertStreamedDocumentAsync(write, chunks, cancellationToken));
            digests.Invalidate(slot);
            writes?.RecordDocument(document);
            return stored;
        }
    }

    /// <summary>Documents of one project in one transaction of its database (the pipeline's batched writer); ids in input order.</summary>
    public async Task<IReadOnlyList<long>> UpsertDocumentsAsync(IReadOnlyList<DocumentWrite> documents, CancellationToken cancellationToken)
    {
        if (documents.Count == 0) return [];
        var ids = new long[documents.Count];
        // In practice one project per batch; documents of other projects (other databases) are written per project, in order.
        foreach (var group in documents.Select((d, i) => (Document: d, Index: i)).GroupBy(x => x.Document.ProjectId, StringComparer.Ordinal))
        {
            var (handle, slot) = await OpenProjectAsync(group.Key, cancellationToken);
            using (handle)
            {
                var batch = group.Select(x => x.Document.ExistingId is { } id && KnowledgeIds.SlotOf(id) == slot
                    ? x.Document.ExistingId == KnowledgeIds.LocalOf(id) ? x.Document : x.Document.WithExistingId(KnowledgeIds.LocalOf(id))
                    : x.Document.ExistingId is null ? x.Document : x.Document.WithExistingId(null)).ToList();
                digests.Invalidate(slot);
                var stored = await handle.Store.UpsertDocumentsAsync(batch, cancellationToken);
                var k = 0;
                foreach (var (document, index) in group)
                {
                    ids[index] = KnowledgeIds.Encode(slot, stored[k++]);
                    writes?.RecordDocument(document);
                }
            }
        }
        return ids;
    }

    public async Task UpdateDocumentRevisionsAsync(IReadOnlyList<DocumentRevisionUpdate> updates, CancellationToken cancellationToken)
    {
        foreach (var group in updates.GroupBy(u => KnowledgeIds.SlotOf(u.DocumentId)))
        {
            var (handle, _) = await OpenSlotAsync(group.Key, cancellationToken);
            if (handle is null) continue;
            using (handle)
                await handle.Store.UpdateDocumentRevisionsAsync(group.Select(u => u with { DocumentId = KnowledgeIds.LocalOf(u.DocumentId) }).ToList(), cancellationToken);
        }
    }

    public async Task<IReadOnlyList<long>> GetDocumentIdsIndexedSinceAsync(string projectId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
            return (await handle.Store.GetDocumentIdsIndexedSinceAsync(projectId, since, cancellationToken)).Select(id => KnowledgeIds.Encode(slot, id)).ToList();
    }

    private static DocumentWrite CopyWithExistingId(DocumentWrite d, long? existingId) => new()
    {
        ExistingId = existingId, ProjectId = d.ProjectId, SourceId = d.SourceId, SourceName = d.SourceName, Path = d.Path, DocumentKey = d.DocumentKey,
        Title = d.Title, Kind = d.Kind, Numbering = d.Numbering, Language = d.Language, Content = d.Content, ContentHash = d.ContentHash, SizeBytes = d.SizeBytes,
        LineCount = d.LineCount, ModifiedAt = d.ModifiedAt, ChangeToken = d.ChangeToken, GitBranch = d.GitBranch, GitCommit = d.GitCommit,
        Uncommitted = d.Uncommitted, Scope = d.Scope, AnalyzerFingerprint = d.AnalyzerFingerprint, AnalysisStatus = d.AnalysisStatus, Chunks = d.Chunks,
        Sections = d.Sections, Entities = d.Entities, Relations = d.Relations,
    };

    public async Task UpdateDocumentRevisionAsync(long documentId, DateTimeOffset? modifiedAt, string? changeToken, string? gitBranch, string? gitCommit,
        bool uncommitted, CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenSlotAsync(KnowledgeIds.SlotOf(documentId), cancellationToken);
        if (handle is null) return;
        using (handle)
            await handle.Store.UpdateDocumentRevisionAsync(KnowledgeIds.LocalOf(documentId), modifiedAt, changeToken, gitBranch, gitCommit, uncommitted, cancellationToken);
    }

    public async Task ReplaceAnalysisAsync(IReadOnlyList<AnalysisReplacement> replacements, CancellationToken cancellationToken)
    {
        foreach (var group in replacements.GroupBy(r => KnowledgeIds.SlotOf(r.DocumentId)))
        {
            var (handle, _) = await OpenSlotAsync(group.Key, cancellationToken);
            if (handle is null) continue;
            using (handle)
            {
                digests.Invalidate(group.Key);
                var local = group.Select(r => r with { DocumentId = KnowledgeIds.LocalOf(r.DocumentId) }).ToList();
                await handle.Store.ReplaceAnalysisAsync(local, cancellationToken);
                // Facts of the corpus analyzers and the linker: rows of this database that are not attributed to one project here.
                var facts = local.Sum(r => (long)r.Entities.Count + r.Relations.Count);
                writes?.Record(null, facts, 64 * facts);
            }
        }
    }

    public async Task DeleteDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken)
    {
        foreach (var (slot, ids) in BySlot(documentIds))
        {
            var (handle, _) = await OpenSlotAsync(slot, cancellationToken);
            if (handle is null) continue;
            digests.Invalidate(slot);
            using (handle) await handle.Store.DeleteDocumentsAsync(ids, cancellationToken);
        }
    }

    public async Task DeleteSourceAsync(string projectId, Guid sourceId, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        digests.Invalidate(slot);
        using (handle) await handle.Store.DeleteSourceAsync(projectId, sourceId, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetSourceIdsAsync(string projectId, CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle) return await handle.Store.GetSourceIdsAsync(projectId, cancellationToken);
    }

    public async Task DeleteProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        if (route.UnavailableReason is not null) return;
        using var handle = await OpenAsync(route.Database, cancellationToken);
        digests.Invalidate(route.Slot);
        await handle.Store.DeleteProjectAsync(projectId, cancellationToken);
    }

    public async Task<string?> GetDocumentContentAsync(long documentId, CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenSlotAsync(KnowledgeIds.SlotOf(documentId), cancellationToken);
        if (handle is null) return null;
        using (handle) return await handle.Store.GetDocumentContentAsync(KnowledgeIds.LocalOf(documentId), cancellationToken);
    }

    public async Task<IReadOnlyList<EmbeddingWorkItem>> GetPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, int limit,
        CancellationToken cancellationToken)
    {
        var results = await FanOutAsync(projectIds, null, (store, group, ct) => store.GetPendingEmbeddingsAsync(modelKey, group.Projects, limit, ct), cancellationToken);
        return results.SelectMany(r => r.Result).DistinctBy(w => w.TextHash).Take(limit).ToList();
    }

    /// <summary>
    /// The keyset page of one database: the embedding stage asks per project, and a project lives in one database. The chunk ids of the page and
    /// its cursor are that database's own ids (the cursor only travels back into the same call). Several databases: each answers the same
    /// cursor, which is only meaningful for one of them, so the default (cursor-less) page is used then.
    /// </summary>
    public async Task<EmbeddingWorkPage> GetPendingEmbeddingsPageAsync(EmbeddingWorkQuery query, CancellationToken cancellationToken)
    {
        var groups = await GroupAsync(query.ProjectIds, null, cancellationToken);
        if (groups.Count == 1)
        {
            using var handle = await OpenAsync(groups[0].Database, cancellationToken);
            return await handle.Store.GetPendingEmbeddingsPageAsync(query with { ProjectIds = groups[0].Projects }, cancellationToken);
        }
        var items = await GetPendingEmbeddingsAsync(query.ModelKey, query.ProjectIds, query.Limit, cancellationToken);
        return new EmbeddingWorkPage(items.Select(i => new EmbeddingWorkPageItem(0, i.TextHash, i.Text)).ToList(), query.AfterChunkId, items.Count < query.Limit);
    }

    public async Task<EmbeddingWorkStart> GetPendingEmbeddingsStartAsync(EmbeddingWorkQuery query, CancellationToken cancellationToken)
    {
        var groups = await GroupAsync(query.ProjectIds, null, cancellationToken);
        if (groups.Count != 1) return new EmbeddingWorkStart(1, long.MaxValue);
        using var handle = await OpenAsync(groups[0].Database, cancellationToken);
        return await handle.Store.GetPendingEmbeddingsStartAsync(query with { ProjectIds = groups[0].Projects }, cancellationToken);
    }

    public async Task<long> CountExcludedPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, IReadOnlyCollection<string> excludedFolders,
        CancellationToken cancellationToken) =>
        (await FanOutAsync(projectIds, null, (store, group, ct) => store.CountExcludedPendingEmbeddingsAsync(modelKey, group.Projects, excludedFolders, ct), cancellationToken))
        .Sum(r => r.Result);

    public async Task<long> CountChunksAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken) =>
        (await FanOutAsync(projectIds, null, (store, group, ct) => store.CountChunksAsync(group.Projects, ct), cancellationToken)).Sum(r => Math.Max(0, r.Result));

    // ------------------------------------------------------------------ vector index maintenance (databases that have approximate indexes)

    public async Task<IReadOnlyList<VectorIndexStatus>> GetVectorIndexStatesAsync(string projectId, CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
            return handle.Store is IVectorIndexMaintenance maintenance ? await maintenance.GetVectorIndexStatesAsync(projectId, cancellationToken) : [];
    }

    public async Task<string> BeginVectorBulkLoadAsync(string projectId, string modelKey, int dimensions, long expectedVectors, VectorIndexOptions options,
        CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
            return handle.Store is IVectorIndexMaintenance maintenance
                ? await maintenance.BeginVectorBulkLoadAsync(projectId, modelKey, dimensions, expectedVectors, options, cancellationToken)
                : VectorIndexStates.None;
    }

    public async Task<VectorIndexStatus> CompleteVectorBulkLoadAsync(string projectId, string modelKey, int dimensions, VectorIndexOptions options,
        CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
            return handle.Store is IVectorIndexMaintenance maintenance
                ? await maintenance.CompleteVectorBulkLoadAsync(projectId, modelKey, dimensions, options, cancellationToken)
                : new VectorIndexStatus(modelKey, dimensions, VectorIndexStates.None, 0, "Exact search (this database has no approximate vector index).");
    }

    public async Task<long> CountPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken) =>
        (await FanOutAsync(projectIds, null, (store, group, ct) => store.CountPendingEmbeddingsAsync(modelKey, group.Projects, ct), cancellationToken))
        .Sum(r => r.Result);

    public async Task StoreEmbeddingsAsync(string projectId, string modelKey, int dimensions, IReadOnlyList<(string TextHash, float[] Vector)> vectors,
        CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle) await handle.Store.StoreEmbeddingsAsync(projectId, modelKey, dimensions, vectors, cancellationToken);
        writes?.RecordVectors(projectId, vectors.Count, dimensions);
    }

    public async Task StoreEmbeddingTokenCountsAsync(string projectId, string modelKey, IReadOnlyList<(string TextHash, int Tokens)> counts,
        CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle) await handle.Store.StoreEmbeddingTokenCountsAsync(projectId, modelKey, counts, cancellationToken);
    }

    public async Task UpdateDocumentTokenCountsAsync(string projectId, string modelKey, CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle) await handle.Store.UpdateDocumentTokenCountsAsync(projectId, modelKey, cancellationToken);
    }

    /// <summary>Prunes the shared tables and every active project database (daily maintenance).</summary>
    public async Task<int> PruneEmbeddingsAsync(IReadOnlyCollection<string> activeModelKeys, CancellationToken cancellationToken)
    {
        var removed = await shared.Store.PruneEmbeddingsAsync(activeModelKeys, cancellationToken);
        foreach (var database in await catalog.ActiveDatabasesAsync(cancellationToken))
        {
            try
            {
                using var handle = await OpenAsync(database, cancellationToken);
                removed += await handle.Store.PruneEmbeddingsAsync(activeModelKeys, cancellationToken);
            }
            catch (ProjectStorageUnavailableException ex)
            {
                logger.LogWarning("Skipping vector pruning of project {Project}: {Reason}", database.ProjectId, ex.Message);
            }
        }
        return removed;
    }

    public async Task<IReadOnlyList<EntityCatalogItem>> GetEntityCatalogAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken) =>
        (await FanOutAsync(projectIds, null, (store, group, ct) => store.GetEntityCatalogAsync(group.Projects, ct), cancellationToken))
        .SelectMany(r => r.Result.Select(e => e with { Id = KnowledgeIds.Encode(r.Group.Slot, e.Id), DocumentId = KnowledgeIds.Encode(r.Group.Slot, e.DocumentId) }))
        .ToList();

    public async Task<IReadOnlyList<RelationTargetItem>> GetRelationTargetsAsync(string projectId, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
            return (await handle.Store.GetRelationTargetsAsync(projectId, cancellationToken)).Select(r => r with { Id = KnowledgeIds.Encode(slot, r.Id) }).ToList();
    }

    public async Task UpdateResolutionsAsync(IReadOnlyList<RelationResolution> resolutions, CancellationToken cancellationToken)
    {
        foreach (var group in resolutions.GroupBy(r => KnowledgeIds.SlotOf(r.RelationId)))
        {
            var (handle, _) = await OpenSlotAsync(group.Key, cancellationToken);
            if (handle is null) continue;
            digests.Invalidate(group.Key);
            using (handle)
                await handle.Store.UpdateResolutionsAsync(group.Select(r => r with { RelationId = KnowledgeIds.LocalOf(r.RelationId) }).ToList(), cancellationToken);
        }
    }

    public async IAsyncEnumerable<(long DocumentId, int StartLine, string Text)> StreamChunkTextsAsync(string projectId, IReadOnlyCollection<long>? documentIds,
        IReadOnlyCollection<string> documentKinds, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
        {
            var local = documentIds?.Where(id => KnowledgeIds.SlotOf(id) == slot).Select(KnowledgeIds.LocalOf).ToList();
            if (local is { Count: 0 } && documentIds is { Count: > 0 }) yield break;
            await foreach (var (documentId, startLine, text) in handle.Store.StreamChunkTextsAsync(projectId, local, documentKinds, cancellationToken))
                yield return (KnowledgeIds.Encode(slot, documentId), startLine, text);
        }
    }

    public async Task<IReadOnlyList<(long DocumentId, string DocumentKey, string Kind)>> ListDocumentKeysAsync(string projectId, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
            return (await handle.Store.ListDocumentKeysAsync(projectId, cancellationToken)).Select(d => (KnowledgeIds.Encode(slot, d.DocumentId), d.DocumentKey, d.Kind)).ToList();
    }

    public async Task<string?> GetMetaAsync(string projectId, string key, CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle) return await handle.Store.GetMetaAsync(projectId, key, cancellationToken);
    }

    public async Task SetMetaAsync(string projectId, string key, string value, CancellationToken cancellationToken)
    {
        var (handle, _) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle) await handle.Store.SetMetaAsync(projectId, key, value, cancellationToken);
    }

    /// <summary>The storage slot and generation of the project's database ("slot:generation"): a moved project never matches an old value.</summary>
    public async Task<string?> GetProjectKnowledgeVersionAsync(string projectId, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
            return slot.ToString(CultureInfo.InvariantCulture) + ":" + (await handle.Store.GetGenerationAsync(cancellationToken)).ToString(CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ reads

    public async Task<IReadOnlyList<ChunkScore>> KeywordSearchAsync(KeywordSearchRequest request, CancellationToken cancellationToken)
    {
        var groups = await GroupAsync(request.Filter.ProjectIds, request.Failures, cancellationToken);
        // Both engines weight terms with the IDF of their own database: scores of several databases of one engine are only
        // comparable with corpus-wide statistics (see RescoreWithCorpusStatistics). A search in one database per engine (the
        // usual single-project search) keeps the plain query.
        var corpusWide = groups.GroupBy(EngineOf, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var lists = await FanOutAsync(groups, request.Failures, async (store, group, ct) =>
        {
            var scoped = request with { Filter = request.Filter with { ProjectIds = group.Projects }, Failures = null };
            return corpusWide.Contains(EngineOf(group)) && store is IKeywordCorpusScoring scoring
                ? new KeywordList(null, await scoring.KeywordSearchWithCorpusStatisticsAsync(scoped, ct))
                : new KeywordList(engine is not null && await engine.TryKeywordSearchAsync(store, group.Database, scoped, ct) is { } found
                    ? found : await store.KeywordSearchAsync(scoped, ct), null);
        }, cancellationToken);
        var hits = lists.Select(l => l.Result.Hits).ToArray();
        foreach (var engine in lists.Select((l, i) => (Engine: EngineOf(l.Group), Index: i, l.Result.Corpus)).Where(x => x.Corpus is not null).GroupBy(x => x.Engine))
        {
            var rescored = RescoreWithCorpusStatistics(engine.Select(x => x.Corpus!).ToList());
            foreach (var (item, list) in engine.Zip(rescored)) hits[item.Index] = list;
        }
        return Merge(lists.Select((l, i) => (EngineOf(l.Group), (IReadOnlyList<ChunkScore>)hits[i]!.Select(h => Encode(l.Group.Slot, h)).ToList())).ToList(),
            request.Limit);
    }

    /// <summary>Keyword hits of one database: plain, or with the corpus statistics for re-scoring.</summary>
    private sealed record KeywordList(IReadOnlyList<ChunkScore>? Hits, KeywordCorpusResult? Corpus);

    public async Task<IReadOnlyList<ChunkScore>> VectorSearchAsync(VectorSearchRequest request, CancellationToken cancellationToken)
    {
        var lists = await FanOutAsync(request.Filter.ProjectIds, request.Failures,
            async (store, group, ct) =>
            {
                var scoped = request with { Filter = request.Filter with { ProjectIds = group.Projects }, Failures = null };
                return engine is not null && await engine.TryVectorSearchAsync(store, group.Database, scoped, ct) is { } found ? found : await store.VectorSearchAsync(scoped, ct);
            },
            cancellationToken);
        // One model per request: cosine similarities of the same vector space are comparable across databases and providers.
        return Merge(lists.Select(l => ("cosine", (IReadOnlyList<ChunkScore>)l.Result.Select(h => Encode(l.Group.Slot, h)).ToList())).ToList(), request.Limit);
    }

    public async Task PrepareVectorSearchAsync(VectorSearchRequest request, CancellationToken cancellationToken) =>
        await FanOutAsync(request.Filter.ProjectIds, request.Failures,
            async (store, group, ct) =>
            {
                var scoped = request with { Filter = request.Filter with { ProjectIds = group.Projects }, Failures = null };
                if (engine is null || !await engine.TryPrepareVectorSearchAsync(store, group.Database, scoped, ct)) await store.PrepareVectorSearchAsync(scoped, ct);
                return true;
            }, cancellationToken);

    private static ChunkScore Encode(int slot, ChunkScore hit) =>
        slot == 0 ? hit : hit with { ChunkId = KnowledgeIds.Encode(slot, hit.ChunkId), DocumentId = KnowledgeIds.Encode(slot, hit.DocumentId) };

    private static ChunkRecord Encode(int slot, ChunkRecord chunk) =>
        slot == 0 ? chunk : chunk with { Id = KnowledgeIds.Encode(slot, chunk.Id), DocumentId = KnowledgeIds.Encode(slot, chunk.DocumentId) };

    public async Task<IReadOnlyList<ChunkRecord>> GetChunksAsync(IReadOnlyCollection<long> chunkIds, CancellationToken cancellationToken)
    {
        var result = new List<ChunkRecord>();
        foreach (var (slot, ids) in BySlot(chunkIds))
        {
            var (handle, _) = await OpenSlotAsync(slot, cancellationToken);
            if (handle is null) continue;
            using (handle) result.AddRange((await handle.Store.GetChunksAsync(ids, cancellationToken)).Select(c => Encode(slot, c)));
        }
        return result;
    }

    public async Task<IReadOnlyList<ChunkRecord>> GetDocumentChunksAsync(long documentId, CancellationToken cancellationToken)
    {
        var slot = KnowledgeIds.SlotOf(documentId);
        var (handle, _) = await OpenSlotAsync(slot, cancellationToken);
        if (handle is null) return [];
        using (handle)
            return (await handle.Store.GetDocumentChunksAsync(KnowledgeIds.LocalOf(documentId), cancellationToken)).Select(c => Encode(slot, c)).ToList();
    }

    public async Task<IReadOnlyList<ChunkRecord>> GetDocumentChunkPageAsync(long documentId, int fromLine, long afterChunkId, int limit, CancellationToken cancellationToken)
    {
        var slot = KnowledgeIds.SlotOf(documentId);
        if (afterChunkId > 0 && KnowledgeIds.SlotOf(afterChunkId) != slot) return [];
        var (handle, _) = await OpenSlotAsync(slot, cancellationToken);
        if (handle is null) return [];
        using (handle)
            return (await handle.Store.GetDocumentChunkPageAsync(KnowledgeIds.LocalOf(documentId), fromLine, afterChunkId > 0 ? KnowledgeIds.LocalOf(afterChunkId) : 0,
                limit, cancellationToken)).Select(c => Encode(slot, c)).ToList();
    }

    public async Task<DocumentRecord?> GetDocumentAsync(long documentId, bool includeContent, CancellationToken cancellationToken)
    {
        var slot = KnowledgeIds.SlotOf(documentId);
        var (handle, _) = await OpenSlotAsync(slot, cancellationToken);
        if (handle is null) return null;
        using (handle)
        {
            var document = await handle.Store.GetDocumentAsync(KnowledgeIds.LocalOf(documentId), includeContent, cancellationToken);
            return document is not null && await OwnsAsync(slot, document.ProjectId, cancellationToken) ? document with { Id = documentId } : null;
        }
    }

    public async Task<IReadOnlyList<DocumentRecord>> GetDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken)
    {
        var result = new List<DocumentRecord>();
        foreach (var (slot, ids) in BySlot(documentIds))
        {
            var (handle, _) = await OpenSlotAsync(slot, cancellationToken);
            if (handle is null) continue;
            using (handle)
            {
                var rows = await handle.Store.GetDocumentsAsync(ids, cancellationToken);
                result.AddRange((await OwnedAsync(slot, rows, d => d.ProjectId, cancellationToken)).Select(d => d with { Id = KnowledgeIds.Encode(slot, d.Id) }));
            }
        }
        return result;
    }

    public async Task<DocumentRecord?> FindDocumentByPathAsync(string projectId, string path, bool includeContent, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
        {
            var document = await handle.Store.FindDocumentByPathAsync(projectId, path, includeContent, cancellationToken);
            return document is null ? null : document with { Id = KnowledgeIds.Encode(slot, document.Id) };
        }
    }

    public async Task<IReadOnlyList<DocumentRecord>> ListDocumentsAsync(DocumentListQuery query, CancellationToken cancellationToken)
    {
        var groups = await GroupAsync(query.ProjectIds, null, cancellationToken);
        if (groups.Count == 1)
        {
            // A single database answers the original (paged) query directly.
            using var handle = await OpenAsync(groups[0].Database, cancellationToken);
            return (await handle.Store.ListDocumentsAsync(query with { ProjectIds = groups[0].Projects }, cancellationToken))
                .Select(d => d with { Id = KnowledgeIds.Encode(groups[0].Slot, d.Id) }).ToList();
        }
        var window = query with { Offset = 0, Limit = query.Offset + query.Limit };
        var results = await FanOutAsync(query.ProjectIds, null, (store, group, ct) => store.ListDocumentsAsync(window with { ProjectIds = group.Projects }, ct),
            cancellationToken);
        return results.SelectMany(r => r.Result.Select(d => d with { Id = KnowledgeIds.Encode(r.Group.Slot, d.Id) }))
            .OrderBy(d => d.ProjectId, StringComparer.Ordinal).ThenBy(d => d.SourceName, StringComparer.Ordinal).ThenBy(d => d.Path, StringComparer.Ordinal)
            .Skip(query.Offset).Take(query.Limit).ToList();
    }

    public async Task<IReadOnlyList<EntityRecord>> FindEntitiesAsync(EntityQuery query, CancellationToken cancellationToken)
    {
        if (query.DocumentId is { } documentId)
        {
            var slot = KnowledgeIds.SlotOf(documentId);
            var (handle, _) = await OpenSlotAsync(slot, cancellationToken);
            if (handle is null) return [];
            using (handle)
            {
                var rows = await handle.Store.FindEntitiesAsync(query with { DocumentId = KnowledgeIds.LocalOf(documentId) }, cancellationToken);
                return (await OwnedAsync(slot, rows, e => e.ProjectId, cancellationToken)).Select(e => Encode(slot, e)).ToList();
            }
        }
        var groups = await GroupAsync(query.ProjectIds, null, cancellationToken);
        if (groups.Count == 1)
        {
            using var handle = await OpenAsync(groups[0].Database, cancellationToken);
            return (await handle.Store.FindEntitiesAsync(query with { ProjectIds = groups[0].Projects }, cancellationToken)).Select(e => Encode(groups[0].Slot, e)).ToList();
        }
        var window = query with { Offset = 0, Limit = query.Offset + query.Limit };
        // Key and exact-name lookups skip project databases that cannot contain a match.
        var selective = query.ProjectIds.Count > 1 && string.IsNullOrEmpty(query.NameContains)
                        && (query.Keys is { Count: > 0 } || !string.IsNullOrEmpty(query.ExactName));
        var results = await FanOutAsync(query.ProjectIds, null, async (store, group, ct) =>
                selective && group.Database is not null && !await digests.MayContainAsync(group.Slot, store, query.Keys, query.ExactName, ct)
                    ? [] : await store.FindEntitiesAsync(window with { ProjectIds = group.Projects }, ct),
            cancellationToken, selective ? g => g.Database is not null && digests.CertainlyAbsent(g.Slot, query.Keys, query.ExactName) : null);
        var merged = results.SelectMany(r => r.Result.Select(e => Encode(r.Group.Slot, e)));
        if (query.RankByName && (query.ExactName ?? query.NameContains) is { Length: > 0 } term)
        {
            // The stores' rank order (EntityNameRanking), merged across databases; a key-only match ranks last.
            return merged.OrderBy(e => EntityNameRanking.MatchTier(e.Name, term)).ThenBy(e => EntityNameRanking.KindTier(e.Kind))
                .ThenBy(e => e.Name.Length).ThenBy(e => e.Certainty).ThenBy(e => e.Key, StringComparer.Ordinal).ThenBy(e => e.Id)
                .Skip(query.Offset).Take(query.Limit).ToList();
        }
        return merged.OrderBy(e => e.Certainty).ThenBy(e => e.Key, StringComparer.Ordinal).ThenBy(e => e.Id)
            .Skip(query.Offset).Take(query.Limit).ToList();
    }

    private static EntityRecord Encode(int slot, EntityRecord e) =>
        slot == 0 ? e : e with { Id = KnowledgeIds.Encode(slot, e.Id), DocumentId = KnowledgeIds.Encode(slot, e.DocumentId) };

    public async Task<IReadOnlyList<RelationRecord>> GetRelationsAsync(RelationQuery query, CancellationToken cancellationToken)
    {
        // Multi-project traversals skip project databases that contain none of the keys.
        var selective = query.ProjectIds.Count > 1;
        var results = await FanOutAsync(query.ProjectIds, null, async (store, group, ct) =>
                selective && group.Database is not null && !await digests.MayContainAsync(group.Slot, store, query.Keys, null, ct)
                    ? [] : await store.GetRelationsAsync(query with { ProjectIds = group.Projects }, ct),
            cancellationToken, selective ? g => g.Database is not null && digests.CertainlyAbsent(g.Slot, query.Keys, null) : null);
        var rows = results.SelectMany(r => r.Result.Select(x => r.Group.Slot == 0 ? x
            : x with { Id = KnowledgeIds.Encode(r.Group.Slot, x.Id), DocumentId = KnowledgeIds.Encode(r.Group.Slot, x.DocumentId) }));
        return results.Count == 1 ? rows.ToList() : rows.OrderBy(r => r.Id).Take(query.Limit).ToList();
    }

    public async Task<IReadOnlyList<RelationRecord>> GetCrossProjectRelationsAsync(CrossProjectRelationQuery query, CancellationToken cancellationToken)
    {
        // Each project's database answers for its own relations; with a failure collector, unavailable databases are reported and skipped.
        var results = await FanOutAsync(query.ProjectIds, query.Failures,
            (store, group, ct) => store.GetCrossProjectRelationsAsync(query with { ProjectIds = group.Projects, Failures = null }, ct), cancellationToken);
        var rows = results.SelectMany(r => r.Result.Select(x => r.Group.Slot == 0 ? x
            : x with { Id = KnowledgeIds.Encode(r.Group.Slot, x.Id), DocumentId = KnowledgeIds.Encode(r.Group.Slot, x.DocumentId) }));
        return rows.OrderBy(r => r.ProjectId, StringComparer.Ordinal).ThenBy(r => r.Id).ToList();
    }

    public async Task<IReadOnlyList<SectionRecord>> GetSectionsAsync(string projectId, long? documentId, CancellationToken cancellationToken)
    {
        var (handle, slot) = await OpenProjectAsync(projectId, cancellationToken);
        using (handle)
        {
            if (documentId is { } id && KnowledgeIds.SlotOf(id) != slot) return [];
            var rows = await handle.Store.GetSectionsAsync(projectId, documentId is { } d ? KnowledgeIds.LocalOf(d) : null, cancellationToken);
            return slot == 0 ? rows : rows.Select(s => s with { Id = KnowledgeIds.Encode(slot, s.Id), DocumentId = KnowledgeIds.Encode(slot, s.DocumentId) }).ToList();
        }
    }

    public async Task<IReadOnlyDictionary<string, long>> GetDocumentCountsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        var results = await FanOutAsync(projectIds, new PartialFailureCollector(),
            (store, group, ct) => store.GetDocumentCountsAsync(group.Projects, ct), cancellationToken);
        return results.SelectMany(r => r.Result).ToDictionary(r => r.Key, r => r.Value, StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<ProjectKnowledgeStatistics>> GetStatisticsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        var failures = new PartialFailureCollector();
        var results = await FanOutAsync(projectIds, failures, (store, group, ct) => store.GetStatisticsAsync(group.Projects, ct), cancellationToken);
        var byProject = results.SelectMany(r => r.Result).ToDictionary(s => s.ProjectId, StringComparer.Ordinal);
        // Projects whose database is unavailable report empty statistics instead of failing dashboards and lists.
        return projectIds.Distinct(StringComparer.Ordinal).Select(p => byProject.GetValueOrDefault(p) ?? new ProjectKnowledgeStatistics { ProjectId = p }).ToList();
    }

    /// <summary>Shared tables plus the project databases (sizes from the file system or the PostgreSQL server; nothing is opened).</summary>
    public async Task<StorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken)
    {
        var info = await shared.Store.GetStorageInfoAsync(cancellationToken);
        var databases = await catalog.ActiveDatabasesAsync(cancellationToken);
        if (databases.Count == 0) return info;
        long total = info.DatabaseSizeBytes ?? 0;
        foreach (var db in databases.Where(d => d.Provider == StorageProviderKind.Sqlite))
        {
            var file = locator.SqliteFile(db);
            if (File.Exists(file)) total += new FileInfo(file).Length;
            if (File.Exists(file + "-wal")) total += new FileInfo(file + "-wal").Length;
        }
        var postgres = databases.Where(d => d.Provider == StorageProviderKind.PostgreSql).ToList();
        if (postgres.Count > 0)
        {
            try
            {
                var (settings, driver) = await locator.ConnectorAsync(postgres[0], cancellationToken);
                total += (await driver.GetDatabaseSizesAsync(settings, postgres.Select(d => d.Location).ToList(), cancellationToken)).Values.Sum();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "PostgreSQL project database sizes are unavailable");
            }
        }
        var sqlite = databases.Count - postgres.Count;
        return info with
        {
            DatabaseSizeBytes = total,
            Description = string.Create(CultureInfo.InvariantCulture,
                $"{info.Description}; {databases.Count} project database(s): {sqlite} SQLite, {postgres.Count} PostgreSQL"),
        };
    }

    public async Task<long> GetGenerationAsync(CancellationToken cancellationToken)
    {
        var generation = await shared.Store.GetGenerationAsync(cancellationToken);
        foreach (var open in pool.Snapshot())
        {
            var database = (await catalog.ActiveDatabasesAsync(cancellationToken)).FirstOrDefault(d => d.Id == open.StorageId);
            if (database is null) continue;
            using var handle = await OpenAsync(database, cancellationToken);
            generation += await handle.Store.GetGenerationAsync(cancellationToken);
        }
        return generation;
    }
}
