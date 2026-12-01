// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Text.Json;

/// <summary>Turns the JSON values a <see cref="JsonStructureChunker"/> reported into JSON value entities (<see cref="EntityKinds.JsonValue"/>).</summary>
public static class JsonStructureEntities
{
    public static List<ExtractedEntity> ToEntities(IReadOnlyList<JsonNodeInfo> nodes, string documentKey)
    {
        var keys = new HashSet<string>(nodes.Select(n => n.Pointer), StringComparer.Ordinal);
        var entities = new List<ExtractedEntity>(nodes.Count);
        foreach (var node in nodes)
        {
            var slash = node.Pointer.LastIndexOf('/');
            var parent = slash > 0 ? node.Pointer[..slash] : null;
            var name = slash >= 0 ? node.Pointer[(slash + 1)..].Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal) : node.Pointer;
            var properties = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["pointer"] = node.Pointer,
                ["type"] = node.Kind,
                ["valueHash"] = node.Hash,
                ["sizeBytes"] = node.SizeBytes.ToString(CultureInfo.InvariantCulture),
            };
            if (node.Kind is JsonValueKinds.Object or JsonValueKinds.Array) properties["children"] = node.ChildCount.ToString(CultureInfo.InvariantCulture);
            if (node.Preview is { } preview) properties["value"] = preview;
            entities.Add(new ExtractedEntity
            {
                Key = EntityKey.JsonValue(documentKey, node.Pointer),
                Kind = EntityKinds.JsonValue,
                Name = name.Length == 0 ? "/" : name,
                QualifiedName = node.Pointer,
                ContainerKey = parent is not null && keys.Contains(parent) ? EntityKey.JsonValue(documentKey, parent) : null,
                StartLine = node.StartLine,
                EndLine = node.EndLine,
                Certainty = Certainty.Verified,
                Signature = node.Kind,
                Properties = properties,
            });
        }
        return entities;
    }
}
