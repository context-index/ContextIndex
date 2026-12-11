// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Indexing;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.ClientSync;

/// <summary>The problems the diagnostics name (stable codes; the dashboard shows <c>AgentProblem_&lt;code&gt;</c>).</summary>
public static class ClientAgentProblemCodes
{
    public const string AreaSuspended = "area-suspended";
    public const string DeletionScheduled = "deletion-scheduled";
    public const string OwnerDisabled = "owner-disabled";
    public const string OwnerDeleted = "owner-deleted";
    public const string NotAllowed = "not-allowed";
    public const string QuotaNear = "quota-near";
    public const string QuotaExceeded = "quota-exceeded";
    public const string DeviceStale = "device-stale";
    public const string DeviceRevoked = "device-revoked";
    public const string AgentOutdated = "agent-outdated";
    public const string RotationPending = "rotation-pending";
    public const string ResyncRequired = "resync-required";
    public const string IndexFailed = "index-failed";
    public const string SyncErrors = "sync-errors";
    public const string NeverSynced = "never-synced";

    public static readonly IReadOnlyList<string> All =
    [
        AreaSuspended, DeletionScheduled, OwnerDisabled, OwnerDeleted, NotAllowed, QuotaNear, QuotaExceeded, DeviceStale, DeviceRevoked, AgentOutdated,
        RotationPending, ResyncRequired, IndexFailed, SyncErrors, NeverSynced,
    ];
}

/// <summary>One problem: its code, how serious it is (info, warning, critical), the device or project it is about and how often it occurred.</summary>
public sealed record ClientAgentProblem(string Code, string Severity, Guid? DeviceId = null, string? ProjectId = null, int Count = 1);

/// <summary>A refusal or abort reason of the sync sessions in the diagnostics window, with its count.</summary>
public sealed record ClientAgentErrorCount(string Code, int Count);

/// <summary>The sync sessions of the diagnostics window (<see cref="ClientAgentDiagnosticsService.Window"/>): counts and bytes only.</summary>
public sealed record ClientAgentSessionStats(int Committed, int Aborted, int Expired, int Open, long UploadedBytes, DateTimeOffset? LastCommittedAt,
    IReadOnlyList<ClientAgentErrorCount> Errors);

/// <summary>A synced folder in the diagnostics: ids, state and numbers (never its name or a path).</summary>
public sealed record ClientAgentFolderDiagnostics(Guid FolderId, string ProjectId, string State, long Generation, long FileCount, long TotalBytes,
    DateTimeOffset? LastCommitAt, IndexRunStatus? LastRunStatus, int LastRunFilesFailed);

/// <summary>The diagnostics of one device.</summary>
/// <param name="DaysSinceSeen">Whole days since the device last called the server.</param>
/// <param name="TokenAgeDays">Whole days since its current device token was issued.</param>
/// <param name="RotationPending">A rotated token was issued and the previous one still works (the agent has not confirmed the new one).</param>
/// <param name="AgentOutdated">The agent is older than the policy's minimum version.</param>
public sealed record ClientAgentDeviceDiagnostics(AgentDeviceInfo Device, int DaysSinceSeen, int TokenAgeDays, bool RotationPending, bool AgentOutdated,
    string? MinimumAgentVersion, IReadOnlyList<ClientAgentFolderDiagnostics> Folders, ClientAgentSessionStats Sessions, IReadOnlyList<ClientAgentProblem> Problems);

/// <summary>The diagnostics of one user's personal area and devices.</summary>
/// <param name="OwnerExists">False after the owner was deleted (offboarding).</param>
/// <param name="OwnerActive">Enabled and not locked out.</param>
/// <param name="AllowedByPolicy">The policy allows the owner (with the groups recorded at the last browser sign-in); null when the owner was deleted.</param>
/// <param name="GroupsUpdatedAt">When the owner's identity-provider groups were last recorded (null: never).</param>
/// <param name="QuotaPercent">The share of the quota the stored files use.</param>
public sealed record ClientAgentUserDiagnostics(string OwnerUserId, string? OwnerName, bool OwnerExists, bool OwnerActive, bool? AllowedByPolicy,
    DateTimeOffset? GroupsUpdatedAt, PersonalAreaMetadata Area, int QuotaPercent, IReadOnlyList<ClientAgentDeviceDiagnostics> Devices,
    ClientAgentSessionStats Sessions, IReadOnlyList<ClientAgentProblem> Problems);

