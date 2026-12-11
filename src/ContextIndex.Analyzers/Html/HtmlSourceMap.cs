// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Html;

/// <summary>Source lines of one element: start tag, end of start tag, content start, last content line and end.</summary>
internal readonly record struct ElementLines(int StartLine, int StartTagEndLine, int ContentStartLine, int ContentEndLine, int EndLine);

/// <summary>
/// Maps DOM nodes back to 1-based source lines. Element starts come from AngleSharp source references (or a raw-text
/// search for elements without one, such as the <c>&lt;svg&gt;</c> root); text node and element end lines are derived by
/// walking the tree in source order and counting the newlines AngleSharp preserves in text, re-synchronizing at every
/// element with a known position.
/// </summary>
internal sealed class HtmlSourceMap
{
    /// <summary>Elements whose end tag is optional; their end is the last content line rather than the next token.</summary>
    private static readonly HashSet<string> OptionalEndTags = new(StringComparer.Ordinal)
    {
        "p", "li", "dt", "dd", "tr", "td", "th", "thead", "tbody", "tfoot", "option", "optgroup", "colgroup", "caption",
        "rt", "rp", "html", "head", "body",
    };

    private readonly string source;
    private readonly LineIndex lineIndex;
    private readonly Dictionary<INode, ElementLines> elements = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<INode, (int First, int Last)> texts = new(ReferenceEqualityComparer.Instance);
    private int searchFrom;

    private HtmlSourceMap(string source)
    {
        this.source = source;
        lineIndex = new LineIndex(source);
        LastLine = ComputeLastLine(source);
    }

    /// <summary>Last non-blank line of the source (at least 1).</summary>
    public int LastLine { get; }

    public static HtmlSourceMap Build(IDocument document, string source)
    {
        var map = new HtmlSourceMap(source);
        var cursor = 1;
        foreach (var child in document.ChildNodes) cursor = map.Walk(child, cursor);
        return map;
    }

    public ElementLines Lines(IElement element) =>
        elements.TryGetValue(element, out var lines) ? lines : new ElementLines(1, 1, 1, 1, 1);

    public int StartLine(IElement element) => Lines(element).StartLine;

    /// <summary>End line for provenance: last content line for elements with optional end tags, else the end tag line.</summary>
    public int EndLine(IElement element)
    {
        var lines = Lines(element);
        return Math.Max(lines.StartLine, lines.EndLine);
    }

    /// <summary>First and last line holding non-whitespace characters of a text node.</summary>
    public (int First, int Last)? TextLines(INode text) => texts.TryGetValue(text, out var lines) ? lines : null;

    private int Walk(INode node, int cursor)
    {
        switch (node)
        {
            case IElement element:
                return WalkElement(element, cursor);
            case IText text:
            {
                var data = text.Data ?? "";
                var first = IndexOfNonWhitespace(data);
                if (first >= 0)
                {
                    var last = LastIndexOfNonWhitespace(data);
                    texts[text] = (cursor + CountNewlines(data, first), cursor + CountNewlines(data, last));
                }
                return cursor + CountNewlines(data, data.Length);
            }
            case IComment comment:
                return cursor + CountNewlines(comment.Data ?? "", (comment.Data ?? "").Length);
            default:
                return cursor;
        }
    }

    private int WalkElement(IElement element, int cursor)
    {
        var index = SourceIndex(element);
        int start;
        int startTagEnd;
        if (index >= 0 && index < source.Length)
        {
            start = lineIndex.LineOf(index);
            var tagEnd = FindTagEnd(index);
            startTagEnd = lineIndex.LineOf(tagEnd);
            searchFrom = Math.Max(searchFrom, tagEnd);
            cursor = startTagEnd;
            // The HTML parser drops a newline directly after <pre>, <listing> and <textarea>.
            if (element.LocalName is "pre" or "listing" or "textarea" && IsHtml(element)
                && tagEnd + 1 < source.Length && source[tagEnd + 1] is '\n' or '\r')
            {
                cursor++;
            }
        }
        else
        {
            start = cursor;
            startTagEnd = cursor;
        }
        var contentStart = cursor;
        var contentEnd = startTagEnd;

        var children = element is IHtmlTemplateElement template ? template.Content.ChildNodes : element.ChildNodes;
        foreach (var child in children)
        {
            cursor = Walk(child, cursor);
            if (child is IElement childElement && elements.TryGetValue(childElement, out var childLines))
                contentEnd = Math.Max(contentEnd, childLines.EndLine);
            else if (texts.TryGetValue(child, out var textLines))
                contentEnd = Math.Max(contentEnd, textLines.Last);
        }

        var end = OptionalEndTags.Contains(element.LocalName) && IsHtml(element) ? contentEnd : Math.Max(cursor, contentEnd);
        elements[element] = new ElementLines(start, startTagEnd, contentStart, contentEnd, end);
        return cursor;
    }

    private static bool IsHtml(IElement element) => element.NamespaceUri == NamespaceNames.HtmlUri;

    /// <summary>0-based source index of the element's start tag, or -1 for implied elements.</summary>
    private int SourceIndex(IElement element)
    {
        var reference = element.SourceReference;
        if (reference is not null)
        {
            var position = reference.Position;
            return position.Line > 0 && position.Index >= 0 ? position.Index : -1;
        }
        // AngleSharp keeps no reference for some foreign roots (e.g. <svg>): search the raw text from the last known tag.
        var name = "<" + element.LocalName;
        var from = Math.Min(searchFrom, source.Length);
        while (from < source.Length)
        {
            var found = source.IndexOf(name, from, StringComparison.OrdinalIgnoreCase);
            if (found < 0) return -1;
            var after = found + name.Length;
            if (after >= source.Length || char.IsWhiteSpace(source[after]) || source[after] is '>' or '/') return found;
            from = found + 1;
        }
        return -1;
    }

    /// <summary>Index of the <c>&gt;</c> closing the start tag at <paramref name="start"/>, honoring quoted attribute values.</summary>
    private int FindTagEnd(int start)
    {
        const int MaxTagLength = 20_000;
        var limit = Math.Min(source.Length, start + MaxTagLength);
        char? quote = null;
        for (var i = start + 1; i < limit; i++)
        {
            var c = source[i];
            if (quote is not null)
            {
                if (c == quote) quote = null;
                continue;
            }
            if (c is '"' or '\'' && i > 0 && source[i - 1] is '=' or ' ' or '\t' or '\n' or '\r') quote = c;
            else if (c == '>') return i;
            else if (c == '<' && i > start + 1) break;
        }
        var plain = source.IndexOf('>', start);
        return plain < 0 ? start : plain;
    }

    private static int IndexOfNonWhitespace(string text)
    {
        for (var i = 0; i < text.Length; i++) if (!char.IsWhiteSpace(text[i])) return i;
        return -1;
    }

    private static int LastIndexOfNonWhitespace(string text)
    {
        for (var i = text.Length - 1; i >= 0; i--) if (!char.IsWhiteSpace(text[i])) return i;
        return -1;
    }

    private static int CountNewlines(string text, int length)
    {
        var count = 0;
        for (var i = 0; i < length && i < text.Length; i++) if (text[i] == '\n') count++;
        return count;
    }

    private static int ComputeLastLine(string text)
    {
        var lines = TextUtilities.SplitLines(text);
        for (var i = lines.Length - 1; i >= 0; i--) if (!string.IsNullOrWhiteSpace(lines[i])) return i + 1;
        return 1;
    }
}
