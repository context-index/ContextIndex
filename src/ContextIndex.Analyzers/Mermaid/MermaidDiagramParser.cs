// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>
/// Mermaid diagram parser for fenced blocks, HTML containers and <c>.mmd</c> files. Supports flowcharts, ER, sequence and
/// class diagrams with dedicated tokenizers; other diagram types yield only the diagram entity and an info diagnostic.
/// The parser never throws: unparsable statements produce warnings and parsing continues.
/// </summary>
public sealed class MermaidDiagramParser : IDiagramParser
{
    public const string ParserId = "mermaid";

    public string Id => ParserId;

    public string DisplayName => "Mermaid";

    public string Version => "1.0.0";

    public bool CanParse(string language)
    {
        var tag = language?.Trim();
        return string.Equals(tag, "mermaid", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "mmd", StringComparison.OrdinalIgnoreCase);
    }

    public DocumentAnalysis Parse(AnalysisContext context, string diagramText, int firstLine) =>
        ParseDiagram(context, diagramText, firstLine).Analysis;

    /// <summary>Parses a diagram and also returns its title (front matter or in-body <c>title</c>) when present.</summary>
    internal static MermaidParseResult ParseDiagram(AnalysisContext context, string? diagramText, int firstLine)
    {
        ArgumentNullException.ThrowIfNull(context);
        var analysis = new DocumentAnalysis();
        firstLine = Math.Max(1, firstLine);
        string? title = null;
        try
        {
            title = ParseCore(context, diagramText ?? "", firstLine, analysis);
        }
        catch (Exception ex)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error,
                $"Mermaid parser failed: {ex.GetType().Name}: {ex.Message}", firstLine, ParserId));
        }
        return new MermaidParseResult(analysis, title);
    }

    private static string? ParseCore(AnalysisContext context, string text, int firstLine, DocumentAnalysis analysis)
    {
        var document = MermaidDocument.Load(text, firstLine, analysis.Diagnostics);
        if (document.HeaderIndex < 0)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, "empty mermaid diagram", firstLine, ParserId));
            return document.FrontMatterTitle;
        }

        var (kind, type) = MermaidDiagramTypes.Classify(document.Keyword);
        var builder = new MermaidDiagramBuilder(context, document, analysis);
        switch (kind)
        {
            case MermaidDiagramKind.Flowchart:
                new FlowchartParser(builder).Parse();
                break;
            case MermaidDiagramKind.EntityRelationship:
                new ErDiagramParser(builder).Parse();
                break;
            case MermaidDiagramKind.Sequence:
                new SequenceDiagramParser(builder).Parse();
                break;
            case MermaidDiagramKind.Class:
                new ClassDiagramParser(builder).Parse();
                break;
            case MermaidDiagramKind.Unsupported:
                builder.Info($"unsupported mermaid diagram type '{type}'", document.HeaderLine);
                builder.Title = FindTitleStatement(document);
                break;
            default:
                builder.Warn($"unrecognized mermaid diagram type '{MermaidText.Truncate(document.Keyword)}'", document.HeaderLine);
                break;
        }

        var title = document.FrontMatterTitle ?? builder.Title;
        var properties = new List<(string, string?)>
        {
            ("diagramType", type),
            ("title", title),
            ("keyword", string.Equals(document.Keyword, type, StringComparison.Ordinal) ? null : document.Keyword),
        };
        properties.AddRange(builder.DiagramProperties.Select(p => (p.Key, (string?)p.Value)));
        analysis.Entities.Insert(0, new ExtractedEntity
        {
            Key = builder.DiagramKey,
            Kind = EntityKinds.Diagram,
            Name = title ?? $"Mermaid {type} (line {firstLine})",
            StartLine = firstLine,
            EndLine = Math.Max(firstLine, document.LastContentLine),
            Certainty = context.FactCertainty,
            Properties = AnalysisFactory.Props([.. properties]),
        });
        return title;
    }

    /// <summary><c>title X</c> / <c>title: X</c> statements used by gantt, pie (<c>pie title X</c>), journey and others.</summary>
    private static string? FindTitleStatement(MermaidDocument document)
    {
        var candidates = new List<string> { document.HeaderRest };
        candidates.AddRange(document.BodyLines().Select(l => l.Text.Trim()));
        foreach (var candidate in candidates)
        {
            var text = candidate;
            if (MermaidText.StartsWithKeyword(text, "showData")) text = text[8..].TrimStart();
            if (!MermaidText.StartsWithKeyword(text, "title")) continue;
            var value = MermaidText.Unquote(text[5..].Trim().TrimStart(':'));
            if (value.Length > 0) return value;
        }
        return null;
    }
}

/// <summary>Result of a Mermaid parse including the diagram title.</summary>
internal sealed record MermaidParseResult(DocumentAnalysis Analysis, string? Title);
