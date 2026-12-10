// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.ClientAgents;

/// <summary>The users of the client agent from the identity database (read on every device request: a disabled owner is refused at once).</summary>
public sealed class ClientAgentUserDirectory(IIdentityDb db, TimeProvider time) : IAgentUserDirectory
{
    public async Task<AgentUser?> FindAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null) return null;
        var roles = await (from ur in db.UserRoles.AsNoTracking()
                           join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                           where ur.UserId == userId
                           select r.Name).ToListAsync(cancellationToken);
        var active = user.IsEnabled && !(user.LockoutEnd > time.GetUtcNow());
        return new AgentUser(user.Id, user.UserName ?? user.Id, Display(user), active, roles.OfType<string>().ToList());
    }

    public async Task<IReadOnlyDictionary<string, string>> NamesAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0) return new Dictionary<string, string>(StringComparer.Ordinal);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync(cancellationToken);
        return users.ToDictionary(u => u.Id, Display, StringComparer.Ordinal);
    }

    private static string Display(ApplicationUser user) => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName ?? user.Id : user.DisplayName;
}
