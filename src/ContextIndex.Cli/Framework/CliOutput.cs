// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ContextIndex.Cli.Framework;

/// <summary>Output of the command-line tool: indented JSON (--json) and a compact human form of JSON results (tables and "name: value" lines).</summary>
public static class CliOutput
{
    /// <summary>The JSON of local results: camelCase and enums as text, like the HTTP API.</summary>
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static readonly JsonSerializerOptions Indented = new(Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Json(object? value) => value is JsonNode node ? node.ToJsonString(Indented) : JsonSerializer.Serialize(value, Indented);

    /// <summary>
    /// The human form: an array of objects as a table (the <paramref name="columns"/>, else the scalar properties of the first item, at most
    /// eight), an object as "name: value" lines (nested objects indented, arrays of scalars joined), a scalar as text.
    /// </summary>
    public static void Human(TextWriter output, JsonNode? node, IReadOnlyList<string>? columns = null)
    {
        switch (node)
        {
            case null:
                output.WriteLine("Done.");
                break;
            case JsonArray array:
                Table(output, array, columns);
                break;
            case JsonObject obj:
                // A page of items (items/total, or entries) prints its items as a table and the rest as lines.
                var listProperty = obj.FirstOrDefault(p => p.Value is JsonArray { Count: > 0 } items && items[0] is JsonObject
                                                          && p.Key is "items" or "entries" or "runs" or "results" or "deliveries" or "events");
                if (listProperty.Key is not null && columns is { Count: > 0 })
                {
                    foreach (var (key, value) in obj.Where(p => p.Key != listProperty.Key && p.Value is JsonValue))
                        output.WriteLine($"{key}: {Scalar(value)}");
                    Table(output, (JsonArray)listProperty.Value!, columns);
                }
                else Lines(output, obj, "", columns);
                break;
            default:
                output.WriteLine(Scalar(node));
                break;
        }
    }

    private static void Lines(TextWriter output, JsonObject obj, string indent, IReadOnlyList<string>? columns)
    {
        foreach (var (key, value) in obj)
        {
            switch (value)
            {
                case null:
                    continue;
                case JsonObject nested when indent.Length < 8:
                    output.WriteLine($"{indent}{key}:");
                    Lines(output, nested, indent + "  ", null);
                    break;
                case JsonArray array when array.All(i => i is JsonValue or null):
                    output.WriteLine($"{indent}{key}: {string.Join(", ", array.Select(Scalar))}");
                    break;
                case JsonArray array when indent.Length < 8:
                    output.WriteLine($"{indent}{key}: {array.Count} item(s)");
                    if (array.Count > 0) Table(output, array, indent.Length == 0 ? columns : null, indent + "  ");
                    break;
                default:
                    output.WriteLine($"{indent}{key}: {Scalar(value)}");
                    break;
            }
        }
    }

    public static void Table(TextWriter output, JsonArray array, IReadOnlyList<string>? columns, string indent = "")
    {
        if (array.Count == 0)
        {
            output.WriteLine(indent + "(none)");
            return;
        }
        if (array.All(i => i is not JsonObject))
        {
            foreach (var item in array) output.WriteLine(indent + Scalar(item));
            return;
        }
        var names = columns is { Count: > 0 }
            ? columns.ToList()
            : array.OfType<JsonObject>().First().Where(p => p.Value is JsonValue or null).Select(p => p.Key).Take(8).ToList();
        var rows = array.OfType<JsonObject>().Select(o => names.Select(n => Truncate(Scalar(Path(o, n)), 60)).ToList()).ToList();
        var widths = names.Select((n, i) => Math.Max(n.Length, rows.Count == 0 ? 0 : rows.Max(r => r[i].Length))).ToList();
        output.WriteLine(indent + string.Join("  ", names.Select((n, i) => n.PadRight(widths[i]))).TrimEnd());
        foreach (var row in rows) output.WriteLine(indent + string.Join("  ", row.Select((c, i) => c.PadRight(widths[i]))).TrimEnd());
    }

    /// <summary>A value by a dotted path ("profile.id").</summary>
    public static JsonNode? Path(JsonNode? node, string path)
    {
        foreach (var part in path.Split('.'))
        {
            if (node is not JsonObject obj) return null;
            node = obj.FirstOrDefault(p => string.Equals(p.Key, part, StringComparison.OrdinalIgnoreCase)).Value;
        }
        return node;
    }

    public static string Scalar(JsonNode? node) => node switch
    {
        null => "",
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        JsonValue value when value.TryGetValue<bool>(out var flag) => flag ? "yes" : "no",
        JsonValue value when value.TryGetValue<double>(out var number) => number.ToString(CultureInfo.InvariantCulture),
        JsonArray array => string.Join(",", array.Select(Scalar)),
        _ => node.ToJsonString(),
    };

    private static string Truncate(string text, int max)
    {
        text = text.ReplaceLineEndings(" ");
        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }
}
