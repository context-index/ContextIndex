// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring.Analytics;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Auditing;

/// <summary>Filters of the audit log (all optional; text filters are case-insensitive "contains", times are UTC, To is exclusive).</summary>
public sealed record AuditFilter
{
    public string? Actor { get; init; }
    /// <summary>An action name of the catalog (exact, including its names before a rename) or a part of a name.</summary>
    public string? Action { get; init; }
    /// <summary>An area ("user", "chat", ...): every action of the area.</summary>
    public string? Area { get; init; }
    /// <summary>ui, api, mcp, cli, system or agent.</summary>
    public string? Channel { get; init; }
    public string? Target { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public bool FailuresOnly { get; init; }
}

/// <summary>
/// Reads the audit log for the audit page, the HTTP API and the CSV/JSON export. Entries about a personal project (client agent) keep their
/// metadata (time, actor, action, outcome, project id) but lose what could describe the project's content: the part of the target after the
/// project id (a file path) and the details (names). Administrators read metadata only (owner decision Q8).
/// </summary>
public sealed class AuditLogQuery(IIdentityDb db, IPersonalProjectDirectory personalProjects)
{
    /// <summary>The details shown instead of those of an entry about a personal project.</summary>
    public const string PersonalDetails = "(personal project: details are visible to its owner only)";

    /// <summary>The most entries one export contains (newest first).</summary>
    public const int MaxExportRows = 100_000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public async Task<(int Total, IReadOnlyList<AuditEvent> Items)> SearchAsync(AuditFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        var query = Apply(db.AuditEvents.AsNoTracking(), filter);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(e => e.Id).Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, 2000)).ToListAsync(cancellationToken);
        return (total, Redact(items, await personalProjects.GetAsync(cancellationToken)));
    }

    /// <summary>The entries with the content of personal projects removed (see the class summary).</summary>
    public static IReadOnlyList<AuditEvent> Redact(IReadOnlyList<AuditEvent> events, PersonalProjectMap personal)
    {
        if (personal.Count == 0) return events;
        foreach (var e in events)
        {
            if (PersonalProjectOf(e.Target, personal) is not { } projectId) continue;
            e.Target = projectId;
            e.Details = PersonalDetails;
        }
        return events;
    }

    /// <summary>The personal project an audit target names ("u-xxxxxxxxxx" or "u-xxxxxxxxxx/..."), or null.</summary>
    public static string? PersonalProjectOf(string? target, PersonalProjectMap personal)
    {
        if (string.IsNullOrEmpty(target) || !PersonalProjectIds.IsReserved(target)) return null;
        var slash = target.IndexOfAny(['/', ':', ' ']);
        var id = slash < 0 ? target : target[..slash];
        return personal.IsPersonal(id) ? id : null;
    }

    /// <summary>The matching entries, newest first (at most <see cref="MaxExportRows"/>).</summary>
    public async Task<IReadOnlyList<AuditEvent>> ExportAsync(AuditFilter filter, CancellationToken cancellationToken) =>
        Redact(await Apply(db.AuditEvents.AsNoTracking(), filter).OrderByDescending(e => e.Id).Take(MaxExportRows).ToListAsync(cancellationToken),
            await personalProjects.GetAsync(cancellationToken));

    public static IQueryable<AuditEvent> Apply(IQueryable<AuditEvent> query, AuditFilter filter)
    {
        // Case-insensitive on every provider (SQLite instr() and PostgreSQL strpos() are case-sensitive).
        if (Text(filter.Actor) is { } actor) query = query.Where(e => e.Actor.ToLower().Contains(actor) || (e.ActorId != null && e.ActorId.ToLower() == actor));
        if (Text(filter.Action) is { } action)
        {
            if (AuditActions.Find(action) is { } known)
            {
                var names = AuditActions.StoredNames(known.Name).ToList();
                query = query.Where(e => names.Contains(e.Action));
            }
            else query = query.Where(e => e.Action.ToLower().Contains(action));
        }
        if (Text(filter.Area) is { } area)
        {
            var prefix = area.TrimEnd('.') + ".";
            var legacy = AuditActions.Renamed.Where(r => r.Value.StartsWith(prefix, StringComparison.Ordinal)).Select(r => r.Key).ToList();
            query = query.Where(e => e.Action.StartsWith(prefix) || legacy.Contains(e.Action));
        }
        if (Text(filter.Channel) is { } channel) query = query.Where(e => e.Channel == channel);
        if (Text(filter.Target) is { } target)
        {
            // In the personal namespace only the project id is searchable: a file path after it must not be found by guessing.
            var prefix = PersonalProjectIds.Prefix;
            var idLength = PersonalProjectIds.Prefix.Length + PersonalProjectIds.RandomLength;
            query = query.Where(e => e.Target != null && e.Target.ToLower().Contains(target)
                                     && (!e.Target.StartsWith(prefix) || e.Target.Length <= idLength || e.Target.ToLower().Substring(0, idLength).Contains(target)));
        }
        if (filter.From is { } from) query = query.Where(e => e.Timestamp >= from);
        if (filter.To is { } to) query = query.Where(e => e.Timestamp < to);
        if (filter.FailuresOnly) query = query.Where(e => !e.Success);
        return query;
    }

    /// <summary>CSV (UTF-8, one row per entry, formula-injection safe).</summary>
    public static string ToCsv(IEnumerable<AuditEvent> events) => Csv.Write(
        ["timestamp_utc", "actor", "actor_id", "credential", "channel", "ip_address", "action", "target", "success", "details"],
        events.Select(e => new object?[] { e.Timestamp, e.Actor, e.ActorId, e.Credential, e.Channel, e.IpAddress, e.Action, e.Target, e.Success ? "true" : "false", e.Details }));

    /// <summary>JSON: an array of entries with every field (camelCase, times in UTC).</summary>
    public static string ToJson(IEnumerable<AuditEvent> events) => JsonSerializer.Serialize(events.Select(e => new
    {
        e.Id, Timestamp = e.Timestamp.ToUniversalTime(), e.Actor, e.ActorId, e.Credential, e.Channel, e.IpAddress, e.Action, e.Target, e.Success, e.Details,
    }), Json);

    /// <summary>A description of the filter for the audit entry of an export ("action: x; from: ...").</summary>
    public static string Describe(AuditFilter filter, string format, int rows) => string.Join("; ", new[]
    {
        "format: " + format, "rows: " + rows,
        filter.Actor is { Length: > 0 } a ? "actor: " + a : null, filter.Action is { Length: > 0 } x ? "action: " + x : null,
        filter.Area is { Length: > 0 } r ? "area: " + r : null, filter.Channel is { Length: > 0 } c ? "channel: " + c : null,
        filter.Target is { Length: > 0 } t ? "target: " + t : null, filter.From is { } f ? $"from: {f.UtcDateTime:yyyy-MM-dd HH:mm}Z" : null,
        filter.To is { } u ? $"to: {u.UtcDateTime:yyyy-MM-dd HH:mm}Z" : null, filter.FailuresOnly ? "failures only" : null,
    }.OfType<string>());

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
}
