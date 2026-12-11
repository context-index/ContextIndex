// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Globalization;
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Usage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// The owner and administrator notifications of the client agent (plan ticket P2-08), raised through the notification system, which decides
/// the recipients, channels and language (<c>NtfTitle_&lt;type&gt;</c> / <c>NtfBody_&lt;type&gt;</c>):
/// <list type="bullet">
/// <item><see cref="NotificationEventTypes.ClientAgentDeviceStale"/>: a device not seen for <see cref="ClientAgentPolicy.StaleDeviceDays"/> (daily check);</item>
/// <item><see cref="NotificationEventTypes.ClientAgentQuotaWarning"/>: the area reached <see cref="ClientAgentPolicy.QuotaWarningPercent"/> of its quota (after a commit);</item>
/// <item><see cref="NotificationEventTypes.ClientAgentQuotaExceeded"/>: a commit was refused because the quota is used up;</item>
/// <item><see cref="NotificationEventTypes.ClientAgentSyncFailed"/>: the index run of a personal project failed, or a folder's content was lost and is
/// uploaded again (to the owner only: the event names the personal project, which hides it from everyone else);</item>
/// <item><see cref="NotificationEventTypes.ClientAgentRevokedDeviceCalling"/>: a revoked device keeps calling (at most once a day per device);</item>
/// <item><see cref="NotificationEventTypes.ClientAgentTokenReuse"/>: a superseded device token was used, the device was revoked (critical, administrators).</item>
/// </list>
/// Texts carry device names, the owner's display name and numbers; never paths, folder names or content. Each kind is counted
/// (<c>agent.notification.*</c>).
/// </summary>
public sealed class ClientAgentAlerts(IServiceProvider services, TimeProvider time) : IDomainEventHandler<IndexRunCompleted>
{
    /// <summary>A revoked device that keeps calling is reported at most this often.</summary>
    public static readonly TimeSpan RevokedCallingInterval = TimeSpan.FromDays(1);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> revokedCalls = new();

    private INotificationPublisher Publisher => services.GetService<INotificationPublisher>() ?? NullNotificationPublisher.Instance;

