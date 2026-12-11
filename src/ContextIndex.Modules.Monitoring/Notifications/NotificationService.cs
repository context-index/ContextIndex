// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Notifications;

public static class NotificationKinds
{
    public const string IndexingFailed = "indexing.failed";
    public const string IndexingFileErrors = "indexing.file_errors";
    public const string IndexStale = "index.stale";
    /// <summary>A project in watch mode has a folder that is not watched for changes (watching could not be set up or stopped).</summary>
    public const string IndexingWatchFailed = "indexing.watch_failed";
    public const string EmbeddingUnavailable = "embedding.unavailable";
    public const string DatabaseUnreachable = "database.unreachable";
    public const string CpuHigh = "resource.cpu";
    public const string MemoryHigh = "resource.memory";
    public const string DiskLow = "resource.disk";
    public const string DiskBusy = "resource.disk_active";
    public const string NetworkErrors = "resource.network_errors";
    public const string GpuMemoryHigh = "resource.gpu_memory";
    public const string TemperatureHigh = "resource.temperature";
    public const string ApiErrorSpike = "api.error_spike";
    public const string McpAuthFailures = "mcp.auth_failures";
    /// <summary>Many API/MCP requests were rejected by the rate limits (the request quota) in the last 15 minutes.</summary>
    public const string RateLimited = "usage.rate_limited";
    /// <summary>A SQLite project grew past the size where PostgreSQL + pgvector is recommended (administrators only).</summary>
    public const string LargeSqliteProject = "storage.large_sqlite";
    /// <summary>
    /// The recurring check of the saved PostgreSQL connection failed: it can no longer provision project databases (CREATEDB
    /// revoked, password changed, server unreachable, pgvector missing, runtime role rejected). One open notification, resolved
    /// when a check passes again.
    /// </summary>
    public const string DatabaseConnectorCheckFailed = "storage.connector_check_failed";
    /// <summary>
    /// The storage self-check at startup found leftover project databases (files or databases without a project) or project deletions that
    /// failed. One open notification for administrators, resolved when a later check finds nothing.
    /// </summary>
    public const string StorageCleanupNeeded = "storage.cleanup_needed";

    /// <summary>Project notifications that only administrators see (they concern server configuration, not the project's content).</summary>
    public static readonly IReadOnlySet<string> AdministratorOnly = new HashSet<string>(StringComparer.Ordinal) { LargeSqliteProject };
}

public sealed record NotificationItem
{
    public long Id { get; init; }
    public required string Kind { get; init; }
    public required string Severity { get; init; }
    public required string Title { get; init; }
    public required string Message { get; init; }
    public string? ProjectId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public int Occurrences { get; init; }
    public DateTimeOffset? ResolvedAt { get; init; }
    public DateTimeOffset? AcknowledgedAt { get; init; }
    public string? AcknowledgedBy { get; init; }
    /// <summary>True for alerts kept in memory only (the database itself is unreachable).</summary>
    public bool Transient { get; init; }
    /// <summary>A personal notification of the notification system (visible to its recipient only).</summary>
    public bool Personal { get; init; }
    /// <summary>Application-relative link of a personal notification.</summary>
    public string? Link { get; init; }
}

public sealed record NotificationList(int Open, int Critical, int Warning, IReadOnlyList<NotificationItem> Items);

/// <summary>Alerts that cannot be stored in the database (database unreachable); kept in memory per process.</summary>
public sealed class NotificationCenter
{
    private readonly ConcurrentDictionary<string, NotificationItem> transient = new(StringComparer.Ordinal);

    public void Raise(string key, NotificationItem item) =>
        transient.AddOrUpdate(key, item, (_, existing) => existing with { UpdatedAt = DateTimeOffset.UtcNow, Occurrences = existing.Occurrences + 1, Message = item.Message });

    public void Resolve(string key) => transient.TryRemove(key, out _);

    public IReadOnlyCollection<NotificationItem> Transient => transient.Values.ToList();
}

