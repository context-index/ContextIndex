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
    /// <summary>Query text, only when <c>RecordQueryText</c> is enabled (off by default; cleared after the query-text retention).</summary>
    public string? Detail { get; set; }
    /// <summary>Search mode actually used (hybrid, keyword, semantic); null for other operations.</summary>
    public string? Mode { get; set; }
    /// <summary>Search returned results but none was confirmed by both keyword and semantic retrieval (hybrid mode).</summary>
    public bool LowConfidence { get; set; }
    /// <summary>The requested mode could not be served (e.g. semantic search unavailable, results are keyword-only).</summary>
    public bool Degraded { get; set; }
}

public interface IUsageRecorder
{
    void Record(UsageEvent usageEvent);
}
