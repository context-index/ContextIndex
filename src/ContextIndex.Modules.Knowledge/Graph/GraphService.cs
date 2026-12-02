// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Knowledge.Graph;

/// <summary>
/// Knowledge-graph queries over indexed, source-backed relations: entity lookup, direct relationships,
/// multi-level dependency tracing (downstream/upstream) and impact analysis. By default only verified and
/// documented relations are used; inferred ones require an explicit opt-in and are always labeled.
/// </summary>
public sealed class GraphService(
    IKnowledgeIndexReader reader,
    ProjectScopeService projectScope,
    ISettingsStore settingsStore,
    IUsageRecorder usage,
    IProjectsDb projectsDb)
{
    private static readonly string[] KindOrder =
    [
        EntityKinds.Application, EntityKinds.Feature, EntityKinds.Service, EntityKinds.Module, EntityKinds.Endpoint,
        EntityKinds.Class, EntityKinds.Interface, EntityKinds.Record, EntityKinds.Struct, EntityKinds.Enum, EntityKinds.Widget,
        EntityKinds.Mixin, EntityKinds.Extension, EntityKinds.Method, EntityKinds.Constructor, EntityKinds.Property, EntityKinds.Function,
        EntityKinds.Library, EntityKinds.Table, EntityKinds.View, EntityKinds.Trigger, EntityKinds.Procedure, EntityKinds.SqlFunction,
        EntityKinds.Index, EntityKinds.Column, EntityKinds.ForeignKey, EntityKinds.DiagramNode, EntityKinds.Diagram,
        EntityKinds.Section, EntityKinds.Document,
    ];

    public async Task<(IReadOnlyList<EntitySummary> Items, bool HasMore)> FindEntitiesAsync(AccessScope scope, EntitySearchRequest request, CancellationToken cancellationToken)
    {
        var projects = await projectScope.ResolveAsync(scope, request.Projects, false, cancellationToken);
        if (projects.Count == 0) return ([], false);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var page = Math.Max(1, request.Page);
        var name = request.Name?.Trim();
        var records = await reader.FindEntitiesAsync(new EntityQuery
        {
            ProjectIds = projects,
            ExactName = request.Exact ? name : null,
            NameContains = request.Exact || string.IsNullOrEmpty(name) ? null : name,
            // A plain name matches names only (the name index); a qualified one (Collections.Generic.Dictionary, sales.orders,
            // table:sales.orders) also keys, which hold the container path.
            NameContainsMatchesKeys = name is not null && IsQualified(name),
            RankByName = !string.IsNullOrEmpty(name),
            Kinds = request.Kinds is { Count: > 0 } k ? k.Select(x => x.ToLowerInvariant()).ToList() : null,
            Evidence = EvidenceFilter.Create(request.Branch, request.ApprovedOnly, request.CommittedOnly),
            Offset = 0,
            Limit = Math.Min(2000, page * pageSize * 4 + 50),
        }, cancellationToken);
        var summaries = Rank(records, name);
        var items = summaries.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return (items, summaries.Count > page * pageSize);
    }

    /// <summary>A name with a qualifier: a dot, colon or slash between its parts (namespace, schema, key prefix, path).</summary>
    internal static bool IsQualified(string name) => name.Trim().AsSpan().IndexOfAny(".:/\\") > 0;

    /// <summary>
    /// The order of found entities (general signals only, no repository-specific paths):
    /// <list type="number">
    /// <item>how the name matches: the same name, a name starting with the query, containing it, a key-only match;</item>
    /// <item>definitions of named things (types, modules, services, endpoints, tables) before members, documentation structure last;</item>
    /// <item>the exact spelling (<c>Span</c> before a field <c>span</c>);</item>
    /// <item>where the primary definition is: implementation before generated code, reference-assembly sources, samples, tests
    /// (<see cref="Search.SourceFileRoles"/>);</item>
    /// <item>visibility (public API before internal and private members), certainty, the shorter name, the kind order, name and key.</item>
    /// </list>
    /// </summary>
    internal static List<EntitySummary> Rank(IReadOnlyList<EntityRecord> records, string? name)
    {
        var primary = records.GroupBy(r => r.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => Mapping.DefinitionOrder(g).First(), StringComparer.Ordinal);
        var term = name ?? "";
        return Mapping.Summarize(records)
            .Select(s => (Summary: s, Record: primary[s.Key]))
            .OrderBy(x => term.Length == 0 ? 0 : EntityNameRanking.MatchTier(x.Summary.Name, term))
            .ThenBy(x => EntityNameRanking.KindTier(x.Summary.Kind))
            .ThenBy(x => string.Equals(x.Summary.Name, term, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => Search.SourceFileRoles.Classify(x.Record.DocumentPath))
            .ThenBy(x => VisibilityRank(x.Record.PropertiesJson))
            .ThenBy(x => x.Record.Certainty)
            .ThenBy(x => x.Summary.Name.Length)
            .ThenBy(x => KindRank(x.Summary.Kind)).ThenBy(x => x.Summary.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Summary.Key, StringComparer.Ordinal)
            .Select(x => x.Summary)
            .ToList();
    }

    /// <summary>0 public or protected (API surface), 1 unknown (languages without modifiers), 2 internal, 3 private.</summary>
    internal static int VisibilityRank(string? propertiesJson)
    {
        var accessibility = Mapping.Properties(propertiesJson)?.GetValueOrDefault("accessibility")?.Trim().ToLowerInvariant();
        return accessibility switch
        {
            null or "" => 1,
            "public" or "protected" or "protected internal" or "export" or "exported" or "open" => 0,
            "internal" or "fileprivate" or "file" or "package" => 2,
            _ when accessibility.StartsWith("private", StringComparison.Ordinal) => 3,
            _ => 1,
        };
    }

    public Task<EntityDetails> GetEntityAsync(AccessScope scope, string keyOrName, IReadOnlyList<string>? projectFilter,
        bool includeInferred, int limit, CancellationToken cancellationToken) =>
        GetEntityAsync(scope, keyOrName, projectFilter, new GraphFilter { IncludeInferred = includeInferred }, limit, cancellationToken);

    public async Task<EntityDetails> GetEntityAsync(AccessScope scope, string keyOrName, IReadOnlyList<string>? projectFilter,
        GraphFilter filter, int limit, CancellationToken cancellationToken)
    {
        var projects = await projectScope.ResolveAsync(scope, projectFilter, false, cancellationToken);
        var evidence = GraphFilters.Evidence(filter);
        var (key, records) = await new EntityResolution(reader, evidence).ResolveAsync(projects, keyOrName, null, cancellationToken);
        limit = Math.Clamp(limit, 1, 500);
        var certainty = GraphFilters.MaxCertainty(filter);
        // With inferred relationships, unresolved references (unknown certainty) are shown as well.
        var maxCertainty = certainty >= Certainty.Inferred ? Certainty.Unknown : certainty;
        var relations = await RelationsAsync(scope, new RelationQuery
        {
            ProjectIds = projects, Keys = [key], Direction = RelationDirection.Both, MaxCertainty = maxCertainty, Evidence = evidence, Limit = limit * 4 + 50,
        }, cancellationToken);
        var labels = new GraphFilters.EvidenceIndex();
        labels.AddRange(relations);
        var definitionProjects = records.Select(r => r.ProjectId).ToHashSet(StringComparer.Ordinal);
        var outgoing = relations.Where(r => r.FromKey == key && r.Kind != RelationKinds.Contains).ToList();
        var incoming = relations.Where(r => r.TargetKey == key && r.Kind != RelationKinds.Contains &&
            (r.TargetProjectId is null ? r.FromKey != key : r.ResolvedProjectId is { } target && definitionProjects.Contains(target))).ToList();
        var childKeys = relations.Where(r => r.FromKey == key && r.Kind == RelationKinds.Contains).Select(r => r.TargetKey).Distinct().Take(200).ToList();
        var names = await NamesAsync(projects, outgoing.Where(r => r.TargetProjectId is null).Select(r => r.TargetKey)
            .Concat(incoming.Where(r => r.TargetProjectId is null).Select(r => r.FromKey)).Concat(childKeys), cancellationToken);
        var explicitNames = new Dictionary<string, Dictionary<string, (string Name, string Kind)>>(StringComparer.Ordinal);
        var explicitEndpoints = outgoing.Where(r => r.TargetProjectId is not null && r.ResolvedProjectId is not null)
            .Select(r => (Project: r.ResolvedProjectId!, Key: r.TargetKey))
            .Concat(incoming.Where(r => r.TargetProjectId is not null).Select(r => (Project: r.ProjectId, Key: r.FromKey)));
        foreach (var group in explicitEndpoints.GroupBy(r => r.Project, StringComparer.Ordinal))
            explicitNames.Add(group.Key, await NamesAsync([group.Key], group.Select(r => r.Key), cancellationToken));
        var noNames = new Dictionary<string, (string Name, string Kind)>(StringComparer.Ordinal);
        var children = childKeys.Count == 0 ? [] : Mapping.Summarize(await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Keys = childKeys, Evidence = evidence, Limit = 1000 }, cancellationToken))
            .OrderBy(c => c.PrimaryLocation.StartLine).ToList();
        var summary = Mapping.Summarize(records).First();
        var notes = new List<string>();
        if (certainty < Certainty.Inferred) notes.Add("Inferred relationships are excluded; set includeInferred=true (or minimumCertainty=inferred) to see potential relationships.");
        if (certainty == Certainty.Verified) notes.Add("Only verified relationships are included (minimumCertainty=verified); documented ones are excluded.");
        notes.AddRange(GraphFilters.Notes(evidence));
        if (summary.UncommittedOnly) notes.Add("This entity is only defined in files with uncommitted local changes.");
        var uncommittedRelations = outgoing.Concat(incoming).Count(r => labels.Labels(r).UncommittedOnly);
        if (uncommittedRelations > 0)
            notes.Add($"{uncommittedRelations} relationship(s) are backed only by uncommitted local changes (uncommittedOnly); set committedOnly=true to exclude them.");
        var unresolved = outgoing.Count(r => r.ResolvedKey is null && r.Resolution is "unresolved" or "ambiguous");
        if (unresolved > 0) notes.Add($"{unresolved} outgoing reference(s) could not be resolved to an indexed entity.");
        usage.Record(new UsageEvent { Channel = scope.Channel, Operation = "get_entity", UserId = scope.UserId, ResultCount = 1 });
        return new EntityDetails
        {
            Entity = summary,
            Definitions = records.OrderBy(r => r.Certainty).Take(50).Select(Mapping.Definition).ToList(),
            Outgoing = outgoing.OrderBy(r => r.Certainty).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.TargetKey, StringComparer.Ordinal)
                .Take(limit).Select(r => Item(r, "outgoing", r.TargetKey,
                    r.TargetProjectId is null ? names : r.ResolvedProjectId is { } target ? explicitNames[target] : noNames, labels)).ToList(),
            Incoming = incoming.OrderBy(r => r.Certainty).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.FromKey, StringComparer.Ordinal)
                .Take(limit).Select(r => Item(r, "incoming", r.FromKey,
                    r.TargetProjectId is null ? names : explicitNames[r.ProjectId], labels)).ToList(),
            Children = children,
            Truncated = outgoing.Count > limit || incoming.Count > limit,
            Notes = notes,
        };
    }

    public async Task<GraphResult> TraceAsync(AccessScope scope, TraceRequest request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var settings = await settingsStore.GetAsync(cancellationToken);
        var projects = await projectScope.ResolveAsync(scope, request.Projects, false, cancellationToken);
        var filter = request.ToFilter();
        var certainty = GraphFilters.MaxCertainty(filter);
        var evidence = GraphFilters.Evidence(filter);
        var (key, records) = await new EntityResolution(reader, evidence).ResolveAsync(projects, request.Key, null, cancellationToken);
        var depth = Math.Clamp(request.Depth ?? settings.GraphDefaultDepth, 1, settings.GraphMaxDepth);
        var maxNodes = Math.Clamp(request.MaxNodes ?? settings.GraphDefaultNodeLimit, 1, settings.GraphMaxNodeLimit);
        var kinds = request.RelationKinds is { Count: > 0 } k ? new HashSet<string>(k.Select(x => x.ToLowerInvariant()), StringComparer.Ordinal) : null;
        var traversal = await TraverseAsync(scope, projects, [key], request.Direction, depth, kinds, certainty, evidence, request.IncludeUnresolved, maxNodes, cancellationToken);
        var nodes = await BuildNodesAsync(projects, traversal, evidence, cancellationToken);
        var root = nodes.First(n => n.Key == key);
        var edges = traversal.Edges.Select(e => ToEdge(e.Relation, e.From, e.To, traversal.Labels)).ToList();
        usage.Record(new UsageEvent { Channel = scope.Channel, Operation = "trace_dependencies", UserId = scope.UserId, DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = nodes.Count });
        return new GraphResult
        {
            Root = root,
            Direction = request.Direction.ToString().ToLowerInvariant(),
            Depth = depth,
            Nodes = nodes,
            Edges = edges,
            Cycles = traversal.Cycles,
            UnresolvedEdges = traversal.Unresolved.Take(100).Select(r => ToEdge(r, r.FromKey, r.ToKey, traversal.Labels)).ToList(),
            Completeness = Completeness(traversal, certainty, evidence, edges),
            IncludedCertainty = GraphFilters.IncludedCertainty(certainty),
        };
    }

    public async Task<ImpactReport> AnalyzeImpactAsync(AccessScope scope, ImpactRequest request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var settings = await settingsStore.GetAsync(cancellationToken);
        var projects = await projectScope.ResolveAsync(scope, request.Projects, false, cancellationToken);
        var filter = request.ToFilter();
        var maxCertainty = GraphFilters.MaxCertainty(filter);
        var evidence = GraphFilters.Evidence(filter);
        var (key, _) = await new EntityResolution(reader, evidence).ResolveAsync(projects, request.Key, null, cancellationToken);
        var depth = Math.Clamp(request.Depth ?? settings.GraphDefaultDepth, 1, settings.GraphMaxDepth);
        var maxNodes = Math.Clamp(request.MaxNodes ?? settings.GraphDefaultNodeLimit, 1, settings.GraphMaxNodeLimit);

        // A change to an entity also changes its parts (table → columns, class → members).
        var partRelations = await RelationsAsync(scope, new RelationQuery
        {
            ProjectIds = projects, Keys = [key], Direction = RelationDirection.Outgoing, Kinds = [RelationKinds.Contains],
            MaxCertainty = Certainty.Documented, Evidence = evidence, Limit = 500,
        }, cancellationToken);
        var parts = partRelations.Select(r => r.TargetKey).Where(p => p != key).Distinct(StringComparer.Ordinal).Take(300).ToList();
        var starts = new List<string> { key };
        starts.AddRange(parts);

        var dependencyKinds = new HashSet<string>(RelationKinds.DependencyKinds, StringComparer.Ordinal);
        var traversal = await TraverseAsync(scope, projects, starts, TraversalDirection.Upstream, depth, dependencyKinds, maxCertainty, evidence,
            includeUnresolved: false, maxNodes + starts.Count, cancellationToken);

        // Roll affected members up to their containing types/modules (a changed method affects its class).
        var affectedKeys = traversal.Nodes.Keys.Where(k => !starts.Contains(k)).ToList();
        var memberKeys = affectedKeys.Where(k => EntityKey.KindPrefix(k) is "method" or "constructor" or "property" or "field" or "function" or "column" or "section").ToList();
        var containers = new List<(RelationRecord Relation, string Member)>();
        foreach (var batch in memberKeys.Chunk(400))
        {
            var rel = await RelationsAsync(scope, new RelationQuery
            {
                ProjectIds = projects, Keys = batch, Direction = RelationDirection.Incoming, Kinds = [RelationKinds.Contains],
                MaxCertainty = Certainty.Documented, Evidence = evidence, Limit = 4000,
            }, cancellationToken);
            foreach (var r in rel.Where(r => !EntityKey.KindPrefix(r.FromKey).Equals("document", StringComparison.Ordinal)))
                containers.Add((r, r.TargetKey));
        }
        foreach (var (relation, member) in containers)
        {
            if (traversal.Nodes.ContainsKey(relation.FromKey) || traversal.Nodes.Count >= maxNodes + starts.Count) continue;
            var memberState = traversal.Nodes[member];
            traversal.Nodes[relation.FromKey] = new NodeState(memberState.Distance, member, relation);
            traversal.Labels.Add(relation);
        }

        // References that might point at the target but could not be resolved make the analysis incomplete.
        var variants = EntityResolution.ReferenceVariants(key).Concat(parts.SelectMany(EntityResolution.ReferenceVariants)).Distinct().Take(400).ToList();
        var possible = await RelationsAsync(scope, new RelationQuery
        {
            ProjectIds = projects, Keys = variants, Direction = RelationDirection.Incoming, MaxCertainty = Certainty.Unknown, Evidence = evidence, Limit = 2000,
        }, cancellationToken);
        var unresolvedReferences = possible.Where(r => r.ResolvedKey is null && r.Resolution is "ambiguous" or "unresolved").ToList();
        traversal.Unresolved.AddRange(unresolvedReferences);
        traversal.Ambiguous += unresolvedReferences.Count(r => r.Resolution == "ambiguous");

        var nodes = await BuildNodesAsync(projects, traversal, evidence, cancellationToken);
        var byKey = nodes.ToDictionary(n => n.Key, StringComparer.Ordinal);
        var items = new List<ImpactItem>();
        foreach (var (nodeKey, state) in traversal.Nodes)
        {
            if (starts.Contains(nodeKey) || !byKey.TryGetValue(nodeKey, out var node)) continue;
            var path = PathToTarget(nodeKey, traversal);
            var certainty = path.Count == 0 ? Certainty.Verified
                : path.Select(p => p.Relation.Kind == RelationKinds.Contains ? Certainty.Verified : p.Relation.Certainty).Aggregate(CertaintyExtensions.Weakest);
            var pathEdges = path.Select(p => ToEdge(p.Relation, p.From, p.To, traversal.Labels)).ToList();
            items.Add(new ImpactItem
            {
                Entity = node, Distance = state.Distance, PathCertainty = certainty.ToWire(),
                PathUncommitted = pathEdges.Any(e => e.UncommittedOnly),
                Explanation = Explain(path, byKey),
                Path = pathEdges,
            });
        }
        var groups = items.GroupBy(i => i.Entity.Kind, StringComparer.Ordinal)
            .OrderBy(g => KindRank(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new ImpactGroup(g.Key, g.Count(), g.OrderBy(i => i.Distance).ThenBy(i => i.Entity.Name, StringComparer.OrdinalIgnoreCase).ToList()))
            .ToList();
        var affectedProjects = items.SelectMany(i => i.Entity.Projects).Concat(byKey[key].Projects).Distinct(StringComparer.Ordinal).OrderBy(p => p).ToList();

        var allEdges = traversal.Edges.Select(e => ToEdge(e.Relation, e.From, e.To, traversal.Labels)).ToList();
        var completeness = Completeness(traversal, maxCertainty, evidence, allEdges);
        var notes = completeness.Notes.ToList();
        var uncommittedItems = items.Count(i => i.PathUncommitted);
        if (uncommittedItems > 0)
            notes.Add($"{uncommittedItems} affected entit(y/ies) depend on the target only through uncommitted local changes (pathUncommitted).");
        var emptyProjects = await EmptyProjectsAsync(projects, cancellationToken);
        if (emptyProjects.Count > 0) notes.Add($"Not indexed (no documents): {string.Join(", ", emptyProjects)}.");
        completeness = completeness with { Notes = notes };

        string? mermaid = null;
        if (request.IncludeDiagram)
            mermaid = MermaidRenderer.Render(nodes, allEdges, key);
        usage.Record(new UsageEvent { Channel = scope.Channel, Operation = "analyze_impact", UserId = scope.UserId, DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = items.Count });
        return new ImpactReport
        {
            Target = byKey[key],
            IncludedParts = parts.Where(byKey.ContainsKey).Select(p => byKey[p]).ToList(),
            AffectedProjects = affectedProjects,
            Groups = groups,
            UnresolvedEdges = traversal.Unresolved.Take(100).Select(r => ToEdge(r, r.FromKey, r.ToKey, traversal.Labels)).ToList(),
            Cycles = traversal.Cycles,
            Completeness = completeness,
            IncludedCertainty = GraphFilters.IncludedCertainty(maxCertainty),
            Mermaid = mermaid,
        };
    }

    public async Task<string> RenderMermaidAsync(AccessScope scope, TraceRequest request, CancellationToken cancellationToken)
    {
        var result = await TraceAsync(scope, request, cancellationToken);
        return MermaidRenderer.Render(result.Nodes, result.Edges, result.Root.Key);
    }

    // ------------------------------------------------------------------ traversal

    internal sealed record NodeState(int Distance, string? Parent, RelationRecord? ParentRelation, string? ProjectId = null);

    internal sealed class Traversal
    {
        public Dictionary<string, NodeState> Nodes { get; } = new(StringComparer.Ordinal);
        public List<(RelationRecord Relation, string From, string To)> Edges { get; } = [];
        public List<RelationRecord> Unresolved { get; } = [];
        public List<IReadOnlyList<string>> Cycles { get; } = [];
        public int ExcludedInferred { get; set; }
        /// <summary>Documented relations excluded because only verified ones were requested.</summary>
        public int ExcludedDocumented { get; set; }
        /// <summary>Provenance of every relation the traversal used (for uncommittedOnly/localOnly labels).</summary>
        public GraphFilters.EvidenceIndex Labels { get; } = new();
        public int Ambiguous { get; set; }
        public bool Truncated { get; set; }
        public bool DepthLimitReached { get; set; }
    }

    /// <summary>Relations with links into unreadable projects redacted (see <see cref="RelationVisibility"/>).</summary>
    private async Task<IReadOnlyList<RelationRecord>> RelationsAsync(AccessScope scope, RelationQuery query, CancellationToken cancellationToken) =>
        RelationVisibility.Redact(await reader.GetRelationsAsync(query, cancellationToken), scope);

    private async Task<Traversal> TraverseAsync(AccessScope scope, IReadOnlyList<string> projects, IReadOnlyList<string> startKeys, TraversalDirection direction,
        int depth, HashSet<string>? kinds, Certainty maxCertainty, EvidenceFilter? evidence, bool includeUnresolved, int maxNodes, CancellationToken cancellationToken)
    {
        var traversal = new Traversal();
        foreach (var start in startKeys) traversal.Nodes.TryAdd(start, new NodeState(0, null, null));
        var seenEdges = new HashSet<long>();
        var frontier = startKeys.Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var queryDirection = direction switch
        {
            TraversalDirection.Downstream => RelationDirection.Outgoing,
            TraversalDirection.Upstream => RelationDirection.Incoming,
            _ => RelationDirection.Both,
        };
        for (var level = 1; level <= depth && frontier.Count > 0; level++)
        {
            var next = new List<string>();
            foreach (var batch in frontier.Chunk(400))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var batchSet = new HashSet<string>(batch, StringComparer.Ordinal);
                var relations = await RelationsAsync(scope, new RelationQuery
                {
                    ProjectIds = projects, Keys = batch, Direction = queryDirection, MaxCertainty = Certainty.Unknown, Evidence = evidence, Limit = 10000,
                }, cancellationToken);
                traversal.Labels.AddRange(relations);
                foreach (var relation in relations.OrderBy(r => r.FromKey, StringComparer.Ordinal).ThenBy(r => r.Kind, StringComparer.Ordinal)
                             .ThenBy(r => r.TargetKey, StringComparer.Ordinal).ThenBy(r => r.Id))
                {
                    if (kinds is not null ? !kinds.Contains(relation.Kind) : relation.Kind == RelationKinds.Contains) continue;
                    if (relation.Certainty > maxCertainty)
                    {
                        if (relation.Certainty == Certainty.Inferred) traversal.ExcludedInferred++;
                        else if (relation.Certainty == Certainty.Documented) traversal.ExcludedDocumented++;
                        if (!(includeUnresolved && relation.Certainty == Certainty.Unknown)) continue;
                    }
                    var pairs = new List<(string Current, string Neighbor, bool Downstream)>(2);
                    if (queryDirection is RelationDirection.Outgoing or RelationDirection.Both && batchSet.Contains(relation.FromKey)
                        && (traversal.Nodes[relation.FromKey].ProjectId is not { } fromProject || fromProject == relation.ProjectId))
                        pairs.Add((relation.FromKey, relation.TargetKey, true));
                    if (queryDirection is RelationDirection.Incoming or RelationDirection.Both && batchSet.Contains(relation.TargetKey)
                        && (relation.TargetProjectId is null || relation.ResolvedKey is not null && projects.Contains(relation.ResolvedProjectId!))
                        && (traversal.Nodes[relation.TargetKey].ProjectId is not { } toProject || toProject == (relation.ResolvedProjectId ?? relation.ProjectId)))
                        pairs.Add((relation.TargetKey, relation.FromKey, false));
                    foreach (var (current, neighbor, downstream) in pairs)
                    {
                        if (string.Equals(current, neighbor, StringComparison.Ordinal))
                        {
                            // The wire graph groups nodes by key. A homonymous cross-project edge still carries its target project.
                            if (relation.TargetProjectId is not null && relation.ResolvedKey is not null && seenEdges.Add(relation.Id * 2))
                                traversal.Edges.Add((relation, current, neighbor));
                            continue;
                        }
                        if (downstream && relation.ResolvedKey is null && relation.Resolution is "unresolved" or "ambiguous" or "pending")
                        {
                            if (relation.Resolution == "ambiguous") traversal.Ambiguous++;
                            traversal.Unresolved.Add(relation);
                            if (!includeUnresolved || relation.TargetProjectId is not null) continue;
                        }
                        if (downstream && relation.Resolution == "external" && relation.ResolvedKey is null && !includeUnresolved) continue;
                        if (!traversal.Nodes.ContainsKey(neighbor))
                        {
                            if (traversal.Nodes.Count >= maxNodes) { traversal.Truncated = true; continue; }
                            var neighborProject = relation.TargetProjectId is null ? null : downstream ? relation.ResolvedProjectId : relation.ProjectId;
                            traversal.Nodes[neighbor] = new NodeState(level, current, relation, neighborProject);
                            next.Add(neighbor);
                        }
                        else if (traversal.Nodes[neighbor] is { ProjectId: { } pinned, Parent: not null } existing
                            && (relation.TargetProjectId is null || pinned != (downstream ? relation.ResolvedProjectId : relation.ProjectId)))
                        {
                            traversal.Nodes[neighbor] = existing with { ProjectId = null };
                            next.Add(neighbor);
                        }
                        else if (IsAncestor(traversal, neighbor, current) && traversal.Cycles.Count < 20)
                        {
                            traversal.Cycles.Add(CyclePath(traversal, neighbor, current));
                        }
                        if (seenEdges.Add(relation.Id * 2 + (downstream ? 0 : 1)))
                            traversal.Edges.Add(downstream ? (relation, current, neighbor) : (relation, neighbor, current));
                    }
                }
            }
            frontier = next.Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
            if (level == depth && frontier.Count > 0) traversal.DepthLimitReached = true;
        }
        traversal.Edges.RemoveAll(e => !traversal.Nodes.ContainsKey(e.From) || !traversal.Nodes.ContainsKey(e.To));
        return traversal;
    }

    private static bool IsAncestor(Traversal traversal, string candidate, string node)
    {
        var guard = 0;
        for (var current = node; current is not null && guard++ < 64; current = traversal.Nodes.TryGetValue(current, out var s) ? s.Parent : null)
            if (string.Equals(current, candidate, StringComparison.Ordinal)) return true;
        return false;
    }

    private static IReadOnlyList<string> CyclePath(Traversal traversal, string ancestor, string node)
    {
        var path = new List<string>();
        var guard = 0;
        for (var current = node; current is not null && guard++ < 64; current = traversal.Nodes[current].Parent)
        {
            path.Add(current);
            if (string.Equals(current, ancestor, StringComparison.Ordinal)) break;
        }
        path.Reverse();
        path.Add(ancestor);
        return path;
    }

    private static List<(RelationRecord Relation, string From, string To)> PathToTarget(string key, Traversal traversal)
    {
        var path = new List<(RelationRecord, string, string)>();
        var guard = 0;
        var current = key;
        while (guard++ < 64 && traversal.Nodes.TryGetValue(current, out var state) && state.Parent is not null && state.ParentRelation is not null)
        {
            var relation = state.ParentRelation;
            // Edge direction as stored: dependent (from) → dependency (to).
            var from = string.Equals(relation.FromKey, current, StringComparison.Ordinal) ? current : relation.FromKey;
            var to = string.Equals(from, current, StringComparison.Ordinal) ? state.Parent : current;
            path.Add((relation, from, to));
            current = state.Parent;
        }
        return path;
    }

    private static string Explain(List<(RelationRecord Relation, string From, string To)> path, IReadOnlyDictionary<string, GraphNode> nodes)
    {
        if (path.Count == 0) return "";
        string Name(string key) => nodes.TryGetValue(key, out var n) ? $"{n.Kind} {n.Name}" : key;
        var parts = path.Select(p => $"{Name(p.From)} —{p.Relation.Kind} ({p.Relation.Certainty.ToWire()})→ {Name(p.To)}");
        return string.Join("; ", parts);
    }

    private async Task<List<GraphNode>> BuildNodesAsync(IReadOnlyList<string> projects, Traversal traversal, EvidenceFilter? evidence, CancellationToken cancellationToken)
    {
        var keys = traversal.Nodes.Keys.ToList();
        var records = new List<EntityRecord>();
        // Key-based graph results can group a key shared by several projects. If traversal reached it only through
        // an explicit endpoint, keep its entity details in that project's scope.
        foreach (var group in keys.GroupBy(key => traversal.Nodes[key].ProjectId, StringComparer.Ordinal))
        foreach (var batch in group.Chunk(400))
        {
            var nodeProjects = group.Key is { } project ? new[] { project } : projects;
            records.AddRange(await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = nodeProjects, Keys = batch, Evidence = evidence, Limit = 20000 }, cancellationToken));
        }
        var summaries = Mapping.Summarize(records).ToDictionary(s => s.Key, StringComparer.Ordinal);
        // Entities reached through passing relations whose own definitions are all filtered out keep their name and kind,
        // but no (filtered-out) location.
        var hidden = new Dictionary<string, EntitySummary>(StringComparer.Ordinal);
        var missing = evidence is null ? [] : keys.Where(k => !summaries.ContainsKey(k)).ToList();
        foreach (var group in missing.GroupBy(key => traversal.Nodes[key].ProjectId, StringComparer.Ordinal))
        foreach (var batch in group.Chunk(400))
        {
            var nodeProjects = group.Key is { } project ? new[] { project } : projects;
            foreach (var s in Mapping.Summarize(await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = nodeProjects, Keys = batch, Limit = 20000 }, cancellationToken)))
                hidden[s.Key] = s;
        }
        var projectNames = await projectsDb.Projects.AsNoTracking().Where(p => projects.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var nodes = new List<GraphNode>(keys.Count);
        foreach (var key in keys)
        {
            var state = traversal.Nodes[key];
            if (summaries.TryGetValue(key, out var s))
            {
                nodes.Add(new GraphNode
                {
                    Key = key, Kind = s.Kind, Name = s.Name, Projects = s.Projects, Distance = state.Distance, Location = s.PrimaryLocation,
                    UncommittedOnly = s.UncommittedOnly, LocalOnly = s.LocalOnly,
                });
            }
            else if (hidden.TryGetValue(key, out var h))
            {
                nodes.Add(new GraphNode { Key = key, Kind = h.Kind, Name = h.Name, Projects = h.Projects, Distance = state.Distance });
            }
            else if (key.StartsWith("application:", StringComparison.Ordinal) && projectNames.TryGetValue(key["application:".Length..], out var projectName))
            {
                nodes.Add(new GraphNode { Key = key, Kind = EntityKinds.Application, Name = projectName, Projects = [key["application:".Length..]], Distance = state.Distance });
            }
            else
            {
                nodes.Add(new GraphNode { Key = key, Kind = EntityKey.KindPrefix(key), Name = EntityKey.ShortName(key), Distance = state.Distance, Resolved = false });
            }
        }
        return nodes.OrderBy(n => n.Distance).ThenBy(n => KindRank(n.Kind)).ThenBy(n => n.Key, StringComparer.Ordinal).ToList();
    }

    private async Task<Dictionary<string, (string Name, string Kind)>> NamesAsync(IReadOnlyList<string> projects, IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        var distinct = keys.Distinct(StringComparer.Ordinal).Take(2000).ToList();
        var result = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (var batch in distinct.Chunk(400))
        {
            var records = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Keys = batch, Limit = 5000 }, cancellationToken);
            foreach (var r in records.OrderBy(r => r.Certainty)) result.TryAdd(r.Key, (r.Name, r.Kind));
        }
        return result;
    }

    internal static RelationshipItem Item(RelationRecord r, string direction, string otherKey, IReadOnlyDictionary<string, (string Name, string Kind)> names,
        GraphFilters.EvidenceIndex labels)
    {
        var (uncommittedOnly, localOnly) = labels.Labels(r);
        return new RelationshipItem
        {
            Kind = r.Kind, Direction = direction, OtherKey = otherKey,
            OtherName = names.TryGetValue(otherKey, out var n) ? n.Name : null, OtherKind = names.TryGetValue(otherKey, out var k) ? k.Kind : EntityKey.KindPrefix(otherKey),
            Certainty = r.Certainty.ToWire(), Resolution = r.Resolution, Evidence = Mapping.Evidence(r), Description = r.Description,
            CrossProject = r.ResolvedProjectId is not null && r.ResolvedProjectId != r.ProjectId,
            OtherProjectId = r.TargetProjectId is null ? null : direction == "incoming" ? r.ProjectId : r.ResolvedProjectId,
            UncommittedOnly = uncommittedOnly, LocalOnly = localOnly,
        };
    }

    internal static GraphEdge ToEdge(RelationRecord r, string from, string to, GraphFilters.EvidenceIndex labels)
    {
        var (uncommittedOnly, localOnly) = labels.Labels(r);
        return new GraphEdge
        {
            From = from, To = to, Kind = r.Kind, Certainty = r.Certainty.ToWire(), Resolution = r.Resolution, Evidence = Mapping.Evidence(r),
            CrossProject = r.ResolvedProjectId is not null && r.ResolvedProjectId != r.ProjectId,
            TargetProjectId = r.TargetProjectId is null ? null : r.ResolvedProjectId,
            UncommittedOnly = uncommittedOnly, LocalOnly = localOnly,
        };
    }

    private static GraphCompleteness Completeness(Traversal traversal, Certainty maxCertainty, EvidenceFilter? evidence, IReadOnlyList<GraphEdge> edges)
    {
        var includeInferred = maxCertainty >= Certainty.Inferred;
        var notes = new List<string>();
        if (traversal.Truncated) notes.Add("The node limit was reached; the result is truncated.");
        if (traversal.DepthLimitReached) notes.Add("The depth limit was reached; more distant dependencies may exist.");
        if (traversal.Unresolved.Count > 0) notes.Add($"{traversal.Unresolved.Count} reference(s) could not be resolved to an indexed entity.");
        if (!includeInferred && traversal.ExcludedInferred > 0)
            notes.Add($"{traversal.ExcludedInferred} inferred (potential) relationship(s) were excluded; set includeInferred=true (or minimumCertainty=inferred) to review them.");
        if (maxCertainty == Certainty.Verified && traversal.ExcludedDocumented > 0)
            notes.Add($"{traversal.ExcludedDocumented} documented relationship(s) were excluded (minimumCertainty=verified).");
        notes.AddRange(GraphFilters.Notes(evidence));
        var uncommitted = edges.Where(e => e.UncommittedOnly).Select(e => (e.From, e.Kind, e.To)).Distinct().Count();
        if (uncommitted > 0)
            notes.Add($"{uncommitted} relationship(s) are backed only by uncommitted local changes (uncommittedOnly); set committedOnly=true to exclude them.");
        if (traversal.Cycles.Count > 0) notes.Add($"{traversal.Cycles.Count} dependency cycle(s) detected.");
        return new GraphCompleteness
        {
            Truncated = traversal.Truncated, UnresolvedReferences = traversal.Unresolved.Count, AmbiguousReferences = traversal.Ambiguous,
            ExcludedInferredEdges = includeInferred ? 0 : traversal.ExcludedInferred, CyclesDetected = traversal.Cycles.Count > 0, Notes = notes,
        };
    }

    private async Task<List<string>> EmptyProjectsAsync(IReadOnlyList<string> projects, CancellationToken cancellationToken)
    {
        var stats = await reader.GetStatisticsAsync(projects, cancellationToken);
        var withDocs = stats.Where(s => s.Documents > 0).Select(s => s.ProjectId).ToHashSet(StringComparer.Ordinal);
        return projects.Where(p => !withDocs.Contains(p)).ToList();
    }

    private static int KindRank(string kind)
    {
        var idx = Array.IndexOf(KindOrder, kind);
        return idx < 0 ? KindOrder.Length : idx;
    }
}
