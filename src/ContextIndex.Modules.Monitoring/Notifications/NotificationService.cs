using System.Collections.Concurrent;
using ContextIndex.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Notifications;

public static class NotificationKinds
{
    public const string IndexingFailed = "indexing.failed";
    public const string IndexingFileErrors = "indexing.file_errors";
    public const string IndexStale = "index.stale";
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
    /// <summary>A SQLite project grew past the size where PostgreSQL + pgvector is recommended (administrators only).</summary>
    public const string LargeSqliteProject = "storage.large_sqlite";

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
/// notifications to everyone who can read the project.
/// </summary>
public sealed class NotificationService(IMonitoringDb db, NotificationCenter center)
{
    public async Task RaiseAsync(string key, string kind, string severity, string title, string message, string? projectId, CancellationToken cancellationToken)
    {
        var open = await db.Notifications.FirstOrDefaultAsync(n => n.Key == key && n.ResolvedAt == null, cancellationToken);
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
    }

    /// <summary>Resolves open notifications whose key starts with <paramref name="keyPrefix"/> and is not in <paramref name="keep"/>.</summary>
    public async Task<int> ResolveAsync(string keyPrefix, IReadOnlySet<string> keep, CancellationToken cancellationToken)
    {
        var open = await db.Notifications.Where(n => n.ResolvedAt == null && n.Key.StartsWith(keyPrefix)).ToListAsync(cancellationToken);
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
        var rows = await query.OrderByDescending(n => n.UpdatedAt).Take(2000).ToListAsync(cancellationToken);
        var visible = rows.Where(n => Visible(scope, n.Kind, n.ProjectId)).Select(ToItem).ToList();
        if (scope.IsAdministrator && projectId is null) visible.InsertRange(0, center.Transient);
        var open = visible.Where(n => n.ResolvedAt is null).ToList();
        return new NotificationList(open.Count, open.Count(n => n.Severity == "critical"), open.Count(n => n.Severity == "warning"),
            visible.Take(Math.Clamp(limit, 1, 500)).ToList());
    }

    public async Task<NotificationItem> AcknowledgeAsync(AccessScope scope, long id, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (notification is null || !Visible(scope, notification.Kind, notification.ProjectId)) throw new NotFoundException("Notification not found.");
        // System notifications: administrators; project notifications: callers who can manage the project.
        if (notification.ProjectId is null ? !scope.IsAdministrator : !scope.CanManage(notification.ProjectId))
            throw new AccessDeniedException("You cannot acknowledge this notification.");
        notification.AcknowledgedAt ??= DateTimeOffset.UtcNow;
        notification.AcknowledgedBy ??= Limit(scope.DisplayName, 256);
        await db.SaveChangesAsync(cancellationToken);
        return ToItem(notification);
    }

    private static bool Visible(AccessScope scope, string kind, string? projectId) =>
        projectId is null || NotificationKinds.AdministratorOnly.Contains(kind) ? scope.IsAdministrator : scope.CanRead(projectId);

    private static NotificationItem ToItem(MonitoringNotification n) => new()
    {
        Id = n.Id, Kind = n.Kind, Severity = n.Severity, Title = n.Title, Message = n.Message, ProjectId = n.ProjectId, CreatedAt = n.CreatedAt,
        UpdatedAt = n.UpdatedAt, Occurrences = n.Occurrences, ResolvedAt = n.ResolvedAt, AcknowledgedAt = n.AcknowledgedAt, AcknowledgedBy = n.AcknowledgedBy,
    };

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];
}
