// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Modules.Indexing.Pipeline.LargeFiles;

/// <summary>Structure a classifier found in a streamed document (capped; <see cref="Capped"/> tells when a limit applied).</summary>
internal abstract class StructureClassifier : ILineClassifier
{
    public List<ExtractedSection> Sections { get; } = [];
    public List<ExtractedEntity> Entities { get; } = [];
    public string? Title { get; protected set; }
    public bool Capped { get; protected set; }
    public abstract LineBoundary Classify(ReadOnlySpan<char> start, int line);
    public virtual void Complete(int lastLine) { }

    protected static int Indentation(ReadOnlySpan<char> line)
    {
        var count = 0;
        foreach (var c in line)
        {
            if (c == ' ') count++;
            else if (c == '\t') count += 4;
            else break;
        }
        return count;
    }

    protected static string Clip(ReadOnlySpan<char> text, int length = 120)
    {
        var trimmed = text.Trim();
        return (trimmed.Length > length ? trimmed[..length] : trimmed).ToString();
    }
}

/// <summary>
/// Markdown: chunks end before ATX headings (<c># Title</c>, outside code fences), strongly before levels 1-3; the heading path is the
/// heading trail (<c>Chapter 1 &gt; 1.2 Orders</c>). Every heading is a section (up to <see cref="MaxSections"/>), headings of levels 1 and 2 are
/// section entities (up to <see cref="MaxSectionEntities"/>), the first level-1 heading is the title.
/// </summary>
internal sealed partial class MarkdownLineClassifier(string documentKey) : StructureClassifier
{
    public const int MaxSections = 100_000;
    public const int MaxSectionEntities = 10_000;
    private readonly List<(int Level, string Title, int Line, int Index, string? EntityKey)> open = [];
    private char fence;
    private int fenceLength;

    [GeneratedRegex(@"^(\d+(?:\.\d+)*)\.?\s+")]
    private static partial Regex Numbering();

    public override LineBoundary Classify(ReadOnlySpan<char> start, int line)
    {
        var trimmed = start.TrimStart(' ');
        if (start.Length - trimmed.Length <= 3 && trimmed.Length >= 3 && trimmed[0] is '`' or '~')
        {
            var marker = trimmed[0];
            var length = 0;
            while (length < trimmed.Length && trimmed[length] == marker) length++;
            if (length >= 3)
            {
                if (fence == '\0') { fence = marker; fenceLength = length; }
                else if (marker == fence && length >= fenceLength && trimmed[length..].Trim().IsEmpty) fence = '\0';
                return LineBoundary.None;
            }
        }
        if (fence != '\0' || start.Length - trimmed.Length > 3 || trimmed.Length == 0 || trimmed[0] != '#') return LineBoundary.None;
        var level = 0;
        while (level < trimmed.Length && trimmed[level] == '#') level++;
        if (level > 6 || level < trimmed.Length && trimmed[level] is not (' ' or '\t')) return LineBoundary.None;
        var title = trimmed[level..].Trim().TrimEnd('#').Trim().ToString();
        if (title.Length == 0) return LineBoundary.None;
        if (title.Length > 300) title = title[..300];
        if (level == 1 && Title is null) Title = title;
        Close(level, line - 1);
        var numbering = Numbering().Match(title) is { Success: true } m ? m.Groups[1].Value : null;
        var index = -1;
        if (Sections.Count < MaxSections)
        {
            index = Sections.Count;
            Sections.Add(new ExtractedSection(numbering, title, level, line, line));
        }
        else Capped = true;
        string? entityKey = null;
        if (level <= 2)
        {
            if (Entities.Count < MaxSectionEntities)
            {
                entityKey = EntityKey.Section(documentKey, line);
                Entities.Add(new ExtractedEntity
                {
                    Key = entityKey, Kind = EntityKinds.Section, Name = title, StartLine = line, EndLine = line, Certainty = Certainty.Documented,
                    ContainerKey = open.LastOrDefault(o => o.EntityKey is not null).EntityKey,
                    Properties = numbering is null ? null : new Dictionary<string, string> { ["numbering"] = numbering },
                });
            }
            else Capped = true;
        }
        open.Add((level, title, line, index, entityKey));
        return new LineBoundary(true, level <= 3, string.Join(" > ", open.Select(o => o.Title)));
    }

    /// <summary>Sections of this level or deeper end at <paramref name="endLine"/>.</summary>
    private void Close(int level, int endLine)
    {
        while (open.Count > 0 && open[^1].Level >= level)
        {
            var section = open[^1];
            open.RemoveAt(open.Count - 1);
            SetEnd(section, endLine);
        }
    }

    private void SetEnd((int Level, string Title, int Line, int Index, string? EntityKey) section, int endLine)
    {
        var end = Math.Max(section.Line, endLine);
        if (section.Index >= 0) Sections[section.Index] = Sections[section.Index] with { EndLine = end };
        if (section.EntityKey is { } key)
        {
            var i = Entities.FindLastIndex(e => e.Key == key);
            if (i >= 0) Entities[i] = Entities[i] with { EndLine = end };
        }
    }

    public override void Complete(int lastLine) => Close(0, lastLine);
}

/// <summary>Plain text and logs: chunks end at paragraphs (a line after a blank line) and at log records (a line that starts with a timestamp).</summary>
internal sealed partial class TextLineClassifier : StructureClassifier
{
    private bool previousBlank = true;

    [GeneratedRegex(@"^\[?\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}")]
    private static partial Regex Timestamp();

