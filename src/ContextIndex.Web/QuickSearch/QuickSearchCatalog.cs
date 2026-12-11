// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Resources;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.QuickSearch;

/// <summary>A setting that the global search finds by its label and opens with its field focused.</summary>
/// <param name="LabelKey">Resource key of the field label.</param>
/// <param name="Href">Page of the setting.</param>
/// <param name="FieldId">Element id of the field on that page.</param>
/// <param name="PageKey">Resource key of the page (shown as context).</param>
/// <param name="SectionKey">Resource key of the section, if any.</param>
/// <param name="HintKey">Resource key of the help text (searched with a lower rank).</param>
/// <param name="AdminOnly">Only administrators may open the page.</param>
public sealed record SettingEntry(string LabelKey, string Href, string FieldId, string PageKey, string? SectionKey = null, string? HintKey = null,
    bool AdminOnly = true);

/// <summary>
/// The in-memory part of the global search: pages of the navigation (<see cref="NavCatalog"/>), individual settings and
/// actions. Labels match in the UI language and in English. Administrator-only pages, settings and actions are offered to
/// administrators only (the pages enforce this again).
/// </summary>
public sealed class QuickSearchCatalog(IStringLocalizer<SharedResource> localizer, ContextIndexOptions options)
{
    private static readonly ResourceManager English = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    /// <summary>Settings with a field id on their page (docs/design-system.md, "Global search").</summary>
    public static readonly IReadOnlyList<SettingEntry> Settings =
    [
        // Administration > Client agents (policy tab)
        new("AgentPolicyEnabled", "/admin/client-agents?tab=policy", "agent-policy-enabled", "NavClientAgents", "AgentPolicyAccess", "AgentPolicyEnabledHint"),
        new("AgentPolicyQuota", "/admin/client-agents?tab=policy", "agent-policy-quota", "NavClientAgents", "AgentPolicyLimits"),
        // Administration > Settings
        new("DefaultIndexingMode", "/admin/settings", "settings-default-indexing-mode", "Settings", "IndexingDefaults"),
        new("IntervalMinutes", "/admin/settings", "settings-default-interval-minutes", "Settings", "IndexingDefaults"),
        new("WatchDebounceSeconds", "/admin/settings", "settings-watch-debounce-seconds", "Settings", "IndexingDefaults"),
        new("MaxRetryAttempts", "/admin/settings", "settings-max-retry-attempts", "Settings", "IndexingDefaults"),
        new("MaxFileSizeKb", "/admin/settings", "settings-max-file-size-kb", "Settings", "IndexingDefaults"),
        new("IndexingMaxCpuPercent", "/admin/settings", "indexing-max-cpu", "Settings", "IndexingDefaults", "IndexingMaxCpuPercentHint"),
        new("IndexOnStartup", "/admin/settings", "settings-index-on-startup", "Settings", "IndexingDefaults"),
        new("AutoIndexAfterModelDownload", "/admin/settings", "settings-auto-index-after-model-download", "Settings", "IndexingDefaults", "AutoIndexAfterModelDownloadHint"),
        new("WorktreeMixingPolicy", "/admin/settings", "settings-worktree-mixing", "Settings", "IndexingDefaults", "WorktreeMixingPolicyHint"),
        new("ResLimGpu", "/admin/settings", "settings-gpu-limit", "Settings", "ResLimTitle", "ResLimGpuHint"),
        new("ResLimCpu", "/admin/settings", "settings-cpu-limit", "Settings", "ResLimTitle", "ResLimCpuHint"),
        new("ResLimBackgroundPriority", "/admin/settings", "settings-background-priority", "Settings", "ResLimTitle", "ResLimBackgroundPriorityHint"),
        new("ResLimEmbeddingGpu", "/admin/settings", "settings-embedding-gpu-limit", "Settings", "ResLimTitle", "ResLimEmbeddingGpuHint"),
        new("ResLimEmbeddingCpu", "/admin/settings", "settings-embedding-cpu-limit", "Settings", "ResLimTitle", "ResLimEmbeddingCpuHint"),
        new("ResLimChatGpu", "/admin/settings", "settings-chat-gpu-limit", "Settings", "ResLimTitle", "ResLimChatGpuHint"),
        new("ResLimChatCpu", "/admin/settings", "settings-chat-cpu-limit", "Settings", "ResLimTitle", "ResLimChatCpuHint"),
        new("IndexingParseWorkers", "/admin/settings", "settings-indexing-parse-workers", "Settings", "IndexingPerformance", "IndexingParseWorkersHint"),
        new("EmbeddingOverlap", "/admin/settings", "settings-embedding-overlap", "Settings", "IndexingPerformance", "EmbeddingOverlapHint"),
        new("EmbeddingSessionsPerDevice", "/admin/settings", "settings-embedding-sessions", "Settings", "IndexingPerformance", "EmbeddingSessionsPerDeviceHint"),
        new("EmbeddingSkipTestAndGeneratedFolders", "/admin/settings", "settings-embedding-skip-tests", "Settings", "IndexingPerformance", "EmbeddingSkipExplanation"),
        new("VectorIndexDeferredBuild", "/admin/settings", "settings-vector-index-deferred", "Settings", "IndexingPerformance", "VectorIndexDeferredBuildHint"),
        new("DefaultSearchMode", "/admin/settings", "settings-default-search-mode", "Settings", "SearchDefaults"),
        new("DefaultPageSize", "/admin/settings", "settings-search-default-page-size", "Settings", "SearchDefaults"),
        new("MaxPageSize", "/admin/settings", "settings-search-max-page-size", "Settings", "SearchDefaults"),
        new("TestFilePenalty", "/admin/settings", "settings-search-test-file-penalty", "Settings", "SearchDefaults", "TestFilePenaltyHint"),
        new("ChunkTargetCharacters", "/admin/settings", "settings-chunk-target-characters", "Settings", "Chunking", "ChunkingHint"),
        new("ChunkMaxCharacters", "/admin/settings", "settings-chunk-max-characters", "Settings", "Chunking", "ChunkingHint"),
        new("DocumentationExtensions", "/admin/settings", "settings-documentation-extensions", "Settings", "FileTypes"),
        new("CodeExtensions", "/admin/settings", "settings-code-extensions", "Settings", "FileTypes"),
        new("GlobalExcludePatterns", "/admin/settings", "settings-global-exclude-patterns", "Settings", "FileTypes", "ExcludePatternsHint"),
        new("GraphDefaultDepth", "/admin/settings", "settings-graph-default-depth", "Settings", "GraphLimits"),
        new("GraphMaxDepth", "/admin/settings", "settings-graph-max-depth", "Settings", "GraphLimits"),
        new("GraphDefaultNodeLimit", "/admin/settings", "settings-graph-default-node-limit", "Settings", "GraphLimits"),
        new("GraphMaxNodeLimit", "/admin/settings", "settings-graph-max-node-limit", "Settings", "GraphLimits"),
        new("RecordQueryText", "/admin/settings", "settings-record-query-text", "Settings", "PrivacyRetention", "RecordQueryTextHint"),
        new("UsageRetentionDays", "/admin/settings", "settings-usage-retention-days", "Settings", "PrivacyRetention"),
        new("AuditRetentionDays", "/admin/settings", "settings-audit-retention-days", "Settings", "PrivacyRetention"),
        new("DiagnosticsRetentionDays", "/admin/settings", "settings-diagnostics-retention-days", "Settings", "PrivacyRetention"),
        // Administration > Monitoring settings
        new("SampleInterval", "/admin/monitoring", "ms-resource-sample-interval-seconds", "NavMonitoringSettings"),
        new("RawMetricsRetention", "/admin/monitoring", "ms-raw-metrics-retention-days", "NavMonitoringSettings"),
        new("RollupRetention", "/admin/monitoring", "ms-rollup-retention-days", "NavMonitoringSettings"),
        new("IndexRunRetention", "/admin/monitoring", "ms-index-run-retention-days", "NavMonitoringSettings"),
        new("NotificationRetention", "/admin/monitoring", "ms-notification-retention-days", "NavMonitoringSettings"),
        new("QueryTextRetention", "/admin/monitoring", "ms-query-text-retention-days", "NavMonitoringSettings"),
        new("CpuWarning", "/admin/monitoring", "ms-cpu-warning-percent", "NavMonitoringSettings"),
        new("MemoryWarning", "/admin/monitoring", "ms-memory-warning-percent", "NavMonitoringSettings"),
        new("DiskFreeWarning", "/admin/monitoring", "ms-disk-free-warning-percent", "NavMonitoringSettings"),
        new("DiskActiveWarning", "/admin/monitoring", "ms-disk-active-warning-percent", "NavMonitoringSettings"),
        new("NetworkErrorsWarning", "/admin/monitoring", "ms-network-errors-warning-per-minute", "NavMonitoringSettings"),
        new("GpuMemoryWarning", "/admin/monitoring", "ms-gpu-memory-warning-percent", "NavMonitoringSettings"),
        new("TemperatureWarning", "/admin/monitoring", "ms-temperature-warning-celsius", "NavMonitoringSettings"),
        new("ApiErrorRateWarning", "/admin/monitoring", "ms-api-error-rate-warning-percent", "NavMonitoringSettings"),
        new("ApiErrorMinimumRequests", "/admin/monitoring", "ms-api-error-minimum-requests", "NavMonitoringSettings"),
        new("McpAuthFailureWarning", "/admin/monitoring", "ms-mcp-auth-failure-warning-count", "NavMonitoringSettings"),
        new("NtfRateLimitedWarning", "/admin/monitoring", "ms-rate-limited-warning-count", "NavMonitoringSettings"),
        new("NtfSmtpHost", "/admin/notifications", "ntf-smtp-host", "NavNotifications"),
        new("NtfTelegramToken", "/admin/notifications", "ntf-telegram-token", "NavNotifications"),
        new("NtfAllowInternal", "/admin/notifications", "ntf-allow-internal", "NavNotifications"),
        new("NtfQuietHours", "/account/notifications", "myntf-quiet-start", "NavMyNotifications", AdminOnly: false),
        new("SlowRequestWarning", "/admin/monitoring", "ms-slow-request-warning-ms", "NavMonitoringSettings"),
        new("StaleIndexHours", "/admin/monitoring", "ms-stale-index-hours", "NavMonitoringSettings"),
        // Administration > Observability
        new("ObsEndpoint", "/admin/observability", "obs-endpoint", "NavObservability", "ObsExportTitle", "ObsEndpointHint"),
        new("ObsInterval", "/admin/observability", "obs-interval", "NavObservability", "ObsExportTitle", "ObsIntervalHint"),
        new("ObsNewHeaders", "/admin/observability", "obs-headers", "NavObservability", "ObsExportTitle", "ObsHeadersHint"),
        new("ObsLogFolder", "/admin/observability", "obs-store-folder", "NavObservability", "ObsLogStoreTitle", "ObsLogFolderHint"),
        new("ObsRetentionDays", "/admin/observability", "obs-app-retention", "NavObservability", "ObsAppRetention", "ObsRetentionDaysHint"),
        // Account > Profile (every user)
        new("CurrentPassword", "/account/profile", "pwd-current-password", "Profile", AdminOnly: false),
        new("NewPassword", "/account/profile", "pwd-password", "Profile", AdminOnly: false),
    ];

