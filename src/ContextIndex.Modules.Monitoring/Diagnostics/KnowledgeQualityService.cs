// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Hierarchy;
using ContextIndex.Modules.Monitoring.Analytics;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

public sealed record QualityIssueGroup(string Key, string Kind, int Count);

public sealed record DuplicateEntity(string Kind, string Name, IReadOnlyList<string> Keys);

public sealed record HierarchyIssueSample(string Type, string Path, string? Numbering, string Message);

public sealed record KnowledgeQualityReport
{
    public required string ProjectId { get; init; }
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
    public int Relations { get; init; }
    public int UnresolvedRelations { get; init; }
    public int AmbiguousRelations { get; init; }
    /// <summary>Most frequent unresolved targets (relation kind and target key).</summary>
    public IReadOnlyList<QualityIssueGroup> TopUnresolvedTargets { get; init; } = [];
    /// <summary>Documentation links and references to documents that are not indexed.</summary>
    public int BrokenDocumentReferences { get; init; }
    public IReadOnlyList<QualityIssueGroup> BrokenDocumentReferenceSamples { get; init; } = [];
    public int MissingHierarchyParents { get; init; }
    public int AmbiguousHierarchyParents { get; init; }
    public int DuplicateNumberings { get; init; }
    public IReadOnlyList<HierarchyIssueSample> HierarchyIssueSamples { get; init; } = [];
    /// <summary>Entities of the same kind and name with different keys (possible duplicates or inconsistent naming).</summary>
    public int DuplicateEntityNames { get; init; }
    public IReadOnlyList<DuplicateEntity> DuplicateEntitySamples { get; init; } = [];
    /// <summary>Tables, views, procedures, endpoints, services and features that no documentation describes, mentions or links to.</summary>
    public int UndocumentedEntities { get; init; }
    public IReadOnlyList<NamedCount> UndocumentedEntitiesByKind { get; init; } = [];
    public IReadOnlyList<string> UndocumentedEntitySamples { get; init; } = [];
    public int Entities { get; init; }
    /// <summary>0-100: share of resolved relations, documented entities and hierarchy nodes without issues (a rough indicator).</summary>
    public double Score { get; init; }
    public string Note { get; init; } =
        "Undocumented means: no documentation relation (describes, mentions, links_to, references) resolves to the entity. Every entity carries a source citation by construction.";
}

/// <summary>Knowledge quality checks over the index of one project (project read permission).</summary>
public sealed class KnowledgeQualityService(IKnowledgeIndexWriter index, HierarchyService hierarchy)
{
    private const int Samples = 50;
    private static readonly HashSet<string> DocumentableKinds = new(StringComparer.Ordinal)
    {
        EntityKinds.Table, EntityKinds.View, EntityKinds.Procedure, EntityKinds.SqlFunction, EntityKinds.Endpoint, EntityKinds.Service, EntityKinds.Feature,
    };
    private static readonly HashSet<string> DocumentationRelations = new(StringComparer.Ordinal)
    {
        RelationKinds.Describes, RelationKinds.Mentions, RelationKinds.LinksTo, RelationKinds.References,
    };

    public async Task<KnowledgeQualityReport> GetAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        if (!scope.CanRead(projectId)) throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        var relations = await index.GetRelationTargetsAsync(projectId, cancellationToken);
        var entities = await index.GetEntityCatalogAsync([projectId], cancellationToken);
        HierarchyResponse? tree = null;
        try
        {
            tree = await hierarchy.GetAsync(scope, new HierarchyRequest { ProjectId = projectId, IncludeUnnumbered = false, MaxDepth = 20, MaxNodes = 5000 }, cancellationToken);
        }
        catch (NotFoundException)
        {
        }

