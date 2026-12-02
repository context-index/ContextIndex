// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Graph;

/// <summary>
/// Relations of a readable project may have been resolved (through a project link) to an entity of a project the caller
/// cannot read. Such relations are shown as unresolved references: the caller sees the raw reference from the readable
/// source, but not the linked project's key or project id. Explicitly targeted references into unreadable projects
/// are omitted so they cannot appear as references to an entity with the same key in a readable project.
/// </summary>
public static class RelationVisibility
{
    public static IReadOnlyList<RelationRecord> Redact(IReadOnlyList<RelationRecord> relations, AccessScope scope)
    {
        if (relations.All(r => (r.TargetProjectId is null || scope.CanRead(r.TargetProjectId))
            && (r.ResolvedProjectId is null || scope.CanRead(r.ResolvedProjectId)))) return relations;
        return relations.Where(r => r.TargetProjectId is null || scope.CanRead(r.TargetProjectId))
            .Select(r => r.ResolvedProjectId is null || scope.CanRead(r.ResolvedProjectId)
            ? r
            : r with { ResolvedKey = null, ResolvedProjectId = null, Resolution = "unresolved" }).ToList();
    }
}