/// <summary>
/// The diagnostics panel of the client agent administration (plan ticket P2-08), per device and per user: last contact, token rotation, agent
/// version against the policy's minimum, the folders' states and index runs, the sync sessions of the last <see cref="Window"/> with their
/// refusal reasons, quota use, suspension and offboarding, and a list of problems with stable codes. Metadata only (owner decision Q8):
/// never folder names, paths or content. Administrators only; each view is counted (<c>agent.diagnostics.viewed</c>).
/// </summary>
public sealed class ClientAgentDiagnosticsService(
    IClientSyncDb db,
    IIndexingDb indexing,
    ClientAgentPolicyService policies,
    IAgentUserDirectory users,
    PersonalAreaService areas,
    AgentDeviceService devices,
    TimeProvider time,
    FeatureUsageCounters? usage = null)
{
    /// <summary>The sync sessions of this period are summarized.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    public async Task<ClientAgentDeviceDiagnostics> ForDeviceAsync(AccessScope caller, Guid deviceId, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        var info = (await devices.ListDevicesAsync(caller, true, true, null, cancellationToken)).FirstOrDefault(d => d.Id == deviceId)
                   ?? throw new NotFoundException(ServiceMessages.AgentDeviceNotFound);
        var policy = await policies.GetAsync(cancellationToken);
        var result = await BuildDeviceAsync(info, policy, cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.DiagnosticsViewed);
        return result;
    }

    public async Task<ClientAgentUserDiagnostics> ForUserAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        ArgumentException.ThrowIfNullOrEmpty(ownerUserId);
        var policy = await policies.GetAsync(cancellationToken);
        var user = await users.FindAsync(ownerUserId, cancellationToken);
        var area = await areas.GetAsync(caller, ownerUserId, cancellationToken);
        var hasArea = area.ProjectCount > 0 || area.SourceCount > 0 || area.ActiveDeviceCount > 0
                      || await db.ClientStorage.AnyAsync(s => s.OwnerUserId == ownerUserId, cancellationToken)
                      || await db.AgentDevices.AnyAsync(d => d.OwnerUserId == ownerUserId, cancellationToken);
        if (user is null && !hasArea) throw new NotFoundException(ServiceMessages.AgentAreaNotFound);
        var groupsRow = await db.ClientStorage.AsNoTracking().Where(s => s.OwnerUserId == ownerUserId)
            .Select(s => new { s.Groups, s.GroupsUpdatedAt }).FirstOrDefaultAsync(cancellationToken);
        bool? allowed = user is null ? null : ClientAgentAccess.IsAllowed(policy, user, PersonalAreaAdministration.ParseGroups(groupsRow?.Groups));
        var deviceInfos = await devices.ListDevicesAsync(caller, true, false, ownerUserId, cancellationToken);
        var deviceDiagnostics = new List<ClientAgentDeviceDiagnostics>();
        foreach (var device in deviceInfos) deviceDiagnostics.Add(await BuildDeviceAsync(device, policy, cancellationToken));
        var folderIds = await db.ClientSources.AsNoTracking().Where(s => s.OwnerUserId == ownerUserId).Select(s => s.FolderId).ToListAsync(cancellationToken);
        var sessions = await StatsAsync(folderIds, null, cancellationToken);
        var quotaPercent = area.QuotaBytes > 0 ? (int)Math.Min(100, area.RawBytes * 100 / area.QuotaBytes) : 0;

        var problems = new List<ClientAgentProblem>();
        if (user is null) problems.Add(new(ClientAgentProblemCodes.OwnerDeleted, NotificationLevels.Warning));
        else if (!user.IsActive) problems.Add(new(ClientAgentProblemCodes.OwnerDisabled, NotificationLevels.Warning));
        if (allowed == false && policy.Enabled) problems.Add(new(ClientAgentProblemCodes.NotAllowed, NotificationLevels.Warning));
        if (area.DeletionDueAt is not null) problems.Add(new(ClientAgentProblemCodes.DeletionScheduled, NotificationLevels.Critical));
        else if (area.SuspendedAt is not null) problems.Add(new(ClientAgentProblemCodes.AreaSuspended, NotificationLevels.Warning));
        if (area.Projects.SelectMany(p => p.SourceStates).Contains(ClientSourceStates.QuotaExceeded) || quotaPercent >= 100)
            problems.Add(new(ClientAgentProblemCodes.QuotaExceeded, NotificationLevels.Critical));
        else if (policy.QuotaWarningPercent > 0 && quotaPercent >= policy.QuotaWarningPercent)
            problems.Add(new(ClientAgentProblemCodes.QuotaNear, NotificationLevels.Warning));
        foreach (var project in area.Projects)
        {
            if (project.LastRunStatus == IndexRunStatus.Failed) problems.Add(new(ClientAgentProblemCodes.IndexFailed, NotificationLevels.Warning, ProjectId: project.ProjectId));
            if (project.SourceStates.Contains(ClientSourceStates.ResyncRequired))
                problems.Add(new(ClientAgentProblemCodes.ResyncRequired, NotificationLevels.Info, ProjectId: project.ProjectId));
        }
        problems.AddRange(deviceDiagnostics.SelectMany(d => d.Problems).Where(p => p.Code != ClientAgentProblemCodes.SyncErrors));
        if (sessions.Errors.Sum(e => e.Count) is > 0 and var errors) problems.Add(new(ClientAgentProblemCodes.SyncErrors, NotificationLevels.Warning, Count: errors));
        usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.DiagnosticsViewed);
        return new ClientAgentUserDiagnostics(ownerUserId, user?.DisplayName, user is not null, user?.IsActive == true, allowed, groupsRow?.GroupsUpdatedAt, area,
            quotaPercent, deviceDiagnostics, sessions, Order(problems));
    }

    private async Task<ClientAgentDeviceDiagnostics> BuildDeviceAsync(AgentDeviceInfo info, ClientAgentPolicy policy, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var row = await db.AgentDevices.AsNoTracking().Where(d => d.Id == info.Id).Select(d => new { d.PreviousTokenValidUntil }).FirstAsync(cancellationToken);
        var sources = await db.ClientSources.AsNoTracking().Where(s => s.DeviceId == info.Id).OrderBy(s => s.CreatedAt).ToListAsync(cancellationToken);
        var projectIds = sources.Select(s => s.ProjectId).Distinct(StringComparer.Ordinal).ToList();
        var runs = projectIds.Count == 0 ? [] : await indexing.IndexRuns.AsNoTracking().Where(r => projectIds.Contains(r.ProjectId))
            .Select(r => new { r.ProjectId, r.Status, r.QueuedAt, r.FilesFailed }).ToListAsync(cancellationToken);
        var latest = runs.GroupBy(r => r.ProjectId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.MaxBy(r => r.QueuedAt)!, StringComparer.Ordinal);
        var folders = sources.Select(s =>
        {
            latest.TryGetValue(s.ProjectId, out var run);
            return new ClientAgentFolderDiagnostics(s.FolderId, s.ProjectId, s.State, s.Generation, s.FileCount, s.TotalBytes, s.LastCommitAt, run?.Status, run?.FilesFailed ?? 0);
        }).ToList();
        var sessions = await StatsAsync(null, info.Id, cancellationToken);
        var daysSinceSeen = (int)Math.Max(0, Math.Floor((now - info.LastSeenAt).TotalDays));
        var rotationPending = row.PreviousTokenValidUntil > now;
        var outdated = policy.MinimumAgentVersion is { } minimum && info.AgentVersion is { } version
                       && Core.Versioning.SemanticVersion.TryParse(version, out var actual) && Core.Versioning.SemanticVersion.TryParse(minimum, out var required)
                       && actual!.CompareTo(required) < 0;

        var problems = new List<ClientAgentProblem>();
        if (info.RevokedAt is not null) problems.Add(new(ClientAgentProblemCodes.DeviceRevoked, NotificationLevels.Info, info.Id));
        else if (policy.StaleDeviceDays > 0 && daysSinceSeen >= policy.StaleDeviceDays)
            problems.Add(new(ClientAgentProblemCodes.DeviceStale, NotificationLevels.Warning, info.Id));
        if (outdated) problems.Add(new(ClientAgentProblemCodes.AgentOutdated, NotificationLevels.Warning, info.Id));
        if (rotationPending && info.RevokedAt is null) problems.Add(new(ClientAgentProblemCodes.RotationPending, NotificationLevels.Info, info.Id));
        if (info.RevokedAt is null && folders.Count > 0 && folders.All(f => f.LastCommitAt is null))
            problems.Add(new(ClientAgentProblemCodes.NeverSynced, NotificationLevels.Info, info.Id));
        if (sessions.Errors.Sum(e => e.Count) is > 0 and var errors) problems.Add(new(ClientAgentProblemCodes.SyncErrors, NotificationLevels.Warning, info.Id, Count: errors));
        return new ClientAgentDeviceDiagnostics(info, daysSinceSeen, (int)Math.Max(0, Math.Floor((now - info.TokenIssuedAt).TotalDays)), rotationPending, outdated,
            policy.MinimumAgentVersion, folders, sessions, Order(problems));
    }

    /// <summary>The sessions of the window of some folders, or of one device.</summary>
    private async Task<ClientAgentSessionStats> StatsAsync(IReadOnlyCollection<Guid>? folderIds, Guid? deviceId, CancellationToken cancellationToken)
    {
        var since = time.GetUtcNow() - Window;
        var query = db.ClientSyncSessions.AsNoTracking().Where(s => s.CreatedAt >= since);
        if (folderIds is not null) query = query.Where(s => folderIds.Contains(s.SourceId));
        if (deviceId is { } device) query = query.Where(s => s.DeviceId == device);
        var rows = await query.Select(s => new { s.State, s.Error, s.UploadedBytes, s.CommittedAt }).ToListAsync(cancellationToken);
        var errors = rows.Where(r => r.Error is not null && r.State != ClientSyncSessionStates.Committed)
            .GroupBy(r => r.Error!, StringComparer.Ordinal).Select(g => new ClientAgentErrorCount(g.Key, g.Count()))
            .OrderByDescending(e => e.Count).ThenBy(e => e.Code, StringComparer.Ordinal).ToList();
        return new ClientAgentSessionStats(rows.Count(r => r.State == ClientSyncSessionStates.Committed), rows.Count(r => r.State == ClientSyncSessionStates.Aborted),
            rows.Count(r => r.State == ClientSyncSessionStates.Expired), rows.Count(r => r.State == ClientSyncSessionStates.Open), rows.Sum(r => r.UploadedBytes),
            rows.Max(r => r.CommittedAt), errors);
    }

    private static IReadOnlyList<ClientAgentProblem> Order(List<ClientAgentProblem> problems) =>
        problems.OrderByDescending(p => p.Severity switch { NotificationLevels.Critical => 2, NotificationLevels.Warning => 1, _ => 0 })
            .ThenBy(p => p.Code, StringComparer.Ordinal).ToList();

    private static void EnsureAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }

    /// <summary>The severities of a problem (the ids of the notification severities).</summary>
    private static class NotificationLevels
    {
        public const string Info = Core.Notifications.NotificationSeverities.Info;
        public const string Warning = Core.Notifications.NotificationSeverities.Warning;
        public const string Critical = Core.Notifications.NotificationSeverities.Critical;
    }
}
