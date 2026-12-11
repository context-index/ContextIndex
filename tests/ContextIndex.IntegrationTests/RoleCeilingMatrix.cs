// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The role ceiling against a real management database (SQLite and PostgreSQL): every combination of the user's role
/// (Administrator, Maintainer, Reader) × direct user grant × grant to the user's role × grants to one or several of the
/// identity-provider groups of the sign-in, each combination on its own project. A grant gives read access whatever the role;
/// only Maintainers (and Administrators, who manage everything) manage, whether the Manage grant names the user, the role or a group.
/// </summary>
internal static class RoleCeilingMatrix
{
    private static readonly AccessLevel[] Levels = [AccessLevel.None, AccessLevel.Read, AccessLevel.Manage];

    /// <summary>The grants of the member's groups on a project: none, one group, several groups with mixed or equal levels.</summary>
    private static readonly AccessLevel[][] GroupSets =
        [[], [AccessLevel.Read], [AccessLevel.Manage], [AccessLevel.Read, AccessLevel.Manage], [AccessLevel.Manage, AccessLevel.Manage], [AccessLevel.Read, AccessLevel.Read]];

    private sealed record Combination(string ProjectId, AccessLevel Direct, AccessLevel RoleGrant, AccessLevel[] Groups)
    {
        public string Group(int index) => ProjectId + "-g" + index;
        public AccessLevel Own => Direct > RoleGrant ? Direct : RoleGrant;
        public AccessLevel WithGroups => Groups.Aggregate(Own, (max, level) => level > max ? level : max);
    }

    /// <summary>Seeds one user per role with every combination and checks what the resolver gives. Returns the number of checked combinations.</summary>
    public static async Task<int> VerifyAsync(IIdentityDb db, CancellationToken cancellationToken)
    {
        foreach (var role in Roles.All)
        {
            if (!await db.Roles.AnyAsync(r => r.Name == role, cancellationToken))
                db.Roles.Add(new IdentityRole(role) { NormalizedName = role.ToUpperInvariant() });
        }
        await db.SaveChangesAsync(cancellationToken);
        var roleIds = await db.Roles.ToDictionaryAsync(r => r.Name!, r => r.Id, cancellationToken);

        var prefix = "rc" + Guid.NewGuid().ToString("N")[..8];
        var users = new Dictionary<string, string>();
        foreach (var role in Roles.All)
        {
            var user = new ApplicationUser { UserName = prefix + "-" + role, NormalizedUserName = (prefix + "-" + role).ToUpperInvariant(), DisplayName = role };
            db.Users.Add(user);
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = roleIds[role] });
            users[role] = user.Id;
        }

        var combinations = new List<Combination>();
        foreach (var direct in Levels)
            foreach (var roleGrant in Levels)
                for (var set = 0; set < GroupSets.Length; set++)
                    combinations.Add(new Combination($"{prefix}-d{(int)direct}-r{(int)roleGrant}-g{set}", direct, roleGrant, GroupSets[set]));

        foreach (var combination in combinations)
        {
            foreach (var (role, userId) in users)
            {
                if (combination.Direct != AccessLevel.None)
                    db.ProjectPermissions.Add(new ProjectPermission { ProjectId = combination.ProjectId, PrincipalType = PrincipalType.User, PrincipalId = userId, Level = combination.Direct });
                if (combination.RoleGrant != AccessLevel.None)
                    db.ProjectPermissions.Add(new ProjectPermission { ProjectId = combination.ProjectId, PrincipalType = PrincipalType.Role, PrincipalId = role, Level = combination.RoleGrant });
            }
            for (var i = 0; i < combination.Groups.Length; i++)
                db.ProjectPermissions.Add(new ProjectPermission { ProjectId = combination.ProjectId, PrincipalType = PrincipalType.Group, PrincipalId = combination.Group(i), Level = combination.Groups[i] });
        }
        await db.SaveChangesAsync(cancellationToken);

        var resolver = new AccessScopeResolver(db, new MemoryCache(new MemoryCacheOptions()), new ContextIndex.Core.Security.StaticPersonalProjectDirectory());
        var groups = combinations.SelectMany(c => c.Groups.Select((_, i) => c.Group(i))).ToArray();
        foreach (var (role, userId) in users)
        {
            var isAdministrator = role == Roles.Administrator;
            var mayManage = role == Roles.Maintainer;
            var signedIn = await resolver.ResolveAsync(Principal(userId, "cookie", groups), cancellationToken);
            var own = await resolver.ResolveUserAsync(userId, cancellationToken);
            var apiKey = await resolver.ResolveAsync(Principal(userId, "api_key", groups), cancellationToken);
            Assert.NotNull(own);
            Assert.Equal(isAdministrator, signedIn.CanManageAll);
            foreach (var c in combinations)
            {
                var label = $"{role}: direct={c.Direct}, role grant={c.RoleGrant}, groups=[{string.Join(",", c.Groups)}]";
                Assert.True(signedIn.CanRead(c.ProjectId) == (isAdministrator || c.WithGroups >= AccessLevel.Read), label + " (read)");
                Assert.True(signedIn.CanManage(c.ProjectId) == (isAdministrator || (mayManage && c.WithGroups == AccessLevel.Manage)), label + " (manage)");
                // Without the sign-in's groups (notification recipients, API keys): only the user's own and role grants count.
                Assert.True(own.CanManage(c.ProjectId) == (isAdministrator || (mayManage && c.Own == AccessLevel.Manage)), label + " (manage, own grants)");
                Assert.True(own.CanRead(c.ProjectId) == (isAdministrator || c.Own >= AccessLevel.Read), label + " (read, own grants)");
                // API keys never manage.
                Assert.False(apiKey.CanManage(c.ProjectId), label + " (API key)");
            }
            Assert.Equal(isAdministrator, signedIn.CanManage(prefix + "-ungranted"));
            Assert.Equal(isAdministrator, signedIn.CanRead(prefix + "-ungranted"));
        }
        return combinations.Count * users.Count;
    }

    public static ClaimsPrincipal Principal(string userId, string authMethod, params string[] groups) => new(new ClaimsIdentity(
        new[] { new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ContextIndexClaims.AuthMethod, authMethod) }
            .Concat(groups.Select(g => new Claim("groups", g))), "test"));
}
