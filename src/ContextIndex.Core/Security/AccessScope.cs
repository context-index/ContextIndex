// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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
    /// <summary>A scope of the API key of the request (<see cref="ApiKeyScopes"/>), one claim per scope.</summary>
    public const string ApiKeyScope = "contextindex:api_key_scope";
    public const string ProjectScope = "contextindex:project";
    public const string Channel = "contextindex:channel";
    public const string AuthMethod = "contextindex:auth_method";
    /// <summary>A scope of the OAuth access token of the request beyond the read scope (only <see cref="ApiKeyScopes.McpWrite"/>), one claim per scope.</summary>
    public const string OAuthScope = "scope";
    /// <summary>When an external (OIDC) sign-in happened (Unix seconds): the session ends after the configured absolute lifetime.</summary>
    public const string ExternalAuthenticatedAt = "contextindex:external_auth_at";
    /// <summary>When the session signed in (Unix seconds): changes of sign-in methods shortly after a sign-in need no new confirmation.</summary>
    public const string AuthenticatedAt = "contextindex:auth_at";
    /// <summary>The client agent device of a request with a device token (auth method <c>device</c>; only on <c>/api/agent/v1</c>).</summary>
    public const string DeviceId = "contextindex:device_id";
}

public enum AccessLevel { None = 0, Read = 1, Manage = 2 }

/// <summary>
/// What an API key may do besides reading knowledge. A key without scopes (every key created before scopes existed) is read-only.
/// The effective rights are always the intersection of the key's scopes, its project list and the owner's current rights.
/// </summary>
public static class ApiKeyScopes
{
    /// <summary>Knowledge reads (search, documents, graph): every key has it.</summary>
    public const string Read = "read";
    /// <summary>
    /// The owner's non-administrative actions over the HTTP API (channel api only): project management and indexing of the projects the
    /// owner may manage, chat, their own notification settings. Never the owner's credentials (passwords, sign-in methods, recovery codes).
    /// </summary>
    public const string Write = "write";
    /// <summary>Administration over the HTTP API (channel api only); the owner must be an administrator (checked at every request). Implies write.</summary>
    public const string Admin = "admin";

    /// <summary>
    /// The MCP tools of plugins that change data (extension point <c>mcp-tools</c>, plugin API 1.3; <c>McpToolScopes.Write</c>): counts on MCP only and is
    /// independent of write and admin (the built-in MCP tools stay read-only).
    /// </summary>
    public const string McpWrite = "mcp:write";

    public static readonly IReadOnlyList<string> All = [Read, Write, Admin, McpWrite];

    /// <summary>The normalized scopes of a request (lower case, known values, admin implies write, read always); unknown values throw.</summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string>? scopes)
    {
        var set = new HashSet<string>(StringComparer.Ordinal) { Read };
        foreach (var raw in scopes ?? [])
        {
            foreach (var part in raw.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var value = part.ToLowerInvariant();
                if (!All.Contains(value)) throw new ArgumentException($"Unknown API key scope '{part}'. Use read, write, admin or mcp:write.", nameof(scopes));
                set.Add(value);
            }
        }
        if (set.Contains(Admin)) set.Add(Write);
        return All.Where(set.Contains).ToList();
    }

    /// <summary>The scopes stored on a key (empty for read-only keys: read is implied).</summary>
    public static List<string> ForStorage(IEnumerable<string> normalized) => normalized.Where(s => s != Read).ToList();
}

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
    /// <summary>The scopes of the API key of this request (<see cref="ApiKeyScopes"/>); empty without an API key.</summary>
    public IReadOnlyList<string> ApiKeyScopes { get; init; } = [];

    /// <summary>
    /// True for requests with an API key that only reads (no write or admin scope, or one used outside the HTTP API such as MCP, except a key
    /// with <see cref="ApiKeyScopes.McpWrite"/> on MCP, whose plugin MCP tools may change data): such requests never change anything, whatever
    /// the owner may do in the user interface.
    /// </summary>
    public bool IsReadOnlyApiKey => ApiKeyId is not null && !ApiKeyScopes.Contains(Security.ApiKeyScopes.Write)
                                    && !(Channel == "mcp" && ApiKeyScopes.Contains(Security.ApiKeyScopes.McpWrite));

    private static readonly IReadOnlySet<string> NoProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Personal projects of other users (client agent, <see cref="PersonalProjectBoundary"/>): never read or managed by this caller, whatever
    /// <see cref="ReadableProjects"/>, <see cref="ManageableProjects"/>, <see cref="CanManageAll"/> or <see cref="IsAdministrator"/> say. Case-insensitive.
    /// </summary>
    public IReadOnlySet<string> HiddenProjects { get; init; } = NoProjects;

    /// <summary>The caller's own personal projects: readable (they are in <see cref="ReadableProjects"/> unless that is null), never manageable.</summary>
    public IReadOnlySet<string> OwnedPersonalProjects { get; init; } = NoProjects;

    /// <summary>True when <paramref name="projectId"/> is another user's personal project.</summary>
    public bool IsHidden(string projectId) => HiddenProjects.Contains(projectId);

    /// <summary>
    /// True when <see cref="ReadableProjects"/> or <see cref="ManageableProjects"/> alone do not describe the caller's access (personal projects
    /// exist): code that hands project sets to another component (plugins, notifications) uses <see cref="ExplicitReadable"/> instead.
    /// </summary>
    public bool HasPersonalBoundary => HiddenProjects.Count > 0 || OwnedPersonalProjects.Count > 0;

    public bool CanRead(string projectId) =>
        IsAuthenticated && !HiddenProjects.Contains(projectId) && (ReadableProjects is null || ReadableProjects.Contains(projectId));
    public bool CanManage(string projectId) =>
        IsAuthenticated && !HiddenProjects.Contains(projectId) && !OwnedPersonalProjects.Contains(projectId)
        && (CanManageAll || ManageableProjects is null || ManageableProjects.Contains(projectId));

    /// <summary>
    /// The readable projects as a set another component can check without this scope: null ("all") only when no personal project is hidden from
    /// the caller, else the projects of <paramref name="allProjectIds"/> the caller may read.
    /// </summary>
    public IReadOnlySet<string>? ExplicitReadable(IEnumerable<string> allProjectIds) =>
        !HasPersonalBoundary ? ReadableProjects : allProjectIds.Where(CanRead).ToHashSet(StringComparer.Ordinal);

    /// <summary>The manageable projects like <see cref="ExplicitReadable"/> (null: every project).</summary>
    public IReadOnlySet<string>? ExplicitManageable(IEnumerable<string> allProjectIds) =>
        !HasPersonalBoundary ? (CanManageAll ? null : ManageableProjects) : allProjectIds.Where(CanManage).ToHashSet(StringComparer.Ordinal);

    /// <summary>Intersects a requested project list with readable projects. Null request = all readable.</summary>
    public IReadOnlyList<string> FilterReadable(IEnumerable<string> allProjectIds, IEnumerable<string>? requested)
    {
        var candidates = requested?.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase) ?? allProjectIds;
        var known = new HashSet<string>(allProjectIds, StringComparer.OrdinalIgnoreCase);
        // The check runs on the stored id, not on the spelling of the request.
        return candidates.Where(known.Contains).Select(p => known.First(k => string.Equals(k, p, StringComparison.OrdinalIgnoreCase)))
            .Where(CanRead).ToArray();
    }
}

public interface IAccessScopeResolver
{
    Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
}
