// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Identity;

/// <summary>
/// Removes permissions and API-key project scopes of deleted projects, so a project re-created with the same id does not
/// inherit old grants. Keys that were scoped only to deleted projects are revoked (an empty scope would mean "all of the
/// owner's projects").
/// </summary>
public sealed class IdentityProjectData(IIdentityDb db, AccessScopeResolver resolver, IAuditLog audit) : IProjectDeletionParticipant
{
    public async Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken)
    {
        var permissions = await db.ProjectPermissions.Where(p => p.ProjectId == projectId).ToListAsync(cancellationToken);
        db.ProjectPermissions.RemoveRange(permissions);
        var keys = (await db.ApiKeys.ToListAsync(cancellationToken)).Where(k => k.ProjectIds.Contains(projectId)).ToList();
        var revoked = 0;
        foreach (var key in keys)
        {
            key.ProjectIds = key.ProjectIds.Where(p => p != projectId).ToList();
            if (key.ProjectIds.Count == 0 && key.RevokedAt is null)
            {
                key.RevokedAt = DateTimeOffset.UtcNow;
                revoked++;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        resolver.InvalidateAll();
        if (permissions.Count > 0 || keys.Count > 0)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = "system", Action = "project.access-removed", Target = projectId,
                Details = $"{permissions.Count} permission(s) removed, {keys.Count} API key scope(s) updated, {revoked} key(s) revoked",
            }, cancellationToken);
        }
    }
}
