// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Indexing.Linking;

public static class Resolutions
{
    /// <summary>The target key exists exactly.</summary>
    public const string Exact = "exact";
    /// <summary>Matched uniquely by (short) name — less certain than an exact match.</summary>
    public const string Name = "name";
    /// <summary>Several candidates match; the relation is not resolved.</summary>
    public const string Ambiguous = "ambiguous";
    /// <summary>No indexed entity matches.</summary>
    public const string Unresolved = "unresolved";
    /// <summary>The target is a known external/framework entity (e.g. System.*), not expected in the index.</summary>
    public const string External = "external";
    public const string Pending = "pending";
    /// <summary>
    /// An analyzer named a linked project as the target and the key is not there (or the project is not linked): the relation is dropped
    /// (<see cref="KnowledgeResolutions.TargetMissing"/>) and the row kept inactive so that it is revived when the key appears.
    /// </summary>
    public const string TargetMissing = KnowledgeResolutions.TargetMissing;
}

/// <summary>Resolves relation target keys against the entity catalog of a project and its linked projects.</summary>
public sealed class EntityResolver
{
    private static readonly string[] AnyKindPreference =
    [
        "table", "view", "type", "feature", "service", "module", "application", "procedure", "sql_function",
        "trigger", "endpoint", "method", "function", "library", "column", "document",
    ];

    private static readonly HashSet<string> NameResolvablePrefixes = new(StringComparer.Ordinal)
    {
        "table", "view", "column", "procedure", "sql_function", "trigger", "index", "type", "method", "function",
        "constructor", "property", "feature", "service", "module", "application", "library", "endpoint",
    };

    private static readonly string[] ExternalTypePrefixes =
    [
        "type:system.", "type:microsoft.", "type:windows.", "type:newtonsoft.", "type:xunit.", "type:nunit.",
        "type:dart:sdk", "library:dart:sdk/", "type:dart:#state", "type:dart:#statelesswidget", "type:dart:#statefulwidget",
        "method:system.", "method:microsoft.",
        // Standard libraries and third-party packages imported by the generic code analyzer (CodeModules.ExternalPrefixes).
        "package:npm/", "package:node/", "package:python/", "package:go/", "package:rust/", "package:swift/", "package:c/",
        "package:jvm/", "package:docker/", "package:nuget/", "package:maven/", "package:pub/",
    ];

    private readonly string homeProject;
    private readonly Dictionary<string, List<EntityCatalogItem>> byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Candidate>> byShortName = new(StringComparer.Ordinal);
    private readonly List<(string Method, string Route, EntityCatalogItem Item)> endpoints = [];

    /// <summary>
    /// A name-resolution candidate with what every comparison needs, computed once: a common short name ("Dispose", "Id") has
    /// thousands of candidates, compared with every reference of that name.
    /// </summary>
    /// <param name="Family">Kind family of the key's prefix (<see cref="Family(string)"/>).</param>
    /// <param name="Body">The key without its kind prefix and parameter list (<see cref="NameCompatible"/>'s candidate side).</param>
    /// <param name="AfterHash">The part of <paramref name="Body"/> after its first '#', null without one.</param>
    private sealed record Candidate(EntityCatalogItem Item, string Family, string Body, string? AfterHash);

    public EntityResolver(IEnumerable<EntityCatalogItem> catalog, string homeProject)
    {
        this.homeProject = homeProject;
        foreach (var item in catalog)
        {
            // JSON values are addressed by their pointer key only: their names ("id", "name", "result") must never resolve a reference.
            if (item.Kind is EntityKinds.Document or EntityKinds.Section or EntityKinds.Diagram or EntityKinds.JsonValue) { AddKey(item); continue; }
            AddKey(item);
            var shortName = EntityKey.ShortName(item.Key);
            if (shortName.Length == 0) continue;
            if (!byShortName.TryGetValue(shortName, out var list)) byShortName[shortName] = list = [];
            var body = StripParameters(BodyOf(item.Key));
            var hash = body.IndexOf('#', StringComparison.Ordinal);
            list.Add(new Candidate(item, Family(EntityKey.KindPrefix(item.Key)), body, hash >= 0 ? body[(hash + 1)..] : null));
            if (item.Kind == EntityKinds.Endpoint && TrySplitEndpoint(item.Key, out var method, out var route))
                endpoints.Add((method, NormalizeRouteParameters(route), item));
        }
    }

