// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Knowledge;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Deterministic layered layout for dependency graphs: the root sits in its own column, nodes that depend on it
/// (upstream) are placed to the left and its dependencies (downstream) to the right, one column per distance.
/// Rows are ordered by the average position of their neighbours in the previous column to reduce crossings.
/// Pure C#, no JavaScript, so the diagram works offline.
/// </summary>
public static class GraphLayout
{
    public const double NodeWidth = 208;
    public const double NodeHeight = 64;
    public const double ColumnGap = 96;
    public const double RowGap = 20;
    public const double Margin = 16;

    public sealed record PlacedNode(string Key, string Name, string Kind, double X, double Y, int Layer, bool IsRoot, bool Resolved)
    {
        public double CenterY => Y + NodeHeight / 2;
        public double Right => X + NodeWidth;
    }

    public sealed record PlacedEdge(string From, string To, string Kind, string Certainty, string Path, bool Dashed);

    public sealed record Result(IReadOnlyList<PlacedNode> Nodes, IReadOnlyList<PlacedEdge> Edges, double Width, double Height);

    public static Result Compute(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, string? rootKey, string? direction)
    {
        if (nodes.Count == 0) return new Result([], [], Margin * 2, Margin * 2);
        var byKey = new Dictionary<string, GraphNode>(StringComparer.Ordinal);
        foreach (var node in nodes) byKey.TryAdd(node.Key, node);
        var root = rootKey is not null && byKey.ContainsKey(rootKey) ? rootKey : nodes.OrderBy(n => n.Distance).First().Key;
        var validEdges = edges.Where(e => byKey.ContainsKey(e.From) && byKey.ContainsKey(e.To)).ToList();

        // Layer: negative = depends on the root (upstream), positive = dependency of the root (downstream).
        var downstream = Reachable(root, validEdges, forward: true);
        var upstream = Reachable(root, validEdges, forward: false);
        var mode = direction?.Trim().ToLowerInvariant();
        var layers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var node in byKey.Values)
        {
            if (node.Key == root) { layers[node.Key] = 0; continue; }
            var distance = Math.Max(1, node.Distance);
            var isUpstream = mode switch
            {
                "upstream" => true,
                "downstream" => false,
                _ => upstream.Contains(node.Key) && !downstream.Contains(node.Key),
            };
            layers[node.Key] = isUpstream ? -distance : distance;
        }
        var minLayer = layers.Values.Min();

        // Order rows column by column (left to right) by the barycenter of already placed neighbours.
        var columns = layers.GroupBy(l => l.Value).OrderBy(g => g.Key).ToList();
        var rowIndex = new Dictionary<string, double>(StringComparer.Ordinal);
        var neighbours = byKey.Keys.ToDictionary(k => k, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var edge in validEdges)
        {
            neighbours[edge.From].Add(edge.To);
            neighbours[edge.To].Add(edge.From);
        }
        var ordered = new List<List<string>>();
        foreach (var column in columns)
        {
            var keys = column.Select(c => c.Key).ToList();
            var sorted = keys
                .Select(k =>
                {
                    var placed = neighbours[k].Where(rowIndex.ContainsKey).Select(n => rowIndex[n]).ToList();
                    return (Key: k, Weight: placed.Count == 0 ? double.MaxValue : placed.Average());
                })
                .OrderBy(x => x.Weight)
                .ThenBy(x => byKey[x.Key].Kind, StringComparer.Ordinal)
                .ThenBy(x => byKey[x.Key].Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => x.Key).ToList();
            for (var i = 0; i < sorted.Count; i++) rowIndex[sorted[i]] = i;
            ordered.Add(sorted);
        }

        var maxRows = ordered.Max(c => c.Count);
        var height = Margin * 2 + maxRows * NodeHeight + (maxRows - 1) * RowGap;
        var width = Margin * 2 + ordered.Count * NodeWidth + (ordered.Count - 1) * ColumnGap;
        var placedNodes = new List<PlacedNode>();
        for (var c = 0; c < ordered.Count; c++)
        {
            var column = ordered[c];
            var columnHeight = column.Count * NodeHeight + (column.Count - 1) * RowGap;
            var top = Margin + (height - Margin * 2 - columnHeight) / 2;
            for (var r = 0; r < column.Count; r++)
            {
                var node = byKey[column[r]];
                placedNodes.Add(new PlacedNode(node.Key, node.Name, node.Kind,
                    Margin + c * (NodeWidth + ColumnGap), top + r * (NodeHeight + RowGap),
                    layers[node.Key] - minLayer, node.Key == root, node.Resolved));
            }
        }

        var position = placedNodes.ToDictionary(n => n.Key, StringComparer.Ordinal);
        var placedEdges = validEdges
            .DistinctBy(e => (e.From, e.To, e.Kind))
            .Select(e => new PlacedEdge(e.From, e.To, e.Kind, e.Certainty, EdgePath(position[e.From], position[e.To]),
                e.Certainty is not ("verified" or "documented")))
            .ToList();
        return new Result(placedNodes, placedEdges, width, height);
    }

    private static HashSet<string> Reachable(string root, IReadOnlyList<GraphEdge> edges, bool forward)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { root };
        var queue = new Queue<string>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var edge in edges)
            {
                var (from, to) = forward ? (edge.From, edge.To) : (edge.To, edge.From);
                if (from == current && seen.Add(to)) queue.Enqueue(to);
            }
        }
        seen.Remove(root);
        return seen;
    }

    /// <summary>Cubic Bézier from the right edge of <paramref name="from"/> to the left edge of <paramref name="to"/>,
    /// or a loop on the right side when both are in the same or a reversed column (cycles).</summary>
    public static string EdgePath(PlacedNode from, PlacedNode to)
    {
        static string F(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
        if (to.X > from.X)
        {
            double x1 = from.Right, y1 = from.CenterY, x2 = to.X, y2 = to.CenterY;
            var bend = Math.Max(30, (x2 - x1) / 2);
            return $"M{F(x1)},{F(y1)} C{F(x1 + bend)},{F(y1)} {F(x2 - bend)},{F(y2)} {F(x2)},{F(y2)}";
        }
        if (from.Key == to.Key)
        {
            double x = from.Right, y = from.CenterY;
            return $"M{F(x)},{F(y - 8)} C{F(x + 40)},{F(y - 30)} {F(x + 40)},{F(y + 30)} {F(x)},{F(y + 8)}";
        }
        {
            double x1 = from.Right, y1 = from.CenterY, x2 = to.Right, y2 = to.CenterY;
            var loop = 46 + Math.Abs(y2 - y1) / 6;
            return $"M{F(x1)},{F(y1)} C{F(x1 + loop)},{F(y1)} {F(x2 + loop)},{F(y2)} {F(x2)},{F(y2)}";
        }
    }
}
