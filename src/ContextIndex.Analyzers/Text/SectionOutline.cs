// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Text;

/// <summary>A heading found by a document analyzer.</summary>
/// <param name="Line">1-based line of the heading text.</param>
/// <param name="Level">Heading level (1 = top level).</param>
/// <param name="Numbering">Hierarchical numbering such as <c>1.2.3</c>, or null.</param>
/// <param name="Title">Heading text without numbering.</param>
internal sealed record HeadingInfo(int Line, int Level, string? Numbering, string Title)
{
    /// <summary>Numbering and title, e.g. "1.2 Orders" (or just the title when unnumbered).</summary>
    public string Label => string.IsNullOrEmpty(Numbering) ? Title : Numbering + " " + Title;

    /// <summary>Creates a heading, splitting off a hierarchical numbering. Returns null for empty headings.</summary>
    public static HeadingInfo? Create(int line, int level, string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return null;
        return HeadingNumbering.TryParse(trimmed, out var numbering, out var title)
            ? new HeadingInfo(line, level, numbering, title)
            : new HeadingInfo(line, level, null, trimmed);
    }
}

/// <summary>
/// Heading hierarchy of a document: section ranges, parents, heading paths and section entity keys.
/// Shared by the Markdown and plain text analyzers so both emit identical section facts.
/// </summary>
internal sealed class SectionOutline
{
    private readonly int[] endLines;
    private readonly int[] parents;
    private readonly string[] paths;
    private readonly string[] keys;

    private SectionOutline(IReadOnlyList<HeadingInfo> headings, int[] endLines, int[] parents, string[] paths, string[] keys)
    {
        Headings = headings;
        this.endLines = endLines;
        this.parents = parents;
        this.paths = paths;
        this.keys = keys;
    }

    public IReadOnlyList<HeadingInfo> Headings { get; }
    public int Count => Headings.Count;

    /// <summary>Last line of the section: the line before the next heading of the same or a higher level, or the last line.</summary>
    public int EndLine(int index) => endLines[index];

    /// <summary>Index of the enclosing section (nearest previous heading with a lower level), or -1.</summary>
    public int Parent(int index) => parents[index];

    /// <summary>Heading path such as "1 Sales &gt; 1.2 Orders".</summary>
    public string Path(int index) => paths[index];

    /// <summary>Section entity key.</summary>
    public string Key(int index) => keys[index];

    /// <summary>Last line of the section body: the line before the next heading of any level, or the last line.</summary>
    public int BodyEnd(int index, int lastLine) => index + 1 < Count ? Math.Max(Headings[index].Line, Headings[index + 1].Line - 1) : lastLine;

    public static SectionOutline Build(IEnumerable<HeadingInfo> headings, int lastLine, string documentKey)
    {
        var ordered = headings
            .GroupBy(h => h.Line)
            .Select(g => g.First())
            .OrderBy(h => h.Line)
            .ToList();
        var count = ordered.Count;
        var ends = new int[count];
        var parentIndexes = new int[count];
        var headingPaths = new string[count];
        var sectionKeys = new string[count];
        for (var i = 0; i < count; i++)
        {
            var heading = ordered[i];
            var end = lastLine;
            for (var j = i + 1; j < count; j++)
            {
                if (ordered[j].Level <= heading.Level) { end = ordered[j].Line - 1; break; }
            }
            ends[i] = Math.Max(heading.Line, end);

            var parent = -1;
            for (var k = i - 1; k >= 0; k--)
            {
                if (ordered[k].Level < heading.Level) { parent = k; break; }
            }
            parentIndexes[i] = parent;
            headingPaths[i] = parent >= 0 ? headingPaths[parent] + " > " + heading.Label : heading.Label;
            sectionKeys[i] = SectionKey(documentKey, heading.Line);
        }
        return new SectionOutline(ordered, ends, parentIndexes, headingPaths, sectionKeys);
    }

