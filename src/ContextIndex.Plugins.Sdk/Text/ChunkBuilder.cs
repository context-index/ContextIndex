// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Text;

/// <summary>A contiguous line range that should preferably stay together.</summary>
/// <param name="StartLine">1-based first line (inclusive).</param>
/// <param name="EndLine">1-based last line (inclusive).</param>
/// <param name="HeadingPath">Heading/declaration path for context, e.g. "1.2 Orders &gt; Columns".</param>
/// <param name="Atomic">When true the segment is only split if it exceeds the maximum size (e.g. code fences, tables).</param>
/// <param name="StartsNewChunk">When true the segment is never merged with the preceding one (e.g. a top-level heading).</param>
public sealed record ChunkSegment(int StartLine, int EndLine, string? HeadingPath, bool Atomic = false, bool StartsNewChunk = false);

/// <summary>
/// Builds retrieval chunks with exact line provenance. Small consecutive segments are merged up to the target size;
/// oversized segments are split at blank lines, then at line boundaries.
/// </summary>
public static class ChunkBuilder
{
    public const int DefaultTargetCharacters = 1200;
    public const int DefaultMaxCharacters = 2400;

    public static List<ExtractedChunk> Build(IReadOnlyList<string> lines, IReadOnlyList<ChunkSegment> segments,
        int targetCharacters = DefaultTargetCharacters, int maxCharacters = DefaultMaxCharacters)
    {
        targetCharacters = Math.Max(200, targetCharacters);
        maxCharacters = Math.Max(targetCharacters, maxCharacters);
        var chunks = new List<ExtractedChunk>();
        var pieces = new List<ChunkSegment>();
        foreach (var segment in segments.OrderBy(s => s.StartLine))
        {
            var start = Math.Clamp(segment.StartLine, 1, Math.Max(1, lines.Count));
            var end = Math.Clamp(segment.EndLine, start, Math.Max(1, lines.Count));
            var normalized = segment with { StartLine = start, EndLine = end };
            if (Length(lines, start, end) <= maxCharacters) pieces.Add(normalized);
            else pieces.AddRange(Split(lines, normalized, targetCharacters, maxCharacters));
        }

        ChunkSegment? current = null;
        foreach (var piece in pieces)
        {
            if (current is null) { current = piece; continue; }
            var merged = Length(lines, current.StartLine, piece.EndLine);
            if (!piece.StartsNewChunk && OnlyBlankBetween(lines, current.EndLine, piece.StartLine) && merged <= targetCharacters)
            {
                current = current with { EndLine = piece.EndLine };
                continue;
            }
            Emit(lines, current, chunks);
            current = piece;
        }
        if (current is not null) Emit(lines, current, chunks);
        return chunks;
    }

    /// <summary>Chunks plain text by paragraphs (blank-line separated blocks).</summary>
    public static List<ExtractedChunk> ByParagraphs(IReadOnlyList<string> lines, string? headingPath = null,
        int targetCharacters = DefaultTargetCharacters, int maxCharacters = DefaultMaxCharacters)
    {
        var segments = new List<ChunkSegment>();
        var start = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            var blank = string.IsNullOrWhiteSpace(lines[i]);
            if (!blank && start < 0) start = i;
            if (blank && start >= 0) { segments.Add(new ChunkSegment(start + 1, i, headingPath)); start = -1; }
        }
        if (start >= 0) segments.Add(new ChunkSegment(start + 1, lines.Count, headingPath));
        return Build(lines, segments, targetCharacters, maxCharacters);
    }

    private static IEnumerable<ChunkSegment> Split(IReadOnlyList<string> lines, ChunkSegment segment, int target, int max)
    {
        var start = segment.StartLine;
        var size = 0;
        var lastBlank = -1;
        for (var line = segment.StartLine; line <= segment.EndLine; line++)
        {
            var len = lines[line - 1].Length + 1;
            if (size + len > max && line > start)
            {
                var cut = lastBlank > start && !segment.Atomic ? lastBlank : line - 1;
                yield return segment with { StartLine = start, EndLine = cut, StartsNewChunk = start == segment.StartLine && segment.StartsNewChunk };
                start = cut + 1;
                size = Length(lines, start, line);
                lastBlank = -1;
                continue;
            }
            size += len;
            if (string.IsNullOrWhiteSpace(lines[line - 1]) && size >= target / 2) lastBlank = line;
        }
        if (start <= segment.EndLine)
            yield return segment with { StartLine = start, EndLine = segment.EndLine, StartsNewChunk = start == segment.StartLine && segment.StartsNewChunk };
    }

    private static void Emit(IReadOnlyList<string> lines, ChunkSegment segment, List<ExtractedChunk> chunks)
    {
        // Trim leading/trailing blank lines while keeping exact provenance.
        var start = segment.StartLine;
        var end = segment.EndLine;
        while (start < end && string.IsNullOrWhiteSpace(lines[start - 1])) start++;
        while (end > start && string.IsNullOrWhiteSpace(lines[end - 1])) end--;
        var text = string.Join('\n', Enumerable.Range(start, end - start + 1).Select(l => lines[l - 1]));
        if (string.IsNullOrWhiteSpace(text)) return;
        chunks.Add(new ExtractedChunk(start, end, text, segment.HeadingPath));
    }

    /// <summary>True when segments are adjacent or separated only by blank lines (paragraph gaps).</summary>
    private static bool OnlyBlankBetween(IReadOnlyList<string> lines, int previousEnd, int nextStart)
    {
        for (var line = previousEnd + 1; line < nextStart; line++)
        {
            if (line >= 1 && line <= lines.Count && !string.IsNullOrWhiteSpace(lines[line - 1])) return false;
        }
        return nextStart > previousEnd;
    }

    private static int Length(IReadOnlyList<string> lines, int start, int end)
    {
        var total = 0;
        for (var l = start; l <= end && l <= lines.Count; l++) total += lines[l - 1].Length + 1;
        return total;
    }
}
