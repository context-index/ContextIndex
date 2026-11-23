using ContextIndex.Core.Auditing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Identity;

/// <summary>Persists security-relevant events and mirrors them to the structured log.</summary>
public sealed class AuditLog(IIdentityDb db, ILogger<AuditLog> logger, IHttpContextAccessor? http = null) : IAuditLog
{
    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        auditEvent.IpAddress ??= http?.HttpContext?.Connection.RemoteIpAddress?.ToString();
        if (auditEvent.Details?.Length > 2000) auditEvent.Details = auditEvent.Details[..2000];
        db.AuditEvents.Add(auditEvent);
        await db.SaveChangesAsync(cancellationToken);
        ContextIndex.Core.Diagnostics.ProductMetrics.AuditEvent(auditEvent.Action, auditEvent.Success);
        logger.Log(auditEvent.Success ? LogLevel.Information : LogLevel.Warning,
            "AUDIT {Action} by {Actor} on {Target} success={Success} ip={Ip}",
            auditEvent.Action, auditEvent.Actor, auditEvent.Target, auditEvent.Success, auditEvent.IpAddress);
    }
}
