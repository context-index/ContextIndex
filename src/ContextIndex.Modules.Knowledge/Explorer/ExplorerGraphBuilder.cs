// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Explorer;

/// <summary>
/// Collects nodes and (aggregated) edges of an explorer graph under a node limit, then applies the edge limit, detects
/// cycles and reports completeness. Edges with the same source, target and kind are merged: the strongest certainty wins,
/// the count adds up and the strongest evidence rows are kept.
/// </summary>
internal sealed class ExplorerGraphBuilder(string view, int nodeLimit, int edgeLimit)
{
    private readonly Dictionary<string, ExplorerNode> nodes = new(StringComparer.Ordinal);
    private readonly List<string> order = [];
    private readonly Dictionary<(string Source, string Target, string Kind), EdgeAccumulator> edges = new();
    private readonly HashSet<string> omitted = new(StringComparer.Ordinal);
    private readonly HashSet<string> branches = new(StringComparer.Ordinal);
    private readonly HashSet<(long, string, string, string, string, string, string)> seenRelations = [];

    public int NodeLimit => nodeLimit;
    public int EdgeLimit => edgeLimit;
    public int Count => nodes.Count;
    public bool Full => nodes.Count >= nodeLimit;
    public List<string> Notes { get; } = [];
    public int UnresolvedReferences { get; set; }
    public int ExcludedInferred { get; set; }
    public int FilteredNodes { get; set; }
    public bool DepthLimitReached { get; set; }
    public bool ScanLimitReached { get; set; }
    public string? FocusId { get; set; }

    public bool Contains(string id) => nodes.ContainsKey(id);

    public ExplorerNode? Get(string id) => nodes.GetValueOrDefault(id);

    public IEnumerable<ExplorerNode> Nodes => order.Select(id => nodes[id]);

    /// <summary>Adds a node unless the node limit is reached (then it is counted as omitted). Existing nodes are kept.</summary>
    public bool TryAdd(ExplorerNode node)
    {
        if (nodes.ContainsKey(node.Id)) return true;
        if (nodes.Count >= nodeLimit)
        {
            omitted.Add(node.Id);
            return false;
        }
        nodes[node.Id] = node;
        order.Add(node.Id);
        if (node.Location?.Branch is { Length: > 0 } branch) branches.Add(branch);
        return true;
    }

    /// <summary>Replaces an existing node (e.g. to mark it as focus or expanded).</summary>
    public void Update(string id, Func<ExplorerNode, ExplorerNode> change)
    {
        if (nodes.TryGetValue(id, out var node)) nodes[id] = change(node);
    }

    public void Remove(string id)
    {
        if (nodes.Remove(id)) order.Remove(id);
    }

    /// <summary>Removes a node and every edge that touches it (filtered nodes are not reported as omitted edges).</summary>
    public void RemoveWithEdges(string id)
    {
        Remove(id);
        foreach (var key in edges.Keys.Where(k => k.Source == id || k.Target == id).ToList()) edges.Remove(key);
    }

    /// <summary>Ids of nodes adjacent to <paramref name="id"/> through recorded edges.</summary>
    public IEnumerable<string> Neighbours(string id) =>
        edges.Keys.Where(k => k.Source == id || k.Target == id).Select(k => k.Source == id ? k.Target : k.Source);

    /// <summary>Records one relation (evidence row) between two nodes.</summary>
    public void AddRelation(string source, string target, RelationRecord relation, Certainty certainty, bool aggregated,
        string? fromName = null, string? toName = null)
    {
        if (string.Equals(source, target, StringComparison.Ordinal)) return;
        // The same evidence row reached from both ends (both nodes on the frontier) counts once.
        if (!seenRelations.Add((relation.Id, relation.ProjectId, relation.FromKey, relation.TargetKey, relation.Kind, source, target))) return;
        var key = (source, target, relation.Kind);
        if (!edges.TryGetValue(key, out var edge)) edges[key] = edge = new EdgeAccumulator();
        edge.Add(relation, certainty, aggregated, fromName, toName);
        if (relation.GitBranch is { Length: > 0 } branch) branches.Add(branch);
    }

    /// <summary>Records a configured relationship without source evidence (a project link).</summary>
    public void AddDeclared(string source, string target, string kind, string? description)
    {
        var key = (source, target, kind);
        if (!edges.TryGetValue(key, out var edge)) edges[key] = edge = new EdgeAccumulator();
        edge.Declared = true;
        edge.DeclaredDescription = description;
    }