        var unresolved = relations.Where(r => r.Resolution == "unresolved").ToList();
        var broken = unresolved.Where(r => r.ToKey.StartsWith("document:", StringComparison.Ordinal)
                                           && r.Kind is RelationKinds.LinksTo or RelationKinds.References or RelationKinds.Describes).ToList();
        // Targets reached from documentation; resolved keys of links into readable projects only (others were never resolved for this project).
        var documented = relations.Where(r => DocumentationRelations.Contains(r.Kind) && r.ResolvedKey is not null
                                              && (r.ResolvedProjectId is null || r.ResolvedProjectId == projectId || scope.CanRead(r.ResolvedProjectId)))
            .Select(r => r.ResolvedKey!).ToHashSet(StringComparer.Ordinal);
        var documentable = entities.Where(e => DocumentableKinds.Contains(e.Kind)).GroupBy(e => e.Key, StringComparer.Ordinal).Select(g => g.First()).ToList();
        var undocumented = documentable.Where(e => !documented.Contains(e.Key)).ToList();
        var duplicates = entities.Where(e => e.Kind is not (EntityKinds.Document or EntityKinds.Section or EntityKinds.Column or EntityKinds.DiagramNode or EntityKinds.JsonValue))
            .GroupBy(e => (e.Kind, Name: e.Name.ToLowerInvariant()))
            .Select(g => new { g.Key.Kind, g.Key.Name, Keys = g.Select(e => e.Key).Distinct(StringComparer.Ordinal).ToList() })
            .Where(g => g.Keys.Count > 1).OrderByDescending(g => g.Keys.Count).ToList();
        var issues = tree?.Issues ?? [];
        var resolvedShare = relations.Count == 0 ? 1 : 1 - (double)unresolved.Count / relations.Count;
        var documentedShare = documentable.Count == 0 ? 1 : 1 - (double)undocumented.Count / documentable.Count;
        var hierarchyShare = tree is null || tree.TotalSections == 0 ? 1 : 1 - Math.Min(1, (double)issues.Count / tree.TotalSections);
        return new KnowledgeQualityReport
        {
            ProjectId = projectId,
            Relations = relations.Count,
            UnresolvedRelations = unresolved.Count,
            AmbiguousRelations = relations.Count(r => r.Resolution == "ambiguous"),
            TopUnresolvedTargets = unresolved.GroupBy(r => (r.Kind, r.ToKey)).Select(g => new QualityIssueGroup(g.Key.ToKey, g.Key.Kind, g.Count()))
                .OrderByDescending(g => g.Count).ThenBy(g => g.Key, StringComparer.Ordinal).Take(Samples).ToList(),
            BrokenDocumentReferences = broken.Count,
            BrokenDocumentReferenceSamples = broken.GroupBy(r => (r.Kind, r.ToKey)).Select(g => new QualityIssueGroup(g.Key.ToKey, g.Key.Kind, g.Count()))
                .OrderByDescending(g => g.Count).Take(Samples).ToList(),
            MissingHierarchyParents = issues.Count(i => i.Type == "missing-parent"),
            AmbiguousHierarchyParents = issues.Count(i => i.Type == "ambiguous-parent"),
            DuplicateNumberings = issues.Count(i => i.Type == "duplicate-numbering"),
            HierarchyIssueSamples = issues.Take(Samples).Select(i => new HierarchyIssueSample(i.Type, i.Path, i.Numbering, i.Message)).ToList(),
            DuplicateEntityNames = duplicates.Count,
            DuplicateEntitySamples = duplicates.Take(Samples).Select(d => new DuplicateEntity(d.Kind, d.Name, d.Keys.Take(10).ToList())).ToList(),
            UndocumentedEntities = undocumented.Count,
            UndocumentedEntitiesByKind = undocumented.GroupBy(e => e.Kind).Select(g => new NamedCount(g.Key, g.Count())).OrderByDescending(g => g.Count).ToList(),
            UndocumentedEntitySamples = undocumented.Select(e => e.Key).Order(StringComparer.Ordinal).Take(Samples).ToList(),
            Entities = entities.Select(e => e.Key).Distinct(StringComparer.Ordinal).Count(),
            Score = Math.Round(100 * (0.4 * resolvedShare + 0.4 * documentedShare + 0.2 * hierarchyShare), 1),
        };
    }
}
