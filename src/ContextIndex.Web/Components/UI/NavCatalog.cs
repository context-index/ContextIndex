// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.AspNetCore.Components.Routing;

namespace ContextIndex.Web.Components.UI;

/// <summary>
/// An entry of the side navigation. LabelKey is a SharedResource key. <paramref name="NewTab"/> marks a page outside the Blazor
/// application (the API reference): the side navigation opens it in a new tab, the global search with a full page load.
/// </summary>
public sealed record NavEntry(string LabelKey, string Href, string Icon, NavLinkMatch Match = NavLinkMatch.Prefix, bool AdminOnly = false,
    IReadOnlyList<string>? Also = null, bool NewTab = false)
{
    /// <summary>True when the (base-relative, query-less) path belongs to this entry.</summary>
    public bool Owns(string path)
    {
        var href = Href.TrimStart('/');
        if (Match == NavLinkMatch.All) return string.Equals(path, href, StringComparison.OrdinalIgnoreCase);
        if (path.Equals(href, StringComparison.OrdinalIgnoreCase) || path.StartsWith(href + "/", StringComparison.OrdinalIgnoreCase)) return true;
        return Also?.Any(a => path.Equals(a, StringComparison.OrdinalIgnoreCase) || path.StartsWith(a + "/", StringComparison.OrdinalIgnoreCase)) == true;
    }
}

public sealed record NavSection(string LabelKey, IReadOnlyList<NavEntry> Entries);

/// <summary>The application's navigation (maps every route to a section for breadcrumbs).</summary>
public static class NavCatalog
{
    public static readonly IReadOnlyList<NavSection> Sections =
    [
        new("NavWorkspace",
        [
            new("NavOverview", "/", Icons.Overview, NavLinkMatch.All),
            new("Projects", "/projects", Icons.Folder),
            new("Search", "/search", Icons.Search, Also: ["documents"]),
            new("NavKnowledgeExplorer", "/explore", Icons.Explorer),
            new("NavImpactAnalysis", "/impact", Icons.Impact),
            new("NavGraphExplorer", "/graph", Icons.Graph),
            new("NavChat", "/chat", Icons.Assistant),
            new("NavSupport", "/support", Icons.Heart),
            new("NavReleaseNotes", "/release-notes", Icons.Megaphone),
        ]),
        // Day-to-day state of the instance: indexing, the administrators' dashboards and analytics, reports and the
        // user's own usage and notifications.
        new("Monitoring",
        [
            new("NavIndexingJobs", "/indexing", Icons.Refresh),
            new("NavOperationsDashboard", "/operations", Icons.Activity, AdminOnly: true),
            new("NavSystemMonitor", "/monitoring/system", Icons.Gauge, AdminOnly: true),
            new("NavMcpAnalytics", "/monitoring/mcp", Icons.Terminal, AdminOnly: true),
            new("NavChatAnalytics", "/monitoring/chat", Icons.Chat, AdminOnly: true),
            new("NavApiAnalytics", "/monitoring/api", Icons.Code, AdminOnly: true),
            new("NavTokenAnalytics", "/monitoring/tokens", Icons.Layers, AdminOnly: true),
            new("NavSearchQuality", "/monitoring/search", Icons.Search, AdminOnly: true),
            new("Reports", "/reports", Icons.Chart),
            new("NavMyUsage", "/account/usage", Icons.Activity),
            new("NavMyNotifications", "/account/notifications", Icons.Bell),
        ]),
        // Embedding and local chat models (administrators only: the section is not shown to other users).
        new("NavAi",
        [
            new("NavModels", "/admin/models", Icons.Chip, AdminOnly: true),
            new("NavAiModels", "/admin/ai-models", Icons.Sparkle, AdminOnly: true),
            new("NavModelPerformance", "/monitoring/models", Icons.Timer, AdminOnly: true),
        ]),
        // Connecting clients: MCP and integrations, the API reference (a separate page, opened in a new tab), API keys,
        // OAuth clients and plugins.
        new("NavDevelopers",
        [
            new("NavIntegrations", "/developers", Icons.Link),
            new("NavApiDocs", "/api/docs", Icons.Book, NewTab: true),
            new("NavApiAccess", "/account/api-keys", Icons.Code),
            // Shown only while the client agent policy is on and allows the user (Components/Layout/NavGates).
            new("NavClientAgent", "/account/agent", Icons.Upload),
            new("OAuthClients", "/admin/oauth-clients", Icons.Key, AdminOnly: true),
        ]),
        new("Administration",
        [
            new("Plugins", "/admin/plugins", Icons.Plug, AdminOnly: true),
            new("NavUsersAccess", "/admin/users", Icons.Users, AdminOnly: true),
            new("NavSignInMethods", "/admin/sign-in", Icons.Fingerprint, AdminOnly: true),
            // Central mode only (Components/Layout/NavGates).
            new("NavClientAgents", "/admin/client-agents", Icons.Server, AdminOnly: true),
            new("NavSecurityAudit", "/admin/audit", Icons.Shield, AdminOnly: true),
            new("Diagnostics", "/admin/diagnostics", Icons.Pulse, AdminOnly: true),
            new("NavMonitoringSettings", "/admin/monitoring", Icons.Bell, AdminOnly: true),
            new("NavObservability", "/admin/observability", Icons.Activity, AdminOnly: true),
            new("NavLogs", "/admin/logs", Icons.FileText, AdminOnly: true),
            new("NavNotifications", "/admin/notifications", Icons.Send, AdminOnly: true),
            new("DatabaseConnections", "/admin/database-connections", Icons.Server, AdminOnly: true),
            new("Database", "/admin/database", Icons.Database, AdminOnly: true),
            new("Settings", "/admin/settings", Icons.Sliders, AdminOnly: true),
            new("NavUsageStatistics", "/admin/usage-statistics", Icons.Chart, AdminOnly: true),
            new("NavUpdates", "/admin/updates", Icons.Download, AdminOnly: true),
        ]),
    ];

    /// <summary>True when <paramref name="href"/> is an entry that is not a page of the Blazor application (needs a full page load).</summary>
    public static bool IsNewTab(string href) =>
        Sections.Any(s => s.Entries.Any(e => e.NewTab && string.Equals(e.Href, href.Split('?', '#')[0], StringComparison.OrdinalIgnoreCase)));

    /// <summary>Section and entry of a base-relative path ("explore/entity?key=…").</summary>
    public static (NavSection Section, NavEntry Entry)? Find(string relativePath)
    {
        var path = relativePath.Split('?', '#')[0].Trim('/');
        // The most specific entry wins: /admin/plugins/store is the plugin store's own entry, not a page below /admin/plugins.
        (NavSection Section, NavEntry Entry)? found = null;
        foreach (var section in Sections)
            foreach (var entry in section.Entries)
                if (entry.Owns(path) && (found is null || entry.Href.Length > found.Value.Entry.Href.Length)) found = (section, entry);
        return found;
    }
}
