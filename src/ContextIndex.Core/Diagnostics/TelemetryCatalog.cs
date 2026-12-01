// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Diagnostics;

/// <summary>A selectable set of metrics (a sub-option of a <see cref="TelemetryGroup"/>).</summary>
/// <param name="Id">Stable id (stored in the settings, used in docs and resource keys <c>ObsMetric_&lt;id&gt;</c>).</param>
/// <param name="EnabledByDefault">Selected unless an administrator turns it off.</param>
public sealed record TelemetrySet(string Id, bool EnabledByDefault = true);

/// <summary>A group of metric sets (one checkbox with expandable sub-options in the UI, one row in the Grafana dashboard).</summary>
public sealed record TelemetryGroup(string Id, IReadOnlyList<TelemetrySet> Sets);

/// <summary>
/// The metric groups the OpenTelemetry export offers and which instruments belong to which set. Instruments of the
/// <c>ContextIndex</c> meter are mapped by name prefix (longest wins); instruments of framework meters by meter name.
/// An instrument that maps to no set belongs to <see cref="Other"/> (exported while that set is on).
/// </summary>
public static class TelemetryCatalog
{
    public const string Other = "process.runtime";

    public static readonly IReadOnlyList<TelemetryGroup> Groups =
    [
        new("http", [new("http.server"), new("http.client")]),
        new("api", [new("api.endpoints"), new("api.keys", EnabledByDefault: false)]),
        new("mcp", [new("mcp.tools")]),
        new("auth", [new("auth.signin"), new("auth.oauth"), new("auth.ratelimit")]),
        new("search", [new("search.queries"), new("search.quality")]),
        new("chat", [new("chat.answers"), new("chat.consent"), new("chat.models")]),
        new("indexing", [new("indexing.runs"), new("indexing.files"), new("indexing.watch")]),
        new("knowledge", [new("knowledge.size")]),
        new("embeddings", [new("embeddings.throughput"), new("embeddings.cache")]),
        new("notifications", [new("notifications.delivery")]),
        new("plugins", [new("plugins.lifecycle")]),
        new("operations", [new("operations.maintenance")]),
        new("database", [new("database.pool"), new("database.queries"), new("database.size")]),
        new("system", [new("system.resources")]),
        new("process", [new("process.runtime")]),
    ];

    public static IEnumerable<TelemetrySet> Sets => Groups.SelectMany(g => g.Sets);

    public static bool IsKnownSet(string id) => Sets.Any(s => s.Id == id);

    /// <summary>Framework meters subscribed by the export and their set.</summary>
    public static readonly IReadOnlyDictionary<string, string> FrameworkMeters = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Microsoft.AspNetCore.Hosting"] = "http.server",
        ["Microsoft.AspNetCore.Server.Kestrel"] = "http.server",
        ["Microsoft.AspNetCore.Diagnostics"] = "http.server",
        ["Microsoft.AspNetCore.Routing"] = "http.server",
        ["Microsoft.AspNetCore.Components"] = "http.server",
        ["Microsoft.AspNetCore.Components.Server.Circuits"] = "auth.signin",
        ["Microsoft.AspNetCore.RateLimiting"] = "auth.ratelimit",
        ["Microsoft.AspNetCore.Identity"] = "auth.signin",
        ["Microsoft.AspNetCore.Authentication"] = "auth.signin",
        ["Microsoft.AspNetCore.Authorization"] = "auth.signin",
        ["System.Net.Http"] = "http.client",
        ["System.Net.NameResolution"] = "http.client",
        ["System.Runtime"] = "process.runtime",
        ["Npgsql"] = "database.queries",
        ["Microsoft.EntityFrameworkCore"] = "database.queries",
    };

    // Longest prefix wins.
    private static readonly (string Prefix, string Set)[] Prefixes = new (string, string)[]
    {
        ("contextindex.requests", "http.server"),
        ("contextindex.request.", "http.server"),
        ("contextindex.http.", "http.server"),
        ("contextindex.exceptions", "http.server"),
        ("contextindex.api.key.", "api.keys"),
        ("contextindex.api.", "api.endpoints"),
        ("mcp.", "mcp.tools"),
        ("contextindex.mcp.", "mcp.tools"),
        ("contextindex.auth.oauth.", "auth.oauth"),
        ("contextindex.auth.", "auth.signin"),
        ("contextindex.ratelimit.", "auth.ratelimit"),
        ("contextindex.search.quality.", "search.quality"),
        ("contextindex.search.", "search.queries"),
        ("gen_ai.", "chat.answers"),
        ("contextindex.chat.consent.", "chat.consent"),
        ("contextindex.chat.model.", "chat.models"),
        ("contextindex.model.download.", "chat.models"),
        ("contextindex.chat.", "chat.answers"),
        ("contextindex.indexing.watch.", "indexing.watch"),
        ("contextindex.indexing.files", "indexing.files"),
        ("contextindex.indexing.chunks", "indexing.files"),
        ("contextindex.indexing.errors", "indexing.files"),
        ("contextindex.indexing.", "indexing.runs"),
        ("contextindex.knowledge.", "knowledge.size"),
        ("contextindex.embeddings.cache.", "embeddings.cache"),
        ("contextindex.embeddings.", "embeddings.throughput"),
        ("contextindex.notifications.", "notifications.delivery"),
        ("contextindex.plugins.", "plugins.lifecycle"),
        ("contextindex.backups.", "operations.maintenance"),
        ("contextindex.migrations.", "operations.maintenance"),
        ("contextindex.usage_statistics.", "operations.maintenance"),
        ("db.client.connection.", "database.pool"),
        ("contextindex.database.size", "database.size"),
        ("system.", "system.resources"),
        ("hw.", "system.resources"),
        ("process.", "system.resources"),
        ("contextindex.host.", "system.resources"),
        ("contextindex.process.", "system.resources"),
        ("process.uptime", "process.runtime"),
        ("contextindex.health.", "process.runtime"),
        ("contextindex.build.", "process.runtime"),
    }.OrderByDescending(p => p.Item1.Length).ToArray();

    /// <summary>The set an instrument belongs to.</summary>
    public static string SetOf(string meterName, string instrumentName)
    {
        if (!string.Equals(meterName, ContextIndexTelemetry.MeterName, StringComparison.Ordinal))
            return FrameworkMeters.TryGetValue(meterName, out var framework) ? framework : Other;
        foreach (var (prefix, set) in Prefixes)
            if (instrumentName.StartsWith(prefix, StringComparison.Ordinal)) return set;
        return Other;
    }
}
