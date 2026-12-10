// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.ClientSync;

/// <summary>Whether this installation offers the client agent at all: only a Central mode server (a team server) does.</summary>
public sealed record ClientAgentDeployment(bool Central);

/// <summary>The bookkeeping of the administrator notice (settings key <see cref="ClientAgentNotice.StateKey"/>).</summary>
public sealed record ClientAgentNoticeState
{
    public DateTimeOffset RaisedAt { get; init; }
}

/// <summary>
/// Tells the administrators once that the client agent exists and is switched off. The feature is off by default, so without the notice
/// nobody would find it. Raised through the notification system (type <see cref="NotificationEventTypes.ClientAgentAvailable"/>, in-app for
/// administrators: each administrator dismisses it in the notification bell, which is audited as <c>notifications.acknowledged</c>), only on a
/// Central mode server, only while the policy is off, and only once per installation: the time it was raised is stored before it is published,
/// so restarts, several web hosts on one database and an administrator who switches the feature on and off again never raise it twice.
/// Audited as <c>agent.notice-raised</c>.
/// </summary>
public sealed class ClientAgentNotice(IServiceScopeFactory scopes, ClientAgentPolicyService policies, ClientAgentDeployment deployment, TimeProvider time)
{
    /// <summary>The settings key that records that the notice was raised.</summary>
    public const string StateKey = "client-agents.notice";

    /// <summary>The audit action of the notice.</summary>
    public const string RaisedAction = "agent.notice-raised";

    /// <summary>The English texts (the localized templates are <c>NtfTitle_agent_available</c> and <c>NtfBody_agent_available</c>).</summary>
    public const string Title = "The client agent is available and switched off";
    public const string Body = "Employees can sync folders from their computers into private personal projects. The client agent stays off until an administrator switches it on in the client agent policy.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>When the notice was raised, or null when it was not (yet).</summary>
    public async Task<DateTimeOffset?> RaisedAtAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopes.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<IClientSyncDb>().Settings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == StateKey, cancellationToken);
        if (row is null) return null;
        try { return JsonSerializer.Deserialize<ClientAgentNoticeState>(row.Value, Json)?.RaisedAt; }
        catch (JsonException) { return row.UpdatedAt; }
    }

    /// <summary>Raises the notice when it is due (Central mode, policy off, never raised); true when this call raised it.</summary>
    public async Task<bool> RaiseIfNeededAsync(CancellationToken cancellationToken = default)
    {
        if (!deployment.Central) return false;
        if ((await policies.GetAsync(cancellationToken)).Enabled) return false;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
        if (await db.Settings.AsNoTracking().AnyAsync(s => s.Key == StateKey, cancellationToken)) return false;
        var now = time.GetUtcNow();
        var claimed = await db.InsertIfMissingAsync(new SettingEntry
        {
            Key = StateKey, Value = JsonSerializer.Serialize(new ClientAgentNoticeState { RaisedAt = now }, Json), UpdatedAt = now, UpdatedBy = AuditActor.System.Actor,
        }, cancellationToken);
        // Another web host on the same database raised it at the same moment.
        if (!claimed) return false;
        var publisher = scope.ServiceProvider.GetService<INotificationPublisher>() ?? NullNotificationPublisher.Instance;
        await publisher.PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.ClientAgentAvailable, Severity = NotificationSeverity.Info, Title = Title, Body = Body,
            DedupKey = NotificationEventTypes.ClientAgentAvailable, DedupWindow = TimeSpan.FromDays(3650),
        }, cancellationToken);
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = AuditActor.System.Actor, Channel = AuditChannels.System, Action = RaisedAction, Target = ClientAgentPolicyService.SettingsKey,
                Details = "Administrators notified: the client agent is available and switched off",
            }, cancellationToken);
        return true;
    }
}

/// <summary>Web host: raises the administrator notice of the client agent once the server has started (<see cref="ClientAgentNotice"/>).</summary>
public sealed class ClientAgentNoticeService(ClientAgentNotice notice, IHostApplicationLifetime lifetime, ILogger<ClientAgentNoticeService> logger) : IHostedService
{
    private readonly CancellationTokenSource stopping = new();

    public Task StartAsync(CancellationToken cancellationToken)
    {
        lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
        {
            try
            {
                if (await notice.RaiseIfNeededAsync(stopping.Token)) logger.LogInformation("Administrators were notified that the client agent is available and switched off");
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                // Retried at the next start: nothing was recorded unless the claim was written.
                logger.LogWarning(ex, "The client agent notice could not be raised");
            }
        }));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => stopping.CancelAsync();
}