    public IEnumerable<EntityCatalogItem> Catalog => byKey.Values.SelectMany(v => v);

    private void AddKey(EntityCatalogItem item)
    {
        if (!byKey.TryGetValue(item.Key, out var list)) byKey[item.Key] = list = [];
        list.Add(item);
    }

    public bool Exists(string key) => byKey.ContainsKey(key);

    /// <summary>Resolves an exact entity identity inside the supplied catalog. The caller validates the project link.</summary>
    public (string? Key, string? ProjectId, string Resolution) Resolve(string toKey, string targetProjectId) =>
        this.byKey.TryGetValue(toKey, out var hits) && hits.Exists(item => item.ProjectId == targetProjectId)
            ? (toKey, targetProjectId, Resolutions.Exact)
            : (null, null, Resolutions.Unresolved);

    public (string? Key, string? ProjectId, string Resolution) Resolve(string toKey)
    {
        if (toKey.StartsWith("any:", StringComparison.Ordinal)) return ResolveAny(toKey[4..]);
        if (byKey.TryGetValue(toKey, out var exact)) return (toKey, Prefer(exact).ProjectId, Resolutions.Exact);
        foreach (var prefix in ExternalTypePrefixes)
        {
            if (toKey.StartsWith(prefix, StringComparison.Ordinal)) return (null, null, Resolutions.External);
        }
        var kind = EntityKey.KindPrefix(toKey);
        if (kind == "endpoint") return ResolveEndpoint(toKey);
        if (!NameResolvablePrefixes.Contains(kind)) return (null, null, Resolutions.Unresolved);
        return ResolveByName(kind, toKey[(kind.Length + 1)..]);
    }

    private (string?, string?, string) ResolveAny(string name)
    {
        if (name.Length == 0) return (null, null, Resolutions.Unresolved);
        foreach (var kind in AnyKindPreference)
        {
            var key = kind is "table" or "view" or "procedure" or "sql_function" or "trigger" or "column"
                ? kind + ":" + EntityKey.SqlName(name)
                : kind + ":" + name;
            if (byKey.TryGetValue(key, out var hits)) return (key, Prefer(hits).ProjectId, Resolutions.Name);
        }
        var shortName = EntityKey.ShortName("x:" + name);
        if (!byShortName.TryGetValue(shortName, out var candidates)) return (null, null, Resolutions.Unresolved);
        var reference = StripParameters(name);
        var compatible = candidates.Where(c => Compatible(c, reference) && c.Item.Kind != EntityKinds.DiagramNode).Select(c => c.Item).ToList();
        return Pick(compatible);
    }

    private (string?, string?, string) ResolveByName(string kind, string body)
    {
        var shortName = EntityKey.ShortName(kind + ":" + body);
        if (!byShortName.TryGetValue(shortName, out var candidates)) return (null, null, Resolutions.Unresolved);
        var family = Family(kind);
        List<EntityCatalogItem> compatible;
        if (kind == "type" && body.StartsWith("dart:#", StringComparison.Ordinal))
        {
            // Dart name reference: prefer Dart types, accept any type with the same short name.
            var sameFamily = candidates.Where(c => c.Family == family).Select(c => c.Item).ToList();
            compatible = sameFamily.Where(c => c.Key.StartsWith("type:dart:", StringComparison.Ordinal)).ToList();
            if (compatible.Count == 0) compatible = sameFamily;
        }
        else
        {
            // SQL objects and code symbols: accept when one qualified name is a suffix of the other (schema or namespace omitted).
            var reference = StripParameters(body);
            compatible = candidates.Where(c => c.Family == family && Compatible(c, reference)).Select(c => c.Item).ToList();
        }
        return Pick(compatible);
    }