    /// <summary>Pages that are not in the side navigation but can be opened from the search.</summary>
    private static readonly IReadOnlyList<NavEntry> ExtraPages =
    [
        new("PluginsTabStore", "/admin/plugins/store", Icons.Plug, AdminOnly: true),
        new("PluginFeatures", "/admin/plugins/features", Icons.Plug, AdminOnly: true),
        new("PluginsTabSettings", "/admin/plugins/settings", Icons.Plug, AdminOnly: true),
        new("Profile", "/account/profile", Icons.User),
        new("UiKit", "/ui-kit", Icons.Layers, AdminOnly: true),
    ];

    /// <summary>English text of a resource (the neutral resources); null when the key is unknown.</summary>
    public static string? InEnglish(string key) => English.GetString(key, CultureInfo.InvariantCulture);

    private string Local(string key) => localizer[key].Value;

    /// <summary>Pages (with settings) and actions matching the query, best first, at most <paramref name="limit"/> per group.</summary>
    /// <param name="hidden">Navigation entries switched off for the caller (Components/Layout/NavGates), by href; null: only the support page follows its option.</param>
    public IReadOnlyList<QuickSearchGroupResult> Search(AccessScope scope, string query, int limit, IReadOnlySet<string>? hidden = null)
    {
        limit = Math.Clamp(limit, 1, QuickSearchService.MaxLimit);
        var pages = Pages(scope, query, hidden).Concat(SettingsFor(scope, query).Where(s => hidden?.Contains(s.Href?.Split('?', '#')[0] ?? "") != true)).OrderByDescending(i => i.Score).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        var actions = Actions(scope, query, hidden).OrderByDescending(i => i.Score).ToList();
        return
        [
            new() { Group = QuickSearchGroups.Pages, Items = pages.Take(limit).ToList(), HasMore = pages.Count > limit },
            new() { Group = QuickSearchGroups.Actions, Items = actions.Take(limit).ToList(), HasMore = actions.Count > limit },
        ];
    }

