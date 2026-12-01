// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Media.Catalog;

/// <summary>A product feature: one line of <c>features.jsonl</c> (fields not listed here are kept in <see cref="Extra"/>).</summary>
public sealed record Feature
{
    public required string Id { get; init; }
    public string? Parent { get; init; }
    public required string Kind { get; init; }
    public required string Title { get; init; }
    public string? Route { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string> Sources { get; init; } = [];
    public IReadOnlyList<string> Resx { get; init; } = [];
    public IReadOnlyList<string> Settings { get; init; } = [];
    public IReadOnlyList<string> Api { get; init; } = [];
    public IReadOnlyList<string> Cli { get; init; } = [];
    public string? Permission { get; init; }
    public IReadOnlyList<string> Related { get; init; } = [];
    public string? TutorialNotes { get; init; }
    public JsonObject Extra { get; init; } = [];

    public static readonly string[] Kinds = ["page", "section", "element", "behavior", "setting", "dialog", "action"];
}

/// <summary>A tutorial (narrated how-to video): one line of <c>tutorials.jsonl</c>.</summary>
public sealed record Tutorial
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    /// <summary>The video composition that renders it (video registry), if it is made with the video project.</summary>
    public string? Composition { get; init; }
    public IReadOnlyList<string> Languages { get; init; } = ["en"];
    /// <summary><c>planned</c>, <c>recorded</c> or <c>published</c> (set by people; the derived status adds <c>needs-regeneration</c>).</summary>
    public string Status { get; init; } = "planned";
    /// <summary>The features it explains (catalog ids), in the order shown.</summary>
    public IReadOnlyList<string> Features { get; init; } = [];
    public string? RecordedCommit { get; init; }
    public string? Notes { get; init; }
    public JsonObject Extra { get; init; } = [];
}

public sealed record AssetFeature(string Asset, string Feature, string Relation, string Origin, string? Rule);

public sealed record FeatureState(string Feature, string Fingerprint, string Status, string? Reason, string? CheckedCommit);

public sealed record AssetFlag(string Asset, string Feature, string Chain, string RaisedAt, string? RaisedCommit);

/// <summary>
/// The canonical text of the catalog: JSON Lines, one object per line, sorted by key, known fields in a fixed order (then further fields
/// sorted by name), compact, UTF-8 without escaping of non-ASCII text, LF line ends. Reading and writing it again gives the same bytes.
/// </summary>
public static class CatalogText
{
    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly string[] FeatureFields =
        ["id", "parent", "kind", "title", "route", "description", "sources", "resx", "settings", "api", "cli", "permission", "related", "tutorial_notes"];

    private static readonly string[] TutorialFields = ["id", "title", "composition", "languages", "status", "covers", "features", "recorded_commit", "notes"];

