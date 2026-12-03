// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Indexing.Analysis;

/// <summary>
/// The <see cref="ILinkedProjects"/> of one indexing run (plugin API 1.8): the links of the project being indexed and a read-only existence
/// check for keys in the projects it links to. Nothing else is reachable through it: a project that the indexed project does not link to is
/// never read, and the answer for it does not depend on whether it exists.
/// </summary>
public sealed class LinkedProjectsAccess : ILinkedProjects
{
    private readonly IReadOnlyList<PluginProjectLink> links;
    private readonly HashSet<string> upstream;
    private readonly IKnowledgeIndexReader? reader;

    /// <param name="projectId">The project being indexed.</param>
    /// <param name="links">Its links, outgoing and incoming.</param>
    /// <param name="reader">The knowledge reader of the host (null: the lookup throws).</param>
    public LinkedProjectsAccess(string projectId, IEnumerable<PluginProjectLink> links, IKnowledgeIndexReader? reader)
    {
        this.links = links.Where(l => !string.Equals(l.ProjectId, projectId, StringComparison.Ordinal))
            .OrderBy(l => l.ProjectId, StringComparer.Ordinal).ThenBy(l => l.Direction).ThenBy(l => l.Kind).ToList().AsReadOnly();
        this.upstream = this.links.Where(l => l.Direction == PluginProjectLinkDirection.Outgoing).Select(l => l.ProjectId).ToHashSet(StringComparer.Ordinal);
        this.reader = reader;
    }

    /// <summary>The ids of the projects the indexed project links to: the only projects whose keys can be looked up or targeted.</summary>
    public IReadOnlySet<string> LinkedProjectIds => this.upstream;

    public IReadOnlyList<PluginProjectLink> Links => this.links;

    public async Task<LinkedProjectKeys> LookupKeysAsync(string linkedProjectId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count > ILinkedProjects.MaxKeysPerLookup)
            throw new ArgumentException($"At most {ILinkedProjects.MaxKeysPerLookup} keys can be looked up in one call.", nameof(keys));
        if (keys.Any(k => k is null)) throw new ArgumentException("A key must not be null.", nameof(keys));
        // The link is the permission: any other project id (unknown, not linked, the project itself) gets the same answer and is never read.
        if (linkedProjectId is null || !this.upstream.Contains(linkedProjectId)) return LinkedProjectKeys.NotLinked(linkedProjectId ?? "");
        var distinct = keys.Distinct(StringComparer.Ordinal).ToList();
        if (distinct.Count == 0) return new LinkedProjectKeys(linkedProjectId, true, []);
        var reader = this.reader ?? throw new InvalidOperationException("The knowledge index is not available to this analysis.");
        var found = await reader.FindEntitiesAsync(new EntityQuery
        {
            ProjectIds = [linkedProjectId], Keys = distinct, Limit = Math.Clamp(distinct.Count * 50, 50, 50000),
        }, cancellationToken);
        // The same entities the linker resolves relation targets against: every kind except document sections. Several rows can share a
        // key (defined in several files); the first kind in key order is reported.
        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entity in found)
        {
            if (!string.Equals(entity.ProjectId, linkedProjectId, StringComparison.Ordinal) || entity.Kind == EntityKinds.Section) continue;
            kinds.TryAdd(entity.Key, entity.Kind);
        }
        return new LinkedProjectKeys(linkedProjectId, true,
            distinct.Select(k => kinds.TryGetValue(k, out var kind) ? new LinkedProjectKey(k, true, kind) : new LinkedProjectKey(k, false, null)).ToList().AsReadOnly());
    }

    /// <summary>The links of <paramref name="projectId"/>, outgoing first, from the rows of the projects database.</summary>
    public static IEnumerable<PluginProjectLink> ToPluginLinks(string projectId, IEnumerable<ProjectLink> rows) =>
        rows.Where(l => !string.Equals(l.ProjectId, l.LinkedProjectId, StringComparison.Ordinal)).Select(l =>
            string.Equals(l.ProjectId, projectId, StringComparison.Ordinal)
                ? new PluginProjectLink(l.LinkedProjectId, Map(l.Kind), PluginProjectLinkDirection.Outgoing)
                : new PluginProjectLink(l.ProjectId, Map(l.Kind), PluginProjectLinkDirection.Incoming));

    /// <summary>Maps the stored link kind to the kind of the plugin contract.</summary>
    public static PluginProjectLinkKind Map(ProjectLinkKind kind) => kind switch
    {
        ProjectLinkKind.SharesDatabase => PluginProjectLinkKind.SharesDatabase,
        ProjectLinkKind.Related => PluginProjectLinkKind.Related,
        _ => PluginProjectLinkKind.DependsOn,
    };
}
