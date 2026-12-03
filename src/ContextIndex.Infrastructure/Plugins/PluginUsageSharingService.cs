// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>How a plugin's meters appear in the usage statistics.</summary>
public static class PluginUsageReporting
{
    /// <summary>A first-party plugin (signed with a ContextIndex publisher key, an id <c>contextindex.*</c>): its meters are reported by name.</summary>
    public const string ByName = "by-name";

    /// <summary>Any other plugin: its meters only add to the third-party totals, never by name.</summary>
    public const string Totals = "totals";
}

/// <summary>"Share this plugin's usage statistics" of one plugin.</summary>
/// <param name="PluginId">The plugin id.</param>
/// <param name="DisplayName">The plugin's name (null when it is no longer installed).</param>
/// <param name="Installed">The plugin is installed.</param>
/// <param name="Share">The plugin's own switch: on follows the global setting (the default), off excludes the plugin from the report.</param>
/// <param name="Reported">The plugin's meters are part of the next report: its switch is on and usage statistics and their feature usage are on.</param>
/// <param name="Reporting"><see cref="PluginUsageReporting.ByName"/> or <see cref="PluginUsageReporting.Totals"/>.</param>
public sealed record PluginUsageSharingEntry(string PluginId, string? DisplayName, bool Installed, bool Share, bool Reported, string Reporting);

/// <summary>The global usage statistics settings and the switch of every plugin.</summary>
public sealed record PluginUsageSharingOverview(bool UsageStatistics, bool FeatureUsage, IReadOnlyList<PluginUsageSharingEntry> Plugins);

/// <summary>Sets the switch of a plugin.</summary>
public sealed record SetPluginUsageSharingRequest(bool Enabled);

/// <summary>
/// The per-plugin switch "Share this plugin's usage statistics" (administration of the usage statistics, plugin card): reads the state of every
/// installed plugin and sets it. The choice lives in the usage statistics settings (<see cref="UsageStatisticsService.SetPluginSharingAsync(string, bool, string, string?, string, CancellationToken)"/>),
/// which audits it (plugin id, old → new) and discards the plugin's counts when it is switched off.
/// </summary>
public partial class PluginUsageSharingService(UsageStatisticsService statistics, PluginAdministrationService plugins)
{
    /// <summary>The longest plugin id.</summary>
    public const int MaxIdLength = 200;

    public virtual async Task<PluginUsageSharingOverview> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var (settings, installed) = await LoadAsync(scope, cancellationToken);
        return Overview(settings, installed);
    }

    /// <summary>The entry of one plugin; <see cref="NotFoundException"/> for a plugin that is neither installed nor excluded.</summary>
    public async Task<PluginUsageSharingEntry> GetAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        var overview = await GetAsync(scope, cancellationToken);
        return overview.Plugins.FirstOrDefault(p => string.Equals(p.PluginId, pluginId, StringComparison.Ordinal))
               ?? throw new NotFoundException($"Plugin '{pluginId}' was not found.");
    }

    /// <summary>
    /// Switches the plugin on (follows the global setting) or off (excluded from the usage statistics). The plugin must be installed, or still
    /// be excluded (to switch it on again after it was uninstalled).
    /// </summary>
    public virtual async Task<PluginUsageSharingEntry> SetAsync(AccessScope scope, string pluginId, SetPluginUsageSharingRequest request, string channel,
        CancellationToken cancellationToken)
    {
        pluginId = Validate(pluginId);
        var (settings, installed) = await LoadAsync(scope, cancellationToken);
        if (!installed.Any(p => string.Equals(p.PluginId ?? p.ExpectedPluginId, pluginId, StringComparison.Ordinal))
            && !settings.ExcludedPlugins.Contains(pluginId, StringComparer.Ordinal))
            throw new NotFoundException($"Plugin '{pluginId}' was not found.");
        await statistics.SetPluginSharingAsync(pluginId, request.Enabled, scope.DisplayName, scope.UserId, channel, cancellationToken);
        // A plugin that is not installed (any more) is only listed while it is excluded.
        return (await GetAsync(scope, cancellationToken)).Plugins.FirstOrDefault(p => string.Equals(p.PluginId, pluginId, StringComparison.Ordinal))
               ?? new PluginUsageSharingEntry(pluginId, null, false, request.Enabled, false,
                   PluginUsageKeys.HasFirstPartyId(pluginId) ? PluginUsageReporting.ByName : PluginUsageReporting.Totals);
    }

    private async Task<(UsageStatisticsSettings Settings, IReadOnlyList<PluginInfo> Installed)> LoadAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var overview = await plugins.GetOverviewAsync(scope, cancellationToken);
        return (await statistics.GetSettingsAsync(cancellationToken), overview.Plugins);
    }

    private static PluginUsageSharingOverview Overview(UsageStatisticsSettings settings, IReadOnlyList<PluginInfo> installed)
    {
        var collecting = settings.Enabled && settings.FeatureUsage;
        var entries = new Dictionary<string, PluginUsageSharingEntry>(StringComparer.Ordinal);
        foreach (var plugin in installed)
        {
            var id = plugin.PluginId ?? plugin.ExpectedPluginId;
            var share = !settings.ExcludedPlugins.Contains(id, StringComparer.Ordinal);
            entries[id] = new PluginUsageSharingEntry(id, plugin.DisplayName, true, share, share && collecting,
                IsReportedByName(plugin) ? PluginUsageReporting.ByName : PluginUsageReporting.Totals);
        }
        foreach (var id in settings.ExcludedPlugins)
            entries.TryAdd(id, new PluginUsageSharingEntry(id, null, false, false, false,
                PluginUsageKeys.HasFirstPartyId(id) ? PluginUsageReporting.ByName : PluginUsageReporting.Totals));
        return new PluginUsageSharingOverview(settings.Enabled, settings.FeatureUsage,
            entries.Values.OrderBy(e => e.DisplayName ?? e.PluginId, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.PluginId, StringComparer.Ordinal).ToList());
    }

    /// <summary>Whether the plugin's meters are reported by name: a first-party package (signed with a ContextIndex publisher key) with a ContextIndex id.</summary>
    public static bool IsReportedByName(PluginInfo plugin) => plugin.Compatibility is not null && PluginUsageKeys.HasFirstPartyId(plugin.PluginId ?? plugin.ExpectedPluginId);

    private static string Validate(string? pluginId)
    {
        var id = pluginId?.Trim() ?? "";
        if (id.Length is 0 or > MaxIdLength || !IdPattern().IsMatch(id))
            throw ValidationException.For("pluginId", $"Give the plugin id (letters, digits, '.', '_' and '-', at most {MaxIdLength} characters).");
        return id;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}
