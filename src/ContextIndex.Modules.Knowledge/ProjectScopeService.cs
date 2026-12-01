// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Knowledge;

/// <summary>Turns requested project ids into the access-checked set of projects that a query may touch.</summary>
public sealed class ProjectScopeService(IProjectsDb db, ContextIndex.Core.Extensions.IProjectCompositionExpander? compositions = null)
{
    /// <summary>
    /// Returns readable projects. Null/empty request = every readable project. Unknown or unreadable projects
    /// produce <see cref="NotFoundException"/> (no information leak about existence).
    /// </summary>
    public async Task<IReadOnlyList<string>> ResolveAsync(AccessScope scope, IReadOnlyCollection<string>? requested,
        bool includeLinked, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated) throw new AccessDeniedException("Authentication is required.");
        var all = await db.Projects.AsNoTracking().Where(p => p.Enabled).Select(p => p.Id).ToListAsync(cancellationToken);
        List<string> result;
        if (requested is null || requested.Count == 0)
        {
            result = all.Where(scope.CanRead).ToList();
        }
        else
        {
            result = [];
            foreach (var id in requested.Select(r => r.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal))
            {
                // A project composition (monorepo partitioning plugin): its readable members; unknown to callers without any of them.
                if (!all.Contains(id, StringComparer.Ordinal) && compositions?.Expand(id) is { } members)
                {
                    var readable = members.Where(m => all.Contains(m, StringComparer.Ordinal) && scope.CanRead(m)).ToList();
                    if (readable.Count == 0) throw new NotFoundException($"Project '{id}' was not found or you do not have access to it.");
                    result.AddRange(readable.Where(m => !result.Contains(m, StringComparer.Ordinal)));
                    continue;
                }
                if (!all.Contains(id, StringComparer.Ordinal) || !scope.CanRead(id))
                    throw new NotFoundException($"Project '{id}' was not found or you do not have access to it.");
                if (!result.Contains(id, StringComparer.Ordinal)) result.Add(id);
            }
        }
        if (includeLinked && result.Count > 0)
        {
            var linked = await db.ProjectLinks.AsNoTracking().Where(l => result.Contains(l.ProjectId))
                .Select(l => l.LinkedProjectId).Distinct().ToListAsync(cancellationToken);
            result.AddRange(linked.Where(l => all.Contains(l, StringComparer.Ordinal) && scope.CanRead(l) && !result.Contains(l, StringComparer.Ordinal)));
        }
        return result;
    }

    /// <summary>True when the project exists, is enabled and the caller may read it (documents addressed by id use this).</summary>
    public async Task<bool> CanReadEnabledAsync(AccessScope scope, string projectId, CancellationToken cancellationToken) =>
        scope.IsAuthenticated && scope.CanRead(projectId)
        && await db.Projects.AsNoTracking().AnyAsync(p => p.Id == projectId && p.Enabled, cancellationToken);

    /// <summary>Display names of projects (callers pass access-checked ids only).</summary>
    public async Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken) =>
        await db.Projects.AsNoTracking().Where(p => projectIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, StringComparer.Ordinal, cancellationToken);
}
