namespace ContextIndex.Core.Auditing;

/// <summary>Security-relevant event (logins, permission changes, key management, configuration).</summary>
public sealed class AuditEvent
{
    public long Id { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public string Actor { get; set; } = "";
    public string? ActorId { get; set; }
    public string Action { get; set; } = "";
    public string? Target { get; set; }
    public bool Success { get; set; } = true;
    public string? IpAddress { get; set; }
    public string? Details { get; set; }
}

public interface IAuditLog
{
    Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default);
}

/// <summary>Usage of retrieval operations, used for statistics (no query text by default).</summary>
public sealed class UsageEvent
{
    public long Id { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>ui | api | mcp | cli</summary>
    public string Channel { get; set; } = "";
    public string Operation { get; set; } = "";
    public string? ProjectId { get; set; }
    public string? UserId { get; set; }
    public int DurationMs { get; set; }
    public int ResultCount { get; set; }
    public bool Success { get; set; } = true;
    public string? Detail { get; set; }
}

public interface IUsageRecorder
{
    void Record(UsageEvent usageEvent);
}
