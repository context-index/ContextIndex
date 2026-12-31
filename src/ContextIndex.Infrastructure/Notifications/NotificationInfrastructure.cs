// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Notifications;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Notifications;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Notifications;

/// <summary>Encrypts notification secrets with the installation's Data Protection key ring (same in every host).</summary>
public sealed class NotificationSecretProtector(DataPaths paths, ContextIndexOptions options) : INotificationSecretProtector
{
    private const string Purpose = "ContextIndex.Notifications.Secrets.v1";
    private readonly Lazy<IDataProtector> protector = new(() =>
        DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection).CreateProtector(Purpose));

    public string Protect(string value) => protector.Value.Protect(value);

    public string? Unprotect(string protectedValue)
    {
        try { return protector.Value.Unprotect(protectedValue); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }
}

/// <summary>The in-app channel: a personal entry in the notification bell (<c>ci_notifications</c> with the recipient's user id).</summary>
public sealed class InAppNotificationSink(IMonitoringDb db) : IInAppNotificationSink
{
    public async Task DeliverAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        db.Notifications.Add(new MonitoringNotification
        {
            Key = $"user:{delivery.UserId}:{delivery.Id}", Kind = delivery.EventType, Severity = delivery.Severity,
            Title = Limit(delivery.Title, 200), Message = Limit(delivery.Body, 1000), ProjectId = delivery.ProjectId, UserId = delivery.UserId,
            Link = delivery.Link, CreatedAt = delivery.CreatedAt, UpdatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>
/// Turns security-relevant audit events into notifications (sign-in lockouts, new API keys, administrative changes, failed project
/// database changes). Decorates the audit log, so every place that audits such an action notifies without its own code.
/// </summary>
public sealed class NotifyingAuditLog(Modules.Identity.AuditLog inner, INotificationPublisher publisher) : IAuditLog
{
    /// <summary>Audited actions reported as "administrative change".</summary>
    public static readonly IReadOnlySet<string> AdminActions = new HashSet<string>(StringComparer.Ordinal)
    {
        "user.created", "user.updated", "user.deleted", "user.password-reset", "user.unlocked", "user.recovery-code-used",
        "user.recovery-codes-regenerated", "user.password-reset-by-email", "user.provisioned-external", "setup.administrator-created",
        "permission.granted", "permission.revoked", "settings.updated", "monitoring-settings.updated", "storage.defaults-updated",
        "oauth.client-created", "oauth.client-updated", "oauth.client-deleted", "oauth.client-registered", "chat.settings-changed",
        "notifications.settings-updated", "notifications.secret-stored", "notifications.secret-removed", "notifications.webhook-created",
        "notifications.webhook-updated", "notifications.webhook-deleted", "project.created", "project.deleted", "embedding-profile.created",
        "usage-statistics.enabled", "usage-statistics.disabled", "usage-statistics.deleted",
        "observability.settings-updated", "observability.headers-stored", "observability.headers-removed", "observability.short-interval-confirmed",
        "logs.auto-delete-enabled", "logs.deleted", "logs.security-deleted",
        "sign-in.policy-updated", "sign-in.secret-stored", "sign-in.secret-removed", "user.sign-in-methods-reset", "agent.policy-changed",
    };

    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        await inner.WriteAsync(auditEvent, cancellationToken);
        if (ToNotification(auditEvent) is { } notification) await publisher.PublishAsync(notification, cancellationToken);
    }

    /// <summary>The notification of an audit event, or null (texts carry names and action ids only, never audit details).</summary>
    public static NotificationEvent? ToNotification(AuditEvent audit)
    {
        var actor = Short(audit.Actor);
        var target = Short(audit.Target ?? "");
        switch (audit.Action)
        {
            case "login.locked-out":
                return new NotificationEvent
                {
                    Type = NotificationEventTypes.SignInLockout, Severity = NotificationSeverity.Warning,
                    Title = $"Account {actor} locked after failed sign-ins", Body = "Further sign-in attempts are refused until the lockout ends.",
                    Arguments = [actor], Link = "/admin/users", UserId = audit.ActorId, DedupKey = $"{NotificationEventTypes.SignInLockout}|{audit.ActorId ?? actor}",
                };
            case "apikey.created" when audit.Success:
                return new NotificationEvent
                {
                    Type = NotificationEventTypes.ApiKeyCreated, Severity = NotificationSeverity.Info,
                    Title = $"New API key {target}", Body = $"Created by {actor}. If this was not you, revoke the key.",
                    Arguments = [target, actor], Link = "/account/api-keys", UserId = audit.ActorId,
                    DedupKey = $"{NotificationEventTypes.ApiKeyCreated}|{audit.ActorId}|{target}",
                };
            case "apikey.rotated" when audit.Success:
                return new NotificationEvent
                {
                    Type = NotificationEventTypes.ApiKeyRotated, Severity = NotificationSeverity.Info,
                    Title = $"API key {target} rotated", Body = $"Rotated by {actor}: the old secret stopped working and a new one was issued. If this was not you, revoke the key.",
                    Arguments = [target, actor], Link = "/account/api-keys", UserId = audit.ActorId,
                    DedupKey = $"{NotificationEventTypes.ApiKeyRotated}|{audit.ActorId}|{target}|{audit.Timestamp.UtcTicks}",
                };
            case "agent.device-enrolled" when audit.Success && audit.ActorId is not null:
                // The owner of the new device (the agent acts as its owner): a device the owner does not know is a copied enrollment code.
                return new NotificationEvent
                {
                    Type = NotificationEventTypes.ClientAgentDeviceEnrolled, Severity = NotificationSeverity.Info,
                    Title = $"New device {target} connected", Body = "A client agent was connected to your account. If this was not you, revoke the device.",
                    Arguments = [target], Link = "/account/agent", UserId = audit.ActorId,
                    DedupKey = $"{NotificationEventTypes.ClientAgentDeviceEnrolled}|{audit.ActorId}|{audit.Credential}",
                };
            case "project.storage.change-failed":
                return new NotificationEvent
                {
                    Type = NotificationEventTypes.StorageChangeFailed, Severity = NotificationSeverity.Warning,
                    Title = $"Database change of project {target} failed", Body = "The project stays on its previous database. See the project's storage page.",
                    Arguments = [target], Link = "/projects/" + Uri.EscapeDataString(audit.Target ?? ""), ProjectId = audit.Target,
                    DedupKey = $"{NotificationEventTypes.StorageChangeFailed}|{audit.Target}",
                };
            case var action when AdminActions.Contains(action) && audit.Success:
                return new NotificationEvent
                {
                    Type = NotificationEventTypes.AdminChange, Severity = NotificationSeverity.Info,
                    Title = $"Administrative change: {action}", Body = target.Length > 0 ? $"{actor} changed {target}." : $"Changed by {actor}.",
                    Arguments = [action, actor, target], Link = "/admin/audit",
                    // Every change is its own event (rate limiting still applies per recipient).
                    DedupKey = $"{NotificationEventTypes.AdminChange}|{action}|{target}|{audit.Timestamp.UtcTicks}",
                };
            default:
                return null;
        }
    }

    private static string Short(string value)
    {
        var line = value.ReplaceLineEndings(" ").Trim();
        return line.Length <= 100 ? line : line[..99] + "…";
    }
}

/// <summary>
/// Service start, stop and recovery after an unclean end (web host): a marker file in the data directory exists while the service
/// runs; when it is still there at the next start, the previous run ended without a clean shutdown (crash, power loss, killed process).
/// </summary>
public sealed class ServiceLifecycleNotifier(INotificationPublisher publisher, DataPaths paths, IHostApplicationLifetime lifetime,
    ILogger<ServiceLifecycleNotifier> logger) : IHostedService
{
    private string Marker => Path.Combine(paths.DataDirectory, "contextindex.running");

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var version = Core.Versioning.ProductInfo.Current.Version;
        DateTimeOffset? previousStart = null;
        try
        {
            if (File.Exists(Marker)) previousStart = File.GetLastWriteTimeUtc(Marker);
            Directory.CreateDirectory(paths.DataDirectory);
            await File.WriteAllTextAsync(Marker, version, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "The run marker could not be written");
        }
        lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
        {
            if (previousStart is { } since)
                await publisher.PublishAsync(new NotificationEvent
                {
                    Type = NotificationEventTypes.CrashRecovered, Severity = NotificationSeverity.Warning,
                    Title = "ContextIndex recovered from an unexpected stop",
                    Body = "The previous run did not shut down cleanly. Interrupted indexing runs are resumed automatically.",
                    Link = "/admin/diagnostics", DedupKey = NotificationEventTypes.CrashRecovered + "|" + since.UtcTicks,
                });
            await publisher.PublishAsync(new NotificationEvent
            {
                Type = NotificationEventTypes.ServiceStarted, Severity = NotificationSeverity.Info, Title = $"ContextIndex {version} started",
                Body = "The service is running.", Arguments = [version], Link = "/operations", DedupKey = NotificationEventTypes.ServiceStarted + "|" + DateTimeOffset.UtcNow.UtcTicks,
            });
        }));
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // Queued in the outbox; delivered now if the dispatcher still runs, otherwise after the next start.
        await publisher.PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.ServiceStopping, Severity = NotificationSeverity.Info, Title = "ContextIndex is stopping",
            Body = "The service was asked to shut down.", Link = "/operations", DedupKey = NotificationEventTypes.ServiceStopping + "|" + DateTimeOffset.UtcNow.UtcTicks,
        }, CancellationToken.None);
        try { File.Delete(Marker); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { logger.LogDebug(ex, "The run marker could not be removed"); }
    }
}

