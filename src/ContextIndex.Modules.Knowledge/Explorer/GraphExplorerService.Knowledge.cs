// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Knowledge.Graph;

namespace ContextIndex.Modules.Knowledge.Explorer;

public sealed partial class GraphExplorerService
{
    /// <summary>
    /// Knowledge graph around one entity: a bounded breadth-first traversal over source-backed relations in both (or one)
    /// direction(s), plus one extra level around every expanded node. Nodes are (project, key) pairs: a relation leaves its
    /// project only when the linker resolved it to an entity of a linked project.
    /// </summary>
    private async Task<ExplorerGraph> BuildKnowledgeGraphAsync(ExplorerContext context, CancellationToken cancellationToken)
    {
        var request = context.Request;
        if (string.IsNullOrWhiteSpace(request.Focus)) throw new ArgumentException(ServiceMessages.ExplorerFocusRequired);
        var builder = new ExplorerGraphBuilder(ExplorerViews.Knowledge, context.MaxNodes, context.MaxEdges);

        var focusInput = request.Focus.Trim();
        IReadOnlyList<string> focusProjects = context.ProjectIds;
        if (TryParseEntityId(focusInput, out var focusProject, out var focusKey))
        {
            if (!context.ProjectIds.Contains(focusProject, StringComparer.Ordinal))
                throw new NotFoundException(ServiceMessages.Format(ServiceMessages.EntityNotFound, focusKey));
            focusProjects = [focusProject];
            focusInput = focusKey;
        }
        var (key, records) = await new EntityResolution(reader, context.Evidence).ResolveAsync(focusProjects, focusInput, null, cancellationToken);
        var starts = records.Select(r => r.ProjectId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(p => (Project: p, Key: key)).ToList();
        if (starts.Count == 0) starts.Add((focusProjects[0], key));

        var state = new Dictionary<string, (string Project, string Key, int Distance)>(StringComparer.Ordinal);
        foreach (var (project, startKey) in starts)
        {
            var id = EntityId(project, startKey);
            state[id] = (project, startKey, 0);
            builder.TryAdd(Placeholder(id, project, startKey, 0));
        }
        builder.FocusId = EntityId(starts[0].Project, starts[0].Key);

        var frontier = starts.Select(s => EntityId(s.Project, s.Key)).ToList();
        for (var level = 1; level <= context.Depth && frontier.Count > 0; level++)
        {
            frontier = await TraverseStepAsync(context, builder, state, frontier, context.Direction, level, cancellationToken);
            if (level == context.Depth && frontier.Count > 0) builder.DepthLimitReached = true;
        }
        var expandable = new HashSet<string>(frontier, StringComparer.Ordinal);

        // Lazy expansion: one more level around each node the client expanded ("out:id", "in:id" or "id").
        foreach (var raw in request.Expand ?? [])
        {
            var (direction, id) = ParseExpansion(raw, context.Direction);
            if (!TryParseEntityId(id, out var project, out var expandKey) || !context.ProjectIds.Contains(project, StringComparer.Ordinal)) continue;
            if (!state.ContainsKey(id))
            {
                state[id] = (project, expandKey, 1);
                if (!builder.TryAdd(Placeholder(id, project, expandKey, 1))) continue;
            }
            var found = await TraverseStepAsync(context, builder, state, [id], direction, state[id].Distance + 1, cancellationToken);
            expandable.Remove(id);
            foreach (var f in found) expandable.Add(f);
        }

        await DescribeEntitiesAsync(context, builder, state, expandable, cancellationToken);
        var multiProject = state.Values.Select(v => v.Project).Distinct(StringComparer.Ordinal).Count() > 1;
        if (multiProject) AddProjectGroups(context, builder, state.Values.Select(v => v.Project));
        ApplyKindFilter(context, builder, state.Keys);
        context.Projects = await DescribeProjectsAsync(context, context.ProjectIds, cancellationToken);
        return builder.Build(context);
    }

    /// <summary>One breadth-first level: relations of the frontier nodes in the requested direction(s). Returns the new nodes.</summary>
    private async Task<List<string>> TraverseStepAsync(ExplorerContext context, ExplorerGraphBuilder builder,
        Dictionary<string, (string Project, string Key, int Distance)> state, IReadOnlyList<string> frontier, RelationDirection direction, int level,
        CancellationToken cancellationToken)
    {
        var next = new List<string>();
        var frontierSet = frontier.ToHashSet(StringComparer.Ordinal);
        var kinds = context.RelationKinds is { } k ? k.ToList() : null;

        void Visit(string fromId, string toId, string toProject, string toKey, RelationRecord relation, Certainty certainty, bool newNodeIsTarget)
        {
            var neighbour = newNodeIsTarget ? toId : fromId;
            if (!state.ContainsKey(neighbour))
            {
                var (project, entityKey) = newNodeIsTarget ? (toProject, toKey) : (relation.ProjectId, relation.FromKey);
                if (!builder.TryAdd(Placeholder(neighbour, project, entityKey, level))) return;
                state[neighbour] = (project, entityKey, level);
                next.Add(neighbour);
            }
            builder.AddRelation(fromId, toId, relation, certainty, aggregated: false);
        }

        bool Accept(RelationRecord relation, out Certainty certainty)
        {
            certainty = EffectiveCertainty(relation);
            if (relation.Kind == RelationKinds.Contains && !context.Request.IncludeStructure && context.RelationKinds is null) return false;
            if (certainty > context.MaxCertainty)
            {
                if (certainty == Certainty.Inferred) builder.ExcludedInferred++;
                return false;
            }
            return true;
        }

        if (direction is RelationDirection.Outgoing or RelationDirection.Both)
        {
            foreach (var group in frontier.Select(id => state[id]).GroupBy(s => s.Project, StringComparer.Ordinal))
            {
                var rows = await RelationsBatchedAsync(context, [group.Key], group.Select(g => g.Key), RelationDirection.Outgoing, kinds, Certainty.Unknown,
                    ExplorerLimits.MaxRelationsScanned, builder, cancellationToken);
                foreach (var relation in rows.OrderBy(r => r.Certainty).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.TargetKey, StringComparer.Ordinal).ThenBy(r => r.Id))
                {
                    var fromId = EntityId(relation.ProjectId, relation.FromKey);
                    if (!frontierSet.Contains(fromId)) continue;
                    if (IsUnresolved(relation))
                    {
                        if (relation.Resolution != "external") builder.UnresolvedReferences++;
                        continue;
                    }
                    if (!Accept(relation, out var certainty)) continue;
                    var targetProject = relation.ResolvedProjectId ?? relation.ProjectId;
                    if (!context.Scope.CanRead(targetProject)) continue;
                    Visit(fromId, EntityId(targetProject, relation.TargetKey), targetProject, relation.TargetKey, relation, certainty, newNodeIsTarget: true);
                }
            }
        }
        if (direction is RelationDirection.Incoming or RelationDirection.Both)
        {
            var keys = frontier.Select(id => state[id].Key).Distinct(StringComparer.Ordinal).ToList();
            var rows = await RelationsBatchedAsync(context, context.ProjectIds, keys, RelationDirection.Incoming, kinds, Certainty.Unknown,
                ExplorerLimits.MaxRelationsScanned, builder, cancellationToken);
            foreach (var relation in rows.OrderBy(r => r.Certainty).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.FromKey, StringComparer.Ordinal).ThenBy(r => r.Id))
            {
                // The relation must point at this project's entity: same project, or resolved into it through a project link.
                if (relation.TargetProjectId is not null && relation.ResolvedKey is null) continue;
                var targetProject = relation.ResolvedProjectId ?? relation.ProjectId;
                var toId = EntityId(targetProject, relation.TargetKey);
                if (!frontierSet.Contains(toId)) continue;
                if (relation.FromKey == relation.TargetKey && relation.ProjectId == targetProject) continue;
                if (!Accept(relation, out var certainty)) continue;
                Visit(EntityId(relation.ProjectId, relation.FromKey), toId, targetProject, relation.TargetKey, relation, certainty, newNodeIsTarget: false);
            }
        }
        // Contract matches of endpoints between linked projects (inferred; see LinkedEndpointRelationsAsync).
        var endpointKeys = frontier.Select(id => state[id].Key).Where(key => EntityKey.KindPrefix(key) == EntityKinds.Endpoint).Distinct(StringComparer.Ordinal).ToList();
        if (endpointKeys.Count > 0 && context.ProjectIds.Count > 1)
        {
            foreach (var relation in await LinkedEndpointRelationsAsync(context, builder, context.ProjectIds, endpointKeys, cancellationToken))
            {
                var fromId = EntityId(relation.ProjectId, relation.FromKey);
                var toId = EntityId(relation.ResolvedProjectId!, relation.TargetKey);
                if (direction is RelationDirection.Outgoing or RelationDirection.Both && frontierSet.Contains(fromId))
                    Visit(fromId, toId, relation.ResolvedProjectId!, relation.TargetKey, relation, Certainty.Inferred, newNodeIsTarget: true);
                if (direction is RelationDirection.Incoming or RelationDirection.Both && frontierSet.Contains(toId))
                    Visit(fromId, toId, relation.ResolvedProjectId!, relation.TargetKey, relation, Certainty.Inferred, newNodeIsTarget: false);
            }
        }
        return next;
    }

    /// <summary>Replaces the placeholders by entity details (name, kind, primary definition, provenance) read per project.</summary>
    private async Task DescribeEntitiesAsync(ExplorerContext context, ExplorerGraphBuilder builder, Dictionary<string, (string Project, string Key, int Distance)> state,
        IReadOnlySet<string> expandable, CancellationToken cancellationToken)
    {
        foreach (var group in state.Where(s => builder.Contains(s.Key)).GroupBy(s => s.Value.Project, StringComparer.Ordinal))
        {
            var project = group.Key;
            var keys = group.Select(g => g.Value.Key).ToList();
            var summaries = await ForProjectAsync(context, project, () => SummariesAsync([project], keys, context.Evidence, cancellationToken), cancellationToken) ?? [];
            var missing = context.Evidence is null ? [] : keys.Where(k => !summaries.ContainsKey(k)).ToList();
            var hidden = missing.Count == 0 ? [] : await ForProjectAsync(context, project, () => SummariesAsync([project], missing, null, cancellationToken), cancellationToken) ?? [];
            foreach (var (id, (_, entityKey, distance)) in group)
            {
                var isFocus = distance == 0 && entityKey == state[builder.FocusId!].Key;
                builder.Update(id, node =>
                {
                    if (summaries.TryGetValue(entityKey, out var s))
                    {
                        return node with
                        {
                            Kind = s.Kind, Label = s.Name, Certainty = s.Certainty, Location = s.PrimaryLocation, Focus = isFocus,
                            Expandable = expandable.Contains(id), UncommittedOnly = s.UncommittedOnly, LocalOnly = s.LocalOnly,
                            Summary = s.QualifiedName,
                        };
                    }
                    if (hidden.TryGetValue(entityKey, out var h))
                        return node with { Kind = h.Kind, Label = h.Name, Certainty = h.Certainty, Focus = isFocus, Expandable = expandable.Contains(id), Summary = h.QualifiedName };
                    if (entityKey.StartsWith("application:", StringComparison.Ordinal) && context.ProjectNames.TryGetValue(entityKey["application:".Length..], out var name))
                        return node with { Kind = EntityKinds.Application, Label = name, Focus = isFocus, Expandable = expandable.Contains(id) };
                    return node with { Resolved = false, Focus = isFocus, Expandable = false };
                });
            }
        }
    }

    private static void AddProjectGroups(ExplorerContext context, ExplorerGraphBuilder builder, IEnumerable<string> projects)
    {
        var ids = projects.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        foreach (var project in ids)
        {
            var group = ProjectNodeId(project);
            // Groups are structural: they never count against the node limit's omitted nodes.
            builder.TryAdd(new ExplorerNode
            {
                Id = group, Kind = "project", Category = ExplorerCategories.Project, Label = context.ProjectName(project), ProjectId = project, IsGroup = true,
            });
        }
        foreach (var node in builder.Nodes.Where(n => !n.IsGroup && n.ProjectId is not null).ToList())
            builder.Update(node.Id, n => n with { Parent = ProjectNodeId(n.ProjectId!) });
        foreach (var project in ids)
        {
            var members = builder.Nodes.Count(n => n.Parent == ProjectNodeId(project));
            builder.Update(ProjectNodeId(project), g => g with { MemberCount = members });
        }
    }

    private static void ApplyKindFilter(ExplorerContext context, ExplorerGraphBuilder builder, IEnumerable<string> ids)
    {
        if (context.NodeKinds is not { } kinds) return;
        foreach (var id in ids.ToList())
        {
            var node = builder.Get(id);
            if (node is null || node.Focus || node.IsGroup || kinds.Contains(node.Kind)) continue;
            builder.RemoveWithEdges(id);
            builder.FilteredNodes++;
        }
    }

    private static ExplorerNode Placeholder(string id, string project, string key, int distance) => new()
    {
        Id = id, Kind = KindOfKey(key), Category = ExplorerCategories.Entity, Label = LabelOfKey(key), Key = key, ProjectId = project, Distance = distance,
    };

    internal static bool TryParseEntityId(string value, out string project, out string key)
    {
        project = key = "";
        if (!value.StartsWith("e:", StringComparison.Ordinal)) return false;
        var bar = value.IndexOf('|', StringComparison.Ordinal);
        if (bar < 3 || bar == value.Length - 1) return false;
        project = value[2..bar];
        key = value[(bar + 1)..];
        return true;
    }

    private static (RelationDirection Direction, string Id) ParseExpansion(string raw, RelationDirection fallback)
    {
        var value = raw.Trim();
        if (value.StartsWith("out:", StringComparison.Ordinal)) return (RelationDirection.Outgoing, value[4..]);
        if (value.StartsWith("in:", StringComparison.Ordinal)) return (RelationDirection.Incoming, value[3..]);
        if (value.StartsWith("both:", StringComparison.Ordinal)) return (RelationDirection.Both, value[5..]);
        return (fallback, value);
    }
}
