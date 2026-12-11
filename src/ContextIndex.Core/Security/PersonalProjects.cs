// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace ContextIndex.Core.Security;

/// <summary>
/// The owners of the personal projects (client agent): a personal project is read by its owner only. Administrators and "all projects"
/// grantees never read its content; they get metadata through the dedicated administrator services. An immutable snapshot.
/// </summary>
public sealed class PersonalProjectMap
{
    public static readonly PersonalProjectMap Empty = new([]);

    private static readonly IReadOnlySet<string> None = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> ownerByProject;
    private readonly Dictionary<string, HashSet<string>> projectsByOwner;
    private readonly ConcurrentDictionary<string, IReadOnlySet<string>> hiddenByUser = new(StringComparer.Ordinal);
    private readonly IReadOnlySet<string> all;

    /// <param name="owners">Project id → owner user id.</param>
    public PersonalProjectMap(IEnumerable<KeyValuePair<string, string>> owners)
    {
        ownerByProject = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (projectId, ownerUserId) in owners) ownerByProject[projectId] = ownerUserId;
        projectsByOwner = ownerByProject.GroupBy(p => p.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.Ordinal);
        all = ownerByProject.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public int Count => ownerByProject.Count;

    /// <summary>Every personal project id (case-insensitive set).</summary>
    public IReadOnlySet<string> All => all;

    public bool IsPersonal(string projectId) => ownerByProject.ContainsKey(projectId);

    /// <summary>The owner of a personal project, or null for a company project.</summary>
    public string? OwnerOf(string projectId) => ownerByProject.GetValueOrDefault(projectId);

    /// <summary>The personal projects of <paramref name="userId"/> (case-insensitive set; empty for null).</summary>
    public IReadOnlySet<string> OwnedBy(string? userId) =>
        userId is not null && projectsByOwner.TryGetValue(userId, out var owned) ? owned : None;

    /// <summary>The personal projects <paramref name="userId"/> must never see: everyone else's (case-insensitive set).</summary>
    public IReadOnlySet<string> HiddenFrom(string? userId)
    {
        if (Count == 0) return None;
        return hiddenByUser.GetOrAdd(userId ?? "", id =>
        {
            var owned = OwnedBy(id.Length == 0 ? null : id);
            return owned.Count == 0 ? all : all.Where(p => !owned.Contains(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        });
    }

    /// <summary>This map with one more personal project (a project being created).</summary>
    public PersonalProjectMap With(string projectId, string ownerUserId) =>
        new(ownerByProject.Where(p => !string.Equals(p.Key, projectId, StringComparison.OrdinalIgnoreCase)).Append(new(projectId, ownerUserId)));
}

/// <summary>
/// The port to the ownership of personal projects (implemented by the client agent module). Cached; every change of ownership calls
/// <see cref="Invalidate"/>, and a project being created is announced before it is saved, so it is never visible as a company project.
/// </summary>
public interface IPersonalProjectDirectory
{
    /// <summary>The current owners (cached; loaded from the database when invalidated or expired).</summary>
    Task<PersonalProjectMap> GetAsync(CancellationToken cancellationToken);

    /// <summary>Marks a personal project before its rows are saved: from now on it is hidden from everyone except its owner.</summary>
    void Announce(string projectId, string ownerUserId);

    /// <summary>Drops the cache: the next <see cref="GetAsync"/> reads the database.</summary>
    void Invalidate();
}

/// <summary>A fixed map (hosts and tests without the client agent module).</summary>
public sealed class StaticPersonalProjectDirectory(PersonalProjectMap? map = null) : IPersonalProjectDirectory
{
    private PersonalProjectMap current = map ?? PersonalProjectMap.Empty;

    public Task<PersonalProjectMap> GetAsync(CancellationToken cancellationToken) => Task.FromResult(current);

    public void Announce(string projectId, string ownerUserId) => current = current.With(projectId, ownerUserId);

    public void Invalidate()
    {
    }
}

/// <summary>Ids of personal projects: <c>u-</c> and ten random characters, so the id says nothing about the folder and cannot be guessed.</summary>
public static class PersonalProjectIds
{
    /// <summary>Reserved for personal projects: company projects cannot use it.</summary>
    public const string Prefix = "u-";
    public const int RandomLength = 10;

    /// <summary>Crockford base32 in lower case (no i, l, o, u): 5 bits per character, 50 random bits per id.</summary>
    private const string Alphabet = "0123456789abcdefghjkmnpqrstvwxyz";

    public static string NewId() => Prefix + RandomNumberGenerator.GetString(Alphabet, RandomLength);

    /// <summary>True for an id in the reserved namespace (a company project may not be created with it).</summary>
    public static bool IsReserved(string? projectId) => projectId?.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>True for an id <see cref="NewId"/> could have produced.</summary>
    public static bool IsWellFormed(string? projectId) =>
        projectId is { Length: 12 } && projectId.StartsWith(Prefix, StringComparison.Ordinal) && projectId[2..].All(c => Alphabet.Contains(c));
}

/// <summary>
/// The privacy boundary of personal projects, applied once to every scope a request or a notification recipient gets
/// (<c>AccessScopeResolver</c>): everyone else's personal projects become <see cref="AccessScope.HiddenProjects"/> (refused by
/// <see cref="AccessScope.CanRead"/>, <see cref="AccessScope.CanManage"/> and <see cref="AccessScope.FilterReadable"/>, also for
/// administrators and "all projects" grants), and the owner's own become readable (never manageable: owners act through the client agent
/// endpoints). Owner access is not capped by the role ceiling.
/// </summary>
public static class PersonalProjectBoundary
{
    public static AccessScope Apply(AccessScope scope, PersonalProjectMap map)
    {
        if (!scope.IsAuthenticated || map.Count == 0) return scope;
        var owned = map.OwnedBy(scope.UserId);
        var hidden = map.HiddenFrom(scope.UserId);
        var readable = scope.ReadableProjects;
        if (readable is not null)
        {
            var set = new HashSet<string>(readable.Where(p => !hidden.Contains(p)), StringComparer.Ordinal);
            set.UnionWith(owned);
            readable = set;
        }
        var manageable = scope.ManageableProjects;
        if (manageable is not null && manageable.Any(p => hidden.Contains(p) || owned.Contains(p)))
            manageable = manageable.Where(p => !hidden.Contains(p) && !owned.Contains(p)).ToHashSet(StringComparer.Ordinal);
        return scope with { ReadableProjects = readable, ManageableProjects = manageable, HiddenProjects = hidden, OwnedPersonalProjects = owned };
    }
}
