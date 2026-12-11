// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Attachments;

/// <summary>
/// Builds the indexed text of an attachment part by part (page, slide, sheet, or the heading sections of a Word file): every part starts with a
/// header line (<c>Page 3</c>, <c>Slide 4 › Title</c>, <c>Sheet Revenue</c>) so <c>get_document</c> shows where a passage is; its paragraphs follow,
/// separated by blank lines. Sections, chunks (never across two parts, each with the part's heading path) and the part entities refer to the
/// lines of this text. The text stops at the character limit; what did not fit is reported once.
/// </summary>
internal sealed class AttachmentTextBuilder(int maxCharacters)
{
    private readonly StringBuilder text = new();
    private readonly List<string> lines = [];
    private readonly List<ChunkSegment> segments = [];
    private readonly List<ExtractedSection> sections = [];
    private readonly List<(AttachmentAnchor? Anchor, string Title, int Start, int End)> parts = [];
    private string? headingPath;
    private int partStart;
    private string? partTitle;
    private AttachmentAnchor? partAnchor;
    private bool firstSegmentOfPart;
    private int partLevel = 1;

    /// <summary>True when the character limit stopped the text: later parts are not added.</summary>
    public bool Full { get; private set; }

    /// <summary>Characters of text added so far.</summary>
    public long Characters => text.Length;

    /// <summary>Parts started (also those without text).</summary>
    public int PartCount => parts.Count + (partTitle is null ? 0 : 1);

    /// <summary>Characters of paragraph text (not the header lines).</summary>
    public long ContentCharacters { get; private set; }

    /// <summary>
    /// Starts a part: its header line is written, its chunks carry <paramref name="heading"/> as heading path. <paramref name="anchor"/> is null for
    /// the sections of a Word file (they have no page).
    /// </summary>
    public void BeginPart(AttachmentAnchor? anchor, string title, string heading, int level = 1)
    {
        EndPart();
        if (Full) return;
        partAnchor = anchor;
        partTitle = title;
        partLevel = level;
        headingPath = heading;
        partStart = lines.Count + 1;
        firstSegmentOfPart = true;
        AppendLine(title);
    }

    /// <summary>Adds a paragraph (may contain line breaks) to the current part; empty paragraphs are ignored.</summary>
    public void AddParagraph(string? paragraph)
    {
        if (Full || string.IsNullOrWhiteSpace(paragraph)) return;
        var normalized = Normalize(paragraph);
        if (normalized.Length == 0) return;
        if (text.Length + normalized.Length + 2 > maxCharacters)
        {
            Full = true;
            return;
        }
        if (lines.Count > 0 && lines[^1].Length > 0) AppendLine("");
        var start = lines.Count + 1;
        foreach (var line in normalized.Split('\n')) AppendLine(line);
        ContentCharacters += normalized.Length;
        // The part's header line belongs to its first chunk; a new part never continues the previous part's chunk.
        segments.Add(new ChunkSegment(firstSegmentOfPart ? partStart : start, lines.Count, headingPath, StartsNewChunk: firstSegmentOfPart));
        firstSegmentOfPart = false;
    }

    /// <summary>Ends the current part (a part without text keeps its header line as its only line and its own chunk).</summary>
    public void EndPart()
    {
        if (partTitle is null) return;
        if (firstSegmentOfPart && partStart <= lines.Count)
            segments.Add(new ChunkSegment(partStart, partStart, headingPath, StartsNewChunk: true));
        var end = Math.Max(partStart, lines.Count);
        while (end > partStart && lines[end - 1].Length == 0) end--;
        parts.Add((partAnchor, partTitle, partStart, end));
        sections.Add(new ExtractedSection(null, partTitle, partLevel, partStart, end));
        partTitle = null;
        partAnchor = null;
    }

    /// <summary>The text, its sections and chunks, and the part entities (contained in <paramref name="attachmentKey"/>).</summary>
    public (string Text, List<ExtractedSection> Sections, List<ExtractedChunk> Chunks, List<ExtractedEntity> Parts) Build(string attachmentKey,
        Certainty certainty, int chunkTarget, int chunkMax)
    {
        EndPart();
        var chunks = lines.Count == 0 ? [] : ChunkBuilder.Build(lines, segments, chunkTarget, chunkMax);
        var entities = new List<ExtractedEntity>();
        foreach (var part in parts)
        {
            if (part.Anchor is not { } anchor) continue;
            entities.Add(new ExtractedEntity
            {
                Key = EntityKey.AttachmentPart(attachmentKey, anchor.ToFragment()),
                Kind = EntityKinds.AttachmentPart,
                Name = part.Title,
                QualifiedName = attachmentKey["attachment:".Length..] + "#" + anchor.ToFragment(),
                ContainerKey = attachmentKey,
                StartLine = part.Start,
                EndLine = part.End,
                Certainty = certainty,
                Properties = AttachmentProperties.Of(("anchor", anchor.ToFragment()), ("partKind", anchor.Kind),
                    ("number", anchor.Number.ToString(CultureInfo.InvariantCulture)), ("name", anchor.Name)),
            });
        }
        return (text.ToString(), sections, chunks, entities);
    }

    private void AppendLine(string line)
    {
        if (text.Length > 0) text.Append('\n');
        text.Append(line);
        lines.Add(line);
    }

    /// <summary>Line endings to <c>\n</c>, control characters removed, runs of blank lines collapsed, trailing spaces trimmed.</summary>
    internal static string Normalize(string value)
    {
        var sb = new StringBuilder(value.Length);
        var blank = 0;
        foreach (var raw in value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
        {
            var line = Clean(raw).TrimEnd();
            if (line.Length == 0)
            {
                if (sb.Length > 0) blank++;
                continue;
            }
            if (sb.Length > 0) sb.Append(blank > 0 ? "\n\n" : "\n");
            blank = 0;
            sb.Append(line);
        }
        return sb.ToString();

        static string Clean(string line)
        {
            var needs = false;
            foreach (var c in line)
                if (char.IsControl(c) && c != '\t') { needs = true; break; }
            if (!needs) return line;
            var cleaned = new StringBuilder(line.Length);
            foreach (var c in line) cleaned.Append(char.IsControl(c) && c != '\t' ? ' ' : c);
            return cleaned.ToString();
        }
    }
}

/// <summary>Entity properties of attachments (string values; empty values are left out).</summary>
internal static class AttachmentProperties
{
    public static IReadOnlyDictionary<string, string>? Of(params (string Key, string? Value)[] values)
    {
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
            if (!string.IsNullOrWhiteSpace(value)) properties[key] = value.Length > 500 ? value[..500] : value;
        return properties.Count == 0 ? null : properties;
    }
}
