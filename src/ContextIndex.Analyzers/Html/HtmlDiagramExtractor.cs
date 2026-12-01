// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using ContextIndex.Analyzers.Common;
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Html;

/// <summary>
/// Extracts diagram facts from HTML: data-attribute diagrams, Graphviz SVG output, embedded Mermaid and relationship
/// tables. Diagram entities are contained by the enclosing heading section; their nodes by the diagram.
/// </summary>
internal sealed class HtmlDiagramExtractor
{
    private static readonly string[] NodeIdAttributes = ["data-node-id", "data-node", "data-entity", "data-id"];

    private readonly AnalysisContext context;
    private readonly DocumentAnalysis analysis;
    private readonly HtmlSourceMap map;
    private readonly HtmlSections sections;
    private readonly IDiagramParser mermaidParser;
    private readonly HashSet<string> entityKeys = new(StringComparer.Ordinal);

    public HtmlDiagramExtractor(AnalysisContext context, DocumentAnalysis analysis, HtmlSourceMap map, HtmlSections sections,
        IDiagramParser mermaidParser)
    {
        this.context = context;
        this.analysis = analysis;
        this.map = map;
        this.sections = sections;
        this.mermaidParser = mermaidParser;
        foreach (var entity in analysis.Entities) entityKeys.Add(entity.Key);
    }

    private Certainty Certainty => context.FactCertainty;

    public async Task ExtractAsync(IDocument document, CancellationToken cancellationToken)
    {
        var mermaidElements = document.All.Where(IsMermaidElement)
            .Where(e => !HtmlDom.HasAncestor(e, IsMermaidElement)).ToList();
        ExtractDataAttributeDiagrams(document);
        new GraphvizSvgExtractor(this).Extract(document);
        ExtractRelationshipTables(document);
        await ExtractMermaidAsync(mermaidElements, cancellationToken).ConfigureAwait(false);
    }

    // ---- shared emit helpers (also used by GraphvizSvgExtractor) ----

    internal string DocumentKey => context.DocumentKey;

    internal HtmlSourceMap Map => map;

    internal string? SectionKeyAt(int line) => sections.At(line)?.Key;