    /// <summary>Index of the section whose heading is the nearest at or before <paramref name="line"/>, or -1.</summary>
    public int IndexAt(int line)
    {
        int lo = 0, hi = Count - 1, result = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (Headings[mid].Line <= line) { result = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return result;
    }

    /// <summary>Adds <see cref="ExtractedSection"/>s and verified section entities (with container keys) to the analysis.</summary>
    public void AddTo(DocumentAnalysis analysis)
    {
        for (var i = 0; i < Count; i++)
        {
            var heading = Headings[i];
            analysis.Sections.Add(new ExtractedSection(heading.Numbering, heading.Title, heading.Level, heading.Line, endLines[i]));
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = keys[i],
                Kind = EntityKinds.Section,
                Name = heading.Title,
                QualifiedName = heading.Label,
                StartLine = heading.Line,
                EndLine = endLines[i],
                Certainty = Certainty.Verified,
                ContainerKey = parents[i] >= 0 ? keys[parents[i]] : null,
                Properties = AnalysisFactory.Props(
                    ("numbering", heading.Numbering),
                    ("level", heading.Level.ToString(CultureInfo.InvariantCulture))),
            });
        }
    }

    /// <summary>Section key for a heading line. Tolerates document keys without the <c>document:</c> prefix.</summary>
    public static string SectionKey(string documentKey, int line) =>
        documentKey.StartsWith("document:", StringComparison.Ordinal)
            ? EntityKey.Section(documentKey, line)
            : "section:" + EntityKey.Normalize(documentKey) + "#l" + line.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Line helpers shared by the document analyzers.</summary>
internal static class DocumentLines
{
    /// <summary>Removes a leading byte order mark (does not change line numbering).</summary>
    public static string WithoutBom(string? content) =>
        string.IsNullOrEmpty(content) ? "" : content[0] == '﻿' ? content[1..] : content;

    /// <summary>Last real line of the text: the empty "line" after a final line break is not counted.</summary>
    public static int LastLine(IReadOnlyList<string> lines)
    {
        var count = lines.Count;
        if (count > 1 && lines[count - 1].Length == 0) count--;
        return Math.Max(1, count);
    }

    /// <summary>File name without extension, with an optional leading numbering split off ("1.2.3 Orders" → "Orders").</summary>
    public static (string Title, string? Numbering) FileTitle(string relativePath)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(relativePath.Replace('\\', '/').Split('/')[^1]).Trim();
        if (name.Length == 0) name = relativePath;
        return HeadingNumbering.TryParse(name, out var numbering, out var title) ? (title, numbering) : (name, null);
    }

    /// <summary>Normalized extension without the dot, falling back to the path's extension.</summary>
    public static string Extension(string? extension, string relativePath)
    {
        var ext = string.IsNullOrWhiteSpace(extension) ? System.IO.Path.GetExtension(relativePath) : extension;
        return ext.Trim().TrimStart('.').ToLowerInvariant();
    }

    /// <summary>
    /// Paragraph chunks for text without structure. Unlike <see cref="ChunkBuilder.ByParagraphs"/> the segments are
    /// contiguous, so small consecutive paragraphs are merged up to the target size.
    /// </summary>
    public static List<ExtractedChunk> ParagraphChunks(IReadOnlyList<string> lines, int lastLine, int targetCharacters, int maxCharacters) =>
        ChunkBuilder.Build(lines, ParagraphSegments(lines, 1, Math.Min(lastLine, lines.Count), null, false).ToList(), targetCharacters, maxCharacters);

    /// <summary>Builds chunk segments for a section body, keeping paragraph boundaries as separate segments.</summary>
    public static IEnumerable<ChunkSegment> ParagraphSegments(IReadOnlyList<string> lines, int start, int end, string? headingPath, bool startsNewChunk)
    {
        // Segments stay contiguous (blank lines stay with the preceding paragraph) so the chunk builder can merge them.
        var segmentStart = start;
        var first = true;
        for (var line = start + 1; line <= end; line++)
        {
            var previousBlank = string.IsNullOrWhiteSpace(lines[line - 2]);
            var currentBlank = string.IsNullOrWhiteSpace(lines[line - 1]);
            if (previousBlank && !currentBlank && line > segmentStart)
            {
                yield return new ChunkSegment(segmentStart, line - 1, headingPath, StartsNewChunk: first && startsNewChunk);
                first = false;
                segmentStart = line;
            }
        }
        if (segmentStart <= end) yield return new ChunkSegment(segmentStart, end, headingPath, StartsNewChunk: first && startsNewChunk);
    }
}