/// <summary>
/// In-app notifications. Open notifications are deduplicated by key (repeated conditions increase the occurrence count)
/// and resolved automatically when the condition clears. System notifications are visible to administrators, project
/// notifications to everyone who can read the project, personal notifications (the in-app channel of the notification system)
/// to their recipient only. A new alert, and an alert whose severity rises, is also published to the notification system
/// (e-mail, Telegram, webhooks; docs/NOTIFICATIONS.md) - the thresholds stay the monitoring thresholds.
/// </summary>
public sealed class NotificationService(IMonitoringDb db, NotificationCenter center, INotificationPublisher? publisher = null,
    Core.Auditing.IAuditLog? audit = null)
{
    public Task RaiseAsync(string key, string kind, string severity, string title, string message, string? projectId, CancellationToken cancellationToken) =>
        RaiseAsync(key, kind, severity, title, message, projectId, null, cancellationToken);

    /// <param name="arguments">Arguments of the localized notification templates (<c>NtfTitle_&lt;kind&gt;</c>, <c>NtfBody_&lt;kind&gt;</c>).</param>
    public async Task RaiseAsync(string key, string kind, string severity, string title, string message, string? projectId, IReadOnlyList<string>? arguments,
        CancellationToken cancellationToken)
    {
        var open = await db.Notifications.FirstOrDefaultAsync(n => n.Key == key && n.ResolvedAt == null && n.UserId == null, cancellationToken);
        var publish = open is null || NotificationSeverities.Parse(severity) > NotificationSeverities.Parse(open.Severity);
        if (open is null)
        {
            db.Notifications.Add(new MonitoringNotification
            {
                Key = Limit(key, 200), Kind = kind, Severity = severity, Title = Limit(title, 200), Message = Limit(message, 1000), ProjectId = projectId,
            });
        }
        else
        {
            open.UpdatedAt = DateTimeOffset.UtcNow;
            open.Occurrences++;
            open.Message = Limit(message, 1000);
            open.Severity = severity;
        }
        await db.SaveChangesAsync(cancellationToken);
        if (publish && publisher is not null)
            await publisher.PublishAsync(new NotificationEvent
            {
                Type = kind, Severity = NotificationSeverities.Parse(severity), Title = title, Body = message, Arguments = arguments ?? [], ProjectId = projectId,
                Link = LinkFor(kind, projectId), DedupKey = key + "|" + severity, ShownInBell = true,
            }, cancellationToken);
    }

    /// <summary>Where a notification of a kind leads in the application.</summary>
    public static string? LinkFor(string kind, string? projectId) => kind switch
    {
        NotificationKinds.IndexingFailed or NotificationKinds.IndexingFileErrors or NotificationKinds.IndexStale when projectId is not null =>
            "/indexing?project=" + Uri.EscapeDataString(projectId),
        NotificationKinds.LargeSqliteProject or NotificationKinds.IndexingWatchFailed when projectId is not null => "/projects/" + Uri.EscapeDataString(projectId),
        NotificationKinds.CpuHigh or NotificationKinds.MemoryHigh or NotificationKinds.DiskLow or NotificationKinds.DiskBusy or NotificationKinds.NetworkErrors
            or NotificationKinds.GpuMemoryHigh or NotificationKinds.TemperatureHigh => "/monitoring/system",
        NotificationKinds.ApiErrorSpike or NotificationKinds.RateLimited => "/monitoring/api",
        NotificationKinds.McpAuthFailures => "/monitoring/mcp",
        NotificationKinds.EmbeddingUnavailable => "/monitoring/models",
        NotificationKinds.DatabaseUnreachable => "/operations",
        NotificationKinds.DatabaseConnectorCheckFailed or NotificationKinds.StorageCleanupNeeded => "/admin/database-connections",
        _ => null,
    };

    /// <summary>Resolves open notifications whose key starts with <paramref name="keyPrefix"/> and is not in <paramref name="keep"/>.</summary>
    public async Task<int> ResolveAsync(string keyPrefix, IReadOnlySet<string> keep, CancellationToken cancellationToken)
    {
        var open = await db.Notifications.Where(n => n.ResolvedAt == null && n.UserId == null && n.Key.StartsWith(keyPrefix)).ToListAsync(cancellationToken);
        var resolved = 0;
        foreach (var notification in open.Where(n => !keep.Contains(n.Key)))
        {
            notification.ResolvedAt = DateTimeOffset.UtcNow;
            resolved++;
        }
        if (resolved > 0) await db.SaveChangesAsync(cancellationToken);
        return resolved;
    }

    public async Task<NotificationList> ListAsync(AccessScope scope, bool includeResolved, string? projectId, int limit, CancellationToken cancellationToken)
    {
        var query = db.Notifications.AsNoTracking();
        if (!includeResolved) query = query.Where(n => n.ResolvedAt == null);
        if (projectId is not null) query = query.Where(n => n.ProjectId == projectId);
        // Personal notifications of other users are never loaded.
        var userId = scope.UserId;
        query = query.Where(n => n.UserId == null || n.UserId == userId);
        var rows = await query.OrderByDescending(n => n.UpdatedAt).Take(2000).ToListAsync(cancellationToken);
        var visible = rows.Where(n => Visible(scope, n)).Select(ToItem).ToList();
        if (scope.IsAdministrator && projectId is null) visible.InsertRange(0, center.Transient.Where(n => n.ProjectId is null || !scope.IsHidden(n.ProjectId)));
        var open = visible.Where(n => n.ResolvedAt is null).ToList();
        return new NotificationList(open.Count, open.Count(n => n.Severity == "critical"), open.Count(n => n.Severity == "warning"),
            visible.Take(Math.Clamp(limit, 1, 500)).ToList());
    }

    public async Task<NotificationItem> AcknowledgeAsync(AccessScope scope, long id, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (notification is null || !Visible(scope, notification)) throw new NotFoundException("Notification not found.");
        // Personal notifications: their recipient (acknowledging also resolves them); system notifications: administrators;
        // project notifications: callers who can manage the project.
        if (notification.UserId is null && (notification.ProjectId is null ? !scope.IsAdministrator : !scope.CanManage(notification.ProjectId)))
            throw new AccessDeniedException("You cannot acknowledge this notification.");
        notification.AcknowledgedAt ??= DateTimeOffset.UtcNow;
        notification.AcknowledgedBy ??= Limit(scope.DisplayName, 256);
        if (notification.UserId is not null) notification.ResolvedAt ??= notification.AcknowledgedAt;
        await db.SaveChangesAsync(cancellationToken);
        if (audit is not null)
            await audit.WriteAsync(new Core.Auditing.AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "notifications.acknowledged", Target = id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Details = $"kind: {notification.Kind}" + (notification.ProjectId is null ? "" : $"; project: {notification.ProjectId}"),
            }, cancellationToken);
        return ToItem(notification);
    }

    private static bool Visible(AccessScope scope, MonitoringNotification n) =>
        n.UserId is not null ? scope.IsAuthenticated && string.Equals(n.UserId, scope.UserId, StringComparison.Ordinal)
        : n.ProjectId is not null && scope.IsHidden(n.ProjectId) ? false
        : n.ProjectId is null || NotificationKinds.AdministratorOnly.Contains(n.Kind) ? scope.IsAdministrator : scope.CanRead(n.ProjectId);

    private static NotificationItem ToItem(MonitoringNotification n) => new()
    {
        Id = n.Id, Kind = n.Kind, Severity = n.Severity, Title = n.Title, Message = n.Message, ProjectId = n.ProjectId, CreatedAt = n.CreatedAt,
        UpdatedAt = n.UpdatedAt, Occurrences = n.Occurrences, ResolvedAt = n.ResolvedAt, AcknowledgedAt = n.AcknowledgedAt, AcknowledgedBy = n.AcknowledgedBy,
        Personal = n.UserId is not null, Link = n.Link,
    };

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];
}
