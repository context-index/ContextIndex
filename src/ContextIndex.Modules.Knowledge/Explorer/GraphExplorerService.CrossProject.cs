// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Knowledge.Explorer;

public sealed partial class GraphExplorerService
{
    /// <summary>
    /// Cross-project map: one node per readable project (each with its own database), the project links configured by
    /// administrators, and the relations the linker resolved from one project into another (aggregated per project pair
    /// and kind). Expanding a project (focus or <c>p:id</c>) shows its cross-project relations entity by entity. Entities
    /// of different projects are never merged — not even when they share a key or a name.
    /// </summary>
    private async Task<ExplorerGraph> BuildCrossProjectAsync(ExplorerContext context, CancellationToken cancellationToken)
    {
        var request = context.Request;
        var projects = context.ProjectIds;
        var builder = new ExplorerGraphBuilder(ExplorerViews.CrossProject, Math.Max(context.MaxNodes, projects.Count), context.MaxEdges);
        var expanded = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(request.Focus)) expanded.Add(request.Focus.Trim().StartsWith("p:", StringComparison.Ordinal) ? request.Focus.Trim()[2..] : request.Focus.Trim().ToLowerInvariant());
        foreach (var item in request.Expand ?? []) if (item.StartsWith("p:", StringComparison.Ordinal)) expanded.Add(item[2..]);
        expanded.IntersectWith(projects);

        // Relations resolved across projects, read from each project's own database (failures are reported per project).
        IReadOnlyList<RelationRecord> raw = projects.Count < 2 ? [] : await reader.GetCrossProjectRelationsAsync(new CrossProjectRelationQuery
        {
            ProjectIds = projects, TargetProjectIds = projects, Kinds = context.RelationKinds?.ToList(), MaxCertainty = Certainty.Unknown,
            Evidence = context.Evidence, Limit = ExplorerLimits.MaxRelationsScanned, Failures = context.Failures,
        }, cancellationToken);
        if (raw.Count >= ExplorerLimits.MaxRelationsScanned) builder.ScanLimitReached = true;
        var relations = Graph.RelationVisibility.Redact(raw, context.Scope).Where(r => r.ResolvedProjectId is not null).ToList();
        // Contract matches between linked projects (same endpoint key; inferred, never merged).
        relations.AddRange(await LinkedEndpointRelationsAsync(context, builder, projects.Where(p => !context.Failures.Contains(p)).ToList(), null, cancellationToken));

        var statistics = new Dictionary<string, ProjectKnowledgeStatistics>(StringComparer.Ordinal);
        foreach (var project in projects.Where(p => !context.Failures.Contains(p)))
        {
            var stats = await ForProjectAsync(context, project, () => reader.GetStatisticsAsync([project], cancellationToken), cancellationToken);
            if (stats?.FirstOrDefault() is { } s) statistics[project] = s;
        }
        context.Projects = await DescribeProjectsAsync(context, projects, cancellationToken);
        var described = context.Projects.ToDictionary(p => p.Id, StringComparer.Ordinal);

        foreach (var project in projects.Order(StringComparer.Ordinal))
        {
            var stats = statistics.GetValueOrDefault(project);
            var info = described.GetValueOrDefault(project);
            builder.TryAdd(new ExplorerNode
            {
                Id = ProjectNodeId(project), Kind = "project", Category = ExplorerCategories.Project, Label = context.ProjectName(project), ProjectId = project,
                Key = EntityKey.Application(project), IsGroup = true, Collapsed = !expanded.Contains(project), Expandable = !expanded.Contains(project),
                Storage = info?.Storage, Status = context.Failures.Contains(project) ? "failed" : "ok",
                Counts = stats is null ? null : new Dictionary<string, int>
                {
                    ["documents"] = (int)Math.Min(int.MaxValue, stats.Documents), ["entities"] = (int)Math.Min(int.MaxValue, stats.Entities),
                    ["relations"] = (int)Math.Min(int.MaxValue, stats.Relations),
                },
                MemberCount = stats is null ? 0 : (int)Math.Min(int.MaxValue, stats.Entities),
                Summary = info?.Error,
            });
        }