    private IEnumerable<QuickSearchItem> Pages(AccessScope scope, string query, IReadOnlySet<string>? hidden)
    {
        var entries = NavCatalog.Sections.SelectMany(s => s.Entries.Select(e => (Section: (string?)s.LabelKey, Entry: e)))
            .Concat(ExtraPages.Select(e => (Section: (string?)null, Entry: e)));
        foreach (var (section, entry) in entries)
        {
            if (entry.AdminOnly && !scope.IsAdministrator) continue;
            if (entry.Href == "/support" && !options.Support.Enabled) continue;
            var title = Local(entry.LabelKey);
            var score = QuickMatch.Score(query, [title, InEnglish(entry.LabelKey)], section is null ? null : [Local(section), InEnglish(section)]);
            if (score <= 0) continue;
            yield return new QuickSearchItem
            {
                Id = "page:" + entry.Href, Group = QuickSearchGroups.Pages, Title = title, Subtitle = section is null ? Local("Account") : Local(section),
                Icon = entry.Icon, Href = entry.Href, Score = score + 1,
            };
        }
    }

    private IEnumerable<QuickSearchItem> SettingsFor(AccessScope scope, string query)
    {
        foreach (var setting in Settings)
        {
            if (setting.AdminOnly && !scope.IsAdministrator) continue;
            var title = Local(setting.LabelKey);
            var context = new List<string?> { Local(setting.PageKey), InEnglish(setting.PageKey) };
            if (setting.SectionKey is { } sectionKey) context.AddRange([Local(sectionKey), InEnglish(sectionKey)]);
            if (setting.HintKey is { } hintKey) context.AddRange([Local(hintKey), InEnglish(hintKey)]);
            var score = QuickMatch.Score(query, [title, InEnglish(setting.LabelKey)], context);
            if (score <= 0) continue;
            var where = setting.SectionKey is { } section ? Local(setting.PageKey) + " › " + Local(section) : Local(setting.PageKey);
            yield return new QuickSearchItem
            {
                Id = "setting:" + setting.FieldId, Group = QuickSearchGroups.Pages, Title = title, Subtitle = Local("GsSetting") + " · " + where,
                Icon = Icons.Sliders, Href = setting.Href, FocusId = setting.FieldId, Score = score,
            };
        }
    }

    private IEnumerable<QuickSearchItem> Actions(AccessScope scope, string query, IReadOnlySet<string>? hidden)
    {
        var actions = new List<(string Key, string Href, string Icon)>();
        if (scope.IsAdministrator) actions.Add(("NewProject", "/projects/new", Icons.Plus));
        if (options.Chat.Allowed && scope.ApiKeyId is null) actions.Add(("ChatNew", "/chat", Icons.Chat));
        if (scope.IsAdministrator) actions.Add(("GsActionOpenSettings", "/admin/settings", Icons.Sliders));
        actions.Add(("GsActionCreateApiKey", "/account/api-keys", Icons.Key));
        foreach (var (key, href, icon) in actions)
        {
            var title = Local(key);
            var score = QuickMatch.Score(query, [title, InEnglish(key)]);
            if (score <= 0) continue;
            yield return new QuickSearchItem
            {
                Id = "action:" + key, Group = QuickSearchGroups.Actions, Title = title, Subtitle = Local("GsAction"), Icon = icon, Href = href, Score = score,
            };
        }
    }
}
