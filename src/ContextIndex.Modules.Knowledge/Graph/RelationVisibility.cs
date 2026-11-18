using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Graph;

/// <summary>
/// Relations of a readable project may have been resolved (through a project link) to an entity of a project the caller
/// cannot read. Such relations are shown as unresolved references: the caller sees the raw reference from the readable
/// source, but not the linked project's key or project id.
/// </summary>
public static class RelationVisibility
{
    public static IReadOnlyList<RelationRecord> Redact(IReadOnlyList<RelationRecord> relations, AccessScope scope)
    {
        if (relations.All(r => r.ResolvedProjectId is null || scope.CanRead(r.ResolvedProjectId))) return relations;
        return relations.Select(r => r.ResolvedProjectId is null || scope.CanRead(r.ResolvedProjectId)
            ? r
            : r with { ResolvedKey = null, ResolvedProjectId = null, Resolution = "unresolved" }).ToList();
    }
}
