// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Graph;

/// <summary>Certainty and evidence filtering plus evidence labels shared by the graph, entity and table services.</summary>
internal static class GraphFilters
{
    /// <summary>Weakest certainty to include: <c>minimumCertainty</c> when set, otherwise documented (inferred with includeInferred).</summary>
    public static Certainty MaxCertainty(GraphFilter filter) => filter.MinimumCertainty?.Trim().ToLowerInvariant() switch
    {
        null or "" => filter.IncludeInferred ? Certainty.Inferred : Certainty.Documented,
        "verified" => Certainty.Verified,
        "documented" => Certainty.Documented,
        "inferred" => Certainty.Inferred,
        _ => throw new ArgumentException(ServiceMessages.MinimumCertaintyInvalid),
    };

    public static EvidenceFilter? Evidence(GraphFilter filter) => EvidenceFilter.Create(filter.Branch, filter.ApprovedOnly, filter.CommittedOnly);

    public static string IncludedCertainty(Certainty max) => max switch
    {
        Certainty.Verified => "verified",
        Certainty.Documented => "verified,documented",
        _ => "verified,documented,inferred",
    };

    /// <summary>Human-readable description of the active evidence filters (empty when none).</summary>
    public static IEnumerable<string> Notes(EvidenceFilter? evidence)
    {
        if (evidence is null) yield break;
        var parts = new List<string>();
        if (evidence.Branch is not null) parts.Add($"branch '{evidence.Branch}'");
        if (evidence.ApprovedOnly) parts.Add("approved sources only");
        if (evidence.CommittedOnly) parts.Add("committed content only");
        yield return $"Evidence filter: {string.Join(", ", parts)}. Facts count when at least one evidence document passes; only passing evidence is returned.";
    }

    /// <summary>
    /// Aggregated provenance of every logical relation (from, kind, target) over all of its evidence rows in a result: a
    /// relation is "uncommitted only" when no committed evidence backs it and "local only" when no approved source does.
    /// </summary>
    public sealed class EvidenceIndex
    {
        private readonly Dictionary<(string From, string Kind, string To, string? TargetProject), (bool Committed, bool Approved)> map = new();

        public void Add(RelationRecord relation)
        {
            var key = (relation.FromKey, relation.Kind, relation.TargetKey, relation.TargetProjectId);
            map.TryGetValue(key, out var flags);
            map[key] = (flags.Committed || !relation.Uncommitted, flags.Approved || relation.Scope == KnowledgeScope.Approved);
        }

        public void AddRange(IEnumerable<RelationRecord> relations)
        {
            foreach (var relation in relations) Add(relation);
        }

        public (bool UncommittedOnly, bool LocalOnly) Labels(RelationRecord relation)
        {
            if (!map.TryGetValue((relation.FromKey, relation.Kind, relation.TargetKey, relation.TargetProjectId), out var flags))
                return (relation.Uncommitted, relation.Scope != KnowledgeScope.Approved);
            return (!flags.Committed, !flags.Approved);
        }
    }
}
