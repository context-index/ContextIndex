// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Auditing;

/// <summary>
/// One audited action: every state change (by users, administrators, the system and its scheduler, the HTTP API, MCP and the CLI) and
/// the security-relevant reads (exports, downloads). <see cref="AuditActions"/> lists every action; the audit log fills the actor,
/// channel, credential and client address from <see cref="AuditContext"/> when the writer leaves them empty, and masks secrets.
/// </summary>
public sealed class AuditEvent
{
    public long Id { get; set; }
    /// <summary>When the action happened (UTC).</summary>
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Who: the user name, "system" or "cli:&lt;operating-system user&gt;".</summary>
    public string Actor { get; set; } = "";
    /// <summary>The user id (null for the system and the CLI).</summary>
    public string? ActorId { get; set; }
    /// <summary>"area.action" in the past tense (see <see cref="AuditActions"/>).</summary>
    public string Action { get; set; } = "";
    public string? Target { get; set; }
    public bool Success { get; set; } = true;
    public string? IpAddress { get; set; }
    /// <summary>Old → new values of a change (secrets masked), or the reason of a failure. Never content (code, queries, chat messages).</summary>
    public string? Details { get; set; }
    /// <summary>How the action arrived: ui, api, mcp, cli, system or agent (<see cref="AuditChannels"/>); null for entries written before the channel was recorded.</summary>
    public string? Channel { get; set; }
    /// <summary>The credential other than a sign-in session: "apikey:&lt;id&gt;" or "oauth:&lt;client id&gt;"; null otherwise.</summary>
    public string? Credential { get; set; }
}

/// <summary>The channels of <see cref="AuditEvent.Channel"/>.</summary>
public static class AuditChannels
{
    public const string Ui = "ui";
    public const string Api = "api";
    public const string Mcp = "mcp";
    public const string Cli = "cli";
    public const string System = "system";
    /// <summary>A client agent with its device token (<c>/api/agent/v1</c>; the credential is "device:&lt;id&gt;").</summary>
    public const string Agent = "agent";

    public static readonly IReadOnlyList<string> All = [Ui, Api, Mcp, Cli, System, Agent];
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
