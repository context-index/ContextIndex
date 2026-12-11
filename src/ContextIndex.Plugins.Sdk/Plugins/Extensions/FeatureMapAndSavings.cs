// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// A project's feature map (extension point <c>feature-map</c>): the plugin derives features, structure and infrastructure groupings from the
/// knowledge graph (read through <see cref="IKnowledgeGraphReader"/>, limited to what the viewer may read) and answers feature searches. The
/// core renders the map on the project's feature page (<c>/projects/{id}/features</c>), offers it through the API and counts its use; without a
/// selected, licensed provider the page says that no feature map is available and nothing else changes.
/// </summary>
public interface IFeatureMapProvider : IPluginExtension
{
    /// <summary>The feature map of a project (called when the page or the API asks; cache it in the plugin).</summary>
    Task<FeatureMap> BuildAsync(FeatureMapRequest request, IKnowledgeGraphReader graph, CancellationToken cancellationToken);

    /// <summary>Features matching a query, best first.</summary>
    Task<IReadOnlyList<FeatureSearchHit>> SearchAsync(FeatureSearchRequest request, IKnowledgeGraphReader graph, CancellationToken cancellationToken);
}

/// <summary>The project and the viewer's UI language.</summary>
public sealed record FeatureMapRequest(string ProjectId, string Culture);

/// <summary>A feature map: groups (features, structure, infrastructure) of items with references into the index.</summary>
public sealed record FeatureMap(IReadOnlyList<FeatureGroup> Groups, string? Note = null);

/// <summary>The kinds of <see cref="FeatureGroup.Kind"/>.</summary>
public static class FeatureGroupKinds
{
    public const string Feature = "feature";
    public const string Structure = "structure";
    public const string Infrastructure = "infrastructure";
    public static IReadOnlyList<string> All { get; } = [Feature, Structure, Infrastructure];
}

/// <param name="Kind">feature, structure or infrastructure.</param>
public sealed record FeatureGroup(string Id, string Title, string Kind, IReadOnlyList<FeatureItem> Items);

/// <summary>A feature (or a structure or infrastructure element) with the entities and documents it consists of.</summary>
public sealed record FeatureItem(string Id, string Title, string? Summary, IReadOnlyList<FeatureReference> References);

/// <summary>A reference: an entity (by key) or a document (by id or path), optionally a line.</summary>
public sealed record FeatureReference(string? EntityKey, long? DocumentId, string? Path, int? Line);

public sealed record FeatureSearchRequest(string ProjectId, string Query, int Limit);

public sealed record FeatureSearchHit(string FeatureId, string Title, double Score, string? Summary);

/// <summary>
/// A stable, read-only view of the knowledge graph for plugins (plugin API 1.3). Every call is limited to the projects the current viewer may
/// read; results are bounded (at most 2000 rows per call).
/// </summary>
public interface IKnowledgeGraphReader
{
    Task<IReadOnlyList<GraphProject>> ListProjectsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<GraphEntity>> FindEntitiesAsync(GraphEntityQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<GraphRelation>> GetRelationsAsync(GraphRelationQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<GraphDocument>> ListDocumentsAsync(GraphDocumentQuery query, CancellationToken cancellationToken);
}

public sealed record GraphProject(string Id, string Name);

/// <param name="Kinds">Entity kinds (class, method, table, ...); null for all.</param>
public sealed record GraphEntityQuery(string ProjectId, string? NameContains = null, IReadOnlyList<string>? Kinds = null, string? ContainerKey = null,
    int Offset = 0, int Limit = 200);

public sealed record GraphEntity(string ProjectId, string Key, string Kind, string Name, string? QualifiedName, string? ContainerKey, long DocumentId, string Path,
    int StartLine, int EndLine);

/// <param name="Keys">The entity keys whose relations are wanted.</param>
/// <param name="Direction"><c>out</c>, <c>in</c> or <c>both</c>.</param>
public sealed record GraphRelationQuery(string ProjectId, IReadOnlyList<string> Keys, string Direction = "both", IReadOnlyList<string>? Kinds = null, int Limit = 500);

public sealed record GraphRelation(string ProjectId, string FromKey, string ToKey, string Kind, string Certainty, string Path, int Line);

public sealed record GraphDocumentQuery(string ProjectId, string? PathPrefix = null, string? Kind = null, int Offset = 0, int Limit = 200);

public sealed record GraphDocument(long Id, string ProjectId, string SourceName, string Path, string Title, string Kind, long SizeBytes, int LineCount);

/// <summary>
/// Receives the savings facts the core measures (extension point <c>savings-report</c>): per day, channel, operation, project and user the
/// number of calls, the tokens of context returned, the tokens reading the whole source files would have cost (when computable) and the time.
/// The core stores these aggregates locally (no content, no queries) for the usage retention and offers them through
/// <c>GET /api/v1/admin/extension-points/savings/facts</c>; the report and the estimation of savings are the plugin's.
/// </summary>
public interface ISavingsReportProvider : IPluginExtension
{
    /// <summary>The aggregates written since the last call (every few minutes; at most one call at a time).</summary>
    Task OnFactsAsync(IReadOnlyList<SavingsFact> facts, CancellationToken cancellationToken);

    /// <summary>
    /// Plugin API 1.6: the reader of the per-request token analytics records and their daily rollups (<see cref="ITokenAnalyticsReader"/>),
    /// with filters for the period, project, user and client. The host calls it shortly after it resolves the provider (at start and after a
    /// selection change) and may call it again with the same reader; keep the latest. Providers built for an older revision ignore it.
    /// </summary>
    void AttachTokenAnalytics(ITokenAnalyticsReader reader)
    {
    }
}

/// <summary>An aggregate of measured calls.</summary>
/// <param name="Day">UTC day (yyyy-MM-dd).</param>
/// <param name="Channel">ui, api, mcp or chat.</param>
/// <param name="Operation">The search mode, the MCP tool name or <c>answer</c> for chat answers.</param>
/// <param name="ProjectId">The project, or null for several.</param>
/// <param name="UserId">The caller's user id (local only), or null.</param>
/// <param name="ContextTokens">Estimated tokens of the context returned (characters / 4).</param>
/// <param name="NaiveTokens">Estimated tokens of reading the whole documents the results come from (0 when not computable).</param>
/// <param name="NaiveCalls">Calls whose naive cost could be computed.</param>
public sealed record SavingsFact(string Day, string Channel, string Operation, string? ProjectId, string? UserId, long Calls, long ContextTokens, long NaiveTokens,
    long NaiveCalls, long DurationMs);
