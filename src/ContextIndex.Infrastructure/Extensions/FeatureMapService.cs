// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>A feature map for the page and the API (null map: no provider).</summary>
public sealed record FeatureMapResponse(bool Available, string? Provider, FeatureMap? Map);

/// <summary>
/// The <c>feature-map</c> extension point: runs the selected provider for a project the caller may read, with a <see cref="IKnowledgeGraphReader"/>
/// limited to the caller's projects, under a time limit. Without a provider the response says the feature map is not available.
/// </summary>
public sealed class FeatureMapService(IExtensionPointResolver resolver, IServiceScopeFactory scopes, ExtensionUsageMeter? meter = null)
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public bool Available => resolver.Resolve<IFeatureMapProvider>(PluginExtensionPoints.FeatureMap) is not null;

    public async Task<FeatureMapResponse> GetAsync(AccessScope scope, string projectId, string culture, CancellationToken cancellationToken)
    {
        var provider = resolver.Resolve<IFeatureMapProvider>(PluginExtensionPoints.FeatureMap);
        projectId = await CheckAsync(scope, projectId, cancellationToken);
        if (provider is null) return new FeatureMapResponse(false, null, null);
        using var services = scopes.CreateScope();
        var graph = new KnowledgeGraphReader(scope, services.ServiceProvider);
        var map = await RunAsync(provider, ct => provider.Extension.BuildAsync(new FeatureMapRequest(projectId, culture), graph, ct), cancellationToken);
        meter?.Count("feature-map.viewed");
        return new FeatureMapResponse(true, provider.Extension.DisplayName, Sanitize(map));
    }

    public async Task<IReadOnlyList<FeatureSearchHit>> SearchAsync(AccessScope scope, string projectId, string query, int limit, CancellationToken cancellationToken)
    {
        var provider = resolver.Resolve<IFeatureMapProvider>(PluginExtensionPoints.FeatureMap)
                       ?? throw new InvalidOperationException("Feature search needs a feature-map plugin (Administration → Plugins → Extension points).");
        projectId = await CheckAsync(scope, projectId, cancellationToken);
        if (string.IsNullOrWhiteSpace(query) || query.Length > 500) throw new ArgumentException("The query must contain 1-500 characters.");
        using var services = scopes.CreateScope();
        var graph = new KnowledgeGraphReader(scope, services.ServiceProvider);
        var hits = await RunAsync(provider, ct => provider.Extension.SearchAsync(new FeatureSearchRequest(projectId, query.Trim(), Math.Clamp(limit, 1, 100)), graph, ct),
            cancellationToken);
        meter?.Count("feature-map.searched");
        return (hits ?? []).Take(Math.Clamp(limit, 1, 100)).ToList();
    }

    private async Task<string> CheckAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        using var services = scopes.CreateScope();
        var id = (projectId ?? "").Trim().ToLowerInvariant();
        if (!await services.ServiceProvider.GetRequiredService<ProjectScopeService>().CanReadEnabledAsync(scope, id, cancellationToken))
            throw new NotFoundException($"Project '{id}' was not found or you do not have access to it.");
        return id;
    }

    private async Task<T> RunAsync<T>(ActiveExtension<IFeatureMapProvider> provider, Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try { return await Task.Run(() => call(timeout.Token), timeout.Token).WaitAsync(timeout.Token); }
        catch (Exception ex) when (ex is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
        {
            resolver.ReportFallback(PluginExtensionPoints.FeatureMap, provider.Key, "The feature map failed: " + ex.GetType().Name);
            throw new InvalidOperationException("The feature map plugin could not answer.");
        }
    }

    /// <summary>Bounds the map (groups, items, references, text lengths) and drops unknown group kinds.</summary>
    internal static FeatureMap Sanitize(FeatureMap? map) => new(
        (map?.Groups ?? []).Where(g => g is not null && FeatureGroupKinds.All.Contains(g.Kind)).Take(200).Select(g => g with
        {
            Title = Clip(g.Title, 200), Id = Clip(g.Id, 100),
            Items = (g.Items ?? []).Take(500).Select(i => i with
            {
                Title = Clip(i.Title, 200), Id = Clip(i.Id, 100), Summary = i.Summary is null ? null : Clip(i.Summary, 1000), References = (i.References ?? []).Take(50).ToList(),
            }).ToList(),
        }).ToList(),
        map?.Note is null ? null : Clip(map.Note, 1000));

    private static string Clip(string? value, int max) => value is null ? "" : value.Length > max ? value[..max] : value;

    /// <summary>The knowledge graph as the caller may read it.</summary>
    private sealed class KnowledgeGraphReader(AccessScope scope, IServiceProvider services) : IKnowledgeGraphReader
    {
        private const int MaxRows = 2000;
        private IKnowledgeIndexReader Reader => services.GetRequiredService<IKnowledgeIndexReader>();

        public async Task<IReadOnlyList<GraphProject>> ListProjectsAsync(CancellationToken cancellationToken)
        {
            var projects = services.GetRequiredService<ProjectScopeService>();
            var ids = await projects.ResolveAsync(scope, null, false, cancellationToken);
            var names = await projects.GetNamesAsync(ids, cancellationToken);
            return ids.Select(id => new GraphProject(id, names.GetValueOrDefault(id) ?? id)).ToList();
        }

        public async Task<IReadOnlyList<GraphEntity>> FindEntitiesAsync(GraphEntityQuery query, CancellationToken cancellationToken)
        {
            var project = await ReadableAsync(query.ProjectId, cancellationToken);
            var rows = await Reader.FindEntitiesAsync(new EntityQuery
            {
                ProjectIds = [project], NameContains = query.NameContains, Kinds = query.Kinds, ContainerKey = query.ContainerKey,
                Offset = Math.Max(0, query.Offset), Limit = Math.Clamp(query.Limit, 1, MaxRows),
            }, cancellationToken);
            return rows.Select(e => new GraphEntity(e.ProjectId, e.Key, e.Kind, e.Name, e.QualifiedName, e.ContainerKey, e.DocumentId, e.DocumentPath, e.StartLine, e.EndLine))
                .ToList();
        }

        public async Task<IReadOnlyList<GraphRelation>> GetRelationsAsync(GraphRelationQuery query, CancellationToken cancellationToken)
        {
            var project = await ReadableAsync(query.ProjectId, cancellationToken);
            var direction = query.Direction switch { "out" => RelationDirection.Outgoing, "in" => RelationDirection.Incoming, _ => RelationDirection.Both };
            var rows = await Reader.GetRelationsAsync(new RelationQuery
            {
                ProjectIds = [project], Keys = query.Keys.Take(500).ToList(), Direction = direction, Kinds = query.Kinds, Limit = Math.Clamp(query.Limit, 1, MaxRows),
            }, cancellationToken);
            return rows.Select(r => new GraphRelation(r.ProjectId, r.FromKey, r.ToKey, r.Kind, r.Certainty.ToString().ToLowerInvariant(), r.DocumentPath, r.Line)).ToList();
        }

        public async Task<IReadOnlyList<GraphDocument>> ListDocumentsAsync(GraphDocumentQuery query, CancellationToken cancellationToken)
        {
            var project = await ReadableAsync(query.ProjectId, cancellationToken);
            var rows = await Reader.ListDocumentsAsync(new DocumentListQuery
            {
                ProjectIds = [project], PathPrefix = query.PathPrefix, Kind = query.Kind, Offset = Math.Max(0, query.Offset), Limit = Math.Clamp(query.Limit, 1, MaxRows),
            }, cancellationToken);
            return rows.Select(d => new GraphDocument(d.Id, d.ProjectId, d.SourceName, d.Path, d.Title, d.Kind, d.SizeBytes, d.LineCount)).ToList();
        }

        private async Task<string> ReadableAsync(string projectId, CancellationToken cancellationToken)
        {
            var id = (projectId ?? "").Trim().ToLowerInvariant();
            if (!await services.GetRequiredService<ProjectScopeService>().CanReadEnabledAsync(scope, id, cancellationToken))
                throw new NotFoundException($"Project '{id}' was not found or you do not have access to it.");
            return id;
        }
    }
}
