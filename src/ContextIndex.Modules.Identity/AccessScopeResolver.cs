using System.Security.Claims;
using ContextIndex.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ContextIndex.Modules.Identity;

/// <summary>
/// Computes the effective permissions of a principal. API keys and OAuth access tokens are always read-only;
/// API-key access is the intersection of the key's project list and the owner's current access.
/// </summary>
public sealed class AccessScopeResolver(IIdentityDb db, IMemoryCache cache) : IAccessScopeResolver
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(20);

    public async Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true) return AccessScope.Anonymous;
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (string.IsNullOrEmpty(userId)) return AccessScope.Anonymous;
        var channel = principal.FindFirstValue(ContextIndexClaims.Channel) ?? "ui";
        var authMethod = principal.FindFirstValue(ContextIndexClaims.AuthMethod) ?? "cookie";

        var userScope = await cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return await BuildUserScopeAsync(userId, cancellationToken);
        });
        if (userScope is null) return AccessScope.Anonymous;

        // Group claims from an external identity provider can carry additional read/manage grants.
        var groups = principal.FindAll("groups").Concat(principal.FindAll("group")).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToList();
        if (groups.Count > 0 && !userScope.IsAdministrator)
            userScope = await AddGroupGrantsAsync(userScope, groups, cancellationToken);

        if (authMethod == "api_key")
        {
            var keyId = principal.FindFirstValue(ContextIndexClaims.ApiKeyId);
            var keyProjects = principal.FindAll(ContextIndexClaims.ProjectScope).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
            IReadOnlySet<string>? readable = userScope.ReadableProjects;
            if (keyProjects.Count > 0)
                readable = readable is null ? keyProjects : readable.Where(keyProjects.Contains).ToHashSet(StringComparer.Ordinal);
            return userScope with
            {
                IsAdministrator = false, CanManageAll = false, ManageableProjects = new HashSet<string>(), ReadableProjects = readable,
                Channel = channel, ApiKeyId = keyId,
            };
        }
        if (authMethod == "oauth")
        {
            // Delegated OAuth tokens (remote MCP) are read-only.
            return userScope with { IsAdministrator = false, CanManageAll = false, ManageableProjects = new HashSet<string>(), Channel = channel };
        }
        return userScope with { Channel = channel };
    }

    /// <summary>
    /// The permissions of a user's own account (no API key, no external group claims), cached like <see cref="ResolveAsync"/>;
    /// null for unknown, disabled or locked-out users. Used where no request principal exists (notification recipients).
    /// </summary>
    public async Task<AccessScope?> ResolveUserAsync(string userId, CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return await BuildUserScopeAsync(userId, cancellationToken);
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

    private async Task<AccessScope?> BuildUserScopeAsync(string userId, CancellationToken cancellationToken)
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
            return new AccessScope
            {
                IsAuthenticated = true, UserId = user.Id, DisplayName = Display(user), IsAdministrator = true, CanManageAll = true,
                ReadableProjects = null, ManageableProjects = null,
            };
        }
        var permissions = await db.ProjectPermissions.AsNoTracking()
            .Where(p => (p.PrincipalType == PrincipalType.User && p.PrincipalId == userId)
                        || (p.PrincipalType == PrincipalType.Role && roles.Contains(p.PrincipalId)))
            .ToListAsync(cancellationToken);
        // Deny by default: a non-administrator reads/manages only explicitly granted projects.
        return Combine(new AccessScope
            {
                IsAuthenticated = true, UserId = user.Id, DisplayName = Display(user),
                ReadableProjects = new HashSet<string>(StringComparer.Ordinal), ManageableProjects = new HashSet<string>(StringComparer.Ordinal),
            },
            permissions, roles.Contains(Roles.Maintainer));
    }

    private async Task<AccessScope> AddGroupGrantsAsync(AccessScope scope, List<string> groups, CancellationToken cancellationToken)
    {
        var permissions = await db.ProjectPermissions.AsNoTracking()
            .Where(p => p.PrincipalType == PrincipalType.Group && groups.Contains(p.PrincipalId)).ToListAsync(cancellationToken);
        return permissions.Count == 0 ? scope : Combine(scope, permissions, canManage: true);
    }

    /// <summary>Adds permission grants to a scope. Manage grants only take effect for maintainers (or group grants).</summary>
    internal static AccessScope Combine(AccessScope scope, IEnumerable<ProjectPermission> permissions, bool canManage)
    {
        // Null sets mean "all projects".
        var list = permissions.ToList();
        var readable = scope.ReadableProjects is null ? null : new HashSet<string>(scope.ReadableProjects, StringComparer.Ordinal);
        var manageable = scope.ManageableProjects is null ? null : new HashSet<string>(scope.ManageableProjects, StringComparer.Ordinal);
        // Manage implies read.
        var readGrants = list.Where(p => p.Level >= AccessLevel.Read).ToList();
        if (readable is not null)
        {
            if (readGrants.Any(p => p.ProjectId == ProjectPermission.AllProjects)) readable = null;
            else readable.UnionWith(readGrants.Select(p => p.ProjectId));
        }
        if (canManage && manageable is not null)
        {
            var manageGrants = list.Where(p => p.Level == AccessLevel.Manage).ToList();
            if (manageGrants.Any(p => p.ProjectId == ProjectPermission.AllProjects)) manageable = null;
            else manageable.UnionWith(manageGrants.Select(p => p.ProjectId));
        }
        return scope with { ReadableProjects = readable, ManageableProjects = manageable };
    }

    private static string Display(ApplicationUser user) => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName ?? user.Id : user.DisplayName;
}
