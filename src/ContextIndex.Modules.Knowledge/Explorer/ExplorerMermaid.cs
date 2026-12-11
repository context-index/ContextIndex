// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;

namespace ContextIndex.Modules.Knowledge.Explorer;

/// <summary>
/// Renders an explorer graph as a Mermaid flowchart. Groups become (nested) subgraphs; solid arrows are verified or
/// documented relations, dotted arrows inferred ones, dotted with "?" unknown; aggregated edges carry their count.
/// The diagram is an evidence map, not a runtime call graph.
/// </summary>
public static class ExplorerMermaid
{
    public const int MaxNodes = 300;

    public static string Render(ExplorerGraph graph)
    {
        var nodes = graph.Nodes.Take(MaxNodes).ToList();
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < nodes.Count; i++) ids[nodes[i].Id] = "n" + i.ToString(CultureInfo.InvariantCulture);
        var children = nodes.Where(n => n.Parent is not null && ids.ContainsKey(n.Parent)).GroupBy(n => n.Parent!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var sb = new StringBuilder("flowchart LR\n");
        foreach (var node in nodes.Where(n => n.Parent is null || !ids.ContainsKey(n.Parent)))
            Write(sb, node, ids, children, 1);

        var parents = nodes.ToDictionary(n => n.Id, n => n.Parent, StringComparer.Ordinal);
        foreach (var edge in graph.Edges)
        {
            if (!ids.TryGetValue(edge.Source, out var from) || !ids.TryGetValue(edge.Target, out var to)) continue;
            // Mermaid cannot link to a subgraph that contains the other end; such edges are left out.
            if (IsAncestor(edge.Source, edge.Target, parents) || IsAncestor(edge.Target, edge.Source, parents)) continue;
            var label = edge.Kind + (edge.Count > 1 ? " ×" + edge.Count.ToString(CultureInfo.InvariantCulture) : "")
                        + (edge.Certainty is "verified" or "documented" ? "" : " (" + edge.Certainty + ")");
            var text = Escape(label);
            var arrow = edge.Certainty switch
            {
                "verified" or "documented" => $" -->|\"{text}\"| ",
                "inferred" => $" -.->|\"{text}\"| ",
                _ => $" -.->|\"{text} ?\"| ",
            };
            sb.Append("    ").Append(from).Append(arrow).Append(to).Append('\n');
        }
        sb.Append("    classDef focus fill:#1f6feb,color:#fff,stroke:#0b3d91;\n");
        sb.Append("    classDef db fill:#fff4e5,stroke:#b26b00,color:#3d2600;\n");
        sb.Append("    classDef code fill:#eef6ff,stroke:#2f6db5,color:#0b2545;\n");
        sb.Append("    classDef docs fill:#f3f0ff,stroke:#6741d9,color:#2b1a66;\n");
        sb.Append("    classDef unresolved fill:#f8f9fa,stroke:#868e96,stroke-dasharray:4 3,color:#495057;\n");
        foreach (var node in nodes.Where(n => !n.IsGroup || n.Collapsed))
        {
            var cls = node.Focus ? "focus"
                : !node.Resolved ? "unresolved"
                : node.Kind is "table" or "view" or "procedure" or "sql_function" or "trigger" or "database" or "column" or "sql" ? "db"
                : node.Kind is "document" or "section" or "feature" or "diagram" or "diagram_node" or "markdown" or "html" or "text" ? "docs"
                : "code";
            sb.Append("    class ").Append(ids[node.Id]).Append(' ').Append(cls).Append(";\n");
        }
        if (graph.Nodes.Count > MaxNodes) sb.Append("    %% ").Append(graph.Nodes.Count - MaxNodes).Append(" more nodes omitted\n");
        if (graph.Completeness.Truncated) sb.Append("    %% the graph is truncated (node or edge limit)\n");
        return sb.ToString();
    }

    private static void Write(StringBuilder sb, ExplorerNode node, Dictionary<string, string> ids, Dictionary<string, List<ExplorerNode>> children, int depth)
    {
        var indent = new string(' ', 4 * depth);
        if (children.TryGetValue(node.Id, out var members) && depth < 12)
        {
            sb.Append(indent).Append("subgraph ").Append(ids[node.Id]).Append("[\"").Append(Escape(Label(node))).Append("\"]\n");
            foreach (var member in members) Write(sb, member, ids, children, depth + 1);
            sb.Append(indent).Append("end\n");
            return;
        }
        var (open, close) = Shape(node);
        sb.Append(indent).Append(ids[node.Id]).Append(open).Append('"').Append(Escape(Label(node))).Append('"').Append(close).Append('\n');
    }

    private static string Label(ExplorerNode node)
    {
        var label = node.IsGroup ? node.Label : $"{node.Kind}: {node.Label}";
        if (node.IsGroup && node.Collapsed && node.MemberCount > 0) label += " (" + node.MemberCount.ToString(CultureInfo.InvariantCulture) + ")";
        return label;
    }

    private static bool IsAncestor(string ancestor, string id, Dictionary<string, string?> parents)
    {
        var guard = 0;
        for (var current = parents.GetValueOrDefault(id); current is not null && guard++ < 64; current = parents.GetValueOrDefault(current))
            if (string.Equals(current, ancestor, StringComparison.Ordinal)) return true;
        return false;
    }

    private static (string Open, string Close) Shape(ExplorerNode node) => node.Kind switch
    {
        _ when node.IsGroup => ("[[", "]]"),
        "table" or "view" or "database" => ("[(", ")]"),
        "document" or "section" or "markdown" or "html" or "text" => ("[/", "/]"),
        "feature" or "application" or "service" or "module" => ("([", "])"),
        "endpoint" => (">", "]"),
        "trigger" or "procedure" or "sql_function" => ("[[", "]]"),
        "method" or "function" or "constructor" => ("(", ")"),
        _ => ("[", "]"),
    };

    private static string Escape(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            sb.Append(c switch
            {
                '"' => "#quot;",
                '<' => "#lt;",
                '>' => "#gt;",
                '\n' or '\r' => " ",
                _ => c.ToString(),
            });
        }
        var s = sb.ToString();
        return s.Length > 80 ? s[..77] + "..." : s;
    }
}
