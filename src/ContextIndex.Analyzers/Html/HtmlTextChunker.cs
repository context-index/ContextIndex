// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using AngleSharp.Dom;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Html;

/// <summary>
/// Extracts visible text as retrieval chunks. Text is grouped by block elements (paragraphs, list items, table rows,
/// headings, <c>pre</c>, and direct text of containers such as <c>div</c>/<c>section</c>); each block keeps the HTML
/// source line range it came from. Blocks are merged up to the target size and never across headings.
/// </summary>
internal sealed class HtmlTextChunker
{
    private static readonly HashSet<string> BlockTags = new(StringComparer.Ordinal)
    {
        "address", "article", "aside", "blockquote", "body", "caption", "dd", "details", "dialog", "div", "dl", "dt",
        "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hgroup",
        "legend", "li", "main", "menu", "nav", "ol", "p", "pre", "section", "summary", "table", "tbody", "tfoot", "thead",
        "tr", "ul", "center", "listing",
    };

    private static readonly HashSet<string> ExcludedHtmlTags = new(StringComparer.Ordinal)
    {
        "script", "style", "template", "noscript", "head", "iframe", "object", "embed", "canvas",
    };

    private static readonly HashSet<string> ExcludedForeignTags = new(StringComparer.Ordinal)
    {
        "title", "desc", "style", "script", "metadata",
    };

    private readonly HtmlSourceMap map;
    private readonly List<TextBlock> blocks = [];
    private readonly Stack<Owner> owners = new();

    private HtmlTextChunker(HtmlSourceMap map) => this.map = map;

    private sealed record TextBlock(int StartLine, int EndLine, int TextStartLine, string Text, bool Preformatted, bool Heading);

    private sealed class Owner(IElement? element, bool preformatted, bool heading)
    {
        public IElement? Element { get; } = element;
        public bool Preformatted { get; } = preformatted;
        public bool Heading { get; } = heading;
        public StringBuilder Run { get; } = new();
        public int RunStart { get; set; } = int.MaxValue;
        public int RunEnd { get; set; }
        public bool HasNestedBlock { get; set; }
        public List<TextBlock> Blocks { get; } = [];
    }

    public static List<ExtractedChunk> Build(IDocument document, HtmlSourceMap map, HtmlSections sections,
        int targetCharacters, int maxCharacters)
    {
        var chunker = new HtmlTextChunker(map);
        chunker.Collect(document);
        targetCharacters = Math.Max(200, targetCharacters);
        maxCharacters = Math.Max(targetCharacters, maxCharacters);
        return chunker.Merge(sections, targetCharacters, maxCharacters);
    }

    private void Collect(IDocument document)
    {
        var root = new Owner(null, false, false);
        owners.Push(root);
        foreach (var child in document.ChildNodes) Visit(child);
        Flush(root);
        blocks.AddRange(root.Blocks);
    }

    private void Visit(INode node)
    {
        if (node is IText text) Append(text);
        else if (node is IElement element) VisitElement(element);
    }

    private void VisitElement(IElement element)
    {
        var html = HtmlDom.IsHtml(element);
        var name = element.LocalName;
        if (html ? ExcludedHtmlTags.Contains(name) : ExcludedForeignTags.Contains(name)) return;
        if (element.HasAttribute("hidden")) return;

        var isBlock = html && BlockTags.Contains(name);
        if (isBlock)
        {
            var parent = owners.Peek();
            Flush(parent);
            parent.HasNestedBlock = true;
            var preformatted = name is "pre" or "listing" || parent.Preformatted || HtmlDom.HasClass(element, "mermaid");
            owners.Push(new Owner(element, preformatted, HtmlDom.IsHeading(element)));
        }
        else if (html && name is "td" or "th")
        {
            Separate(owners.Peek(), " | ");
        }
        else if (html && name == "br")
        {
            owners.Peek().Run.Append(owners.Peek().Preformatted ? '\n' : ' ');
        }
        else if (!html && name is "text" or "tspan")
        {
            owners.Peek().Run.Append(' ');
        }

        foreach (var child in element.ChildNodes) Visit(child);

        if (isBlock)
        {
            var own = owners.Pop();
            Flush(own);
            if (!own.HasNestedBlock && own.Blocks.Count == 1 && own.Element is not null)
            {
                // A leaf block covers its element's full source range (start tag to end tag).
                var block = own.Blocks[0];
                own.Blocks[0] = block with
                {
                    StartLine = Math.Min(block.StartLine, map.StartLine(own.Element)),
                    EndLine = Math.Max(block.EndLine, map.EndLine(own.Element)),
                };
            }
            blocks.AddRange(own.Blocks);
        }
        else if (!html && name is "text")
        {
            owners.Peek().Run.Append(' ');
        }
    }

    private void Append(IText text)
    {
        var owner = owners.Peek();
        owner.Run.Append(text.Data);
        if (map.TextLines(text) is { } lines)
        {
            owner.RunStart = Math.Min(owner.RunStart, lines.First);
            owner.RunEnd = Math.Max(owner.RunEnd, lines.Last);
        }
    }

