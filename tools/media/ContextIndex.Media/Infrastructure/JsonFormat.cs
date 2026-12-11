// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Media.Infrastructure;

/// <summary>
/// Compact, diff-friendly JSON for the registries: objects and arrays that contain no other object or array are written on one line
/// (a variant, a list of component names), everything else is indented by two spaces. Keeps the registries readable and a third of
/// the size of fully indented JSON.
/// </summary>
public static class JsonFormat
{
    private static readonly JsonSerializerOptions Leaf = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Write(JsonNode? node)
    {
        var builder = new StringBuilder();
        WriteNode(builder, node, 0);
        return builder.Append('\n').ToString();
    }

    private static void WriteNode(StringBuilder b, JsonNode? node, int indent)
    {
        switch (node)
        {
            case JsonObject o when o.Count == 0:
                b.Append("{}");
                break;
            case JsonArray a when a.Count == 0:
                b.Append("[]");
                break;
            case JsonObject o when o.All(p => p.Value is not (JsonObject or JsonArray)):
                b.Append("{ ").Append(string.Join(", ", o.Select(p => Quote(p.Key) + ": " + Scalar(p.Value)))).Append(" }");
                break;
            case JsonArray a when a.All(v => v is not (JsonObject or JsonArray)):
                b.Append('[').Append(string.Join(", ", a.Select(Scalar))).Append(']');
                break;
            case JsonObject o:
            {
                b.Append("{\n");
                var i = 0;
                foreach (var (key, value) in o)
                {
                    b.Append(' ', indent + 2).Append(Quote(key)).Append(": ");
                    WriteNode(b, value, indent + 2);
                    b.Append(++i < o.Count ? ",\n" : "\n");
                }
                b.Append(' ', indent).Append('}');
                break;
            }
            case JsonArray a:
            {
                b.Append("[\n");
                for (var i = 0; i < a.Count; i++)
                {
                    b.Append(' ', indent + 2);
                    WriteNode(b, a[i], indent + 2);
                    b.Append(i + 1 < a.Count ? ",\n" : "\n");
                }
                b.Append(' ', indent).Append(']');
                break;
            }
            default:
                b.Append(Scalar(node));
                break;
        }
    }

    private static string Quote(string key) => JsonSerializer.Serialize(key, Leaf);

    private static string Scalar(JsonNode? value) => value is null ? "null" : value.ToJsonString(Leaf);
}
