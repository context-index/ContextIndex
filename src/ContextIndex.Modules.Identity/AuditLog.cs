// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Identity;

/// <summary>
/// Persists audited actions and mirrors them to the structured log. Fills what the writer left empty from the ambient
/// <see cref="AuditContext"/> (actor, channel, credential, client address; the system when no entry point set one) and masks secrets
/// in the details whatever the writer passed.
/// </summary>
public sealed class AuditLog(IIdentityDb db, ILogger<AuditLog> logger, IHttpContextAccessor? http = null) : IAuditLog
{
    public const int MaxDetailsLength = 2000;

    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        await AuditContext.CompleteAsync(auditEvent);
        auditEvent.IpAddress ??= http?.HttpContext?.Connection.RemoteIpAddress?.ToString();
        auditEvent.Details = AuditChanges.MaskDetails(auditEvent.Details);
        if (auditEvent.Details?.Length > MaxDetailsLength) auditEvent.Details = auditEvent.Details[..(MaxDetailsLength - 1)] + "…";
        if (auditEvent.Target?.Length > 512) auditEvent.Target = auditEvent.Target[..511] + "…";
        if (auditEvent.Actor.Length > 256) auditEvent.Actor = auditEvent.Actor[..256];
        db.AuditEvents.Add(auditEvent);
        await db.SaveChangesAsync(cancellationToken);
        ContextIndex.Core.Diagnostics.ProductMetrics.AuditEvent(auditEvent.Action, auditEvent.Success);
        AuditContext.NotifyWritten();
        logger.Log(auditEvent.Success ? LogLevel.Information : LogLevel.Warning,
            "AUDIT {Action} by {Actor} via {Channel} on {Target} success={Success} ip={Ip} credential={Credential}",
            auditEvent.Action, LogText.Printable(auditEvent.Actor), auditEvent.Channel, LogText.Printable(auditEvent.Target), auditEvent.Success, auditEvent.IpAddress, auditEvent.Credential);
    }
}
