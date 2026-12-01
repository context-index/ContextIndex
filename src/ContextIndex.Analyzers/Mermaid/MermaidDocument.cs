// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>
/// Preprocessed Mermaid source. Marks front matter, <c>%%{init}%%</c> directives, <c>%%</c> comments and accessibility
/// statements as skipped and locates the diagram header (the first meaningful line) without losing line numbers.
/// </summary>
internal sealed class MermaidDocument
{
    private MermaidDocument(string[] lines, int firstLine)
    {
        Lines = lines;
        FirstLine = firstLine;
        Skip = new bool[lines.Length];
    }

    public string[] Lines { get; }

    /// <summary>Lines that carry no diagram statements (front matter, directives, comments, accessibility text).</summary>
    public bool[] Skip { get; }

    /// <summary>1-based line of <c>Lines[0]</c> in the host document.</summary>
    public int FirstLine { get; }

    /// <summary><c>title:</c> from a leading <c>---</c> front-matter block.</summary>
    public string? FrontMatterTitle { get; private set; }

    /// <summary>Index of the diagram type declaration, or -1 when the text has no meaningful line.</summary>
    public int HeaderIndex { get; private set; } = -1;

    /// <summary>The diagram type keyword as written, e.g. <c>graph</c> or <c>erDiagram</c>.</summary>
    public string Keyword { get; private set; } = "";

    /// <summary>Text after the keyword on the header line, e.g. <c>TD; A--&gt;B</c>.</summary>
    public string HeaderRest { get; private set; } = "";

    /// <summary>Index of the last meaningful line.</summary>
    public int LastContentIndex { get; private set; }

    public int DocLine(int index) => FirstLine + index;

    public int HeaderLine => DocLine(Math.Max(0, HeaderIndex));

    public int LastContentLine => DocLine(LastContentIndex);

    /// <summary>Meaningful (non-skipped, non-blank) lines after the header with their indexes.</summary>
    public IEnumerable<(string Text, int Index)> BodyLines()
    {
        if (HeaderIndex < 0) yield break;
        for (var i = HeaderIndex + 1; i < Lines.Length; i++)
        {
            if (Skip[i] || string.IsNullOrWhiteSpace(Lines[i])) continue;
            yield return (Lines[i], i);
        }
    }

    public static MermaidDocument Load(string text, int firstLine, List<AnalysisDiagnostic> diagnostics)
    {
        var document = new MermaidDocument(TextUtilities.SplitLines(text), firstLine);
        document.Preprocess(diagnostics);
        return document;
    }

    private void Preprocess(List<AnalysisDiagnostic> diagnostics)
    {
        var i = 0;
        while (i < Lines.Length && string.IsNullOrWhiteSpace(Lines[i])) i++;
        if (i < Lines.Length && Lines[i].Trim() == "---")
        {
            var close = -1;
            for (var j = i + 1; j < Lines.Length; j++)
            {
                if (Lines[j].Trim() == "---") { close = j; break; }
            }
            if (close < 0)
            {
                diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                    "Mermaid front matter is not closed with '---'", DocLine(i), MermaidDiagramParser.ParserId));
            }
            else
            {
                for (var k = i; k <= close; k++) Skip[k] = true;
                FrontMatterTitle = ReadFrontMatterTitle(i + 1, close);
                i = close + 1;
            }
        }

        var inDirective = false;
        var inAccessibilityBlock = false;
        for (var k = i; k < Lines.Length; k++)
        {
            var t = Lines[k].Trim();
            if (inDirective)
            {
                Skip[k] = true;
                if (t.Contains("}%%", StringComparison.Ordinal)) inDirective = false;
                continue;
            }
            if (inAccessibilityBlock)
            {
                Skip[k] = true;
                if (t.Contains('}', StringComparison.Ordinal)) inAccessibilityBlock = false;
                continue;
            }
            if (t.StartsWith("%%{", StringComparison.Ordinal))
            {
                Skip[k] = true;
                inDirective = t.IndexOf("}%%", 3, StringComparison.Ordinal) < 0;
                continue;
            }
            if (t.StartsWith("%%", StringComparison.Ordinal))
            {
                Skip[k] = true;
                continue;
            }
            if (IsAccessibilityStatement(t, out var opensBlock))
            {
                Skip[k] = true;
                inAccessibilityBlock = opensBlock;
            }
        }

        for (var k = i; k < Lines.Length; k++)
        {
            if (Skip[k] || string.IsNullOrWhiteSpace(Lines[k])) continue;
            if (HeaderIndex < 0) HeaderIndex = k;
            LastContentIndex = k;
        }
        if (HeaderIndex < 0)
        {
            LastContentIndex = Math.Max(0, Lines.Length - 1);
            return;
        }

        var header = Lines[HeaderIndex].Trim();
        var n = 0;
        while (n < header.Length && (char.IsLetterOrDigit(header[n]) || header[n] is '-' or '_')) n++;
        if (n == 0)
        {
            while (n < header.Length && !char.IsWhiteSpace(header[n])) n++;
        }
        Keyword = header[..n];
        HeaderRest = header[n..].Trim();
    }

    private string? ReadFrontMatterTitle(int start, int end)
    {
        for (var k = start; k < end; k++)
        {
            var line = Lines[k];
            if (line.Length == 0 || char.IsWhiteSpace(line[0])) continue;
            if (!line.StartsWith("title", StringComparison.Ordinal)) continue;
            var rest = line[5..].TrimStart();
            if (!rest.StartsWith(':')) continue;
            var value = MermaidText.Unquote(rest[1..]);
            return value.Length == 0 ? null : value;
        }
        return null;
    }

    private static bool IsAccessibilityStatement(string line, out bool opensBlock)
    {
        opensBlock = false;
        if (!MermaidText.StartsWithKeyword(line, "accTitle") && !MermaidText.StartsWithKeyword(line, "accDescr")) return false;
        var rest = line[8..].TrimStart();
        if (rest.StartsWith(':')) return true;
        if (!rest.StartsWith('{')) return false;
        opensBlock = !rest.Contains('}', StringComparison.Ordinal);
        return true;
    }
}

