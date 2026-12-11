// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Usage;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// Which plugins are excluded from the usage statistics ("Share this plugin's usage statistics" off). Every plugin follows the global
/// settings (usage statistics and their feature usage) until an administrator switches its own switch off; an excluded plugin's meters
/// (<c>feature:plugin.&lt;short id&gt;.*</c> for first-party plugins, the share of the third-party totals otherwise) are neither recorded,
/// nor stored, nor reported. The list is the stored setting (<see cref="ContextIndex.Infrastructure.UsageStatistics.UsageStatisticsSettings.ExcludedPlugins"/>);
/// each process keeps a copy that the settings page, the API, the CLI and every flush of the feature counts refresh.
/// </summary>
public sealed class PluginUsageSharing
{
    private volatile IReadOnlyCollection<string> excluded = [];
    private volatile string[] prefixes = [];

    /// <summary>The plugin ids that are excluded.</summary>
    public IReadOnlyCollection<string> Excluded => excluded;

    /// <summary>Whether the plugin's meters may be recorded and reported (it is not excluded; the global settings still apply).</summary>
    public bool IsShared(string pluginId) => !excluded.Contains(pluginId, StringComparer.Ordinal);

    /// <summary>Replaces the excluded plugin ids (from the stored setting).</summary>
    public void Update(IEnumerable<string>? pluginIds)
    {
        var ids = (pluginIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        prefixes = ids.Select(KeyPrefix).Where(p => p is not null).Select(p => p!).ToArray();
        excluded = ids;
    }

    /// <summary>Whether the feature key (<c>category:name</c>) is a meter of an excluded first-party plugin.</summary>
    public bool IsExcludedKey(string key) => IsExcludedKey(key, prefixes);

    /// <summary>Removes the keys of excluded plugins from <paramref name="counts"/> (the counts a report or a flush would carry); the result is in ordinal key order when keys were removed.</summary>
    public IReadOnlyDictionary<string, long> WithoutExcluded(IReadOnlyDictionary<string, long> counts)
    {
        var current = prefixes;
        if (current.Length == 0 || !counts.Keys.Any(k => IsExcludedKey(k, current))) return counts;
        return new SortedDictionary<string, long>(counts.Where(c => !IsExcludedKey(c.Key, current)).ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal), StringComparer.Ordinal);
    }

    /// <summary>
    /// The feature key prefix of a first-party plugin's meters (<c>feature:plugin.dark-mode.</c> for <c>contextindex.dark-mode</c>), or null for
    /// plugins whose meters are never reported by name (third-party plugins, ids without the ContextIndex prefix).
    /// </summary>
    public static string? KeyPrefix(string pluginId) =>
        PluginUsageKeys.HasFirstPartyId(pluginId)
            ? FeatureUsageKeys.Key(FeatureUsageKeys.Feature, PluginUsageKeys.Prefix + pluginId[PluginUsageKeys.FirstPartyIdPrefix.Length..] + ".")
            : null;

    private static bool IsExcludedKey(string key, string[] prefixes)
    {
        foreach (var prefix in prefixes)
            if (key.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }
}
