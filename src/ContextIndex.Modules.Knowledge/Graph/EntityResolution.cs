// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Graph;

/// <summary>Several entities match a name; the caller must choose one of <see cref="Candidates"/>.</summary>
public sealed class AmbiguousEntityException(string message, IReadOnlyList<EntitySummary> candidates) : Exception(message)
{
    public IReadOnlyList<EntitySummary> Candidates { get; } = candidates;
}

/// <summary>Resolves user input ("Orders", "dbo.Orders", "table:dbo.orders", "OrderService") to entity keys.</summary>
public sealed class EntityResolution(IKnowledgeIndexReader reader, EvidenceFilter? evidence = null)
{
    private static readonly string[] SqlKinds = ["table", "view", "procedure", "sql_function", "trigger", "column"];

    public async Task<(string Key, IReadOnlyList<EntityRecord> Records)> ResolveAsync(IReadOnlyList<string> projects, string keyOrName,
        IReadOnlyCollection<string>? preferredKinds, CancellationToken cancellationToken)
    {
        var input = keyOrName.Trim();
        if (input.Length is 0 or > 512) throw new ArgumentException("An entity key or name of 1-512 characters is required.");
        var prefix = EntityKey.KindPrefix(input);
        // Keys may contain spaces ("endpoint:get /api/orders", "feature:order management").
        if (prefix.Length > 0 && IsKnownPrefix(prefix))
        {
            var normalized = SqlKinds.Contains(prefix, StringComparer.Ordinal)
                ? prefix + ":" + EntityKey.SqlName(input[(prefix.Length + 1)..])
                : input.ToLowerInvariant();
            var exact = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Evidence = evidence, Keys = [normalized], Limit = 200 }, cancellationToken);
            if (exact.Count > 0) return (normalized, exact);
            input = input[(prefix.Length + 1)..];
        }

        // Name lookup (case-insensitive), then key-shaped guesses.
        var byName = (await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Evidence = evidence, ExactName = input, Limit = 200 }, cancellationToken)).ToList();
        if (byName.Count == 0)
        {
            var guesses = new List<string> { EntityKey.Table(input), EntityKey.View(input), EntityKey.Type(input), EntityKey.Feature(input) };
            byName = (await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Evidence = evidence, Keys = guesses, Limit = 200 }, cancellationToken)).ToList();
        }
        if (byName.Count == 0)
        {
            // Qualified names: "dbo.Orders" → match by the last segment and compare the qualified tail.
            var last = input.Contains('.', StringComparison.Ordinal) ? input[(input.LastIndexOf('.') + 1)..] : null;
            if (last is not null)
            {
                var tail = EntityKey.SqlName(input);
                byName = (await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Evidence = evidence, ExactName = last, Limit = 200 }, cancellationToken))
                    .Where(e => e.Key.EndsWith(tail, StringComparison.Ordinal)).ToList();
            }
        }
        byName = byName.Where(e => e.Kind is not (EntityKinds.Section or EntityKinds.Document)).ToList();
        if (byName.Count == 0) throw new Core.Security.NotFoundException(ServiceMessages.Format(ServiceMessages.EntityNotFound, keyOrName));

        var keys = byName.Select(e => e.Key).Distinct(StringComparer.Ordinal).ToList();
        if (keys.Count > 1 && preferredKinds is { Count: > 0 })
        {
            var preferred = byName.Where(e => preferredKinds.Contains(e.Kind)).Select(e => e.Key).Distinct(StringComparer.Ordinal).ToList();
            if (preferred.Count >= 1) keys = preferred;
        }
        if (keys.Count > 1)
        {
            // Prefer non-diagram, more certain definitions when that makes the choice unique.
            var strong = byName.Where(e => keys.Contains(e.Key) && e.Kind is not (EntityKinds.DiagramNode or EntityKinds.JsonValue)).Select(e => e.Key).Distinct(StringComparer.Ordinal).ToList();
            if (strong.Count == 1) keys = strong;
        }
        if (keys.Count > 1)
        {
            var candidates = Mapping.Summarize(byName.Where(e => keys.Contains(e.Key))).OrderBy(c => c.Kind, StringComparer.Ordinal).ThenBy(c => c.Key, StringComparer.Ordinal).Take(25).ToList();
            throw new AmbiguousEntityException(ServiceMessages.Format(ServiceMessages.EntityAmbiguous, keyOrName, keys.Count), candidates);
        }
        var key = keys[0];
        var records = byName.Where(e => e.Key == key).ToList();
        if (records.Count < 2)
            records = (await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Evidence = evidence, Keys = [key], Limit = 200 }, cancellationToken)).ToList();
        return (key, records);
    }

    private static bool IsKnownPrefix(string prefix) => prefix is "table" or "view" or "column" or "procedure" or "sql_function" or "trigger"
        or "index" or "primary_key" or "foreign_key" or "type" or "method" or "constructor" or "property" or "field" or "function"
        or "endpoint" or "feature" or "service" or "module" or "application" or "document" or "section" or "diagram" or "diagram_node"
        or "library" or "namespace" or "json_value";

    /// <summary>Raw keys under which an unresolved reference to <paramref name="key"/> might have been recorded.</summary>
    public static IReadOnlyList<string> ReferenceVariants(string key)
    {
        var prefix = EntityKey.KindPrefix(key);
        var body = key[(prefix.Length + 1)..];
        var shortName = EntityKey.ShortName(key);
        var variants = new HashSet<string>(StringComparer.Ordinal) { key, "any:" + body, "any:" + shortName, prefix + ":" + shortName };
        if (prefix == "type") variants.Add("type:dart:#" + shortName);
        return variants.ToList();
    }
}
