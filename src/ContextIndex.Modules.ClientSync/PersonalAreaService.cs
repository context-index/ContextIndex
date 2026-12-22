// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.ClientSync;

/// <summary>What an administrator sees of one personal project: never its name, folder names, paths or content.</summary>
/// <param name="ProjectId">The random id (<c>u-xxxxxxxxxx</c>).</param>
/// <param name="SourceStates">The states of its synced folders (<see cref="ClientSourceStates"/>).</param>
/// <param name="LastRunStatus">The status of its latest index run, or null before the first run.</param>
/// <param name="LastRunFilesFailed">Files that failed in that run.</param>
public sealed record PersonalProjectMetadata(
    string ProjectId, DateTimeOffset CreatedAt, bool Suspended, int SourceCount, long FileCount, long TotalBytes, DateTimeOffset? LastCommitAt,
    IReadOnlyList<string> SourceStates, IndexRunStatus? LastRunStatus, DateTimeOffset? LastRunFinishedAt, int LastRunFilesFailed);

/// <summary>What an administrator sees of one employee's personal area (client agent): counts, bytes, states and run status.</summary>
/// <param name="QuotaBytes">The effective quota: the override, else the largest quota of the user's groups, else the policy's.</param>
/// <param name="QuotaSource">Where <paramref name="QuotaBytes"/> comes from (<see cref="ClientAgentQuotaSources"/>).</param>
/// <param name="QuotaGroup">The group whose quota applies (null unless the source is the group).</param>
/// <param name="PolicyQuotaBytes">The quota without an own one (the groups' or the policy's per user).</param>
/// <param name="SuspendedAt">When the area was suspended (null: it is not).</param>
/// <param name="SuspensionReason"><see cref="PersonalAreaSuspensions"/>.</param>
/// <param name="DeletionDueAt">Offboarding: the owner was deleted, the area is deleted at this time.</param>
public sealed record PersonalAreaMetadata(
    string OwnerUserId, int ProjectCount, int SourceCount, int ActiveDeviceCount, long FileCount, long TotalBytes, long StoredBytes,
    long? QuotaOverrideBytes, DateTimeOffset? LastCommitAt, IReadOnlyList<PersonalProjectMetadata> Projects, long QuotaBytes = 0,
    DateTimeOffset? SuspendedAt = null, string? SuspensionReason = null, DateTimeOffset? DeletionDueAt = null, long RawBytes = 0, string? OwnerName = null,
    string QuotaSource = ClientAgentQuotaSources.Default, string? QuotaGroup = null, long PolicyQuotaBytes = 0);

/// <summary>
/// The administrators' view of the personal areas (plan decision Q8: metadata only). It is the only way an administrator learns about another
/// user's personal projects: every read of content (search, documents, graph, chat, MCP, exports, runs and their logs) refuses them through
/// <see cref="AccessScope.HiddenProjects"/>. Content access for administrators (break-glass) does not exist.
/// </summary>
public sealed class PersonalAreaService(IClientSyncDb db, IIndexingDb indexing, ClientAgentPolicyService? policies = null, IAgentUserDirectory? users = null)
{
    /// <summary>Every user's area that has a personal project, a synced folder or a device.</summary>
    public async Task<IReadOnlyList<PersonalAreaMetadata>> ListAsync(AccessScope scope, CancellationToken cancellationToken = default)
    {
        EnsureAdministrator(scope);
        var projects = await db.PersonalProjects.AsNoTracking().ToListAsync(cancellationToken);
        var owners = projects.Select(p => p.OwnerUserId)
            .Concat(await db.AgentDevices.AsNoTracking().Where(d => d.RevokedAt == null).Select(d => d.OwnerUserId).ToListAsync(cancellationToken))
            // Areas without projects that are suspended, scheduled for deletion or have their own quota.
            .Concat(await db.ClientStorage.AsNoTracking().Where(s => s.SuspendedAt != null || s.DeletionDueAt != null || s.QuotaOverrideBytes != null || s.StoredBytes > 0)
                .Select(s => s.OwnerUserId).ToListAsync(cancellationToken))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var result = new List<PersonalAreaMetadata>(owners.Count);
        foreach (var owner in owners) result.Add(await BuildAsync(owner, projects.Where(p => p.OwnerUserId == owner).ToList(), cancellationToken));
        return result;
    }

    /// <summary>One user's area (empty counts when the user has none).</summary>
    public async Task<PersonalAreaMetadata> GetAsync(AccessScope scope, string ownerUserId, CancellationToken cancellationToken = default)
    {
        EnsureAdministrator(scope);
        var projects = await db.PersonalProjects.AsNoTracking().Where(p => p.OwnerUserId == ownerUserId).ToListAsync(cancellationToken);
        return await BuildAsync(ownerUserId, projects, cancellationToken);
    }

    private static void EnsureAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }

    private async Task<PersonalAreaMetadata> BuildAsync(string owner, List<PersonalProject> projects, CancellationToken cancellationToken)
    {
        var sources = await db.ClientSources.AsNoTracking().Where(s => s.OwnerUserId == owner)
            .Select(s => new { s.ProjectId, s.FileCount, s.TotalBytes, s.LastCommitAt, s.State }).ToListAsync(cancellationToken);
        var devices = await db.AgentDevices.AsNoTracking().CountAsync(d => d.OwnerUserId == owner && d.RevokedAt == null, cancellationToken);
        var storage = await db.ClientStorage.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == owner, cancellationToken);
        var ids = projects.Select(p => p.ProjectId).ToList();
        var runs = ids.Count == 0 ? [] : await indexing.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId))
            .Select(r => new { r.ProjectId, r.Status, r.QueuedAt, r.FinishedAt, r.FilesFailed }).ToListAsync(cancellationToken);
        var latest = runs.GroupBy(r => r.ProjectId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.MaxBy(r => r.QueuedAt)!, StringComparer.Ordinal);
        var items = projects.OrderBy(p => p.CreatedAt).Select(p =>
        {
            var own = sources.Where(s => s.ProjectId == p.ProjectId).ToList();
            latest.TryGetValue(p.ProjectId, out var run);
            return new PersonalProjectMetadata(p.ProjectId, p.CreatedAt, p.SuspendedAt is not null, own.Count, own.Sum(s => s.FileCount), own.Sum(s => s.TotalBytes),
                own.Max(s => s.LastCommitAt), own.Select(s => s.State).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
                run?.Status, run?.FinishedAt, run?.FilesFailed ?? 0);
        }).ToList();
        var policy = policies is null ? new ClientAgentPolicy() : await policies.GetAsync(cancellationToken);
        var quota = policy.QuotaFor(storage);
        return new PersonalAreaMetadata(owner, items.Count, sources.Count, devices, sources.Sum(s => s.FileCount), sources.Sum(s => s.TotalBytes),
            storage?.StoredBytes ?? 0, storage?.QuotaOverrideBytes, sources.Max(s => s.LastCommitAt), items, quota.Bytes,
            storage?.SuspendedAt, storage?.SuspensionReason, storage?.DeletionDueAt, storage?.RawBytes ?? 0,
            users is null ? null : (await users.FindAsync(owner, cancellationToken))?.DisplayName,
            quota.Source, quota.Group, policy.QuotaFor(new ClientStorageUsage { Groups = storage?.Groups }).Bytes);
    }
}
