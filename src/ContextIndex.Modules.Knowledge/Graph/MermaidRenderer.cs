// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Modules.Knowledge.Graph;

/// <summary>
/// Renders a relationship graph as a Mermaid flowchart. Solid arrows: verified/documented; dotted: inferred;
/// dotted with "?": unresolved. The diagram is an evidence map, not a runtime call graph.
/// </summary>
public static class MermaidRenderer
{
    public const int MaxNodes = 150;

    public static string Render(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, string? rootKey = null)
    {
        var selected = nodes.Take(MaxNodes).ToList();
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < selected.Count; i++) ids[selected[i].Key] = "n" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var sb = new StringBuilder("flowchart LR\n");
        foreach (var node in selected)
        {
            var label = Escape($"{node.Kind}: {node.Name}");
            var (open, close) = Shape(node.Kind);
            sb.Append("    ").Append(ids[node.Key]).Append(open).Append('"').Append(label).Append('"').Append(close).Append('\n');
        }
        var linkIndex = 0;
        var dotted = new List<int>();
        foreach (var edge in edges)
        {
            if (!ids.TryGetValue(edge.From, out var from) || !ids.TryGetValue(edge.To, out var to)) continue;
            var label = Escape(edge.Kind + (edge.Certainty is "verified" or "documented" ? "" : " (" + edge.Certainty + ")"));
            var arrow = edge.Certainty switch
            {
                "verified" or "documented" => $" -->|\"{label}\"| ",
                "inferred" => $" -.->|\"{label}\"| ",
                _ => $" -.->|\"{label} ?\"| ",
            };
            sb.Append("    ").Append(from).Append(arrow).Append(to).Append('\n');
            if (edge.Certainty is not ("verified" or "documented")) dotted.Add(linkIndex);
            linkIndex++;
        }
        sb.Append("    classDef root fill:#1f6feb,color:#fff,stroke:#0b3d91;\n");
        sb.Append("    classDef db fill:#fff4e5,stroke:#b26b00,color:#3d2600;\n");
        sb.Append("    classDef code fill:#eef6ff,stroke:#2f6db5,color:#0b2545;\n");
        sb.Append("    classDef docs fill:#f3f0ff,stroke:#6741d9,color:#2b1a66;\n");
        sb.Append("    classDef unresolved fill:#f8f9fa,stroke:#868e96,stroke-dasharray:4 3,color:#495057;\n");
        foreach (var node in selected)
        {
            var cls = node.Key == rootKey ? "root"
                : !node.Resolved ? "unresolved"
                : EntityKinds.DatabaseKinds.Contains(node.Kind) ? "db"
                : node.Kind is EntityKinds.Document or EntityKinds.Section or EntityKinds.Feature or EntityKinds.Diagram or EntityKinds.DiagramNode ? "docs"
                : "code";
            sb.Append("    class ").Append(ids[node.Key]).Append(' ').Append(cls).Append(";\n");
        }
        if (nodes.Count > MaxNodes) sb.Append("    %% ").Append(nodes.Count - MaxNodes).Append(" more nodes omitted\n");
        return sb.ToString();
    }

    private static (string Open, string Close) Shape(string kind) => kind switch
    {
        EntityKinds.Table or EntityKinds.View or EntityKinds.Database => ("[(", ")]"),
        EntityKinds.Document or EntityKinds.Section => ("[/", "/]"),
        EntityKinds.Feature or EntityKinds.Application or EntityKinds.Service or EntityKinds.Module => ("([", "])"),
        EntityKinds.Endpoint => (">", "]"),
        EntityKinds.Trigger or EntityKinds.Procedure or EntityKinds.SqlFunction => ("[[", "]]"),
        EntityKinds.Method or EntityKinds.Function or EntityKinds.Constructor => ("(", ")"),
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
