// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Indexing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.ClientSync;

/// <summary>What one user, one team or everyone used of the client agent: numbers and times only, never folder names, paths or content.</summary>
/// <param name="Devices">Connected (not revoked) computers, now.</param>
/// <param name="Projects">Personal projects, now.</param>
/// <param name="Folders">Synced folders, now.</param>
/// <param name="Files">Files of those folders, now.</param>
/// <param name="StoredBytes">The storage the server holds, now.</param>
/// <param name="Syncs">Committed syncs in the period.</param>
/// <param name="FailedSyncs">Aborted or expired syncs in the period.</param>
/// <param name="FilesSynced">Files added, changed, renamed or deleted by the committed syncs.</param>
/// <param name="UploadedBytes">Bytes uploaded in the period.</param>
/// <param name="IndexRuns">Index runs of the personal projects in the period.</param>
/// <param name="IndexingSeconds">The time those runs took.</param>
/// <param name="LastSyncAt">The latest commit of a synced folder.</param>
public sealed record ClientAgentUsageCounts(int Devices, int Projects, int Folders, long Files, long StoredBytes, int Syncs, int FailedSyncs, long FilesSynced,
    long UploadedBytes, int IndexRuns, double IndexingSeconds, DateTimeOffset? LastSyncAt)
{
    public static readonly ClientAgentUsageCounts None = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, null);

    public static ClientAgentUsageCounts Sum(IEnumerable<ClientAgentUsageCounts> counts) => counts.Aggregate(None, (a, b) => new ClientAgentUsageCounts(
        a.Devices + b.Devices, a.Projects + b.Projects, a.Folders + b.Folders, a.Files + b.Files, a.StoredBytes + b.StoredBytes, a.Syncs + b.Syncs,
        a.FailedSyncs + b.FailedSyncs, a.FilesSynced + b.FilesSynced, a.UploadedBytes + b.UploadedBytes, a.IndexRuns + b.IndexRuns,
        a.IndexingSeconds + b.IndexingSeconds, a.LastSyncAt is null || b.LastSyncAt > a.LastSyncAt ? b.LastSyncAt : a.LastSyncAt));
}

/// <summary>The signed-in user's own usage.</summary>
/// <param name="Days">The length of the period (at most the server's usage retention).</param>
/// <param name="QuotaBytes">The user's storage quota.</param>
public sealed record ClientAgentOwnUsage(int Days, DateTimeOffset Since, long QuotaBytes, ClientAgentUsageCounts Usage);

/// <summary>One user's usage, as an administrator sees it.</summary>
/// <param name="Name">The display name, or null when the user was deleted.</param>
/// <param name="Teams">The identity-provider groups recorded at the user's last browser sign-in.</param>
public sealed record ClientAgentUserUsage(string UserId, string? Name, IReadOnlyList<string> Teams, long QuotaBytes, ClientAgentUsageCounts Usage);

/// <summary>The usage of the users of one team (an identity-provider group); a user of several groups counts in each.</summary>
public sealed record ClientAgentTeamUsage(string Team, int Users, ClientAgentUsageCounts Usage);

/// <summary>The usage report of the administrators: every user with a personal area or computer, the teams and the total.</summary>
public sealed record ClientAgentUsageReport(int Days, DateTimeOffset Since, IReadOnlyList<ClientAgentUserUsage> Users, IReadOnlyList<ClientAgentTeamUsage> Teams,
    ClientAgentUsageCounts Total);