    /// <summary>
    /// Removes the members of collapsed groups and re-targets their edges to the collapsed group (aggregated).
    /// <paramref name="collapsed"/> ids must be group nodes of this graph.
    /// </summary>
    public void Collapse(IReadOnlySet<string> collapsed)
    {
        if (collapsed.Count == 0) return;
        string? CollapsedAncestor(string id)
        {
            string? result = null;
            var guard = 0;
            for (var current = nodes.GetValueOrDefault(id)?.Parent; current is not null && guard++ < 64; current = nodes.GetValueOrDefault(current)?.Parent)
                if (collapsed.Contains(current)) result = current;
            return result;
        }
        var replacement = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in order)
            if (CollapsedAncestor(id) is { } ancestor) replacement[id] = ancestor;
        if (replacement.Count == 0) return;
        foreach (var group in collapsed)
            Update(group, g => g with { Collapsed = true, Expandable = true });
        var lifted = new Dictionary<(string, string, string), EdgeAccumulator>();
        foreach (var ((source, target, kind), edge) in edges)
        {
            var s = replacement.GetValueOrDefault(source, source);
            var t = replacement.GetValueOrDefault(target, target);
            if (string.Equals(s, t, StringComparison.Ordinal)) continue;
            var changed = !string.Equals(s, source, StringComparison.Ordinal) || !string.Equals(t, target, StringComparison.Ordinal);
            if (!lifted.TryGetValue((s, t, kind), out var target2)) lifted[(s, t, kind)] = target2 = new EdgeAccumulator();
            target2.Merge(edge, changed);
        }
        edges.Clear();
        foreach (var (key, edge) in lifted) edges[key] = edge;
        foreach (var id in replacement.Keys) Remove(id);
    }

    public ExplorerGraph Build(ExplorerContext context)
    {
        var resultNodes = order.Select(id => nodes[id]).ToList();
        // Parents that are not part of the graph are dropped (a member never points at a missing group).
        resultNodes = resultNodes.Select(n => n.Parent is not null && !nodes.ContainsKey(n.Parent) ? n with { Parent = null } : n).ToList();
        var candidates = edges.Where(e => nodes.ContainsKey(e.Key.Source) && nodes.ContainsKey(e.Key.Target)).ToList();
        var omittedEdges = edges.Count - candidates.Count;
        // Under the edge limit, the focus's own relationships come first, then declared links, stronger and more frequent ones.
        var ordered = candidates
            .OrderBy(e => FocusId is not null && (e.Key.Source == FocusId || e.Key.Target == FocusId) ? 0 : 1)
            .ThenBy(e => e.Value.Declared ? 0 : 1)
            .ThenBy(e => (int)e.Value.Best)
            .ThenByDescending(e => e.Value.Count)
            .ThenBy(e => e.Key.Source, StringComparer.Ordinal).ThenBy(e => e.Key.Target, StringComparer.Ordinal).ThenBy(e => e.Key.Kind, StringComparer.Ordinal)
            .ToList();
        if (ordered.Count > edgeLimit)
        {
            omittedEdges += ordered.Count - edgeLimit;
            ordered = ordered.Take(edgeLimit).ToList();
        }
        var resultEdges = ordered.Select(e => e.Value.ToEdge(e.Key.Source, e.Key.Target, e.Key.Kind)).ToList();
        var (cycles, cycleEdges) = ExplorerCycles.Find(resultNodes, resultEdges);
        if (cycleEdges.Count > 0)
            resultEdges = resultEdges.Select(e => cycleEdges.Contains(e.Id) ? e with { InCycle = true } : e).ToList();

        var notes = new List<string>(Notes);
        var truncated = omitted.Count > 0 || omittedEdges > 0;
        if (omitted.Count > 0) notes.Add($"The node limit ({nodeLimit}) was reached; {omitted.Count} node(s) were left out. Expand fewer nodes, filter or raise maxNodes.");
        if (omittedEdges > 0) notes.Add($"{omittedEdges} relationship(s) were left out (edge limit {edgeLimit} or omitted nodes).");
        if (DepthLimitReached) notes.Add("The depth limit was reached; more distant relationships may exist.");
        if (UnresolvedReferences > 0) notes.Add($"{UnresolvedReferences} reference(s) could not be resolved to an indexed entity and are not shown.");
        if (ExcludedInferred > 0) notes.Add($"{ExcludedInferred} inferred (potential) relationship(s) were excluded; set minimumCertainty=inferred to review them.");
        if (FilteredNodes > 0) notes.Add($"{FilteredNodes} node(s) are hidden by the entity-kind filter.");
        if (cycles.Count > 0) notes.Add($"{cycles.Count} dependency cycle(s) detected.");
        notes.AddRange(GraphFiltersNotes(context));
        return new ExplorerGraph
        {
            View = view,
            Nodes = resultNodes,
            Edges = resultEdges,
            FocusId = FocusId,
            Cycles = cycles,
            Completeness = new ExplorerCompleteness
            {
                Truncated = truncated, NodeLimit = nodeLimit, EdgeLimit = edgeLimit, OmittedNodes = omitted.Count, OmittedEdges = omittedEdges,
                FilteredNodes = FilteredNodes, DepthLimitReached = DepthLimitReached, ScanLimitReached = ScanLimitReached,
                UnresolvedReferences = UnresolvedReferences, ExcludedInferred = ExcludedInferred, CyclesDetected = cycles.Count > 0, Notes = notes,
            },
            IncludedCertainty = Graph.GraphFilters.IncludedCertainty(context.MaxCertainty),
            Projects = context.Projects,
            FailedProjects = context.Failures.Failures,
            NodeKinds = resultNodes.Where(n => !n.IsGroup).Select(n => n.Kind).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            RelationKinds = resultEdges.Select(e => e.Kind).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            Branches = branches.Order(StringComparer.Ordinal).ToList(),
            ElapsedMs = context.Stopwatch.ElapsedMilliseconds,
            Generation = context.Generation,
        };
    }

    private static IEnumerable<string> GraphFiltersNotes(ExplorerContext context) => Graph.GraphFilters.Notes(context.Evidence);

    private sealed class EdgeAccumulator
    {
        private readonly List<ExplorerEvidence> evidence = [];
        private bool committed;
        private bool approved;
        private bool any;
        private bool allInferred = true;

        public Certainty Best { get; private set; } = Certainty.Unknown;
        public int Count { get; private set; }
        public bool Aggregated { get; private set; }
        public bool CrossProject { get; private set; }
        public bool Declared { get; set; }
        public string? DeclaredDescription { get; set; }
        public string Resolution { get; private set; } = "exact";

        public void Add(RelationRecord relation, Certainty certainty, bool aggregated, string? fromName, string? toName)
        {
            Count++;
            any = true;
            Aggregated |= aggregated;
            CrossProject |= relation.ResolvedProjectId is not null && !string.Equals(relation.ResolvedProjectId, relation.ProjectId, StringComparison.Ordinal);
            committed |= !relation.Uncommitted;
            approved |= relation.Scope == KnowledgeScope.Approved;
            allInferred &= certainty >= Certainty.Inferred;
            if (Count == 1 || certainty < Best)
            {
                Best = certainty;
                Resolution = relation.Resolution;
            }
            var item = new ExplorerEvidence
            {
                Location = Mapping.Evidence(relation), FromKey = relation.FromKey, ToKey = relation.TargetKey, FromName = fromName, ToName = toName,
                Kind = relation.Kind, Certainty = certainty.ToWire(), Resolution = relation.Resolution, Origin = relation.Origin, Description = relation.Description,
            };
            Keep(item, certainty);
        }

        private void Keep(ExplorerEvidence item, Certainty certainty)
        {
            if (evidence.Count < ExplorerLimits.EvidencePerEdge)
            {
                evidence.Add(item);
                return;
            }
            // Replace the weakest kept row by a stronger one.
            var weakest = evidence.Select((e, i) => (Rank: CertaintyRank(e.Certainty), Index: i)).MaxBy(x => x.Rank);
            if (weakest.Rank > (int)certainty) evidence[weakest.Index] = item;
        }

        public void Merge(EdgeAccumulator other, bool lifted)
        {
            Count += other.Count;
            Aggregated |= other.Aggregated || lifted;
            CrossProject |= other.CrossProject;
            Declared |= other.Declared;
            DeclaredDescription ??= other.DeclaredDescription;
            if (other.any)
            {
                committed |= other.committed;
                approved |= other.approved;
                allInferred &= other.allInferred;
                if (!any || other.Best < Best)
                {
                    Best = other.Best;
                    Resolution = other.Resolution;
                }
                any = true;
            }
            foreach (var item in other.evidence) Keep(item, ParseCertainty(item.Certainty));
        }

        public ExplorerEdge ToEdge(string source, string target, string kind)
        {
            var certainty = any ? Best : Certainty.Documented;
            var declaredEvidence = Declared && !any
                ? new List<ExplorerEvidence>()
                : evidence.OrderBy(e => CertaintyRank(e.Certainty)).ThenBy(e => e.Location.Path, StringComparer.Ordinal).ThenBy(e => e.Location.StartLine).ToList();
            return new ExplorerEdge
            {
                Id = EdgeId(source, target, kind), Source = source, Target = target, Kind = kind, Certainty = certainty.ToWire(),
                Verified = any && Best == Certainty.Verified, InferredOnly = any && allInferred, Resolution = Declared && !any ? "declared" : Resolution,
                Count = Math.Max(1, Count), Aggregated = Aggregated, CrossProject = CrossProject, Declared = Declared,
                UncommittedOnly = any && !committed, LocalOnly = any && !approved, Evidence = declaredEvidence,
            };
        }

        private static int CertaintyRank(string certainty) => (int)ParseCertainty(certainty);

        private static Certainty ParseCertainty(string certainty) => CertaintyExtensions.TryParse(certainty, out var c) ? c : Certainty.Unknown;
    }

    public static string EdgeId(string source, string target, string kind) => source + "->" + target + "#" + kind;
}

