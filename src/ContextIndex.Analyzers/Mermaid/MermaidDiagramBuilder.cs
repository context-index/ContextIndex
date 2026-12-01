// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>Shared state of one Mermaid parse: context, output, diagram key and diagnostics.</summary>
internal sealed class MermaidDiagramBuilder
{
    public MermaidDiagramBuilder(AnalysisContext context, MermaidDocument document, DocumentAnalysis analysis)
    {
        Context = context;
        Document = document;
        Analysis = analysis;
        DiagramKey = DiagramKeys.Diagram(context.DocumentKey, document.FirstLine);
    }

    public AnalysisContext Context { get; }

    public MermaidDocument Document { get; }

    public DocumentAnalysis Analysis { get; }

    public string DiagramKey { get; }

    /// <summary>Certainty of diagram facts (documentation passes <see cref="Certainty.Documented"/>).</summary>
    public Certainty Certainty => Context.FactCertainty;

    /// <summary>A title given inside the diagram body (e.g. <c>title Checkout</c> in sequence diagrams).</summary>
    public string? Title { get; set; }

    /// <summary>Extra properties for the diagram entity (e.g. flowchart direction).</summary>
    public Dictionary<string, string> DiagramProperties { get; } = new(StringComparer.Ordinal);

    public string NodeKey(string nodeId) => DiagramKeys.Node(Context.DocumentKey, nodeId);

    public void Warn(string message, int line) =>
        Analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, message, line, MermaidDiagramParser.ParserId));

    public void Info(string message, int line) =>
        Analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info, message, line, MermaidDiagramParser.ParserId));

    public void AddRelation(string fromKey, string toKey, string kind, int line, string? description,
        params (string Key, string? Value)[] properties)
    {
        if (string.Equals(fromKey, toKey, StringComparison.Ordinal)) return;
        Analysis.Relations.Add(new ExtractedRelation
        {
            FromKey = fromKey,
            ToKey = toKey,
            Kind = kind,
            Certainty = Certainty,
            Line = line,
            Description = string.IsNullOrWhiteSpace(description) ? null : description,
            Properties = AnalysisFactory.Props(properties),
        });
    }
}

/// <summary>Mutable state of a diagram node (flowchart node, participant, UML class) while a diagram is parsed.</summary>
internal sealed class DiagramNodeState
{
    public required string Key { get; init; }

    /// <summary>The node identifier as written in the diagram.</summary>
    public required string Id { get; init; }

    public string? Label { get; set; }

    public int Line { get; set; }

    public int EndLine { get; set; }

    /// <summary>True once the node was explicitly declared/labelled (its line then points at the definition).</summary>
    public bool Defined { get; set; }

    public string? ContainerKey { get; set; }

    public Dictionary<string, string?> Properties { get; } = new(StringComparer.Ordinal);
}

/// <summary>Insertion-ordered node registry keyed by entity key.</summary>
internal sealed class DiagramNodeRegistry
{
    private readonly Dictionary<string, DiagramNodeState> byKey = new(StringComparer.Ordinal);
    private readonly List<DiagramNodeState> ordered = [];

    public IReadOnlyList<DiagramNodeState> Nodes => ordered;

    public DiagramNodeState GetOrAdd(string key, string id, int line, out bool created)
    {
        if (byKey.TryGetValue(key, out var state))
        {
            created = false;
            return state;
        }
        state = new DiagramNodeState { Key = key, Id = id, Line = line, EndLine = line };
        byKey.Add(key, state);
        ordered.Add(state);
        created = true;
        return state;
    }

    /// <summary>Emits all nodes as <c>diagram_node</c> entities.</summary>
    public void Emit(MermaidDiagramBuilder builder)
    {
        foreach (var node in ordered)
        {
            var label = string.IsNullOrWhiteSpace(node.Label) ? node.Id : node.Label;
            var properties = new List<(string, string?)> { ("nodeId", node.Id), ("label", label) };
            properties.AddRange(node.Properties.Select(p => (p.Key, p.Value)));
            builder.Analysis.Entities.Add(new ExtractedEntity
            {
                Key = node.Key,
                Kind = EntityKinds.DiagramNode,
                Name = label,
                StartLine = node.Line,
                EndLine = Math.Max(node.Line, node.EndLine),
                Certainty = builder.Certainty,
                ContainerKey = node.ContainerKey ?? builder.DiagramKey,
                Properties = AnalysisFactory.Props([.. properties]),
            });
        }
    }
}