    internal void Warn(string message, int? line) =>
        analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, message, line, HtmlAnalyzer.AnalyzerId));

    internal void Info(string message, int? line) =>
        analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info, message, line, HtmlAnalyzer.AnalyzerId));

    /// <summary>Adds an entity unless an entity with the same key was already emitted for this document.</summary>
    internal bool AddEntity(ExtractedEntity entity)
    {
        if (!entityKeys.Add(entity.Key)) return false;
        analysis.Entities.Add(entity);
        return true;
    }

    internal string AddDiagram(IElement container, string? name, string diagramType, params (string Key, string? Value)[] extra)
    {
        var line = map.StartLine(container);
        var key = DiagramKeys.Diagram(context.DocumentKey, line);
        var properties = new List<(string, string?)> { ("diagramType", diagramType), ("element", container.LocalName) };
        properties.AddRange(extra);
        AddEntity(new ExtractedEntity
        {
            Key = key,
            Kind = EntityKinds.Diagram,
            Name = string.IsNullOrWhiteSpace(name) ? $"{DiagramTypeName(diagramType)} diagram (line {line})" : name,
            StartLine = line,
            EndLine = map.EndLine(container),
            Certainty = Certainty,
            ContainerKey = SectionKeyAt(line),
            Properties = AnalysisFactory.Props([.. properties]),
        });
        return key;
    }

    private static string DiagramTypeName(string diagramType) => diagramType switch
    {
        "graphviz" => "Graphviz",
        _ => "HTML",
    };

    internal void AddNode(string nodeId, string? label, int startLine, int endLine, string containerKey,
        params (string Key, string? Value)[] extra)
    {
        var name = string.IsNullOrWhiteSpace(label) ? nodeId : label;
        var properties = new List<(string, string?)> { ("nodeId", nodeId), ("label", name) };
        properties.AddRange(extra);
        AddEntity(new ExtractedEntity
        {
            Key = DiagramKeys.Node(context.DocumentKey, nodeId),
            Kind = EntityKinds.DiagramNode,
            Name = name,
            StartLine = startLine,
            EndLine = Math.Max(startLine, endLine),
            Certainty = Certainty,
            ContainerKey = containerKey,
            Properties = AnalysisFactory.Props([.. properties]),
        });
    }

    internal void AddRelation(string fromKey, string toKey, string kind, int line, string? label,
        params (string Key, string? Value)[] properties)
    {
        if (string.Equals(fromKey, toKey, StringComparison.Ordinal)) return;
        analysis.Relations.Add(new ExtractedRelation
        {
            FromKey = fromKey,
            ToKey = toKey,
            Kind = kind,
            Certainty = Certainty,
            Line = line,
            Description = string.IsNullOrWhiteSpace(label) ? null : label,
            Properties = AnalysisFactory.Props(properties),
        });
    }

    // ---- (a) data-attribute diagrams ----

    private static string? NodeIdOf(IElement element)
    {
        foreach (var attribute in NodeIdAttributes)
        {
            var value = HtmlDom.Attribute(element, attribute);
            if (value is not null) return value;
        }
        return null;
    }

    private static bool IsEdgeElement(IElement element) =>
        element.HasAttribute("data-from") || element.HasAttribute("data-to")
        || element.HasAttribute("data-source") || element.HasAttribute("data-target");

    /// <summary>Nearest ancestor with <c>data-diagram</c>, else the outermost ancestor whose class contains "diagram".</summary>
    private static IElement? DiagramContainerOf(IElement element)
    {
        IElement? outermostByClass = null;
        for (var p = element.ParentElement; p is not null; p = p.ParentElement)
        {
            if (p.HasAttribute("data-diagram")) return p;
            if (HtmlDom.ClassContains(p, "diagram") && !IsMermaidElement(p)) outermostByClass = p;
        }
        return outermostByClass;
    }

    private void ExtractDataAttributeDiagrams(IDocument document)
    {
        var containers = new List<IElement>();
        var members = new Dictionary<IElement, (List<IElement> Nodes, List<IElement> Edges)>(ReferenceEqualityComparer.Instance);
        foreach (var element in document.All)
        {
            if (element.HasAttribute("data-diagram")) continue;
            var isEdge = IsEdgeElement(element);
            if (!isEdge && NodeIdOf(element) is null) continue;
            var container = DiagramContainerOf(element);
            if (container is null || HtmlDom.HasAncestor(element, IsMermaidElement)) continue;
            if (!members.TryGetValue(container, out var group))
            {
                group = ([], []);
                members.Add(container, group);
                containers.Add(container);
            }
            (isEdge ? group.Edges : group.Nodes).Add(element);
        }

        foreach (var container in containers)
        {
            var (nodes, edges) = members[container];
            EmitDataDiagram(container, nodes, edges);
        }
    }

    private void EmitDataDiagram(IElement container, List<IElement> nodes, List<IElement> edges)
    {
        var dataDiagram = HtmlDom.Attribute(container, "data-diagram");
        var name = (dataDiagram is not null && dataDiagram != "true" ? dataDiagram : null)
            ?? HtmlDom.Attribute(container, "data-title") ?? HtmlDom.Attribute(container, "aria-label")
            ?? HtmlDom.Attribute(container, "title") ?? HtmlDom.Attribute(container, "id");
        var diagramKey = AddDiagram(container, name, "html", ("diagramId", dataDiagram));
        var known = new HashSet<string>(StringComparer.Ordinal);
        var nodeSet = new HashSet<IElement>(nodes, ReferenceEqualityComparer.Instance);

        foreach (var node in nodes)
        {
            var id = NodeIdOf(node)!;
            string? parentKey = null;
            for (var p = node.ParentElement; p is not null && !ReferenceEquals(p, container); p = p.ParentElement)
            {
                if (nodeSet.Contains(p))
                {
                    parentKey = DiagramKeys.Node(context.DocumentKey, NodeIdOf(p)!);
                    break;
                }
            }
            var label = LabelOf(node, nodeSet);
            AddNode(id, label, map.StartLine(node), map.EndLine(node), parentKey ?? diagramKey,
                ("nodeType", HtmlDom.Attribute(node, "data-type") ?? HtmlDom.Attribute(node, "data-kind")));
            known.Add(DiagramKeys.Node(context.DocumentKey, id));
        }

        foreach (var edge in edges)
        {
            var line = map.StartLine(edge);
            string? from, to;
            if (edge.HasAttribute("data-from") || edge.HasAttribute("data-to"))
            {
                from = HtmlDom.Attribute(edge, "data-from");
                to = HtmlDom.Attribute(edge, "data-to");
            }
            else
            {
                from = HtmlDom.Attribute(edge, "data-source");
                to = HtmlDom.Attribute(edge, "data-target");
            }
            if (from is null || to is null)
            {
                Warn($"diagram edge <{edge.LocalName}> needs both data-from/data-to or data-source/data-target", line);
                continue;
            }
            foreach (var endpoint in new[] { from, to })
            {
                var key = DiagramKeys.Node(context.DocumentKey, endpoint);
                if (known.Add(key)) AddNode(endpoint, null, line, line, diagramKey, ("implicit", "true"));
            }
            var relationName = HtmlDom.Attribute(edge, "data-relation") ?? HtmlDom.Attribute(edge, "data-kind")
                ?? HtmlDom.Attribute(edge, "data-type");
            var kind = RelationKindNames.TryMap(relationName, out var mapped) ? mapped : RelationKinds.FlowsTo;
            var label = LabelOf(edge, nodeSet);
            AddRelation(DiagramKeys.Node(context.DocumentKey, from), DiagramKeys.Node(context.DocumentKey, to), kind, line, label,
                ("label", label), ("relation", relationName));
        }
    }

    private static string? LabelOf(IElement element, HashSet<IElement> nodes)
    {
        var label = HtmlDom.Attribute(element, "data-label") ?? HtmlDom.Attribute(element, "aria-label")
            ?? HtmlDom.Attribute(element, "title");
        if (label is not null) return HtmlDom.Collapse(label);
        var text = HtmlDom.OwnText(element, e => nodes.Contains(e) || IsEdgeElement(e));
        return text.Length == 0 ? null : HtmlDom.Truncate(text, 200);
    }

    // ---- (c) embedded Mermaid ----

    private static bool IsMermaidElement(IElement element)
    {
        if (!HtmlDom.IsHtml(element)) return false;
        return element.LocalName switch
        {
            "pre" or "div" => HtmlDom.HasClass(element, "mermaid"),
            "code" => HtmlDom.HasClass(element, "language-mermaid") || HtmlDom.HasClass(element, "lang-mermaid"),
            _ => false,
        };
    }

    private async Task ExtractMermaidAsync(List<IElement> elements, CancellationToken cancellationToken)
    {
        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lines = map.Lines(element);
            if (element.QuerySelector("svg") is not null)
            {
                Info("Mermaid container holds rendered SVG output; source text not available", lines.StartLine);
                continue;
            }
            var text = element.TextContent;
            if (string.IsNullOrWhiteSpace(text)) continue;

            DocumentAnalysis? result = null;
            if (context.Fragments is not null)
            {
                try
                {
                    result = await context.Fragments.AnalyzeFragmentAsync(context, "mermaid", text, lines.ContentStartLine,
                        cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Warn($"Mermaid fragment analysis failed: {ex.Message}", lines.StartLine);
                }
            }
            result ??= mermaidParser.Parse(context, text, lines.ContentStartLine);

            foreach (var entity in result.Entities)
            {
                var adjusted = entity.Kind == EntityKinds.Diagram && entity.ContainerKey is null
                    ? entity with { ContainerKey = SectionKeyAt(entity.StartLine) }
                    : entity;
                if (!entityKeys.Add(adjusted.Key)) continue;
                analysis.Entities.Add(adjusted);
            }
            analysis.Relations.AddRange(result.Relations);
            analysis.Diagnostics.AddRange(result.Diagnostics);
        }
    }

    // ---- (d) relationship tables ----

    private void ExtractRelationshipTables(IDocument document)
    {
        foreach (var table in document.All.OfType<IHtmlTableElement>())
        {
            var rows = table.Rows.ToList();
            if (rows.Count < 2) continue;
            var header = table.Head?.Rows.LastOrDefault()
                ?? rows.FirstOrDefault(r => r.Cells.Length > 0 && r.Cells.All(c => c.LocalName == "th"))
                ?? rows[0];
            int from = -1, to = -1, relation = -1, description = -1;
            for (var i = 0; i < header.Cells.Length; i++)
            {
                switch (TableHeaders.Classify(HtmlDom.Collapse(header.Cells[i].TextContent)))
                {
                    case TableHeaderRole.From when from < 0: from = i; break;
                    case TableHeaderRole.To when to < 0: to = i; break;
                    case TableHeaderRole.RelationKind when relation < 0: relation = i; break;
                    case TableHeaderRole.Description when description < 0: description = i; break;
                }
            }
            if (from < 0 || to < 0) continue;

            foreach (var row in rows)
            {
                if (ReferenceEquals(row, header) || row.ParentElement is IHtmlTableSectionElement { LocalName: "thead" }) continue;
                var line = map.StartLine(row);
                var cells = row.Cells;
                if (cells.Length == 0) continue;
                var sources = Names(Cell(cells, from));
                var targets = Names(Cell(cells, to));
                if (sources.Count == 0 && targets.Count == 0) continue;
                if (sources.Count == 0 || targets.Count == 0)
                {
                    Warn("relationship table row without source or target", line);
                    continue;
                }
                var relationText = HtmlDom.Collapse(Cell(cells, relation)?.TextContent);
                if (TableHeaders.IsNegative(relationText)) relationText = "";
                var descriptionText = HtmlDom.Collapse(Cell(cells, description)?.TextContent);
                if (TableHeaders.IsNegative(descriptionText)) descriptionText = "";
                var kind = RelationKindNames.TryMap(relationText, out var mapped) ? mapped : RelationKinds.DependsOn;
                var label = relationText.Length > 0 ? relationText : descriptionText.Length > 0 ? descriptionText : null;
                foreach (var source in sources)
                foreach (var target in targets)
                {
                    AddRelation(DiagramKeys.AnyName(source), DiagramKeys.AnyName(target), kind, line,
                        descriptionText.Length > 0 ? descriptionText : label,
                        ("label", label), ("description", descriptionText.Length > 0 ? descriptionText : null),
                        ("source", "relationship-table"));
                }
            }
        }
    }

    private static IElement? Cell(IHtmlCollection<IHtmlTableCellElement> cells, int index) =>
        index >= 0 && index < cells.Length ? cells[index] : null;

    private static List<string> Names(IElement? cell)
    {
        if (cell is null) return [];
        return HtmlDom.TextWithBreaks(cell)
            .Split(['\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => HtmlDom.Collapse(n).Trim('`', '"', '\'', '*'))
            .Where(n => n.Length > 0 && n is not ("-" or "–" or "—" or "n/a" or "N/A"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
