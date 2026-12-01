// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Analyzers.Html;

/// <summary>Maps free-text relation names (EN/DE, e.g. "calls", "depends-on", "liest") to <see cref="RelationKinds"/>.</summary>
internal static class RelationKindNames
{
    private static readonly Dictionary<string, string> Kinds = Build();

    /// <summary>Maps a relation name to a relation kind; <see cref="RelationKinds.Contains"/> is never produced.</summary>
    public static bool TryMap(string? value, out string kind)
    {
        kind = "";
        if (string.IsNullOrWhiteSpace(value)) return false;
        var normalized = Normalize(value);
        if (Kinds.TryGetValue(normalized, out var mapped))
        {
            kind = mapped;
            return true;
        }
        return false;
    }

    private static string Normalize(string value)
    {
        var chars = value.Trim().ToLowerInvariant().Select(c => c is '-' or ' ' or '.' ? '_' : c).ToArray();
        var text = new string(chars).Trim('_', '*', '`', ':');
        while (text.Contains("__", StringComparison.Ordinal)) text = text.Replace("__", "_", StringComparison.Ordinal);
        return text;
    }

    private static Dictionary<string, string> Build()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kind in new[]
        {
            RelationKinds.LinksTo, RelationKinds.Mentions, RelationKinds.Describes, RelationKinds.DependsOn,
            RelationKinds.References, RelationKinds.ForeignKey, RelationKinds.OnTable, RelationKinds.Reads,
            RelationKinds.Writes, RelationKinds.Calls, RelationKinds.Inherits, RelationKinds.Implements, RelationKinds.Uses,
            RelationKinds.Imports, RelationKinds.Exposes, RelationKinds.MapsTo, RelationKinds.FlowsTo, RelationKinds.PartOf,
            RelationKinds.Depicts, RelationKinds.StateOf,
        })
        {
            map[kind] = kind;
        }

        void Add(string kind, params string[] synonyms)
        {
            foreach (var synonym in synonyms) map[Normalize(synonym)] = kind;
        }

        Add(RelationKinds.Calls, "call", "invokes", "invoke", "ruft", "ruft auf", "aufruf", "ruft an");
        Add(RelationKinds.Uses, "use", "using", "nutzt", "benutzt", "verwendet");
        Add(RelationKinds.Reads, "read", "reads from", "liest", "liest aus", "lesen");
        Add(RelationKinds.Writes, "write", "writes to", "schreibt", "schreibt in", "schreiben");
        Add(RelationKinds.DependsOn, "depends", "depends on", "dependson", "dependency", "requires", "hängt ab von",
            "abhängig von", "abhängigkeit", "benötigt");
        Add(RelationKinds.References, "reference", "ref", "refs", "referenziert", "verweist auf");
        Add(RelationKinds.FlowsTo, "flow", "flows", "flows to", "sends", "sends to", "publishes", "sendet", "fließt");
        Add(RelationKinds.Inherits, "inherit", "extends", "erbt", "erbt von");
        Add(RelationKinds.Implements, "implement", "realizes", "implementiert");
        Add(RelationKinds.Imports, "import", "importiert");
        Add(RelationKinds.ForeignKey, "fk", "foreign key", "fremdschlüssel");
        Add(RelationKinds.LinksTo, "link", "links", "links to");
        Add(RelationKinds.MapsTo, "maps", "maps to", "mapped to");
        Add(RelationKinds.Exposes, "expose", "provides", "stellt bereit");
        Add(RelationKinds.PartOf, "part of", "belongs to", "gehört zu", "teil von");
        return map;
    }
}
