using ContextIndex.Domain;

namespace ContextIndex.Application;

/// <summary>
/// Traverses indexed evidence only. Candidate edges are excluded by default;
/// this is a bounded dependency exploration, not proof of runtime impact.
/// </summary>
public sealed class RelationExplorer(IKnowledgeStore store)
{
    public async Task<RelationTrace> TraceAsync(string entityId, int depth = 2,
        bool includeCandidates = false, int maxRelations = 20, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(entityId) || entityId.Length > 512)
            throw new ArgumentException("A valid entity ID is required.", nameof(entityId));
        if (depth is < 1 or > 5) throw new ArgumentOutOfRangeException(nameof(depth));
        if (maxRelations is < 1 or > 200) throw new ArgumentOutOfRangeException(nameof(maxRelations));

        var visited = new HashSet<string>(StringComparer.Ordinal) { entityId };
        var queued = new Queue<(string Id, int Distance)>();
        queued.Enqueue((entityId, 0));
        var relations = new List<TracedRelation>();
        var seenEdges = new HashSet<string>(StringComparer.Ordinal);
        var truncated = false;
        while (queued.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (current, distance) = queued.Dequeue();
            if (distance >= depth) continue;
            var edges = await store.FindRelationsAsync(current, ct);
            foreach (var edge in edges.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                if (!includeCandidates && !edge.Confirmed) continue;
                if (!seenEdges.Add(edge.Id)) continue;
                if (relations.Count == maxRelations) { truncated = true; break; }
                var next = edge.FromEntityId == current ? edge.ToEntityId : edge.FromEntityId;
                relations.Add(new TracedRelation(edge, distance + 1, next));
                if (visited.Add(next)) queued.Enqueue((next, distance + 1));
            }
            if (truncated) break;
        }
        return new RelationTrace(entityId, depth, includeCandidates, relations, truncated,
            "Indexed evidence only. An absence of indexed relations does not prove no dependency exists.");
    }
}

public sealed record TracedRelation(KnowledgeRelation Relation, int Depth, string NeighborEntityId);
public sealed record RelationTrace(string RootEntityId, int RequestedDepth, bool IncludesCandidates,
    IReadOnlyList<TracedRelation> Relations, bool Truncated, string Disclaimer);