    public override LineBoundary Classify(ReadOnlySpan<char> start, int line)
    {
        var blank = start.Trim().IsEmpty;
        var boundary = !blank && (previousBlank || Timestamp().IsMatch(start));
        previousBlank = blank;
        return boundary ? new LineBoundary(true, false, null) : LineBoundary.None;
    }
}

/// <summary>
/// Source code without its analyzer (streamed files): chunks end before top-level declarations (a line at column 0 after a blank line, or one
/// that starts with a declaration keyword), whose first line is the heading path. Symbols are not extracted (reported as an analyzer limit).
/// </summary>
internal sealed partial class CodeLineClassifier : StructureClassifier
{
    private bool previousBlank = true;

    [GeneratedRegex(@"^(?:export\s+|public\s+|private\s+|protected\s+|internal\s+|static\s+|abstract\s+|sealed\s+|partial\s+|async\s+|pub\s+)*(?:class|struct|interface|enum|record|namespace|module|function|def|func|fn|impl|trait|type|object|package|procedure|create)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Declaration();

    public override LineBoundary Classify(ReadOnlySpan<char> start, int line)
    {
        var blank = start.Trim().IsEmpty;
        var topLevel = !blank && start[0] is not (' ' or '\t' or '}' or ')' or ']' or '#' or '/' or '*');
        var declaration = topLevel && Declaration().IsMatch(start);
        var boundary = declaration || topLevel && previousBlank;
        previousBlank = blank;
        if (!boundary) return LineBoundary.None;
        return new LineBoundary(true, declaration, declaration ? Clip(start) : null);
    }
}

/// <summary>YAML: chunks end before documents (<c>---</c>) and top-level keys (strong) and second-level keys; the heading path is the key path.</summary>
internal sealed partial class YamlLineClassifier : StructureClassifier
{
    public const int MaxSections = 2_000;
    private string? topKey;
    private int document;

    [GeneratedRegex(@"^([^\s#\-][^:#]*?|""[^""]*""|'[^']*'):(\s|$)")]
    private static partial Regex Key();

    public override LineBoundary Classify(ReadOnlySpan<char> start, int line)
    {
        if (start.StartsWith("---"))
        {
            document++;
            topKey = null;
            return new LineBoundary(true, true, "document " + (document + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        var indent = Indentation(start);
        if (indent > 2) return LineBoundary.None;
        var text = start.TrimStart(' ').ToString();
        var match = Key().Match(text);
        if (!match.Success) return LineBoundary.None;
        var key = Clip(match.Groups[1].Value.Trim('"', '\''), 80);
        if (indent == 0)
        {
            topKey = key;
            if (Sections.Count < MaxSections) Sections.Add(new ExtractedSection(null, key, 1, line, line));
            else Capped = true;
            return new LineBoundary(true, true, key);
        }
        return new LineBoundary(true, false, topKey is null ? key : topKey + " > " + key);
    }

    public override void Complete(int lastLine)
    {
        for (var i = 0; i < Sections.Count; i++)
        {
            var end = i + 1 < Sections.Count ? Sections[i + 1].StartLine - 1 : lastLine;
            Sections[i] = Sections[i] with { EndLine = Math.Max(Sections[i].StartLine, end) };
        }
    }
}

/// <summary>CSV and TSV: every record is a boundary (chunks hold whole rows); the header row is the heading path of every chunk.</summary>
internal sealed class CsvLineClassifier : StructureClassifier
{
    public override LineBoundary Classify(ReadOnlySpan<char> start, int line)
    {
        if (line == 1) return new LineBoundary(false, false, "columns: " + Clip(start, 300));
        return new LineBoundary(true, false, null);
    }
}

/// <summary>
/// XML: chunks end before the start tags of the root's children (strong; their indentation tells, for pretty-printed XML) and of deeper
/// elements; the heading path is the element name with its id, name or key attribute. Minified XML is chunked by size.
/// </summary>
internal sealed partial class XmlLineClassifier : StructureClassifier
{
    public const int MaxSections = 2_000;
    private int? rootIndent;
    private int? childIndent;

    [GeneratedRegex(@"^<([A-Za-z_][\w:.\-]*)(?:[^>]*?\s(?:id|name|key|Include)\s*=\s*[""']([^""']{1,80})[""'])?")]
    private static partial Regex StartTag();

    public override LineBoundary Classify(ReadOnlySpan<char> start, int line)
    {
        var indent = Indentation(start);
        var text = start.TrimStart().ToString();
        if (!text.StartsWith('<') || text.StartsWith("</", StringComparison.Ordinal) || text.StartsWith("<?", StringComparison.Ordinal)
            || text.StartsWith("<!", StringComparison.Ordinal)) return LineBoundary.None;
        var match = StartTag().Match(text);
        if (!match.Success) return LineBoundary.None;
        if (rootIndent is null)
        {
            rootIndent = indent;
            return LineBoundary.None;
        }
        if (indent <= rootIndent) return LineBoundary.None;
        childIndent ??= indent;
        var name = match.Groups[1].Value + (match.Groups[2].Success ? $"[{match.Groups[2].Value}]" : "");
        if (indent == childIndent)
        {
            if (Sections.Count < MaxSections) Sections.Add(new ExtractedSection(null, name, 1, line, line));
            else Capped = true;
            return new LineBoundary(true, true, name);
        }
        return new LineBoundary(true, false, null);
    }

    public override void Complete(int lastLine)
    {
        for (var i = 0; i < Sections.Count; i++)
        {
            var end = i + 1 < Sections.Count ? Sections[i + 1].StartLine - 1 : lastLine;
            Sections[i] = Sections[i] with { EndLine = Math.Max(Sections[i].StartLine, end) };
        }
    }
}
