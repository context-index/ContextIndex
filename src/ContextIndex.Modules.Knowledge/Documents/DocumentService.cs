// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Core.Text.Json;

namespace ContextIndex.Modules.Knowledge.Documents;

/// <summary>
/// Full document retrieval (line-range paging keeps responses token-efficient), document outlines and JSON values by JSON Pointer. Streamed
/// large files keep their text in their chunks only: their pages are rebuilt from the chunks of the requested lines, never from the whole file.
/// </summary>
public sealed class DocumentService(IKnowledgeIndexReader reader, ProjectScopeService projectScope, IUsageRecorder usage,
    Attachments.AttachmentLookup? attachments = null)
{
    public const int DefaultMaxLines = 400;
    public const int HardMaxLines = 2000;
    /// <summary>Characters a page of a streamed large file returns at most (its lines can be very long, e.g. minified JSON).</summary>
    public const int HardMaxCharacters = 256 * 1024;
    public const int JsonValueDefaultCharacters = 20_000;
    public const int JsonValueMaxCharacters = 200_000;

    public async Task<DocumentContent> GetAsync(AccessScope scope, long? documentId, string? projectId, string? path,
        int? startLine, int? endLine, int? maxLines, bool includeOutline, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var record = await ResolveAsync(scope, documentId, projectId, path, includeContent: true, cancellationToken);
        var limit = Math.Clamp(maxLines ?? DefaultMaxLines, 1, HardMaxLines);
        int total, start, end;
        bool truncated;
        string content;
        if (IsStoredInChunks(record))
        {
            // A streamed large file: the requested lines come from its chunks (exact, contiguous slices of the text).
            total = record.LineCount;
            start = Math.Clamp(startLine ?? 1, 1, Math.Max(1, total));
            var requestedEnd = endLine is null ? start + limit - 1 : Math.Clamp(endLine.Value, start, Math.Max(start, total));
            var wanted = Math.Min(Math.Min(requestedEnd, start + limit - 1), total);
            var page = await ReadLinesFromChunksAsync(record.Id, start, wanted, HardMaxCharacters, cancellationToken);
            content = page.Text;
            end = page.LastLine;
            truncated = page.CutInLine || end < (endLine ?? total);
        }
        else
        {
            var lines = TextUtilities.SplitLines(record.Content ?? "");
            total = lines.Length;
            start = Math.Clamp(startLine ?? 1, 1, Math.Max(1, total));
            var requestedEnd = endLine is null ? start + limit - 1 : Math.Clamp(endLine.Value, start, Math.Max(start, total));
            end = Math.Min(Math.Min(requestedEnd, start + limit - 1), total);
            truncated = end < (endLine ?? total);
            content = total == 0 ? "" : string.Join('\n', lines[(start - 1)..end]);
        }
        IReadOnlyList<OutlineItem>? outline = null;
        if (includeOutline)
        {
            var sections = await reader.GetSectionsAsync(record.ProjectId, record.Id, cancellationToken);
            outline = sections.OrderBy(s => s.StartLine).Select(s => new OutlineItem(s.Numbering, s.Title, s.Level, s.StartLine, s.EndLine)).ToList();
        }
        usage.Record(new UsageEvent
        {
            Channel = scope.Channel, Operation = "get_document", ProjectId = record.ProjectId, UserId = scope.UserId,
            DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = 1,
        });
        AttachmentInfo? attachment = null;
        if (attachments is not null && ContextIndex.Core.Indexing.AttachmentFormats.IsAttachmentKind(record.Kind))
            attachment = (await attachments.DecorateAsync([record.ProjectId], [record], [], cancellationToken)).Documents.GetValueOrDefault(record.Id);
        return new DocumentContent
        {
            Attachment = attachment,
            Document = Mapping.ToSummary(record), StartLine = start, EndLine = end, TotalLines = total, Truncated = truncated,
            // A page cut inside a very long line continues with the next line (the rest of that line is too long for one page).
            NextStartLine = truncated ? Math.Min(end + 1, Math.Max(total, 1)) : null, Content = content, Outline = outline,
        };
    }

    /// <summary>The text of a streamed large file lives in its chunks (<see cref="DocumentWrite.ContentInChunks"/>).</summary>
    public static bool IsStoredInChunks(DocumentRecord record) => string.IsNullOrEmpty(record.Content) && record.SizeBytes > 0 && record.LineCount > 0;

    /// <param name="CutInLine">The character limit ended the page inside line <paramref name="LastLine"/>.</param>
    private sealed record LinePage(string Text, int LastLine, bool CutInLine);

    /// <summary>Lines <paramref name="first"/> to <paramref name="last"/> rebuilt from the chunks (at most <paramref name="maxCharacters"/>).</summary>
    private async Task<LinePage> ReadLinesFromChunksAsync(long documentId, int first, int last, int maxCharacters, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        var line = 0; // the line of the next character
        var started = false;
        long after = 0;
        while (true)
        {
            var chunks = await reader.GetDocumentChunkPageAsync(documentId, first, after, 200, cancellationToken);
            if (chunks.Count == 0) break;
            foreach (var chunk in chunks)
            {
                if (!started)
                {
                    line = chunk.StartLine;
                    started = true;
                }
                foreach (var c in chunk.Text)
                {
                    if (line >= first)
                    {
                        if (c == '\n')
                        {
                            if (line >= last) return new LinePage(text.ToString(), line, false);
                            text.Append('\n');
                        }
                        else if (c != '\r')
                        {
                            text.Append(c);
                            if (text.Length >= maxCharacters) return new LinePage(text.ToString(), line, true);
                        }
                    }
                    if (c == '\n') line++;
                }
                after = chunk.Id;
            }
        }
        return new LinePage(text.ToString(), Math.Max(first, Math.Min(line, last)), false);
    }

    /// <summary>
    /// One value of an indexed JSON document by JSON Pointer (<c>/cases/12/result</c>; "" is the whole document): its JSON text exactly as
    /// indexed (cut at the character limit), type, line range, size, value hash and the pointers of its first members or elements, read from the
    /// index as a stream (a document of 45 MB is never loaded at once). Read-only.
    /// </summary>
    public async Task<JsonValueResponse> GetJsonValueAsync(AccessScope scope, long? documentId, string? projectId, string? path, string? pointer,
        int? maxCharacters, int? maxChildren, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var normalized = (pointer ?? "").Trim();
        try
        {
            JsonPointer.Parse(normalized);
        }
        catch (FormatException ex)
        {
            throw new ArgumentException(ex.Message, nameof(pointer));
        }
        var record = await ResolveAsync(scope, documentId, projectId, path, includeContent: true, cancellationToken);
        var characters = Math.Clamp(maxCharacters ?? JsonValueDefaultCharacters, 100, JsonValueMaxCharacters);
        var children = Math.Clamp(maxChildren ?? 50, 0, 500);
        JsonPointerValue value;
        await using (Stream stream = IsStoredInChunks(record)
            ? new ChunkTextStream(reader, record.Id, cancellationToken)
            : new MemoryStream(Encoding.UTF8.GetBytes(record.Content ?? ""), writable: false))
        {
            // The reader works synchronously on the stream (its pages come from the database): on a worker thread.
            value = await Task.Run(() => JsonPointerReader.Read(stream, normalized, characters, children, cancellationToken), cancellationToken);
        }
        usage.Record(new UsageEvent
        {
            Channel = scope.Channel, Operation = "get_json_value", ProjectId = record.ProjectId, UserId = scope.UserId,
            DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = value.Found ? 1 : 0,
        });
        return new JsonValueResponse { Document = Mapping.ToSummary(record), Value = value };
    }

    public async Task<DocumentSummary> GetSummaryAsync(AccessScope scope, long documentId, CancellationToken cancellationToken) =>
        Mapping.ToSummary(await ResolveAsync(scope, documentId, null, null, false, cancellationToken));

    public async Task<IReadOnlyList<DocumentSummary>> ListAsync(AccessScope scope, string projectId, Guid? sourceId, string? pathPrefix,
        string? kind, int offset, int limit, CancellationToken cancellationToken)
    {
        var projects = await projectScope.ResolveAsync(scope, [projectId], false, cancellationToken);
        var docs = await reader.ListDocumentsAsync(new DocumentListQuery
        {
            ProjectIds = projects, SourceId = sourceId, PathPrefix = pathPrefix, Kind = kind,
            Offset = Math.Max(0, offset), Limit = Math.Clamp(limit, 1, 500),
        }, cancellationToken);
        return docs.Select(Mapping.ToSummary).ToList();
    }

    private async Task<DocumentRecord> ResolveAsync(AccessScope scope, long? documentId, string? projectId, string? path,
        bool includeContent, CancellationToken cancellationToken)
    {
        DocumentRecord? record = null;
        if (documentId is > 0)
        {
            record = await reader.GetDocumentAsync(documentId.Value, includeContent, cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(projectId) && !string.IsNullOrWhiteSpace(path))
        {
            await projectScope.ResolveAsync(scope, [projectId], false, cancellationToken);
            record = await reader.FindDocumentByPathAsync(projectId.Trim().ToLowerInvariant(), path.Trim().Replace('\\', '/'), includeContent, cancellationToken);
        }
        else
        {
            throw new ArgumentException("Specify a documentId, or a projectId together with a path (source/relative/path.md).");
        }
        // By id too, documents of disabled projects are not readable (as with every other query).
        if (record is null || !await projectScope.CanReadEnabledAsync(scope, record.ProjectId, cancellationToken))
            throw new NotFoundException("The document was not found or you do not have access to it.");
        return record;
    }

    /// <summary>The text of a streamed document as UTF-8 bytes, read page by page from its chunks.</summary>
    private sealed class ChunkTextStream(IKnowledgeIndexReader reader, long documentId, CancellationToken cancellationToken) : Stream
    {
        private readonly Queue<ChunkRecord> pending = new();
        private byte[] current = [];
        private int position;
        private long after;
        private bool exhausted;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            while (position >= current.Length)
            {
                if (pending.Count == 0)
                {
                    if (exhausted) return 0;
                    // Runs on a worker thread (Task.Run in GetJsonValueAsync): the page query is awaited synchronously.
                    var page = reader.GetDocumentChunkPageAsync(documentId, 1, after, 500, cancellationToken).GetAwaiter().GetResult();
                    if (page.Count == 0)
                    {
                        exhausted = true;
                        return 0;
                    }
                    foreach (var chunk in page) pending.Enqueue(chunk);
                    after = page[^1].Id;
                }
                current = Encoding.UTF8.GetBytes(pending.Dequeue().Text);
                position = 0;
            }
            var count = Math.Min(buffer.Length, current.Length - position);
            current.AsSpan(position, count).CopyTo(buffer);
            position += count;
            return count;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
