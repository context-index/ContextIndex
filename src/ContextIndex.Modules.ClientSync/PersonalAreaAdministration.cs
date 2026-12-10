// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using SourceStates = ContextIndex.Modules.ClientSync.ClientSourceStates;

namespace ContextIndex.Modules.ClientSync;

/// <summary>The audit actions of the personal areas (client agent administration and offboarding).</summary>
public static class PersonalAreaAuditActions
{
    public const string Suspended = "agent.area-suspended";
    public const string Resumed = "agent.area-resumed";
    public const string Deleted = "agent.area-deleted";
    public const string QuotaChanged = "agent.area-quota-changed";
    public const string DeletionScheduled = "agent.area-deletion-scheduled";
}

/// <summary>What changed one area (the summary of an administration action or of offboarding).</summary>
/// <param name="Changed">False when the area was already in the requested state (nothing written, nothing audited).</param>
public sealed record PersonalAreaChange(string OwnerUserId, bool Changed, int Projects, int Folders);

/// <summary>
/// The administration of the personal areas (plan ticket P2-06; metadata and state only, never content): suspend, resume, delete, quota
/// override, and offboarding tied to the user lifecycle (owner decision Q10):
/// <list type="bullet">
/// <item>disabling a user suspends the area at once (its devices already fail to authenticate); enabling the user again resumes an area that
/// offboarding suspended (an area an administrator suspended stays suspended);</item>
/// <item>deleting a user suspends the area and schedules its deletion after <see cref="ClientAgentPolicy.OffboardingRetentionDays"/> (0: at once);
/// the daily maintenance (<see cref="DeleteDueAsync"/>) deletes due areas (promotion to a company project, which would keep one, follows in P3);</item>
/// <item>a browser sign-in records the owner's identity-provider groups, against which the policy's allowed groups are evaluated for the
/// owner's devices (requests of a device carry no sign-in claims).</item>
/// </list>
/// Every change is audited (<see cref="PersonalAreaAuditActions"/>) and counted (<see cref="ClientAgentUsage"/>).
/// </summary>
public sealed class PersonalAreaAdministration(
    IClientSyncDb db,
    ProjectService projects,
    ClientAgentPolicyService policies,
    IAgentUserDirectory users,
    ClientSyncMaintenance maintenance,
    IAuditLog audit,
    TimeProvider time,
    FeatureUsageCounters? usage = null) : IUserDeletionParticipant, IUserStatusParticipant, IUserSignInParticipant
{
    /// <summary>How long an administrator's deletion waits for the projects' deletion before it answers (the deletion continues in the background).</summary>
    public static readonly TimeSpan DeletionWait = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private DateTimeOffset Now => time.GetUtcNow();

    // ------------------------------------------------------------------------------------------------------------------------ administrators

    /// <summary>Suspends a user's area: no sync and no new synced folder until it is resumed (<c>agent.area-suspended</c>).</summary>
    public async Task<PersonalAreaChange> SuspendAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        await EnsureAreaAsync(ownerUserId, cancellationToken);
        var change = await SuspendCoreAsync(ownerUserId, PersonalAreaSuspensions.Administrator, caller.DisplayName, cancellationToken);
        if (change.Changed)
            await WriteAsync(caller, PersonalAreaAuditActions.Suspended, ownerUserId,
                $"reason: administrator; projects: {change.Projects}; folders: {change.Folders}", ClientAgentUsage.AreaSuspended, cancellationToken);
        return change;
    }

    /// <summary>Resumes a suspended area (<c>agent.area-resumed</c>); refused while the area of a deleted owner waits for its deletion.</summary>
    public async Task<PersonalAreaChange> ResumeAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        await EnsureAreaAsync(ownerUserId, cancellationToken);
        var row = await db.ClientStorage.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == ownerUserId, cancellationToken);
        if (row?.DeletionDueAt is { } due)
            throw ValidationException.For("area", ServiceMessages.Format(ServiceMessages.AgentAreaOwnerDeleted, due.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        var change = await ResumeCoreAsync(ownerUserId, cancellationToken);
        if (change.Changed)
            await WriteAsync(caller, PersonalAreaAuditActions.Resumed, ownerUserId,
                $"reason: administrator; projects: {change.Projects}; folders: {change.Folders}", ClientAgentUsage.AreaResumed, cancellationToken);
        return change;
    }

    /// <summary>
    /// Deletes a user's area now: every personal project (with its index, folders and content in the store) and the unused content
    /// (<c>agent.area-deleted</c>). The user's devices stay: an allowed owner can sync again into new personal projects.
    /// </summary>
    public async Task<PersonalAreaChange> DeleteAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        await EnsureAreaAsync(ownerUserId, cancellationToken);
        return await DeleteCoreAsync(ownerUserId, caller, "administrator", cancellationToken);
    }

    /// <summary>
    /// Sets the user's own storage quota instead of the policy's (<paramref name="quotaBytes"/> null: the policy's again;
    /// <c>agent.area-quota-changed</c>). Possible before the user has an area.
    /// </summary>
    public async Task<PersonalAreaChange> SetQuotaAsync(AccessScope caller, string ownerUserId, long? quotaBytes, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        ArgumentException.ThrowIfNullOrEmpty(ownerUserId);
        if (quotaBytes is { } bytes && (bytes < ClientAgentPolicyLimits.MinQuotaBytes || bytes > ClientAgentPolicyLimits.MaxQuotaBytes))
            throw ValidationException.For("quotaBytes", ServiceMessages.Format(ServiceMessages.AgentAreaQuotaRange,
                ClientAgentPolicyLimits.MinQuotaBytes / ClientAgentPolicy.MiB, ClientAgentPolicyLimits.MaxQuotaBytes / ClientAgentPolicy.MiB));
        var row = await db.ClientStorage.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == ownerUserId, cancellationToken);
        if (row is null && await users.FindAsync(ownerUserId, cancellationToken) is null) throw new NotFoundException(ServiceMessages.AgentAreaNotFound);
        var previous = row?.QuotaOverrideBytes;
        if (previous == quotaBytes) return new PersonalAreaChange(ownerUserId, false, 0, 0);
        await EnsureRowAsync(ownerUserId, cancellationToken);
        await db.ClientStorage.Where(s => s.OwnerUserId == ownerUserId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.QuotaOverrideBytes, quotaBytes).SetProperty(s => s.UpdatedAt, Now), cancellationToken);
        await WriteAsync(caller, PersonalAreaAuditActions.QuotaChanged, ownerUserId, $"quota: {Quota(previous)} → {Quota(quotaBytes)}",
            ClientAgentUsage.AreaQuotaChanged, cancellationToken);
        return new PersonalAreaChange(ownerUserId, true, 0, 0);
    }

    // ------------------------------------------------------------------------------------------------------------------------ offboarding

    /// <summary>Disabling a user suspends the area at once; enabling the user resumes an area that offboarding suspended.</summary>
    public async Task<string?> UserEnabledChangedAsync(string userId, bool enabled, AccessScope changedBy, CancellationToken cancellationToken)
    {
        if (!await HasAreaAsync(userId, cancellationToken)) return null;
        if (!enabled)
        {
            var change = await SuspendCoreAsync(userId, PersonalAreaSuspensions.Offboarding, changedBy.DisplayName, cancellationToken);
            if (!change.Changed) return null;
            await WriteAsync(changedBy, PersonalAreaAuditActions.Suspended, userId,
                $"reason: owner disabled; projects: {change.Projects}; folders: {change.Folders}", ClientAgentUsage.AreaSuspended, cancellationToken);
            return "personal area suspended";
        }
        var row = await db.ClientStorage.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == userId, cancellationToken);
        if (row is not { SuspensionReason: PersonalAreaSuspensions.Offboarding, DeletionDueAt: null }) return null;
        var resumed = await ResumeCoreAsync(userId, cancellationToken);
        if (!resumed.Changed) return null;
        await WriteAsync(changedBy, PersonalAreaAuditActions.Resumed, userId,
            $"reason: owner enabled again; projects: {resumed.Projects}; folders: {resumed.Folders}", ClientAgentUsage.AreaResumed, cancellationToken);
        return "personal area resumed";
    }

    /// <summary>
    /// Deleting a user suspends the area and schedules its deletion after the policy's retention (<c>agent.area-deletion-scheduled</c>);
    /// with a retention of 0 days the area is deleted at once.
    /// </summary>
    public async Task<string?> UserDeletingAsync(string userId, AccessScope deletedBy, CancellationToken cancellationToken)
    {
        if (!await HasAreaAsync(userId, cancellationToken)) return null;
        var policy = await policies.GetAsync(cancellationToken);
        if (policy.OffboardingRetentionDays == 0)
        {
            var deleted = await DeleteCoreAsync(userId, deletedBy, "owner deleted, no retention", cancellationToken, waitForProjects: false);
            return $"personal area deleted ({deleted.Projects} project(s))";
        }
        var change = await SuspendCoreAsync(userId, PersonalAreaSuspensions.Offboarding, deletedBy.DisplayName, cancellationToken);
        var due = Now.AddDays(policy.OffboardingRetentionDays);
        await db.ClientStorage.Where(s => s.OwnerUserId == userId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.DeletionDueAt, due).SetProperty(s => s.SuspensionReason, PersonalAreaSuspensions.Offboarding)
                .SetProperty(s => s.UpdatedAt, Now), cancellationToken);
        await db.PersonalProjects.Where(p => p.OwnerUserId == userId).ExecuteUpdateAsync(u => u.SetProperty(p => p.RetainUntil, due), cancellationToken);
        await WriteAsync(deletedBy, PersonalAreaAuditActions.DeletionScheduled, userId,
            $"reason: owner deleted; due: {Iso(due)}; retention days: {policy.OffboardingRetentionDays}; projects: {change.Projects}; folders: {change.Folders}",
            ClientAgentUsage.AreaDeletionScheduled, cancellationToken);
        return $"personal area deleted on {due:yyyy-MM-dd}";
    }

    /// <summary>The daily maintenance: deletes the areas whose offboarding retention ended; returns how many.</summary>
    public async Task<int> DeleteDueAsync(CancellationToken cancellationToken)
    {
        var now = Now;
        var due = await db.ClientStorage.AsNoTracking().Where(s => s.DeletionDueAt != null).Select(s => new { s.OwnerUserId, s.DeletionDueAt })
            .ToListAsync(cancellationToken);
        var deleted = 0;
        foreach (var area in due.Where(a => a.DeletionDueAt <= now))
        {
            await DeleteCoreAsync(area.OwnerUserId, AccessScope.LocalAdministrator(AuditChannels.System), "offboarding retention ended", cancellationToken);
            deleted++;
        }
        return deleted;
    }

    // ------------------------------------------------------------------------------------------------------------------------ groups

    /// <summary>A browser sign-in refreshes the groups of a user who has an area or a device (nobody else gets a row).</summary>
    public async Task UserSignedInAsync(string userId, IReadOnlyCollection<string> groups, CancellationToken cancellationToken)
    {
        if (!await db.ClientStorage.AnyAsync(s => s.OwnerUserId == userId, cancellationToken)
            && !await db.AgentDevices.AnyAsync(d => d.OwnerUserId == userId && d.RevokedAt == null, cancellationToken))
            return;
        await RecordGroupsAsync(userId, groups, cancellationToken);
    }

    /// <summary>Records the identity-provider groups of the user's session (enrollment code creation and browser sign-in).</summary>
    public Task RecordGroupsAsync(string userId, IReadOnlyCollection<string> groups, CancellationToken cancellationToken) =>
        RecordGroupsAsync(db, userId, groups, Now, cancellationToken);

    /// <summary>Records <paramref name="groups"/> for <paramref name="userId"/> with the caller's database context.</summary>
    public static async Task RecordGroupsAsync(IClientSyncDb db, string userId, IReadOnlyCollection<string> groups, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var json = SerializeGroups(groups);
        await db.InsertIfMissingAsync(new ClientStorageUsage { OwnerUserId = userId, UpdatedAt = now }, cancellationToken);
        await db.ClientStorage.Where(s => s.OwnerUserId == userId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Groups, json).SetProperty(s => s.GroupsUpdatedAt, now), cancellationToken);
    }

    /// <summary>The groups last recorded for <paramref name="userId"/>, or null when none were recorded.</summary>
    public static async Task<IReadOnlyCollection<string>?> GroupsAsync(IClientSyncDb db, string userId, CancellationToken cancellationToken) =>
        ParseGroups(await db.ClientStorage.AsNoTracking().Where(s => s.OwnerUserId == userId).Select(s => s.Groups).FirstOrDefaultAsync(cancellationToken));

    internal static string SerializeGroups(IReadOnlyCollection<string> groups)
    {
        var kept = new List<string>();
        foreach (var group in groups.Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            kept.Add(group);
            if (JsonSerializer.Serialize(kept, Json).Length > ClientSyncLimits.GroupsLength)
            {
                kept.RemoveAt(kept.Count - 1);
                break;
            }
        }
        return JsonSerializer.Serialize(kept, Json);
    }

    internal static IReadOnlyCollection<string>? ParseGroups(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------ core

    /// <summary>True when the user has a personal project, a synced folder, a storage record or a device that is not revoked.</summary>
    internal async Task<bool> HasAreaAsync(string userId, CancellationToken cancellationToken) =>
        await db.PersonalProjects.AnyAsync(p => p.OwnerUserId == userId, cancellationToken)
        || await db.ClientSources.AnyAsync(s => s.OwnerUserId == userId, cancellationToken)
        || await db.ClientStorage.AnyAsync(s => s.OwnerUserId == userId, cancellationToken)
        || await db.AgentDevices.AnyAsync(d => d.OwnerUserId == userId && d.RevokedAt == null, cancellationToken);

    private async Task EnsureAreaAsync(string ownerUserId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(ownerUserId) || !await HasAreaAsync(ownerUserId, cancellationToken)) throw new NotFoundException(ServiceMessages.AgentAreaNotFound);
    }

    private async Task EnsureRowAsync(string ownerUserId, CancellationToken cancellationToken) =>
        await db.InsertIfMissingAsync(new ClientStorageUsage { OwnerUserId = ownerUserId, UpdatedAt = Now }, cancellationToken);

    /// <summary>
    /// Marks the area, its personal projects and its active folders suspended. Paused folders and folders that need a full sync keep their
    /// state (resuming must not lose it); the area flag alone refuses every sync and every new folder.
    /// </summary>
    private async Task<PersonalAreaChange> SuspendCoreAsync(string ownerUserId, string reason, string actor, CancellationToken cancellationToken)
    {
        var now = Now;
        var by = Limit(actor, ClientSyncLimits.ActorLength);
        await EnsureRowAsync(ownerUserId, cancellationToken);
        var row = await db.ClientStorage.AsNoTracking().FirstAsync(s => s.OwnerUserId == ownerUserId, cancellationToken);
        if (row.SuspendedAt is not null)
        {
            // An administrator's suspension outlasts offboarding: enabling the owner again must not resume it.
            if (reason == PersonalAreaSuspensions.Administrator && row.SuspensionReason != reason && row.DeletionDueAt is null)
                await db.ClientStorage.Where(s => s.OwnerUserId == ownerUserId)
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.SuspensionReason, reason).SetProperty(s => s.SuspendedBy, by), cancellationToken);
            return new PersonalAreaChange(ownerUserId, reason == PersonalAreaSuspensions.Administrator && row.SuspensionReason != reason && row.DeletionDueAt is null, 0, 0);
        }
        await db.ClientStorage.Where(s => s.OwnerUserId == ownerUserId).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.SuspendedAt, now).SetProperty(s => s.SuspendedBy, by).SetProperty(s => s.SuspensionReason, reason).SetProperty(s => s.UpdatedAt, now),
            cancellationToken);
        var projectCount = await db.PersonalProjects.Where(p => p.OwnerUserId == ownerUserId && p.SuspendedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.SuspendedAt, now).SetProperty(p => p.SuspendedBy, by), cancellationToken);
        var folders = await db.ClientSources
            .Where(s => s.OwnerUserId == ownerUserId && (s.State == SourceStates.Active || s.State == SourceStates.QuotaExceeded))
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, SourceStates.Suspended).SetProperty(s => s.UpdatedAt, now), cancellationToken);
        return new PersonalAreaChange(ownerUserId, true, projectCount, folders);
    }

    private async Task<PersonalAreaChange> ResumeCoreAsync(string ownerUserId, CancellationToken cancellationToken)
    {
        var now = Now;
        var row = await db.ClientStorage.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == ownerUserId, cancellationToken);
        if (row?.SuspendedAt is null) return new PersonalAreaChange(ownerUserId, false, 0, 0);
        await db.ClientStorage.Where(s => s.OwnerUserId == ownerUserId).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.SuspendedAt, (DateTimeOffset?)null).SetProperty(s => s.SuspendedBy, (string?)null)
            .SetProperty(s => s.SuspensionReason, (string?)null).SetProperty(s => s.UpdatedAt, now), cancellationToken);
        var projectCount = await db.PersonalProjects.Where(p => p.OwnerUserId == ownerUserId && p.SuspendedAt != null)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.SuspendedAt, (DateTimeOffset?)null).SetProperty(p => p.SuspendedBy, (string?)null), cancellationToken);
        var folders = await db.ClientSources.Where(s => s.OwnerUserId == ownerUserId && s.State == SourceStates.Suspended)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, SourceStates.Active).SetProperty(s => s.UpdatedAt, now), cancellationToken);
        return new PersonalAreaChange(ownerUserId, true, projectCount, folders);
    }

    private async Task<PersonalAreaChange> DeleteCoreAsync(string ownerUserId, AccessScope actor, string reason, CancellationToken cancellationToken,
        bool waitForProjects = true)
    {
        var ids = await db.PersonalProjects.AsNoTracking().Where(p => p.OwnerUserId == ownerUserId).Select(p => p.ProjectId).ToListAsync(cancellationToken);
        var folders = await db.ClientSources.CountAsync(s => s.OwnerUserId == ownerUserId, cancellationToken);
        // Each personal project goes through the normal project deletion (journal, index, storage); its cleanup participant removes the
        // folders' manifests and content from the store.
        foreach (var id in ids) await projects.RequestPersonalDeletionAsync(actor, id, cancellationToken);
        if (waitForProjects)
        {
            var until = Now + DeletionWait;
            foreach (var id in ids)
            {
                var left = until - Now;
                if (left <= TimeSpan.Zero) break;
                await projects.WaitForDeletionAsync(id, left, cancellationToken);
            }
        }
        var ownerExists = await users.FindAsync(ownerUserId, cancellationToken) is not null;
        if (ownerExists)
            await db.ClientStorage.Where(s => s.OwnerUserId == ownerUserId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.DeletionDueAt, (DateTimeOffset?)null).SetProperty(s => s.UpdatedAt, Now), cancellationToken);
        // Content no folder references any more (the folders of projects still being deleted keep theirs until their cleanup).
        await maintenance.CollectAsync(ownerUserId, TimeSpan.Zero, cancellationToken);
        if (!ownerExists) await db.ClientStorage.Where(s => s.OwnerUserId == ownerUserId).ExecuteDeleteAsync(cancellationToken);
        await WriteAsync(actor, PersonalAreaAuditActions.Deleted, ownerUserId, $"reason: {reason}; projects: {ids.Count}; folders: {folders}",
            ClientAgentUsage.AreaDeleted, cancellationToken);
        return new PersonalAreaChange(ownerUserId, true, ids.Count, folders);
    }

    private async Task WriteAsync(AccessScope actor, string action, string ownerUserId, string details, string meter, CancellationToken cancellationToken)
    {
        var system = actor.UserId is null or "local" && actor.Channel == AuditChannels.System;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = system ? AuditActor.System.Actor : actor.DisplayName, ActorId = system ? null : actor.UserId, Action = action, Target = "user " + ownerUserId,
            Details = details, Channel = system ? AuditChannels.System : null,
        }, CancellationToken.None);
        usage?.Count(FeatureUsageKeys.Feature, meter);
    }

    private static void EnsureAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }

    private static string Quota(long? bytes) => bytes is { } b ? $"{b / ClientAgentPolicy.MiB} MB" : "policy";

    private static string Iso(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];
}