    public Task DeviceStaleAsync(AgentDevice device, string ownerName, int days, CancellationToken cancellationToken) =>
        PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.ClientAgentDeviceStale, Severity = NotificationSeverity.Warning,
            Title = $"Device {device.Name} not seen for {days} days", Body = $"The client agent of {ownerName} on {device.Name} has not connected since {Day(device.LastSeenAt)}. " +
                "Start the agent on that computer, or revoke the device.",
            Arguments = [device.Name, N(days), ownerName, Day(device.LastSeenAt)], Link = "/account/agent", UserId = device.OwnerUserId,
            // One notification per absence: a device that comes back and goes away again is reported again.
            DedupKey = $"{NotificationEventTypes.ClientAgentDeviceStale}|{device.Id}|{device.LastSeenAt.UtcTicks}", DedupWindow = TimeSpan.FromDays(3650),
        }, ClientAgentUsage.NotifiedDeviceStale, cancellationToken);

    public Task QuotaWarningAsync(string ownerUserId, string ownerName, long usedBytes, long quotaBytes, int percent, CancellationToken cancellationToken) =>
        PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.ClientAgentQuotaWarning, Severity = NotificationSeverity.Warning,
            Title = $"Personal area of {ownerName} at {percent}% of its quota", Body = $"It uses {Mb(usedBytes)} MB of {Mb(quotaBytes)} MB. " +
                "Remove synced folders you no longer need, or ask an administrator for more space.",
            Arguments = [ownerName, N(percent), Mb(usedBytes), Mb(quotaBytes)], Link = "/account/agent", UserId = ownerUserId,
            DedupKey = $"{NotificationEventTypes.ClientAgentQuotaWarning}|{ownerUserId}", DedupWindow = TimeSpan.FromDays(7),
        }, ClientAgentUsage.NotifiedQuotaWarning, cancellationToken);

    public Task QuotaExceededAsync(string ownerUserId, string ownerName, long quotaBytes, CancellationToken cancellationToken) =>
        PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.ClientAgentQuotaExceeded, Severity = NotificationSeverity.Warning,
            Title = $"Personal area of {ownerName} is full", Body = $"A sync was refused: the quota of {Mb(quotaBytes)} MB is used up. " +
                "Changes are synced again once there is space.",
            Arguments = [ownerName, Mb(quotaBytes)], Link = "/account/agent", UserId = ownerUserId,
            DedupKey = $"{NotificationEventTypes.ClientAgentQuotaExceeded}|{ownerUserId}", DedupWindow = TimeSpan.FromDays(1),
        }, ClientAgentUsage.NotifiedQuotaExceeded, cancellationToken);

    /// <summary>To the owner only: <paramref name="projectId"/> hides the event from everyone who may not read the personal project.</summary>
    public Task SyncFailedAsync(string ownerUserId, string projectId, string projectName, CancellationToken cancellationToken) =>
        PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.ClientAgentSyncFailed, Severity = NotificationSeverity.Warning,
            Title = $"Sync problem in {projectName}", Body = "A synced folder could not be indexed, or its content is uploaded again. The client agent page shows the details.",
            Arguments = [projectName], Link = "/account/agent", UserId = ownerUserId, ProjectId = projectId,
            DedupKey = $"{NotificationEventTypes.ClientAgentSyncFailed}|{projectId}", DedupWindow = TimeSpan.FromHours(12),
        }, ClientAgentUsage.NotifiedSyncFailed, cancellationToken);

    /// <summary>A revoked device presented its token (reported at most once a day per device, also across hosts through the deduplication).</summary>
    public Task RevokedDeviceCallingAsync(AgentDevice device, string ownerName, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (revokedCalls.TryGetValue(device.Id, out var last) && now - last < RevokedCallingInterval) return Task.CompletedTask;
        revokedCalls[device.Id] = now;
        if (revokedCalls.Count > 10_000) revokedCalls.Clear();
        return PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.ClientAgentRevokedDeviceCalling, Severity = NotificationSeverity.Warning,
            Title = $"Revoked device {device.Name} is still calling", Body = $"The client agent of {ownerName} on {device.Name} keeps calling the server with a revoked device token. " +
                "Uninstall the agent on that computer, or enroll it again.",
            Arguments = [device.Name, ownerName], Link = "/admin/client-agents?tab=devices", UserId = device.OwnerUserId,
            DedupKey = $"{NotificationEventTypes.ClientAgentRevokedDeviceCalling}|{device.Id}", DedupWindow = RevokedCallingInterval,
        }, ClientAgentUsage.NotifiedRevokedDeviceCalling, cancellationToken);
    }

    public Task TokenReuseAsync(AgentDevice device, string ownerName, CancellationToken cancellationToken) =>
        PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.ClientAgentTokenReuse, Severity = NotificationSeverity.Critical,
            Title = $"Copied device token suspected: {device.Name} revoked", Body = $"A superseded device token of {ownerName}'s device {device.Name} was used after its rotation. " +
                "The device was revoked; check the computer and enroll it again.",
            Arguments = [device.Name, ownerName], Link = "/admin/client-agents?tab=devices", UserId = device.OwnerUserId,
            DedupKey = $"{NotificationEventTypes.ClientAgentTokenReuse}|{device.Id}", DedupWindow = TimeSpan.FromDays(3650),
        }, ClientAgentUsage.NotifiedTokenReuse, cancellationToken);

    /// <summary>The daily check: every device that is not revoked and was not seen for the policy's days (returns how many were reported).</summary>
    public async Task<int> CheckStaleDevicesAsync(CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var policy = await scope.ServiceProvider.GetRequiredService<ClientAgentPolicyService>().GetAsync(cancellationToken);
        if (!policy.Enabled || policy.StaleDeviceDays <= 0) return 0;
        var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
        var limit = time.GetUtcNow().AddDays(-policy.StaleDeviceDays);
        var stale = (await db.AgentDevices.AsNoTracking().Where(d => d.RevokedAt == null).ToListAsync(cancellationToken)).Where(d => d.LastSeenAt < limit).ToList();
        if (stale.Count == 0) return 0;
        var names = await scope.ServiceProvider.GetRequiredService<IAgentUserDirectory>()
            .NamesAsync(stale.Select(d => d.OwnerUserId).Distinct(StringComparer.Ordinal).ToList(), cancellationToken);
        foreach (var device in stale)
            await DeviceStaleAsync(device, names.GetValueOrDefault(device.OwnerUserId) ?? device.OwnerUserId,
                (int)Math.Floor((time.GetUtcNow() - device.LastSeenAt).TotalDays), cancellationToken);
        return stale.Count;
    }

    /// <summary>A failed index run of a personal project tells its owner.</summary>
    public async Task HandleAsync(IndexRunCompleted domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.Run.Status != IndexRunStatus.Failed || !Core.Security.PersonalProjectIds.IsReserved(domainEvent.Run.ProjectId)) return;
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetService<IClientSyncDb>();
        if (db is null) return;
        var owner = await db.PersonalProjects.AsNoTracking().Where(p => p.ProjectId == domainEvent.Run.ProjectId).Select(p => p.OwnerUserId)
            .FirstOrDefaultAsync(cancellationToken);
        if (owner is null) return;
        var name = await scope.ServiceProvider.GetRequiredService<Projects.IProjectsDb>().Projects.AsNoTracking()
            .Where(p => p.Id == domainEvent.Run.ProjectId).Select(p => p.Name).FirstOrDefaultAsync(cancellationToken) ?? domainEvent.Run.ProjectId;
        await SyncFailedAsync(owner, domainEvent.Run.ProjectId, name, cancellationToken);
    }

    private async Task PublishAsync(NotificationEvent notification, string meter, CancellationToken cancellationToken)
    {
        await Publisher.PublishAsync(notification with { OccurredAt = time.GetUtcNow() }, cancellationToken);
        services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, meter);
    }

    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Mb(long bytes) => (bytes / ClientAgentPolicy.MiB).ToString(CultureInfo.InvariantCulture);

    private static string Day(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
