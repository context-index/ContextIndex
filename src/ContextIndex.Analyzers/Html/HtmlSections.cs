// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using AngleSharp.Dom;
using ContextIndex.Analyzers.Common;
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Html;

/// <summary>A heading-delimited section of an HTML page.</summary>
internal sealed record HtmlSection(
    string Key,
    string? Numbering,
    string Title,
    string HeadingText,
    int Level,
    int StartLine,
    int EndLine,
    string? ContainerKey,
    string HeadingPath);

/// <summary>Sections from <c>h1</c>–<c>h6</c> with hierarchical numbering (<c>1.2.3</c>) and line lookups.</summary>
internal sealed class HtmlSections
{
    private readonly List<HtmlSection> sections;

    private HtmlSections(List<HtmlSection> sections) => this.sections = sections;

    public IReadOnlyList<HtmlSection> All => sections;

    /// <summary>
    /// Builds sections. The container of a numbered heading is the closest earlier heading carrying the parent number
    /// (<c>1.2</c> for <c>1.2.3</c>); otherwise heading levels decide. A section ends before the next heading that is
    /// not nested in it.
    /// </summary>
    public static HtmlSections Extract(IDocument document, HtmlSourceMap map, string documentKey)
    {
        var drafts = new List<(string Key, string? Numbering, string Title, string Text, int Level, int Line)>();
        var seenLines = new HashSet<int>();
        foreach (var element in document.All)
        {
            if (!HtmlDom.IsHeading(element)) continue;
            var text = HtmlDom.Collapse(element.TextContent);
            if (text.Length == 0) continue;
            var line = map.StartLine(element);
            if (!seenLines.Add(line)) continue;
            var numbered = HeadingNumbering.TryParse(text, out var numbering, out var title);
            drafts.Add((DiagramKeys.Section(documentKey, line), numbered ? numbering : null, numbered ? title : text, text,
                HtmlDom.HeadingLevel(element), line));
        }

        var parents = new int[drafts.Count];
        var stack = new Stack<int>();
        for (var i = 0; i < drafts.Count; i++)
        {
            var draft = drafts[i];
            while (stack.Count > 0 && drafts[stack.Peek()].Level >= draft.Level) stack.Pop();
            var parent = stack.Count > 0 ? stack.Peek() : -1;
            if (draft.Numbering is not null && HeadingNumbering.ParentOf(draft.Numbering) is { } parentNumber)
            {
                for (var j = i - 1; j >= 0; j--)
                {
                    if (drafts[j].Numbering == parentNumber) { parent = j; break; }
                }
            }
            parents[i] = parent;
            stack.Push(i);
        }

        var result = new List<HtmlSection>(drafts.Count);
        for (var i = 0; i < drafts.Count; i++)
        {
            var draft = drafts[i];
            var end = map.LastLine;
            for (var j = i + 1; j < drafts.Count; j++)
            {
                if (IsDescendant(j, i, parents)) continue;
                end = drafts[j].Line - 1;
                break;
            }
            var path = new List<string>();
            for (var p = i; p >= 0 && path.Count < 32; p = parents[p]) path.Insert(0, drafts[p].Text);
            result.Add(new HtmlSection(draft.Key, draft.Numbering, draft.Title, draft.Text, draft.Level, draft.Line,
                Math.Max(draft.Line, end), parents[i] >= 0 ? drafts[parents[i]].Key : null, string.Join(" > ", path)));
        }
        return new HtmlSections(result);
    }

    private static bool IsDescendant(int candidate, int ancestor, int[] parents)
    {
        for (var p = parents[candidate]; p >= 0; p = parents[p])
        {
            if (p == ancestor) return true;
            if (p >= candidate) return false;
        }
        return false;
    }

    /// <summary>The innermost section containing <paramref name="line"/> (the last heading at or before it).</summary>
    public HtmlSection? At(int line)
    {
        HtmlSection? found = null;
        foreach (var section in sections)
        {
            if (section.StartLine > line) break;
            found = section;
        }
        return found;
    }

    public void Emit(DocumentAnalysis analysis)
    {
        foreach (var section in sections)
        {
            analysis.Sections.Add(new ExtractedSection(section.Numbering, section.Title, section.Level, section.StartLine, section.EndLine));
            analysis.Entities.Add(new ExtractedEntity
            {
                Key = section.Key,
                Kind = EntityKinds.Section,
                Name = section.Title,
                QualifiedName = section.Numbering is null ? null : section.HeadingText,
                StartLine = section.StartLine,
                EndLine = section.EndLine,
                Certainty = Certainty.Verified,
                ContainerKey = section.ContainerKey,
                Properties = AnalysisFactory.Props(
                    ("numbering", section.Numbering),
                    ("level", section.Level.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            });
        }
    }
}
