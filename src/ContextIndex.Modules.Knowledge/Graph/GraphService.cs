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

    private readonly EntityResolution resolution = new(reader);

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
            Kinds = request.Kinds is { Count: > 0 } k ? k.Select(x => x.ToLowerInvariant()).ToList() : null,
            Offset = 0,
            Limit = Math.Min(2000, page * pageSize * 4 + 50),
        }, cancellationToken);
        var summaries = Mapping.Summarize(records)
            .OrderBy(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(s => KindRank(s.Kind)).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Key, StringComparer.Ordinal)
            .ToList();
        var items = summaries.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return (items, summaries.Count > page * pageSize);
    }

    public async Task<EntityDetails> GetEntityAsync(AccessScope scope, string keyOrName, IReadOnlyList<string>? projectFilter,
        bool includeInferred, int limit, CancellationToken cancellationToken)
    {
        var projects = await projectScope.ResolveAsync(scope, projectFilter, false, cancellationToken);
        var (key, records) = await resolution.ResolveAsync(projects, keyOrName, null, cancellationToken);
        limit = Math.Clamp(limit, 1, 500);
        var maxCertainty = includeInferred ? Certainty.Unknown : Certainty.Documented;
        var relations = await RelationsAsync(scope, new RelationQuery
        {
            ProjectIds = projects, Keys = [key], Direction = RelationDirection.Both, MaxCertainty = maxCertainty, Limit = limit * 4 + 50,
        }, cancellationToken);
        var outgoing = relations.Where(r => r.FromKey == key && r.Kind != RelationKinds.Contains).ToList();
        var incoming = relations.Where(r => r.TargetKey == key && r.FromKey != key && r.Kind != RelationKinds.Contains).ToList();
        var childKeys = relations.Where(r => r.FromKey == key && r.Kind == RelationKinds.Contains).Select(r => r.TargetKey).Distinct().Take(200).ToList();
        var names = await NamesAsync(projects, outgoing.Select(r => r.TargetKey).Concat(incoming.Select(r => r.FromKey)).Concat(childKeys), cancellationToken);
        var children = childKeys.Count == 0 ? [] : Mapping.Summarize(await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Keys = childKeys, Limit = 1000 }, cancellationToken))
            .OrderBy(c => c.PrimaryLocation.StartLine).ToList();
        var summary = Mapping.Summarize(records).First();
        var notes = new List<string>();
        if (!includeInferred) notes.Add("Inferred relationships are excluded; set includeInferred=true to see potential relationships.");
        var unresolved = outgoing.Count(r => r.ResolvedKey is null && r.Resolution is "unresolved" or "ambiguous");
        if (unresolved > 0) notes.Add($"{unresolved} outgoing reference(s) could not be resolved to an indexed entity.");
        usage.Record(new UsageEvent { Channel = scope.Channel, Operation = "get_entity", UserId = scope.UserId, ResultCount = 1 });
        return new EntityDetails
        {
            Entity = summary,
            Definitions = records.OrderBy(r => r.Certainty).Take(50).Select(Mapping.Definition).ToList(),
            Outgoing = outgoing.OrderBy(r => r.Certainty).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.TargetKey, StringComparer.Ordinal)
                .Take(limit).Select(r => Item(r, "outgoing", r.TargetKey, names)).ToList(),
            Incoming = incoming.OrderBy(r => r.Certainty).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.FromKey, StringComparer.Ordinal)
                .Take(limit).Select(r => Item(r, "incoming", r.FromKey, names)).ToList(),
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
        var (key, records) = await resolution.ResolveAsync(projects, request.Key, null, cancellationToken);
        var depth = Math.Clamp(request.Depth ?? settings.GraphDefaultDepth, 1, settings.GraphMaxDepth);
        var maxNodes = Math.Clamp(request.MaxNodes ?? settings.GraphDefaultNodeLimit, 1, settings.GraphMaxNodeLimit);
        var kinds = request.RelationKinds is { Count: > 0 } k ? new HashSet<string>(k.Select(x => x.ToLowerInvariant()), StringComparer.Ordinal) : null;
        var traversal = await TraverseAsync(scope, projects, [key], request.Direction, depth, kinds, request.IncludeInferred, request.IncludeUnresolved, maxNodes, cancellationToken);
        var nodes = await BuildNodesAsync(projects, traversal, cancellationToken);
        var root = nodes.First(n => n.Key == key);
        usage.Record(new UsageEvent { Channel = scope.Channel, Operation = "trace_dependencies", UserId = scope.UserId, DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = nodes.Count });
        return new GraphResult
        {
            Root = root,
            Direction = request.Direction.ToString().ToLowerInvariant(),
            Depth = depth,
            Nodes = nodes,
            Edges = traversal.Edges.Select(e => ToEdge(e.Relation, e.From, e.To)).ToList(),
            Cycles = traversal.Cycles,
            UnresolvedEdges = traversal.Unresolved.Take(100).Select(r => ToEdge(r, r.FromKey, r.ToKey)).ToList(),
            Completeness = Completeness(traversal, request.IncludeInferred),
            IncludedCertainty = request.IncludeInferred ? "verified,documented,inferred" : "verified,documented",
        };
    }

    public async Task<ImpactReport> AnalyzeImpactAsync(AccessScope scope, ImpactRequest request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var settings = await settingsStore.GetAsync(cancellationToken);
        var projects = await projectScope.ResolveAsync(scope, request.Projects, false, cancellationToken);
        var (key, _) = await resolution.ResolveAsync(projects, request.Key, null, cancellationToken);
        var depth = Math.Clamp(request.Depth ?? settings.GraphDefaultDepth, 1, settings.GraphMaxDepth);
        var maxNodes = Math.Clamp(request.MaxNodes ?? settings.GraphDefaultNodeLimit, 1, settings.GraphMaxNodeLimit);

        // A change to an entity also changes its parts (table → columns, class → members).
        var partRelations = await RelationsAsync(scope, new RelationQuery
        {
            ProjectIds = projects, Keys = [key], Direction = RelationDirection.Outgoing, Kinds = [RelationKinds.Contains],
            MaxCertainty = Certainty.Documented, Limit = 500,
        }, cancellationToken);
        var parts = partRelations.Select(r => r.TargetKey).Where(p => p != key).Distinct(StringComparer.Ordinal).Take(300).ToList();
        var starts = new List<string> { key };
        starts.AddRange(parts);

        var dependencyKinds = new HashSet<string>(RelationKinds.DependencyKinds, StringComparer.Ordinal);
        var traversal = await TraverseAsync(scope, projects, starts, TraversalDirection.Upstream, depth, dependencyKinds, request.IncludeInferred,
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
                MaxCertainty = Certainty.Documented, Limit = 4000,
            }, cancellationToken);
            foreach (var r in rel.Where(r => !EntityKey.KindPrefix(r.FromKey).Equals("document", StringComparison.Ordinal)))
                containers.Add((r, r.TargetKey));
        }
        foreach (var (relation, member) in containers)
        {
            if (traversal.Nodes.ContainsKey(relation.FromKey) || traversal.Nodes.Count >= maxNodes + starts.Count) continue;
            var memberState = traversal.Nodes[member];
            traversal.Nodes[relation.FromKey] = new NodeState(memberState.Distance, member, relation);
        }

        // References that might point at the target but could not be resolved make the analysis incomplete.
        var variants = EntityResolution.ReferenceVariants(key).Concat(parts.SelectMany(EntityResolution.ReferenceVariants)).Distinct().Take(400).ToList();
        var possible = await RelationsAsync(scope, new RelationQuery
        {
            ProjectIds = projects, Keys = variants, Direction = RelationDirection.Incoming, MaxCertainty = Certainty.Unknown, Limit = 2000,
        }, cancellationToken);
        var unresolvedReferences = possible.Where(r => r.ResolvedKey is null && r.Resolution is "ambiguous" or "unresolved").ToList();
        traversal.Unresolved.AddRange(unresolvedReferences);
        traversal.Ambiguous += unresolvedReferences.Count(r => r.Resolution == "ambiguous");

        var nodes = await BuildNodesAsync(projects, traversal, cancellationToken);
        var byKey = nodes.ToDictionary(n => n.Key, StringComparer.Ordinal);
        var items = new List<ImpactItem>();
        foreach (var (nodeKey, state) in traversal.Nodes)
        {
            if (starts.Contains(nodeKey) || !byKey.TryGetValue(nodeKey, out var node)) continue;
            var path = PathToTarget(nodeKey, traversal);
            var certainty = path.Count == 0 ? Certainty.Verified
                : path.Select(p => p.Relation.Kind == RelationKinds.Contains ? Certainty.Verified : p.Relation.Certainty).Aggregate(CertaintyExtensions.Weakest);
            items.Add(new ImpactItem
            {
                Entity = node, Distance = state.Distance, PathCertainty = certainty.ToWire(),
                Explanation = Explain(path, byKey),
                Path = path.Select(p => ToEdge(p.Relation, p.From, p.To)).ToList(),
            });
        }
        var groups = items.GroupBy(i => i.Entity.Kind, StringComparer.Ordinal)
            .OrderBy(g => KindRank(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new ImpactGroup(g.Key, g.Count(), g.OrderBy(i => i.Distance).ThenBy(i => i.Entity.Name, StringComparer.OrdinalIgnoreCase).ToList()))
            .ToList();
        var affectedProjects = items.SelectMany(i => i.Entity.Projects).Concat(byKey[key].Projects).Distinct(StringComparer.Ordinal).OrderBy(p => p).ToList();

        var completeness = Completeness(traversal, request.IncludeInferred);
        var notes = completeness.Notes.ToList();
        var emptyProjects = await EmptyProjectsAsync(projects, cancellationToken);
        if (emptyProjects.Count > 0) notes.Add($"Not indexed (no documents): {string.Join(", ", emptyProjects)}.");
        completeness = completeness with { Notes = notes };

        string? mermaid = null;
        if (request.IncludeDiagram)
        {
            var allEdges = traversal.Edges.Select(e => ToEdge(e.Relation, e.From, e.To)).ToList();
            mermaid = MermaidRenderer.Render(nodes, allEdges, key);
        }
        usage.Record(new UsageEvent { Channel = scope.Channel, Operation = "analyze_impact", UserId = scope.UserId, DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = items.Count });
        return new ImpactReport
        {
            Target = byKey[key],
            IncludedParts = parts.Where(byKey.ContainsKey).Select(p => byKey[p]).ToList(),
            AffectedProjects = affectedProjects,
            Groups = groups,
            UnresolvedEdges = traversal.Unresolved.Take(100).Select(r => ToEdge(r, r.FromKey, r.ToKey)).ToList(),
            Cycles = traversal.Cycles,
            Completeness = completeness,
            IncludedCertainty = request.IncludeInferred ? "verified,documented,inferred" : "verified,documented",
            Mermaid = mermaid,
        };
    }

    public async Task<string> RenderMermaidAsync(AccessScope scope, TraceRequest request, CancellationToken cancellationToken)
    {
        var result = await TraceAsync(scope, request, cancellationToken);
        return MermaidRenderer.Render(result.Nodes, result.Edges, result.Root.Key);
    }

    // ------------------------------------------------------------------ traversal

    internal sealed record NodeState(int Distance, string? Parent, RelationRecord? ParentRelation);

    internal sealed class Traversal
    {
        public Dictionary<string, NodeState> Nodes { get; } = new(StringComparer.Ordinal);
        public List<(RelationRecord Relation, string From, string To)> Edges { get; } = [];
        public List<RelationRecord> Unresolved { get; } = [];
        public List<IReadOnlyList<string>> Cycles { get; } = [];
        public int ExcludedInferred { get; set; }
        public int Ambiguous { get; set; }
        public bool Truncated { get; set; }
        public bool DepthLimitReached { get; set; }
    }

    /// <summary>Relations with links into unreadable projects redacted (see <see cref="RelationVisibility"/>).</summary>
    private async Task<IReadOnlyList<RelationRecord>> RelationsAsync(AccessScope scope, RelationQuery query, CancellationToken cancellationToken) =>
        RelationVisibility.Redact(await reader.GetRelationsAsync(query, cancellationToken), scope);

    private async Task<Traversal> TraverseAsync(AccessScope scope, IReadOnlyList<string> projects, IReadOnlyList<string> startKeys, TraversalDirection direction,
        int depth, HashSet<string>? kinds, bool includeInferred, bool includeUnresolved, int maxNodes, CancellationToken cancellationToken)
    {
        var traversal = new Traversal();
        foreach (var start in startKeys) traversal.Nodes.TryAdd(start, new NodeState(0, null, null));
        var seenEdges = new HashSet<long>();
        var frontier = startKeys.Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var maxCertainty = includeInferred ? Certainty.Inferred : Certainty.Documented;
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
                    ProjectIds = projects, Keys = batch, Direction = queryDirection, MaxCertainty = Certainty.Unknown, Limit = 10000,
                }, cancellationToken);
                foreach (var relation in relations.OrderBy(r => r.FromKey, StringComparer.Ordinal).ThenBy(r => r.Kind, StringComparer.Ordinal)
                             .ThenBy(r => r.TargetKey, StringComparer.Ordinal).ThenBy(r => r.Id))
                {
                    if (kinds is not null ? !kinds.Contains(relation.Kind) : relation.Kind == RelationKinds.Contains) continue;
                    if (relation.Certainty > maxCertainty)
                    {
                        if (relation.Certainty == Certainty.Inferred) traversal.ExcludedInferred++;
                        if (!(includeUnresolved && relation.Certainty == Certainty.Unknown)) continue;
                    }
                    var pairs = new List<(string Current, string Neighbor, bool Downstream)>(2);
                    if (queryDirection is RelationDirection.Outgoing or RelationDirection.Both && batchSet.Contains(relation.FromKey))
                        pairs.Add((relation.FromKey, relation.TargetKey, true));
                    if (queryDirection is RelationDirection.Incoming or RelationDirection.Both && batchSet.Contains(relation.TargetKey))
                        pairs.Add((relation.TargetKey, relation.FromKey, false));
                    foreach (var (current, neighbor, downstream) in pairs)
                    {
                        if (string.Equals(current, neighbor, StringComparison.Ordinal)) continue;
                        if (downstream && relation.ResolvedKey is null && relation.Resolution is "unresolved" or "ambiguous" or "pending")
                        {
                            if (relation.Resolution == "ambiguous") traversal.Ambiguous++;
                            traversal.Unresolved.Add(relation);
                            if (!includeUnresolved) continue;
                        }
                        if (downstream && relation.Resolution == "external" && relation.ResolvedKey is null && !includeUnresolved) continue;
                        if (!traversal.Nodes.ContainsKey(neighbor))
                        {
                            if (traversal.Nodes.Count >= maxNodes) { traversal.Truncated = true; continue; }
                            traversal.Nodes[neighbor] = new NodeState(level, current, relation);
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

    private async Task<List<GraphNode>> BuildNodesAsync(IReadOnlyList<string> projects, Traversal traversal, CancellationToken cancellationToken)
    {
        var keys = traversal.Nodes.Keys.ToList();
        var records = new List<EntityRecord>();
        foreach (var batch in keys.Chunk(400))
            records.AddRange(await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = projects, Keys = batch, Limit = 20000 }, cancellationToken));
        var summaries = Mapping.Summarize(records).ToDictionary(s => s.Key, StringComparer.Ordinal);
        var projectNames = await projectsDb.Projects.AsNoTracking().Where(p => projects.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var nodes = new List<GraphNode>(keys.Count);
        foreach (var key in keys)
        {
            var state = traversal.Nodes[key];
            if (summaries.TryGetValue(key, out var s))
            {
                nodes.Add(new GraphNode { Key = key, Kind = s.Kind, Name = s.Name, Projects = s.Projects, Distance = state.Distance, Location = s.PrimaryLocation });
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

    private static RelationshipItem Item(RelationRecord r, string direction, string otherKey, Dictionary<string, (string Name, string Kind)> names) => new()
    {
        Kind = r.Kind, Direction = direction, OtherKey = otherKey,
        OtherName = names.TryGetValue(otherKey, out var n) ? n.Name : null, OtherKind = names.TryGetValue(otherKey, out var k) ? k.Kind : EntityKey.KindPrefix(otherKey),
        Certainty = r.Certainty.ToWire(), Resolution = r.Resolution, Evidence = Mapping.Evidence(r), Description = r.Description,
        CrossProject = r.ResolvedProjectId is not null && r.ResolvedProjectId != r.ProjectId,
    };

    internal static GraphEdge ToEdge(RelationRecord r, string from, string to) => new()
    {
        From = from, To = to, Kind = r.Kind, Certainty = r.Certainty.ToWire(), Resolution = r.Resolution, Evidence = Mapping.Evidence(r),
        CrossProject = r.ResolvedProjectId is not null && r.ResolvedProjectId != r.ProjectId,
    };

    private static GraphCompleteness Completeness(Traversal traversal, bool includeInferred)
    {
        var notes = new List<string>();
        if (traversal.Truncated) notes.Add("The node limit was reached; the result is truncated.");
        if (traversal.DepthLimitReached) notes.Add("The depth limit was reached; more distant dependencies may exist.");
        if (traversal.Unresolved.Count > 0) notes.Add($"{traversal.Unresolved.Count} reference(s) could not be resolved to an indexed entity.");
        if (!includeInferred && traversal.ExcludedInferred > 0)
            notes.Add($"{traversal.ExcludedInferred} inferred (potential) relationship(s) were excluded; set includeInferred=true to review them.");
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
