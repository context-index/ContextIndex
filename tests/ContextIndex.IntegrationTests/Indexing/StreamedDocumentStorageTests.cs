// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.IntegrationTests.Sqlite;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>The storage contract of streamed large files (both providers): batched chunk writes, line positioning, incomplete writes, keyword-only chunks.</summary>
internal static class StreamedDocumentStorage
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static DocumentWrite Header(string project, Guid source, string path, int lines) => new()
    {
        ProjectId = project, SourceId = source, SourceName = "src", Path = path, DocumentKey = EntityKey.Document("src", path), Title = path, Kind = "text",
        Content = "", ContentHash = "final-hash", SizeBytes = lines * 10L, LineCount = lines, AnalyzerFingerprint = "large-file/1:text", Scope = KnowledgeScope.Local,
        Sections = [new ExtractedSection(null, "Part 1", 1, 1, lines)],
    };

    /// <summary>Chunk i covers lines 3i+1 .. 3i+3; chunks of ordinal 7 and later are keyword-only.</summary>
    public static async IAsyncEnumerable<IReadOnlyList<ChunkWrite>> ChunksAsync(int count, int batch, int failAt = -1)
    {
        for (var start = 0; start < count; start += batch)
        {
            await Task.Yield();
            if (failAt >= 0 && start >= failAt) throw new IOException("the source went away");
            yield return Enumerable.Range(start, Math.Min(batch, count - start)).Select(i =>
                new ChunkWrite(i, 3 * i + 1, 3 * i + 3, $"line {3 * i + 1}\nline {3 * i + 2}\nline {3 * i + 3}\n", $"chunk {i} words", (i >= 7 ? "kw:" : "") + "h" + i, null, 5)).ToList();
        }
    }

    public static async Task WritesInBatchesAndFindsLinesAsync(IKnowledgeStore store)
    {
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        var id = await store.UpsertStreamedDocumentAsync(Header(project, source, "big.log", 90), ChunksAsync(30, 4), Ct);
        var states = await store.GetDocumentStatesAsync(project, source, Ct);
        var state = Assert.Single(states);
        Assert.Equal("final-hash", state.ContentHash);
        Assert.Equal("large-file/1:text", state.AnalyzerFingerprint);
        Assert.Equal(30, (await store.GetDocumentChunksAsync(id, Ct)).Count);
        foreach (var line in new[] { 1, 2, 3, 4, 44, 45, 46, 88, 90 })
        {
            var page = await store.GetDocumentChunkPageAsync(id, line, 0, 2, Ct);
            Assert.InRange(line, page[0].StartLine, page[0].EndLine);
            Assert.Equal(line <= 87 ? 2 : 1, page.Count);
        }
        var first = await store.GetDocumentChunkPageAsync(id, 1, 0, 10, Ct);
        var next = await store.GetDocumentChunkPageAsync(id, 1, first[^1].Id, 100, Ct);
        Assert.Equal(Enumerable.Range(0, 30), first.Concat(next).Select(c => c.Ordinal));
        Assert.Empty(await store.GetDocumentChunkPageAsync(id, 1, next[^1].Id, 100, Ct));
        // Keyword-only chunks are never pending for embedding.
        Assert.Equal(7, await store.CountPendingEmbeddingsAsync("test:model@1", [project], Ct));
        Assert.Single(await store.GetSectionsAsync(project, id, Ct));

        // Written again (changed file): the old chunks are replaced.
        var again = await store.UpsertStreamedDocumentAsync(Header(project, source, "big.log", 30).WithExistingId(id), ChunksAsync(10, 3), Ct);
        Assert.Equal(id, again);
        Assert.Equal(10, (await store.GetDocumentChunksAsync(id, Ct)).Count);
    }

    public static async Task AnInterruptedWriteLeavesAnIncompleteDocumentAsync(IKnowledgeStore store)
    {
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        await Assert.ThrowsAsync<IOException>(() => store.UpsertStreamedDocumentAsync(Header(project, source, "big.log", 90), ChunksAsync(30, 4, failAt: 12), Ct));
        var state = Assert.Single(await store.GetDocumentStatesAsync(project, source, Ct));
        // Neither the hash nor the fingerprint matches a complete write: the next run indexes the file again.
        Assert.Equal("", state.ContentHash);
        Assert.Equal(DocumentWrite.IncompleteFingerprint, state.AnalyzerFingerprint);
    }
}

public sealed class SqliteStreamedDocumentStorageTests(SqliteTestDatabase database) : IClassFixture<SqliteTestDatabase>
{
    [Fact]
    public async Task Streamed_documents_are_written_in_batches_and_lines_are_found_by_binary_search() =>
        await StreamedDocumentStorage.WritesInBatchesAndFindsLinesAsync(await database.CreateStoreAsync());

    [Fact]
    public async Task An_interrupted_streamed_write_leaves_an_incomplete_document() =>
        await StreamedDocumentStorage.AnInterruptedWriteLeavesAnIncompleteDocumentAsync(await database.CreateStoreAsync());
}

public sealed class PostgresStreamedDocumentStorageTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    [PostgresFact]
    public async Task Streamed_documents_are_written_in_batches_and_lines_are_found_by_binary_search()
    {
        await using var store = await database.CreateStoreAsync();
        await StreamedDocumentStorage.WritesInBatchesAndFindsLinesAsync(store);
    }

    [PostgresFact]
    public async Task An_interrupted_streamed_write_leaves_an_incomplete_document()
    {
        await using var store = await database.CreateStoreAsync();
        await StreamedDocumentStorage.AnInterruptedWriteLeavesAnIncompleteDocumentAsync(store);
    }
}
