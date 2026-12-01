// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Html;

/// <summary>
/// Reads Graphviz (dot) SVG output: <c>&lt;g class="node"&gt;</c> → nodes, <c>&lt;g class="edge"&gt;</c> with titles like
/// <c>A-&gt;B</c> / <c>A--B</c> → <c>flows_to</c> relations, <c>&lt;g class="cluster"&gt;</c> → subgraph nodes. Node membership
/// in clusters uses DOM nesting when present, otherwise the drawn geometry (node center inside the cluster outline).
/// </summary>
internal sealed partial class GraphvizSvgExtractor(HtmlDiagramExtractor owner)
{
    [GeneratedRegex(@"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    [GeneratedRegex(@"^%\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex AnonymousGraph();

    private sealed record Box(double MinX, double MinY, double MaxX, double MaxY)
    {
        public double Area => Math.Max(0, MaxX - MinX) * Math.Max(0, MaxY - MinY);

        public bool Contains(double x, double y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;

        public bool Contains(Box other) =>
            other.MinX >= MinX && other.MaxX <= MaxX && other.MinY >= MinY && other.MaxY <= MaxY && other.Area < Area;
    }

    private sealed record Cluster(IElement Element, string Id, string Key, Box? Box);

    public void Extract(IDocument document)
    {
        foreach (var svg in document.All.Where(e => HtmlDom.IsSvg(e) && e.LocalName == "svg"))
        {
            var groups = HtmlDom.Descendants(svg)
                .Where(e => e.LocalName == "g" && NearestSvg(e) == svg && TitleOf(e) is not null)
                .ToList();
            var nodes = groups.Where(g => HtmlDom.HasClass(g, "node")).ToList();
            var edges = groups.Where(g => HtmlDom.HasClass(g, "edge")).ToList();
            if (nodes.Count == 0 && edges.Count == 0) continue;
            var clusters = groups.Where(g => HtmlDom.HasClass(g, "cluster")).ToList();
            ExtractGraph(svg, nodes, edges, clusters);
        }
    }

    private void ExtractGraph(IElement svg, List<IElement> nodes, List<IElement> edges, List<IElement> clusterElements)
    {
        var documentKey = owner.DocumentKey;
        var map = owner.Map;
        var graphGroup = HtmlDom.Descendants(svg).FirstOrDefault(e => e.LocalName == "g" && HtmlDom.HasClass(e, "graph"));
        var graphName = graphGroup is null ? null : TitleOf(graphGroup);
        var name = graphName is null || AnonymousGraph().IsMatch(graphName) ? null : graphName;
        var diagramKey = owner.AddDiagram(svg, name, "graphviz", ("graphName", graphName));

        var clusters = clusterElements
            .Select(c => new Cluster(c, TitleOf(c)!, DiagramKeys.Node(documentKey, TitleOf(c)!), ShapeBox(c)))
            .ToList();
        foreach (var cluster in clusters)
        {
            var parent = DomCluster(cluster.Element, clusters)
                ?? (cluster.Box is null ? null : clusters
                    .Where(c => !ReferenceEquals(c, cluster) && c.Box is not null && c.Box.Contains(cluster.Box))
                    .MinBy(c => c.Box!.Area));
            var label = TextOf(cluster.Element);
            var display = label ?? StripClusterPrefix(cluster.Id);
            owner.AddNode(cluster.Id, display, map.StartLine(cluster.Element), map.EndLine(cluster.Element),
                parent?.Key ?? diagramKey, ("subgraph", "true"));
        }

        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            var id = TitleOf(node)!;
            known.Add(id);
            var cluster = DomCluster(node, clusters);
            if (cluster is null && Center(node) is { } center)
            {
                cluster = clusters.Where(c => c.Box is not null && c.Box.Contains(center.X, center.Y)).MinBy(c => c.Box!.Area);
            }
            owner.AddNode(id, TextOf(node), map.StartLine(node), map.EndLine(node), cluster?.Key ?? diagramKey);
        }

        foreach (var edge in edges)
        {
            var title = TitleOf(edge)!;
            var line = map.StartLine(edge);
            if (!TrySplitEdge(title, known, out var from, out var to, out var arrow))
            {
                owner.Warn($"Graphviz edge title '{title}' is not of the form 'A->B' or 'A--B'", line);
                continue;
            }
            foreach (var endpoint in new[] { from, to })
            {
                if (known.Add(endpoint)) owner.AddNode(endpoint, null, line, line, diagramKey, ("implicit", "true"));
            }
            var label = TextOf(edge);
            owner.AddRelation(DiagramKeys.Node(documentKey, from), DiagramKeys.Node(documentKey, to), RelationKinds.FlowsTo,
                line, label, ("label", label), ("arrow", arrow), ("directed", arrow == "->" ? null : "false"));
        }
    }

    private static IElement? NearestSvg(IElement element)
    {
        for (var p = element.ParentElement; p is not null; p = p.ParentElement)
        {
            if (p.LocalName == "svg") return p;
        }
        return null;
    }

    /// <summary>Text of the direct <c>&lt;title&gt;</c> child (entities such as <c>&amp;#45;&amp;gt;</c> are already decoded).</summary>
    private static string? TitleOf(IElement group)
    {
        var title = group.Children.FirstOrDefault(c => c.LocalName == "title");
        var text = title is null ? null : HtmlDom.Collapse(title.TextContent);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string? TextOf(IElement group)
    {
        var parts = HtmlDom.Descendants(group).Where(e => e.LocalName == "text")
            .Select(e => HtmlDom.Collapse(e.TextContent)).Where(t => t.Length > 0).ToList();
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static Cluster? DomCluster(IElement element, List<Cluster> clusters)
    {
        for (var p = element.ParentElement; p is not null; p = p.ParentElement)
        {
            var match = clusters.FirstOrDefault(c => ReferenceEquals(c.Element, p));
            if (match is not null) return match;
        }
        return null;
    }

    private static string StripClusterPrefix(string id)
    {
        if (id.StartsWith("cluster_", StringComparison.OrdinalIgnoreCase)) return id[8..];
        if (id.StartsWith("cluster", StringComparison.OrdinalIgnoreCase) && id.Length > 7) return id[7..];
        return id;
    }

    /// <summary>
    /// Splits an edge title at an arrow so that both sides are known node names (ports like <c>A:p1</c> are stripped);
    /// falls back to the first arrow.
    /// </summary>
    private static bool TrySplitEdge(string title, HashSet<string> known, out string from, out string to, out string arrow)
    {
        foreach (var separator in new[] { "->", "--" })
        {
            for (var idx = title.IndexOf(separator, StringComparison.Ordinal); idx >= 0;
                 idx = title.IndexOf(separator, idx + 1, StringComparison.Ordinal))
            {
                var left = Resolve(title[..idx].Trim(), known);
                var right = Resolve(title[(idx + separator.Length)..].Trim(), known);
                if (left is null || right is null) continue;
                (from, to, arrow) = (left, right, separator);
                return true;
            }
        }
        foreach (var separator in new[] { "->", "--" })
        {
            var idx = title.IndexOf(separator, StringComparison.Ordinal);
            if (idx <= 0 || idx + separator.Length >= title.Length) continue;
            from = StripPort(title[..idx].Trim());
            to = StripPort(title[(idx + separator.Length)..].Trim());
            if (from.Length == 0 || to.Length == 0) continue;
            arrow = separator;
            return true;
        }
        from = to = arrow = "";
        return false;
    }

    private static string? Resolve(string name, HashSet<string> known)
    {
        var candidate = name;
        while (true)
        {
            if (known.Contains(candidate)) return candidate;
            var colon = candidate.LastIndexOf(':');
            if (colon <= 0) return null;
            candidate = candidate[..colon];
        }
    }

    private static string StripPort(string name)
    {
        var colon = name.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 ? name[..colon] : name;
    }

    /// <summary>Bounding box of the first outline shape (polygon, path, rect, ellipse) that is a direct child.</summary>
    private static Box? ShapeBox(IElement group)
    {
        foreach (var child in group.Children)
        {
            var box = child.LocalName switch
            {
                "polygon" or "polyline" => PointsBox(child.GetAttribute("points")),
                "path" => PointsBox(child.GetAttribute("d")),
                "rect" => RectBox(child),
                "ellipse" or "circle" => EllipseBox(child),
                _ => null,
            };
            if (box is not null) return box;
        }
        return null;
    }

    private static (double X, double Y)? Center(IElement group)
    {
        if (ShapeBox(group) is { } box) return ((box.MinX + box.MaxX) / 2, (box.MinY + box.MaxY) / 2);
        var text = HtmlDom.Descendants(group).FirstOrDefault(e => e.LocalName == "text");
        if (text is not null && TryNumber(text.GetAttribute("x"), out var x) && TryNumber(text.GetAttribute("y"), out var y))
            return (x, y);
        return null;
    }

    private static Box? PointsBox(string? points)
    {
        if (string.IsNullOrWhiteSpace(points)) return null;
        var numbers = Number().Matches(points).Select(m => double.Parse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture)).ToList();
        if (numbers.Count < 2) return null;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        for (var i = 0; i + 1 < numbers.Count; i += 2)
        {
            minX = Math.Min(minX, numbers[i]);
            maxX = Math.Max(maxX, numbers[i]);
            minY = Math.Min(minY, numbers[i + 1]);
            maxY = Math.Max(maxY, numbers[i + 1]);
        }
        return new Box(minX, minY, maxX, maxY);
    }

    private static Box? RectBox(IElement rect)
    {
        if (!TryNumber(rect.GetAttribute("x"), out var x) || !TryNumber(rect.GetAttribute("y"), out var y)
            || !TryNumber(rect.GetAttribute("width"), out var w) || !TryNumber(rect.GetAttribute("height"), out var h))
            return null;
        return new Box(x, y, x + w, y + h);
    }

    private static Box? EllipseBox(IElement ellipse)
    {
        if (!TryNumber(ellipse.GetAttribute("cx"), out var cx) || !TryNumber(ellipse.GetAttribute("cy"), out var cy)) return null;
        var hasR = TryNumber(ellipse.GetAttribute("r"), out var r);
        var rx = TryNumber(ellipse.GetAttribute("rx"), out var rxv) ? rxv : hasR ? r : 0;
        var ry = TryNumber(ellipse.GetAttribute("ry"), out var ryv) ? ryv : hasR ? r : 0;
        return new Box(cx - rx, cy - ry, cx + rx, cy + ry);
    }

    private static bool TryNumber(string? value, out double number) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
}
