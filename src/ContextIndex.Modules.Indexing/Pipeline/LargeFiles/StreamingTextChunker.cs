// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Modules.Indexing.Pipeline.LargeFiles;

/// <summary>Where a line starts a new piece of the document (<see cref="ILineClassifier"/>).</summary>
/// <param name="Starts">The line starts a segment (a heading, a record, a top-level declaration): a chunk of at least the target size ends before it.</param>
/// <param name="Strong">A strong boundary (a main heading, a top-level key): a chunk of a quarter of the target size already ends before it.</param>
/// <param name="HeadingPath">The heading path of the text from this line on (null: unchanged).</param>
internal readonly record struct LineBoundary(bool Starts, bool Strong, string? HeadingPath)
{
    public static LineBoundary None => default;
}

/// <summary>The format-specific part of <see cref="StreamingTextChunker"/>: classifies each line by its beginning.</summary>
internal interface ILineClassifier
{
    /// <summary>The beginning of line <paramref name="line"/> (at most 4,096 characters, without the line break).</summary>
    LineBoundary Classify(ReadOnlySpan<char> start, int line);

    /// <summary>The document ended after <paramref name="lastLine"/> lines (close open sections).</summary>
    void Complete(int lastLine);
}

/// <summary>
/// Streaming chunker for line-oriented text (Markdown, plain text and logs, code, YAML, CSV, XML): reads the text in blocks, so memory stays
/// bounded by the chunk size whatever the document's size, and cuts chunks at the boundaries its <see cref="ILineClassifier"/> reports (a chunk
/// ends before a boundary once it reaches the target size, before a strong boundary at a quarter of it), at a line break when it reaches the
/// maximum, and inside a line only when a single line is longer than the maximum. Chunks are exact, contiguous slices of the text: their
/// concatenation is the document. Also computes the content hash (SHA-256 of the text's UTF-8 bytes) and the line count.
/// </summary>
internal sealed class StreamingTextChunker(int target, int max, ILineClassifier classifier, Action<ExtractedChunk> onChunk)
{
    private const int ClassifyLength = 4096;
    private readonly int target = Math.Max(200, target);
    private readonly int max = Math.Max(Math.Max(200, target), max);
    private readonly StringBuilder current = new();
    private readonly StringBuilder lineHead = new();
    private int chunkStartLine = 1;
    private string? headingAtChunkStart;
    private string? heading;
    private int line = 1;
    private bool atLineStart = true;
    private bool lineClassified;

    public int ChunkCount { get; private set; }
    public int LineCount { get; private set; }
    public string ContentHash { get; private set; } = "";
    public long Characters { get; private set; }

    public void Run(TextReader reader, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var encoder = new UTF8Encoding(false).GetEncoder();
        var block = new char[1 << 16];
        var bytes = new byte[Encoding.UTF8.GetMaxByteCount(block.Length)];
        int read;
        while ((read = reader.Read(block, 0, block.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = encoder.GetBytes(block, 0, read, bytes, 0, flush: false);
            hash.AppendData(bytes, 0, count);
            Characters += read;
            Process(block.AsSpan(0, read));
        }
        var tail = encoder.GetBytes([], 0, 0, bytes, 0, flush: true);
        hash.AppendData(bytes, 0, tail);
        if (!lineClassified && lineHead.Length > 0) ClassifyPendingLine();
        Flush();
        LineCount = Characters == 0 ? 0 : line;
        classifier.Complete(LineCount);
        ContentHash = Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private void Process(ReadOnlySpan<char> text)
    {
        while (text.Length > 0)
        {
            if (atLineStart && !lineClassified)
            {
                // Collect the beginning of the line until the line break or 4,096 characters, then decide whether a chunk ends before it.
                var room = ClassifyLength - lineHead.Length;
                var newline = text[..Math.Min(text.Length, room)].IndexOf('\n');
                if (newline >= 0)
                {
                    lineHead.Append(text[..(newline + 1)]);
                    text = text[(newline + 1)..];
                    ClassifyPendingLine();
                    EndLine();
                    continue;
                }
                var take = Math.Min(text.Length, room);
                lineHead.Append(text[..take]);
                text = text[take..];
                if (lineHead.Length >= ClassifyLength) ClassifyPendingLine();
                continue;
            }
            // The rest of a long line (already classified).
            var end = text.IndexOf('\n');
            var piece = end >= 0 ? text[..(end + 1)] : text;
            Append(piece);
            text = text[piece.Length..];
            if (end >= 0) EndLine();
        }
    }

    private void ClassifyPendingLine()
    {
        var head = lineHead.ToString();
        var content = head.AsSpan().TrimEnd('\n').TrimEnd('\r');
        var boundary = classifier.Classify(content, line);
        if (boundary.Starts && current.Length > 0 && (current.Length >= target || boundary.Strong && current.Length >= target / 4)) Flush();
        if (boundary.HeadingPath is not null)
        {
            heading = boundary.HeadingPath.Length == 0 ? null : boundary.HeadingPath;
            if (current.Length == 0) headingAtChunkStart = heading;
        }
        lineClassified = true;
        lineHead.Clear();
        Append(head);
    }

    private void EndLine()
    {
        line++;
        atLineStart = true;
        lineClassified = false;
    }

    private void Append(ReadOnlySpan<char> text)
    {
        if (current.Length == 0)
        {
            chunkStartLine = line;
            headingAtChunkStart = heading;
        }
        current.Append(text);
        while (current.Length >= max) CutAtMaximum();
    }

    /// <summary>The chunk reached the maximum: end it at its last line break (if that keeps half the target), else inside the line.</summary>
    private void CutAtMaximum()
    {
        var length = max;
        for (var i = max - 1; i >= target / 2; i--)
        {
            if (current[i] == '\n')
            {
                length = i + 1;
                break;
            }
        }
        if (length == max && char.IsHighSurrogate(current[length - 1])) length--;
        Emit(current.ToString(0, length));
        current.Remove(0, length);
        // The rest continues on the line where the cut chunk ended.
        chunkStartLine = linesAfterLastEmit;
        headingAtChunkStart = heading;
    }

    private int linesAfterLastEmit = 1;

    private void Flush()
    {
        if (current.Length == 0) return;
        Emit(current.ToString());
        current.Clear();
    }

    private void Emit(string text)
    {
        var breaks = text.AsSpan().Count('\n');
        var endLine = chunkStartLine + breaks - (text.EndsWith('\n') ? 1 : 0);
        onChunk(new ExtractedChunk(chunkStartLine, Math.Max(chunkStartLine, endLine), text, headingAtChunkStart));
        ChunkCount++;
        linesAfterLastEmit = chunkStartLine + breaks;
    }
}
