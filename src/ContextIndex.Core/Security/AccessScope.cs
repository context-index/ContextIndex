using System.Security.Claims;

namespace ContextIndex.Core.Security;

public static class Roles
{
    public const string Administrator = "Administrator";
    /// <summary>May manage projects, folders and indexing for projects with Manage permission.</summary>
    public const string Maintainer = "Maintainer";
    /// <summary>Read-only knowledge access for granted projects.</summary>
    public const string Reader = "Reader";

    public static readonly IReadOnlyList<string> All = [Administrator, Maintainer, Reader];

    /// <summary>
    /// The highest project access a role allows: the ceiling of every grant that reaches a user with this role, whether the grant
    /// names the user, one of their roles or one of their identity-provider groups. Administrators and Maintainers may manage;
    /// Readers (and unknown roles) may only read, so a <see cref="AccessLevel.Manage"/> grant counts as <see cref="AccessLevel.Read"/>.
    /// </summary>
    public static AccessLevel Ceiling(string? role) => role is Administrator or Maintainer ? AccessLevel.Manage : AccessLevel.Read;

    /// <summary>The ceiling of a user with these roles: the highest of the roles' ceilings (Read for a user without a role).</summary>
    public static AccessLevel Ceiling(IEnumerable<string> roles) => roles.Select(Ceiling).DefaultIfEmpty(AccessLevel.Read).Max();

    /// <summary>The level a grant gives a user whose roles allow at most <paramref name="ceiling"/>.</summary>
    public static AccessLevel Effective(AccessLevel granted, AccessLevel ceiling) => granted < ceiling ? granted : ceiling;
}

public static class ContextIndexClaims
{
    public const string ApiKeyId = "contextindex:api_key_id";
    public const string ProjectScope = "contextindex:project";
    public const string Channel = "contextindex:channel";
    public const string AuthMethod = "contextindex:auth_method";
    /// <summary>When an external (OIDC) sign-in happened (Unix seconds): the session ends after the configured absolute lifetime.</summary>
    public const string ExternalAuthenticatedAt = "contextindex:external_auth_at";
    /// <summary>When the session signed in (Unix seconds): changes of sign-in methods shortly after a sign-in need no new confirmation.</summary>
    public const string AuthenticatedAt = "contextindex:auth_at";
}

public enum AccessLevel { None = 0, Read = 1, Manage = 2 }

/// <summary>The resolved permissions of the current caller. All knowledge queries are filtered through this.</summary>
public sealed record AccessScope
{
    public static readonly AccessScope Anonymous = new() { IsAuthenticated = false, DisplayName = "anonymous", ReadableProjects = new HashSet<string>() };

    /// <summary>Read access to every project for trusted local processes (local stdio MCP on the same machine).</summary>
    public static AccessScope LocalReader(string channel) => new()
    {
        IsAuthenticated = true, DisplayName = "local", ReadableProjects = null, ManageableProjects = new HashSet<string>(),
        Channel = channel, UserId = "local",
    };

    /// <summary>Full access for the local administrative CLI (requires file-system access to the data directory).</summary>
    public static AccessScope LocalAdministrator(string channel) => new()
    {
        IsAuthenticated = true, DisplayName = "local-admin", IsAdministrator = true, CanManageAll = true,
        ReadableProjects = null, ManageableProjects = null, Channel = channel, UserId = "local",
    };

    public bool IsAuthenticated { get; init; }
    public string? UserId { get; init; }
    public string DisplayName { get; init; } = "";
    public bool IsAdministrator { get; init; }
    /// <summary>True for administrators.</summary>
    public bool CanManageAll { get; init; }
    /// <summary>
    /// Projects that may be read. Null means every project and must only be set explicitly for administrators and
    /// trusted local processes; the default is the empty set (deny by default).
    /// </summary>
    public IReadOnlySet<string>? ReadableProjects { get; init; } = new HashSet<string>();
    /// <summary>Projects that may be managed (settings, folders, indexing). Null means every project.</summary>
    public IReadOnlySet<string>? ManageableProjects { get; init; } = new HashSet<string>();
    public string Channel { get; init; } = "ui";
    public string? ApiKeyId { get; init; }

    public bool CanRead(string projectId) => IsAuthenticated && (ReadableProjects is null || ReadableProjects.Contains(projectId));
    public bool CanManage(string projectId) =>
        IsAuthenticated && (CanManageAll || ManageableProjects is null || ManageableProjects.Contains(projectId));

    /// <summary>Intersects a requested project list with readable projects. Null request = all readable.</summary>
    public IReadOnlyList<string> FilterReadable(IEnumerable<string> allProjectIds, IEnumerable<string>? requested)
    {
        var candidates = requested?.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase) ?? allProjectIds;
        var known = new HashSet<string>(allProjectIds, StringComparer.OrdinalIgnoreCase);
        return candidates.Where(p => known.Contains(p) && CanRead(p)).Select(p => known.First(k => string.Equals(k, p, StringComparison.OrdinalIgnoreCase))).ToArray();
    }
}

public interface IAccessScopeResolver
{
    Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
}