    /// <summary><see cref="NameCompatible"/> of a candidate and a reference without parameters, without allocating.</summary>
    private static bool Compatible(Candidate candidate, string reference)
    {
        var body = candidate.Body;
        if (string.Equals(body, reference, StringComparison.Ordinal)) return true;
        if (EndsWithSegment(body, reference) || EndsWithSegment(reference, body)) return true;
        return candidate.AfterHash is { } afterHash && string.Equals(afterHash, reference, StringComparison.Ordinal);
    }

    /// <summary><c>value.EndsWith("." + suffix, StringComparison.Ordinal)</c> without building the string.</summary>
    private static bool EndsWithSegment(string value, string suffix) =>
        value.Length > suffix.Length && value[value.Length - suffix.Length - 1] == '.' && value.EndsWith(suffix, StringComparison.Ordinal);

    private (string?, string?, string) ResolveEndpoint(string toKey)
    {
        if (!TrySplitEndpoint(toKey, out var method, out var route)) return (null, null, Resolutions.Unresolved);
        var normalized = NormalizeRouteParameters(route);
        var matches = endpoints
            .Where(e => e.Method == method && e.Item.Key != toKey
                        && (e.Route == normalized || e.Route.EndsWith(normalized, StringComparison.Ordinal) || normalized.EndsWith(e.Route, StringComparison.Ordinal)))
            .Select(e => e.Item).ToList();
        return Pick(matches);
    }

    private (string?, string?, string) Pick(List<EntityCatalogItem> candidates)
    {
        var keys = candidates.Select(c => c.Key).Distinct(StringComparer.Ordinal).ToList();
        if (keys.Count == 0) return (null, null, Resolutions.Unresolved);
        if (keys.Count == 1) return (keys[0], Prefer(candidates).ProjectId, Resolutions.Name);
        var home = candidates.Where(c => c.ProjectId == homeProject).Select(c => c.Key).Distinct(StringComparer.Ordinal).ToList();
        if (home.Count == 1) return (home[0], homeProject, Resolutions.Name);
        return (null, null, Resolutions.Ambiguous);
    }

    private EntityCatalogItem Prefer(List<EntityCatalogItem> items) =>
        items.FirstOrDefault(i => i.ProjectId == homeProject) ?? items.OrderBy(i => i.ProjectId, StringComparer.Ordinal).First();

    private static string BodyOf(string key)
    {
        var idx = key.IndexOf(':', StringComparison.Ordinal);
        return idx < 0 ? key : key[(idx + 1)..];
    }

    /// <summary>"orders" ~ "sales.orders"; "dbo.orders" ~ "orders"; "app.orderservice" ~ "orderservice".</summary>
    internal static bool NameCompatible(string candidate, string reference)
    {
        candidate = StripParameters(candidate);
        reference = StripParameters(reference);
        if (string.Equals(candidate, reference, StringComparison.Ordinal)) return true;
        if (candidate.EndsWith("." + reference, StringComparison.Ordinal) || reference.EndsWith("." + candidate, StringComparison.Ordinal)) return true;
        var hash = candidate.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0 && string.Equals(candidate[(hash + 1)..], reference, StringComparison.Ordinal)) return true;
        // dbo.orders vs sales.orders must not match; but "dbo.orders" vs "orders" does (handled above).
        return false;
    }

    private static string StripParameters(string value)
    {
        var paren = value.IndexOf('(', StringComparison.Ordinal);
        return paren >= 0 ? value[..paren] : value;
    }

    private static string Family(string prefix) => prefix switch
    {
        "table" or "view" => "relation",
        "procedure" or "sql_function" => "routine",
        "method" or "constructor" or "function" => "callable",
        _ => prefix,
    };

    private static bool TrySplitEndpoint(string key, out string method, out string route)
    {
        method = route = "";
        var body = BodyOf(key);
        var space = body.IndexOf(' ', StringComparison.Ordinal);
        if (space <= 0) return false;
        method = body[..space];
        route = body[(space + 1)..];
        return true;
    }

    /// <summary>Normalizes route parameters: "/orders/{id:int}" and "/orders/:id" → "/orders/{}".</summary>
    internal static string NormalizeRouteParameters(string route)
    {
        var parts = route.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].StartsWith('{') || parts[i].StartsWith(':')) parts[i] = "{}";
        }
        return string.Join('/', parts).TrimEnd('/');
    }
}