/// <summary>The notification of the opt-in update check (once per new version).</summary>
public sealed class UpdateNotifications(INotificationPublisher publisher)
{
    /// <summary>The English end of the message (the localized template <c>NtfBody_update_available</c> has the same sentence).</summary>
    public const string TurnOffHint = "To stop these messages, turn off update notifications in the notification bell or under Administration → Updates; " +
                                      "you can turn them on again there.";

    /// <param name="security">A newer release's notes have a Security section: a warning, and the title says so.</param>
    public Task PublishAsync(string version, string installed, bool security, CancellationToken cancellationToken) =>
        publisher.PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.UpdateAvailable, Severity = security ? NotificationSeverity.Warning : NotificationSeverity.Info,
            Title = security ? $"Security update: ContextIndex {version} is available" : $"ContextIndex {version} is available",
            // Every channel says how to stop these messages and how to get them back (the in-app notification has a button for it).
            Body = (security
                ? $"Installed: {installed}. The release notes have a Security section; open Updates for the notes and the upgrade steps."
                : $"Installed: {installed}. Open Updates for the release notes and the upgrade steps.") + " " + TurnOffHint,
            Arguments = [version, installed], Link = "/admin/updates",
            // Once per version (a repeated check of the same release is not announced again for 30 days).
            DedupKey = NotificationEventTypes.UpdateAvailable + "|" + version, DedupWindow = TimeSpan.FromDays(30),
        }, cancellationToken);
}