        // Configured project links (declared by an administrator, no source evidence).
        var links = await projectsDb.ProjectLinks.AsNoTracking()
            .Where(l => projects.Contains(l.ProjectId) && projects.Contains(l.LinkedProjectId)).ToListAsync(cancellationToken);
        foreach (var link in links.OrderBy(l => l.ProjectId, StringComparer.Ordinal).ThenBy(l => l.LinkedProjectId, StringComparer.Ordinal))
            builder.AddDeclared(ProjectNodeId(link.ProjectId), ProjectNodeId(link.LinkedProjectId), LinkKind(link.Kind), null);

        // Resolved relations: entity level for expanded projects, aggregated per project pair otherwise.
        var entityKeys = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var relation in relations.OrderBy(r => r.Certainty).ThenBy(r => r.ProjectId, StringComparer.Ordinal).ThenBy(r => r.Id))
        {
            var certainty = EffectiveCertainty(relation);
            if (certainty > context.MaxCertainty)
            {
                if (certainty == Certainty.Inferred) builder.ExcludedInferred++;
                continue;
            }
            var source = relation.ProjectId;
            var target = relation.ResolvedProjectId!;
            if (expanded.Contains(source) || expanded.Contains(target))
            {
                var fromId = EntityId(source, relation.FromKey);
                var toId = EntityId(target, relation.TargetKey);
                if (!builder.TryAdd(EntityPlaceholder(fromId, source, relation.FromKey)) || !builder.TryAdd(EntityPlaceholder(toId, target, relation.TargetKey))) continue;
                Track(entityKeys, source, relation.FromKey);
                Track(entityKeys, target, relation.TargetKey);
                builder.AddRelation(fromId, toId, relation, certainty, aggregated: false);
            }
            else
            {
                builder.AddRelation(ProjectNodeId(source), ProjectNodeId(target), relation, certainty, aggregated: true);
            }
        }

        // Names and definitions of the entities shown, read from each entity's own project database.
        foreach (var (project, keys) in entityKeys)
        {
            var summaries = await ForProjectAsync(context, project, () => SummariesAsync([project], keys, null, cancellationToken), cancellationToken) ?? [];
            foreach (var key in keys)
            {
                var id = EntityId(project, key);
                if (summaries.TryGetValue(key, out var s))
                    builder.Update(id, n => n with { Kind = s.Kind, Label = s.Name, Certainty = s.Certainty, Location = s.PrimaryLocation, Summary = s.QualifiedName });
                else
                    builder.Update(id, n => n with { Resolved = false });
            }
        }
        foreach (var project in expanded)
            builder.Update(ProjectNodeId(project), n => n with { Collapsed = false, Expandable = false });
        if (projects.Count < 2) builder.Notes.Add("Only one project is readable or selected: there are no cross-project relations to show.");
        builder.Notes.Add("Projects connect only through configured project links and relations the linker resolved across them; entities with equal names in different projects are not merged.");
        if (expanded.Count > 0) builder.FocusId = ProjectNodeId(expanded.Order(StringComparer.Ordinal).First());
        return builder.Build(context);
    }

    private static ExplorerNode EntityPlaceholder(string id, string project, string key) => new()
    {
        Id = id, Kind = KindOfKey(key), Category = ExplorerCategories.Entity, Label = LabelOfKey(key), Key = key, ProjectId = project, Parent = ProjectNodeId(project),
    };

    private static void Track(Dictionary<string, HashSet<string>> keys, string project, string key)
    {
        if (!keys.TryGetValue(project, out var set)) keys[project] = set = new HashSet<string>(StringComparer.Ordinal);
        set.Add(key);
    }

    private static string LinkKind(ProjectLinkKind kind) => kind switch
    {
        ProjectLinkKind.SharesDatabase => "shares_database",
        ProjectLinkKind.Related => "related",
        _ => "depends_on_project",
    };
}