    public static IEnumerable<JsonObject> ReadLines(string text, string file)
    {
        var number = 0;
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            number++;
            var line = raw.Trim();
            if (line.Length == 0) continue;
            JsonNode? node;
            try { node = JsonNode.Parse(line); }
            catch (JsonException ex) { throw new InvalidDataException($"{file}:{number}: not JSON ({ex.Message})"); }
            yield return node as JsonObject ?? throw new InvalidDataException($"{file}:{number}: not a JSON object");
        }
    }

    private static string? Str(JsonObject o, string name) => o[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static IReadOnlyList<string> List(JsonObject o, string name) => o[name] switch
    {
        JsonArray a => a.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToList(),
        JsonValue v when v.TryGetValue<string>(out var s) && s.Length > 0 => [s],
        _ => [],
    };

    private static JsonObject ExtraOf(JsonObject o, string[] known) =>
        new(o.Where(p => !known.Contains(p.Key)).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())));

    public static Feature ToFeature(JsonObject o) => new()
    {
        Id = Str(o, "id") ?? throw new InvalidDataException("feature without id"),
        Parent = Str(o, "parent") is { Length: > 0 } p ? p : null,
        Kind = Str(o, "kind") ?? "",
        Title = Str(o, "title") ?? "",
        Route = Str(o, "route"),
        Description = Str(o, "description"),
        Sources = List(o, "sources"),
        Resx = List(o, "resx"),
        Settings = List(o, "settings"),
        Api = List(o, "api"),
        Cli = List(o, "cli"),
        Permission = Str(o, "permission"),
        Related = List(o, "related"),
        TutorialNotes = Str(o, "tutorial_notes"),
        Extra = ExtraOf(o, FeatureFields),
    };

    public static Tutorial ToTutorial(JsonObject o) => new()
    {
        Id = Str(o, "id") ?? throw new InvalidDataException("tutorial without id"),
        Title = Str(o, "title") ?? "",
        Composition = Str(o, "composition"),
        Languages = List(o, "languages"),
        Status = Str(o, "status") ?? "planned",
        // The tutorial plan names the explained features "covers" ("features" is accepted as well).
        Features = List(o, "covers") is { Count: > 0 } covers ? covers : List(o, "features"),
        RecordedCommit = Str(o, "recorded_commit"),
        Notes = Str(o, "notes"),
        Extra = ExtraOf(o, TutorialFields),
    };

    private static void Put(StringBuilder b, ref bool first, string name, object? value)
    {
        switch (value)
        {
            case null:
            case string { Length: 0 }:
            case IReadOnlyList<string> { Count: 0 }:
                return;
        }
        b.Append(first ? "{" : ", ");
        first = false;
        b.Append(JsonSerializer.Serialize(name, Compact)).Append(": ");
        b.Append(value is JsonNode node ? node.ToJsonString(Compact) : JsonSerializer.Serialize(value, Compact));
    }

    private static string Close(StringBuilder b, bool first) => first ? "{}" : b.Append('}').ToString();

    public static string Line(Feature f)
    {
        var b = new StringBuilder();
        var first = true;
        Put(b, ref first, "id", f.Id);
        Put(b, ref first, "parent", f.Parent);
        Put(b, ref first, "kind", f.Kind);
        Put(b, ref first, "title", f.Title);
        Put(b, ref first, "route", f.Route);
        Put(b, ref first, "description", f.Description);
        Put(b, ref first, "sources", f.Sources);
        Put(b, ref first, "resx", f.Resx);
        Put(b, ref first, "settings", f.Settings);
        Put(b, ref first, "api", f.Api);
        Put(b, ref first, "cli", f.Cli);
        Put(b, ref first, "permission", f.Permission);
        Put(b, ref first, "related", f.Related);
        Put(b, ref first, "tutorial_notes", f.TutorialNotes);
        foreach (var (name, value) in f.Extra.OrderBy(p => p.Key, StringComparer.Ordinal)) Put(b, ref first, name, value?.DeepClone());
        return Close(b, first);
    }

    public static string Line(Tutorial t)
    {
        var b = new StringBuilder();
        var first = true;
        Put(b, ref first, "id", t.Id);
        Put(b, ref first, "title", t.Title);
        Put(b, ref first, "composition", t.Composition);
        Put(b, ref first, "languages", t.Languages);
        Put(b, ref first, "status", t.Status);
        Put(b, ref first, "covers", t.Features);
        Put(b, ref first, "recorded_commit", t.RecordedCommit);
        Put(b, ref first, "notes", t.Notes);
        foreach (var (name, value) in t.Extra.OrderBy(p => p.Key, StringComparer.Ordinal)) Put(b, ref first, name, value?.DeepClone());
        return Close(b, first);
    }

    public static string Line(AssetFeature l)
    {
        var b = new StringBuilder();
        var first = true;
        Put(b, ref first, "asset", l.Asset);
        Put(b, ref first, "feature", l.Feature);
        Put(b, ref first, "relation", l.Relation);
        Put(b, ref first, "origin", l.Origin);
        Put(b, ref first, "rule", l.Rule);
        return Close(b, first);
    }

    public static string Line(FeatureState s)
    {
        var b = new StringBuilder();
        var first = true;
        Put(b, ref first, "feature", s.Feature);
        Put(b, ref first, "fingerprint", s.Fingerprint);
        Put(b, ref first, "status", s.Status);
        Put(b, ref first, "reason", s.Reason);
        Put(b, ref first, "checked_commit", s.CheckedCommit);
        return Close(b, first);
    }

    public static string Line(AssetFlag f)
    {
        var b = new StringBuilder();
        var first = true;
        Put(b, ref first, "asset", f.Asset);
        Put(b, ref first, "feature", f.Feature);
        Put(b, ref first, "chain", f.Chain);
        Put(b, ref first, "raised_at", f.RaisedAt);
        Put(b, ref first, "raised_commit", f.RaisedCommit);
        return Close(b, first);
    }

    public static AssetFeature ToLink(JsonObject o) => new(Str(o, "asset") ?? "", Str(o, "feature") ?? "", Str(o, "relation") ?? "shows", Str(o, "origin") ?? "manual", Str(o, "rule"));

    public static FeatureState ToState(JsonObject o) => new(Str(o, "feature") ?? "", Str(o, "fingerprint") ?? "", Str(o, "status") ?? "unchanged", Str(o, "reason"), Str(o, "checked_commit"));

    public static AssetFlag ToFlag(JsonObject o) => new(Str(o, "asset") ?? "", Str(o, "feature") ?? "", Str(o, "chain") ?? "", Str(o, "raised_at") ?? "", Str(o, "raised_commit"));

    public static string Join(IEnumerable<string> lines) => string.Concat(lines.Select(l => l + "\n"));
}
