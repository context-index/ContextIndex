// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Knowledge.Explorer;

public sealed partial class GraphExplorerService
{
    /// <summary>Relation kind of a contract match: a client's endpoint implemented by the same endpoint of a linked project.</summary>
    public const string ImplementedBy = "implemented_by";

    /// <summary>Resolution of a contract match (same endpoint key in two projects connected by a configured project link).</summary>
    public const string LinkKeyResolution = "link-key";

    /// <summary>
    /// Endpoints (method + normalized route) that a project defines with exactly the same key as a project it is linked to
    /// (a configured project link A → B). They are potential contract matches — typically a client's REST call and the
    /// server endpoint — and are reported as inferred <c>implemented_by</c> relations with resolution <c>link-key</c>. Nothing
    /// is merged, and projects without a link are never connected this way.
    /// </summary>
    private async Task<List<RelationRecord>> LinkedEndpointRelationsAsync(ExplorerContext context, ExplorerGraphBuilder builder,
        IReadOnlyCollection<string> projects, IReadOnlyCollection<string>? onlyKeys, CancellationToken cancellationToken)
    {
        if (projects.Count < 2 || (context.RelationKinds is { } kinds && !kinds.Contains(ImplementedBy))) return [];
        var links = await projectsDb.ProjectLinks.AsNoTracking()
            .Where(l => projects.Contains(l.ProjectId) && projects.Contains(l.LinkedProjectId) && l.Kind == ProjectLinkKind.DependsOn)
            .ToListAsync(cancellationToken);
        if (links.Count == 0) return [];
        var endpoints = new Dictionary<string, Dictionary<string, EntitySummary>>(StringComparer.Ordinal);
        async Task<Dictionary<string, EntitySummary>> EndpointsOf(string project)
        {
            if (endpoints.TryGetValue(project, out var cached)) return cached;
            var found = await ForProjectAsync(context, project, async () => Mapping.Summarize(await reader.FindEntitiesAsync(new EntityQuery
            {
                ProjectIds = [project], Kinds = [EntityKinds.Endpoint], Keys = onlyKeys, Evidence = context.Evidence, Limit = 4000,
            }, cancellationToken)).ToDictionary(s => s.Key, StringComparer.Ordinal), cancellationToken) ?? [];
            endpoints[project] = found;
            return found;
        }
        var result = new List<RelationRecord>();
        foreach (var link in links.OrderBy(l => l.ProjectId, StringComparer.Ordinal).ThenBy(l => l.LinkedProjectId, StringComparer.Ordinal))
        {
            var client = await EndpointsOf(link.ProjectId);
            if (client.Count == 0) continue;
            var server = await EndpointsOf(link.LinkedProjectId);
            foreach (var (key, from) in client.OrderBy(c => c.Key, StringComparer.Ordinal))
            {
                if (!server.ContainsKey(key)) continue;
                if (context.MaxCertainty < Certainty.Inferred)
                {
                    builder.ExcludedInferred++;
                    continue;
                }
                var location = from.PrimaryLocation;
                result.Add(new RelationRecord
                {
                    ProjectId = link.ProjectId, DocumentId = location.DocumentId, DocumentPath = location.Path, SourceName = location.Source,
                    FromKey = key, ToKey = key, ResolvedKey = key, ResolvedProjectId = link.LinkedProjectId, Resolution = LinkKeyResolution,
                    Kind = ImplementedBy, Certainty = Certainty.Inferred, Line = location.StartLine, Origin = "graph-explorer",
                    Description = $"The same endpoint key is defined in the linked project '{link.LinkedProjectId}' (project link {link.ProjectId} → {link.LinkedProjectId}).",
                    GitBranch = location.Branch, GitCommit = location.Commit, Uncommitted = location.Uncommitted,
                    Scope = location.Scope == "approved" ? KnowledgeScope.Approved : KnowledgeScope.Local,
                });
            }
        }
        return result;
    }
}