/// <summary>Cycle detection over the (non-group) nodes of an explorer graph: strongly connected components (Tarjan, iterative).</summary>
public static class ExplorerCycles
{
    public static (IReadOnlyList<IReadOnlyList<string>> Cycles, HashSet<string> CycleEdgeIds) Find(IReadOnlyList<ExplorerNode> nodes, IReadOnlyList<ExplorerEdge> edges)
    {
        var groups = nodes.Where(n => n.IsGroup && !n.Collapsed).Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        var adjacency = new Dictionary<string, List<ExplorerEdge>>(StringComparer.Ordinal);
        foreach (var edge in edges)
        {
            if (edge.Declared || groups.Contains(edge.Source) || groups.Contains(edge.Target)) continue;
            if (!adjacency.TryGetValue(edge.Source, out var list)) adjacency[edge.Source] = list = [];
            list.Add(edge);
        }
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var low = new Dictionary<string, int>(StringComparer.Ordinal);
        var onStack = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        var components = new List<List<string>>();
        var counter = 0;
        foreach (var start in adjacency.Keys.Order(StringComparer.Ordinal))
        {
            if (index.ContainsKey(start)) continue;
            // Iterative Tarjan: (node, next child position).
            var work = new Stack<(string Node, int Child)>();
            work.Push((start, 0));
            index[start] = low[start] = counter++;
            stack.Push(start);
            onStack.Add(start);
            while (work.Count > 0)
            {
                var (node, child) = work.Pop();
                var children = adjacency.GetValueOrDefault(node) ?? [];
                if (child < children.Count)
                {
                    work.Push((node, child + 1));
                    var next = children[child].Target;
                    if (!index.ContainsKey(next))
                    {
                        index[next] = low[next] = counter++;
                        stack.Push(next);
                        onStack.Add(next);
                        work.Push((next, 0));
                    }
                    else if (onStack.Contains(next))
                    {
                        low[node] = Math.Min(low[node], index[next]);
                    }
                    continue;
                }
                if (work.Count > 0)
                {
                    var parent = work.Peek().Node;
                    low[parent] = Math.Min(low[parent], low[node]);
                }
                if (low[node] == index[node])
                {
                    var component = new List<string>();
                    string member;
                    do
                    {
                        member = stack.Pop();
                        onStack.Remove(member);
                        component.Add(member);
                    } while (!string.Equals(member, node, StringComparison.Ordinal));
                    if (component.Count > 1) components.Add(component);
                }
            }
        }
        var cycleEdges = new HashSet<string>(StringComparer.Ordinal);
        var cycles = new List<IReadOnlyList<string>>();
        foreach (var component in components.OrderByDescending(c => c.Count).ThenBy(c => c.Min(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            var members = component.ToHashSet(StringComparer.Ordinal);
            foreach (var edge in component.SelectMany(m => adjacency.GetValueOrDefault(m) ?? []).Where(e => members.Contains(e.Target)))
                cycleEdges.Add(edge.Id);
            if (cycles.Count < ExplorerLimits.MaxCycles && ShortestCycle(component.Min(StringComparer.Ordinal)!, members, adjacency) is { } cycle)
                cycles.Add(cycle);
        }
        return (cycles, cycleEdges);
    }

    /// <summary>Shortest cycle through <paramref name="start"/> inside a strongly connected component (BFS).</summary>
    private static List<string>? ShortestCycle(string start, HashSet<string> members, Dictionary<string, List<ExplorerEdge>> adjacency)
    {
        var parent = new Dictionary<string, string>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        queue.Enqueue(start);
        var seen = new HashSet<string>(StringComparer.Ordinal) { start };
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var edge in (adjacency.GetValueOrDefault(current) ?? []).OrderBy(e => e.Target, StringComparer.Ordinal))
            {
                if (!members.Contains(edge.Target)) continue;
                if (string.Equals(edge.Target, start, StringComparison.Ordinal))
                {
                    var path = new List<string> { start };
                    for (var node = current; !string.Equals(node, start, StringComparison.Ordinal); node = parent[node]) path.Add(node);
                    path.Add(start);
                    path.Reverse();
                    return path;
                }
                if (seen.Add(edge.Target))
                {
                    parent[edge.Target] = current;
                    queue.Enqueue(edge.Target);
                }
            }
        }
        return null;
    }
}