/// <summary>
/// Usage reports per user and per team (client agent plan, phase 3), from the data the sync already keeps: nothing new is recorded about
/// users. A user reads only their own; administrators read every user's and the teams' (delegated team administrators are not part of the
/// free core). A team is an identity-provider group. Each view is counted (<c>agent.usage.viewed</c>), like the diagnostics.
/// </summary>
public sealed class ClientAgentUsageReportService(
    IClientSyncDb db,
    IIndexingDb indexing,
    ClientAgentPolicyService policies,
    IAgentUserDirectory users,
    TimeProvider time,
    ISettingsStore? settings = null,
    FeatureUsageCounters? usage = null)
{
    public const int DefaultDays = 30;

    public async Task<ClientAgentOwnUsage> ForCallerAsync(AccessScope caller, int? days, CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || caller.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        var (length, since) = await PeriodAsync(days, cancellationToken);
        var policy = await policies.GetAsync(cancellationToken);
        var own = (await ReadAsync(caller.UserId, since, cancellationToken)).GetValueOrDefault(caller.UserId);
        usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.UsageViewed);
        return new ClientAgentOwnUsage(length, since, own?.QuotaOverrideBytes ?? policy.QuotaBytesPerUser, own?.Counts ?? ClientAgentUsageCounts.None);
    }

    public async Task<ClientAgentUsageReport> ForAllAsync(AccessScope caller, int? days, CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || !caller.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        var (length, since) = await PeriodAsync(days, cancellationToken);
        var policy = await policies.GetAsync(cancellationToken);
        var read = await ReadAsync(null, since, cancellationToken);
        var names = await users.NamesAsync([.. read.Keys], cancellationToken);
        var rows = read.Select(r => new ClientAgentUserUsage(r.Key, names.GetValueOrDefault(r.Key), r.Value.Teams, r.Value.QuotaOverrideBytes ?? policy.QuotaBytesPerUser,
                r.Value.Counts))
            .OrderByDescending(r => r.Usage.StoredBytes).ThenBy(r => r.Name ?? r.UserId, StringComparer.CurrentCultureIgnoreCase).ToList();
        var teams = rows.SelectMany(r => r.Teams.Distinct(StringComparer.OrdinalIgnoreCase).Select(team => (team, r)))
            .GroupBy(t => t.team, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ClientAgentTeamUsage(g.Key, g.Count(), ClientAgentUsageCounts.Sum(g.Select(t => t.r.Usage))))
            .OrderByDescending(t => t.Usage.StoredBytes).ThenBy(t => t.Team, StringComparer.CurrentCultureIgnoreCase).ToList();
        usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.UsageViewed);
        return new ClientAgentUsageReport(length, since, rows, teams, ClientAgentUsageCounts.Sum(rows.Select(r => r.Usage)));
    }

    // The sessions of the period are kept as long as the usage events, so no report reaches further back.
    private async Task<(int Days, DateTimeOffset Since)> PeriodAsync(int? days, CancellationToken cancellationToken)
    {
        var retention = settings is null ? new SystemSettings().UsageRetentionDays : (await settings.GetAsync(cancellationToken)).UsageRetentionDays;
        var length = Math.Clamp(days ?? DefaultDays, 1, Math.Max(1, retention));
        return (length, time.GetUtcNow().AddDays(-length));
    }

    private sealed record UserRead(IReadOnlyList<string> Teams, long? QuotaOverrideBytes, ClientAgentUsageCounts Counts);

    private async Task<Dictionary<string, UserRead>> ReadAsync(string? owner, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var devices = await db.AgentDevices.AsNoTracking().Where(d => d.RevokedAt == null && (owner == null || d.OwnerUserId == owner))
            .Select(d => d.OwnerUserId).ToListAsync(cancellationToken);
        var projects = await db.PersonalProjects.AsNoTracking().Where(p => owner == null || p.OwnerUserId == owner)
            .Select(p => new { p.OwnerUserId, p.ProjectId }).ToListAsync(cancellationToken);
        var sources = await db.ClientSources.AsNoTracking().Where(s => owner == null || s.OwnerUserId == owner)
            .Select(s => new { s.OwnerUserId, s.FolderId, s.FileCount, s.LastCommitAt }).ToListAsync(cancellationToken);
        var storage = await db.ClientStorage.AsNoTracking().Where(s => owner == null || s.OwnerUserId == owner)
            .Select(s => new { s.OwnerUserId, s.StoredBytes, s.QuotaOverrideBytes, s.Groups }).ToListAsync(cancellationToken);

        var folderIds = sources.Select(s => s.FolderId).ToList();
        var sessions = await db.ClientSyncSessions.AsNoTracking()
            .Where(s => s.CreatedAt >= since && s.State != ClientSyncSessionStates.Open && (owner == null || folderIds.Contains(s.SourceId)))
            .GroupBy(s => new { s.SourceId, s.State })
            .Select(g => new { g.Key.SourceId, g.Key.State, Count = g.Count(), Bytes = g.Sum(s => s.UploadedBytes), Files = g.Sum(s => s.Added + s.Changed + s.Deleted + s.Renamed) })
            .ToListAsync(cancellationToken);
        var projectIds = projects.Select(p => p.ProjectId).ToList();
        // ponytail: loads every run of the period (the duration is not a portable SQL sum); aggregate in the database if reports get slow.
        var runs = projectIds.Count == 0 ? [] : await indexing.IndexRuns.AsNoTracking().Where(r => r.QueuedAt >= since && projectIds.Contains(r.ProjectId))
            .Select(r => new { r.ProjectId, r.StartedAt, r.FinishedAt }).ToListAsync(cancellationToken);

        var devicesByOwner = devices.GroupBy(d => d, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var projectsByOwner = projects.ToLookup(p => p.OwnerUserId, p => p.ProjectId, StringComparer.Ordinal);
        var sourcesByOwner = sources.ToLookup(s => s.OwnerUserId, StringComparer.Ordinal);
        var storageByOwner = storage.ToDictionary(s => s.OwnerUserId, StringComparer.Ordinal);
        var sessionsBySource = sessions.ToLookup(s => s.SourceId);
        var runsByProject = runs.ToLookup(r => r.ProjectId, StringComparer.Ordinal);

        var owners = devices.Concat(projects.Select(p => p.OwnerUserId)).Concat(sources.Select(s => s.OwnerUserId))
            .Concat(storage.Where(s => s.StoredBytes > 0).Select(s => s.OwnerUserId)).Distinct(StringComparer.Ordinal);
        return owners.ToDictionary(id => id, id =>
        {
            var own = sourcesByOwner[id].ToList();
            var synced = own.SelectMany(s => sessionsBySource[s.FolderId]).ToList();
            var committed = synced.Where(s => s.State == ClientSyncSessionStates.Committed).ToList();
            var indexed = projectsByOwner[id].SelectMany(p => runsByProject[p]).ToList();
            var stored = storageByOwner.GetValueOrDefault(id);
            var counts = new ClientAgentUsageCounts(devicesByOwner.GetValueOrDefault(id), projectsByOwner[id].Count(), own.Count, own.Sum(s => s.FileCount),
                stored?.StoredBytes ?? 0, committed.Sum(s => s.Count), synced.Where(s => s.State != ClientSyncSessionStates.Committed).Sum(s => s.Count),
                committed.Sum(s => (long)s.Files), synced.Sum(s => s.Bytes), indexed.Count,
                indexed.Sum(r => r is { StartedAt: { } from, FinishedAt: { } to } && to > from ? (to - from).TotalSeconds : 0), own.Max(s => s.LastCommitAt));
            var teams = PersonalAreaAdministration.ParseGroups(stored?.Groups)?.Order(StringComparer.CurrentCultureIgnoreCase).ToList() ?? [];
            return new UserRead(teams, stored?.QuotaOverrideBytes, counts);
        }, StringComparer.Ordinal);
    }
}