    private static void Separate(Owner owner, string separator)
    {
        var run = owner.Run;
        var hasContent = false;
        for (var i = 0; i < run.Length; i++)
        {
            if (!char.IsWhiteSpace(run[i])) { hasContent = true; break; }
        }
        if (hasContent) run.Append(separator);
    }

    private void Flush(Owner owner)
    {
        var raw = owner.Run.ToString();
        owner.Run.Clear();
        var start = owner.RunStart;
        var end = owner.RunEnd;
        owner.RunStart = int.MaxValue;
        owner.RunEnd = 0;
        var text = owner.Preformatted ? NormalizePreformatted(raw) : HtmlDom.Collapse(raw);
        text = text.Trim().TrimEnd('|').Trim();
        if (text.Length == 0) return;
        if (start == int.MaxValue)
        {
            start = owner.Element is null ? 1 : map.StartLine(owner.Element);
            end = owner.Element is null ? start : map.EndLine(owner.Element);
        }
        owner.Blocks.Add(new TextBlock(start, Math.Max(start, end), start, text, owner.Preformatted, owner.Heading));
    }

    private static string NormalizePreformatted(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(l => l.TrimEnd()).ToList();
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return string.Join('\n', lines);
    }

    private List<ExtractedChunk> Merge(HtmlSections sections, int target, int max)
    {
        var chunks = new List<ExtractedChunk>();
        var ordered = blocks.OrderBy(b => b.StartLine).ToList();
        StringBuilder? text = null;
        int start = 0, end = 0;
        string? path = null;
        foreach (var piece in ordered.SelectMany(b => Split(b, max)))
        {
            var piecePath = sections.At(piece.StartLine)?.HeadingPath;
            if (text is not null && !piece.Heading && string.Equals(piecePath, path, StringComparison.Ordinal)
                && text.Length + 1 + piece.Text.Length <= target)
            {
                text.Append('\n').Append(piece.Text);
                end = Math.Max(end, piece.EndLine);
                continue;
            }
            if (text is not null) chunks.Add(new ExtractedChunk(start, end, text.ToString(), path));
            text = new StringBuilder(piece.Text);
            start = piece.StartLine;
            end = piece.EndLine;
            path = piecePath;
        }
        if (text is not null) chunks.Add(new ExtractedChunk(start, end, text.ToString(), path));
        return chunks;
    }

    /// <summary>Splits oversized blocks; preformatted text keeps per-line provenance, prose keeps the block range.</summary>
    private static IEnumerable<TextBlock> Split(TextBlock block, int max)
    {
        if (block.Text.Length <= max)
        {
            yield return block;
            yield break;
        }
        if (block.Preformatted)
        {
            var lines = block.Text.Split('\n');
            var sb = new StringBuilder();
            var first = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                if (sb.Length > 0 && sb.Length + 1 + lines[i].Length > max)
                {
                    yield return Piece(block, sb.ToString(), first, i - 1);
                    sb.Clear();
                    first = i;
                }
                var lineParts = HardSplit(lines[i], max, out var remainder);
                foreach (var part in lineParts) yield return Piece(block, part, i, i);
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(remainder);
            }
            if (sb.Length > 0) yield return Piece(block, sb.ToString(), first, lines.Length - 1);
            yield break;
        }
        var words = block.Text.Split(' ');
        var current = new StringBuilder();
        var heading = block.Heading;
        foreach (var word in words)
        {
            if (current.Length > 0 && current.Length + 1 + word.Length > max)
            {
                yield return block with { Text = current.ToString(), Heading = heading };
                heading = false;
                current.Clear();
            }
            var wordParts = HardSplit(word, max, out var remainder);
            foreach (var part in wordParts)
            {
                yield return block with { Text = part, Heading = heading };
                heading = false;
            }
            if (current.Length > 0) current.Append(' ');
            current.Append(remainder);
        }
        if (current.Length > 0) yield return block with { Text = current.ToString(), Heading = heading };
    }

    private static TextBlock Piece(TextBlock block, string text, int firstLine, int lastLine) =>
        block with
        {
            StartLine = Math.Clamp(block.TextStartLine + firstLine, block.StartLine, block.EndLine),
            EndLine = Math.Clamp(block.TextStartLine + lastLine, block.StartLine, block.EndLine),
            Text = text,
            Heading = block.Heading && firstLine == 0,
        };

    /// <summary>Yields full <paramref name="max"/>-sized pieces of an over-long token and returns the remainder.</summary>
    private static List<string> HardSplit(string token, int max, out string remainder)
    {
        var parts = new List<string>();
        var offset = 0;
        while (token.Length - offset > max)
        {
            parts.Add(token.Substring(offset, max));
            offset += max;
        }
        remainder = token[offset..];
        return parts;
    }
}
