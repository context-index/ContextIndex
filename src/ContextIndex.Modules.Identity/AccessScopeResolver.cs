// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Claims;
using ContextIndex.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ContextIndex.Modules.Identity;

/// <summary>
/// Computes the effective permissions of a principal. The user's role is the ceiling of every grant (<see cref="Roles.Ceiling(IEnumerable{string})"/>):
/// grants to the user, to a role and to an identity-provider group all count at most at the level the role allows, so only
/// Maintainers (and Administrators, who manage everything) manage projects. OAuth access tokens are read-only (with the mcp:write scope they
/// manage on MCP only, for plugin MCP tools); API keys are read-only unless they have the write or admin scope (HTTP API only) or mcp:write
/// (MCP only). API-key access is the intersection of the key's scopes, its project list and the owner's current access.
/// Every scope it returns has the privacy boundary of personal projects applied (<see cref="PersonalProjectBoundary"/>): other users' personal
/// projects are hidden, also from administrators and "all projects" grants; the owner's own are readable.
/// </summary>
public sealed class AccessScopeResolver(IIdentityDb db, IMemoryCache cache, IPersonalProjectDirectory personalProjects) : IAccessScopeResolver
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(20);

    public async Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true) return AccessScope.Anonymous;
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (string.IsNullOrEmpty(userId)) return AccessScope.Anonymous;
        var channel = principal.FindFirstValue(ContextIndexClaims.Channel) ?? "ui";
        var authMethod = principal.FindFirstValue(ContextIndexClaims.AuthMethod) ?? "cookie";

        var access = await GetUserAccessAsync(userId, cancellationToken);
        if (access is null) return AccessScope.Anonymous;
        var userScope = access.Scope;

        // Group claims from an external identity provider can carry additional grants, capped by the user's role like any other grant.
        var groups = principal.FindAll("groups").Concat(principal.FindAll("group")).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToList();
        if (groups.Count > 0 && !userScope.IsAdministrator)
            userScope = await AddGroupGrantsAsync(userScope, groups, access.Ceiling, cancellationToken);
        // The privacy boundary of personal projects, before any credential narrows the scope: the one place every request scope passes.
        userScope = PersonalProjectBoundary.Apply(userScope, await personalProjects.GetAsync(cancellationToken));

        if (authMethod == "api_key")
        {
            var keyId = principal.FindFirstValue(ContextIndexClaims.ApiKeyId);
            var keyProjects = principal.FindAll(ContextIndexClaims.ProjectScope).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
            IReadOnlySet<string>? readable = userScope.ReadableProjects;
            if (keyProjects.Count > 0)
                readable = readable is null ? keyProjects : readable.Where(keyProjects.Contains).ToHashSet(StringComparer.Ordinal);
            // Write and admin scopes count only on the HTTP API (never on MCP), and never beyond the owner's current rights.
            var scopes = channel == "api"
                ? ApiKeyScopes.Normalize(principal.FindAll(ContextIndexClaims.ApiKeyScope).Select(c => c.Value).Where(ApiKeyScopes.All.Contains))
                : [ApiKeyScopes.Read];
            // mcp:write counts on MCP only: plugin MCP tools that change data (extension point mcp-tools) act with the owner's manage rights
            // (limited to the key's projects); the built-in MCP tools stay read-only.
            if (channel == "mcp" && principal.FindAll(ContextIndexClaims.ApiKeyScope).Any(c => c.Value == ApiKeyScopes.McpWrite))
            {
                IReadOnlySet<string>? manageable = userScope.ManageableProjects;
                if (keyProjects.Count > 0)
                    manageable = manageable is null ? keyProjects : manageable.Where(keyProjects.Contains).ToHashSet(StringComparer.Ordinal);
                return userScope with
                {
                    IsAdministrator = false, CanManageAll = userScope.CanManageAll && keyProjects.Count == 0, ManageableProjects = manageable,
                    ReadableProjects = readable, Channel = channel, ApiKeyId = keyId, ApiKeyScopes = [ApiKeyScopes.Read, ApiKeyScopes.McpWrite],
                };
            }
            if (scopes.Contains(ApiKeyScopes.Admin) && userScope.IsAdministrator && keyProjects.Count == 0)
                return userScope with { Channel = channel, ApiKeyId = keyId, ApiKeyScopes = scopes };
            if (scopes.Contains(ApiKeyScopes.Write))
            {
                IReadOnlySet<string>? manageable = userScope.ManageableProjects;
                if (keyProjects.Count > 0)
                    manageable = manageable is null ? keyProjects : manageable.Where(keyProjects.Contains).ToHashSet(StringComparer.Ordinal);
                return userScope with
                {
                    IsAdministrator = false, CanManageAll = userScope.CanManageAll && keyProjects.Count == 0, ManageableProjects = manageable,
                    ReadableProjects = readable, Channel = channel, ApiKeyId = keyId, ApiKeyScopes = scopes.Where(s => s != ApiKeyScopes.Admin).ToList(),
                };
            }
            return userScope with
            {
                IsAdministrator = false, CanManageAll = false, ManageableProjects = new HashSet<string>(), ReadableProjects = readable,
                Channel = channel, ApiKeyId = keyId, ApiKeyScopes = [ApiKeyScopes.Read],
            };
        }
        if (authMethod == "device")
        {
            // A client agent device uploads into its owner's area through the agent protocol only: it reads and manages nothing (defense in
            // depth; the device token is not accepted outside /api/agent/v1).
            return userScope with
            {
                IsAdministrator = false, CanManageAll = false, ReadableProjects = new HashSet<string>(), ManageableProjects = new HashSet<string>(), Channel = "agent",
            };
        }
        if (authMethod == "oauth")
        {
            // Delegated OAuth tokens (remote MCP) are read-only, except that a token with the mcp:write scope lets plugin MCP tools that change
            // data (extension point mcp-tools) act with the user's manage rights, on MCP only; the built-in MCP tools stay read-only.
            if (channel == "mcp" && principal.FindAll(ContextIndexClaims.OAuthScope).Any(c => c.Value == ApiKeyScopes.McpWrite))
                return userScope with { IsAdministrator = false, Channel = channel };
            return userScope with { IsAdministrator = false, CanManageAll = false, ManageableProjects = new HashSet<string>(), Channel = channel };
        }
        return userScope with { Channel = channel };
    }

    /// <summary>
    /// The permissions of a user's own account (no API key, no external group claims), cached like <see cref="ResolveAsync"/>;
    /// null for unknown, disabled or locked-out users. Used where no request principal exists (notification recipients).
    /// </summary>
    public async Task<AccessScope?> ResolveUserAsync(string userId, CancellationToken cancellationToken) =>
        await GetUserAccessAsync(userId, cancellationToken) is { } access
            ? PersonalProjectBoundary.Apply(access.Scope, await personalProjects.GetAsync(cancellationToken))
            : null;

    /// <summary>A user's own scope and the ceiling their roles put on grants that only the request adds (group claims).</summary>
    private sealed record UserAccess(AccessScope Scope, AccessLevel Ceiling);

    private Task<UserAccess?> GetUserAccessAsync(string userId, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return await BuildUserAccessAsync(userId, cancellationToken);
        });

    public void Invalidate(string userId) => cache.Remove(CacheKey(userId));

    /// <summary>Invalidates every cached scope (role or group grants changed, projects deleted).</summary>
    public void InvalidateAll()
    {
        lock (GenerationLock)
        {
            var next = (cache.TryGetValue(GenerationKey, out long current) ? current : 0) + 1;
            cache.Set(GenerationKey, next, new MemoryCacheEntryOptions { Priority = CacheItemPriority.NeverRemove });
        }
    }

    private const string GenerationKey = "access-scope:generation";
    private static readonly object GenerationLock = new();

    private string CacheKey(string userId) =>
        "access-scope:" + (cache.TryGetValue(GenerationKey, out long generation) ? generation : 0) + ":" + userId;

    private async Task<UserAccess?> BuildUserAccessAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null || !user.IsEnabled || user.LockoutEnd > DateTimeOffset.UtcNow) return null;
        var roles = await (from ur in db.UserRoles.AsNoTracking()
                           join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                           where ur.UserId == userId
                           select r.Name).ToListAsync(cancellationToken);
        var isAdmin = roles.Contains(Roles.Administrator);
        if (isAdmin)
        {
            return new UserAccess(new AccessScope
            {
                IsAuthenticated = true, UserId = user.Id, DisplayName = Display(user), IsAdministrator = true, CanManageAll = true,
                ReadableProjects = null, ManageableProjects = null,
            }, AccessLevel.Manage);
        }
        var permissions = await db.ProjectPermissions.AsNoTracking()
            .Where(p => (p.PrincipalType == PrincipalType.User && p.PrincipalId == userId)
                        || (p.PrincipalType == PrincipalType.Role && roles.Contains(p.PrincipalId)))
            .ToListAsync(cancellationToken);
        var ceiling = Roles.Ceiling(roles);
        // Deny by default: a non-administrator reads/manages only explicitly granted projects.
        return new UserAccess(Combine(new AccessScope
            {
                IsAuthenticated = true, UserId = user.Id, DisplayName = Display(user),
                ReadableProjects = new HashSet<string>(StringComparer.Ordinal), ManageableProjects = new HashSet<string>(StringComparer.Ordinal),
            },
            permissions, ceiling), ceiling);
    }

    private async Task<AccessScope> AddGroupGrantsAsync(AccessScope scope, List<string> groups, AccessLevel ceiling, CancellationToken cancellationToken)
    {
        var permissions = await db.ProjectPermissions.AsNoTracking()
            .Where(p => p.PrincipalType == PrincipalType.Group && groups.Contains(p.PrincipalId)).ToListAsync(cancellationToken);
        return permissions.Count == 0 ? scope : Combine(scope, permissions, ceiling);
    }

    /// <summary>
    /// Adds permission grants to a scope, each at most at <paramref name="ceiling"/> (the level the user's roles allow): the one place
    /// where user, role and group grants become read and manage rights, so all of them are capped the same way.
    /// </summary>
    internal static AccessScope Combine(AccessScope scope, IEnumerable<ProjectPermission> permissions, AccessLevel ceiling)
    {
        // Null sets mean "all projects".
        var effective = permissions.Select(p => (p.ProjectId, Level: Roles.Effective(p.Level, ceiling))).ToList();
        var readable = scope.ReadableProjects is null ? null : new HashSet<string>(scope.ReadableProjects, StringComparer.Ordinal);
        var manageable = scope.ManageableProjects is null ? null : new HashSet<string>(scope.ManageableProjects, StringComparer.Ordinal);
        // Manage implies read.
        var readGrants = effective.Where(p => p.Level >= AccessLevel.Read).ToList();
        if (readable is not null)
        {
            if (readGrants.Any(p => p.ProjectId == ProjectPermission.AllProjects)) readable = null;
            else readable.UnionWith(readGrants.Select(p => p.ProjectId));
        }
        var manageGrants = effective.Where(p => p.Level == AccessLevel.Manage).ToList();
        if (manageable is not null)
        {
            if (manageGrants.Any(p => p.ProjectId == ProjectPermission.AllProjects)) manageable = null;
            else manageable.UnionWith(manageGrants.Select(p => p.ProjectId));
        }
        return scope with { ReadableProjects = readable, ManageableProjects = manageable };
    }

    private static string Display(ApplicationUser user) => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName ?? user.Id : user.DisplayName;
}