internal enum MermaidDiagramKind
{
    Unknown,
    Flowchart,
    EntityRelationship,
    Sequence,
    Class,
    Unsupported,
}

/// <summary>Maps Mermaid header keywords to a canonical diagram type.</summary>
internal static class MermaidDiagramTypes
{
    private static readonly Dictionary<string, (MermaidDiagramKind Kind, string Type)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["graph"] = (MermaidDiagramKind.Flowchart, "flowchart"),
        ["flowchart"] = (MermaidDiagramKind.Flowchart, "flowchart"),
        ["flowchart-elk"] = (MermaidDiagramKind.Flowchart, "flowchart"),
        ["flowchart-v2"] = (MermaidDiagramKind.Flowchart, "flowchart"),
        ["erDiagram"] = (MermaidDiagramKind.EntityRelationship, "erDiagram"),
        ["sequenceDiagram"] = (MermaidDiagramKind.Sequence, "sequenceDiagram"),
        ["classDiagram"] = (MermaidDiagramKind.Class, "classDiagram"),
        ["classDiagram-v2"] = (MermaidDiagramKind.Class, "classDiagram"),
        ["stateDiagram"] = (MermaidDiagramKind.Unsupported, "stateDiagram"),
        ["stateDiagram-v2"] = (MermaidDiagramKind.Unsupported, "stateDiagram"),
        ["gantt"] = (MermaidDiagramKind.Unsupported, "gantt"),
        ["pie"] = (MermaidDiagramKind.Unsupported, "pie"),
        ["journey"] = (MermaidDiagramKind.Unsupported, "journey"),
        ["mindmap"] = (MermaidDiagramKind.Unsupported, "mindmap"),
        ["timeline"] = (MermaidDiagramKind.Unsupported, "timeline"),
        ["gitGraph"] = (MermaidDiagramKind.Unsupported, "gitGraph"),
        ["quadrantChart"] = (MermaidDiagramKind.Unsupported, "quadrantChart"),
        ["requirementDiagram"] = (MermaidDiagramKind.Unsupported, "requirementDiagram"),
        ["C4Context"] = (MermaidDiagramKind.Unsupported, "C4Context"),
        ["C4Container"] = (MermaidDiagramKind.Unsupported, "C4Container"),
        ["C4Component"] = (MermaidDiagramKind.Unsupported, "C4Component"),
        ["C4Dynamic"] = (MermaidDiagramKind.Unsupported, "C4Dynamic"),
        ["C4Deployment"] = (MermaidDiagramKind.Unsupported, "C4Deployment"),
        ["sankey"] = (MermaidDiagramKind.Unsupported, "sankey"),
        ["sankey-beta"] = (MermaidDiagramKind.Unsupported, "sankey"),
        ["xychart"] = (MermaidDiagramKind.Unsupported, "xychart"),
        ["xychart-beta"] = (MermaidDiagramKind.Unsupported, "xychart"),
        ["block"] = (MermaidDiagramKind.Unsupported, "block"),
        ["block-beta"] = (MermaidDiagramKind.Unsupported, "block"),
        ["packet"] = (MermaidDiagramKind.Unsupported, "packet"),
        ["packet-beta"] = (MermaidDiagramKind.Unsupported, "packet"),
        ["architecture"] = (MermaidDiagramKind.Unsupported, "architecture"),
        ["architecture-beta"] = (MermaidDiagramKind.Unsupported, "architecture"),
        ["kanban"] = (MermaidDiagramKind.Unsupported, "kanban"),
        ["zenuml"] = (MermaidDiagramKind.Unsupported, "zenuml"),
        ["radar-beta"] = (MermaidDiagramKind.Unsupported, "radar"),
        ["treemap"] = (MermaidDiagramKind.Unsupported, "treemap"),
        ["treemap-beta"] = (MermaidDiagramKind.Unsupported, "treemap"),
        ["info"] = (MermaidDiagramKind.Unsupported, "info"),
    };

    public static (MermaidDiagramKind Kind, string Type) Classify(string keyword) =>
        Known.TryGetValue(keyword, out var known) ? known : (MermaidDiagramKind.Unknown, keyword);
}
