// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Plugins;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>The plugin meters (plugin API 1.6 usage channel) of a usage report, for the settings preview.</summary>
public static class UsagePluginMeters
{
    /// <summary>The feature key prefix of plugin meters: <c>feature:plugin.</c>.</summary>
    public static readonly string KeyPrefix = FeatureUsageKeys.Key(FeatureUsageKeys.Feature, PluginUsageKeys.Prefix);

    /// <summary>
    /// The <c>feature:plugin.*</c> counts of a report's JSON (<see cref="UsageStatisticsService.PreviewJsonAsync"/>) in ordinal key order; empty when
    /// the feature section has none, null when the report has no feature section or the JSON is unreadable.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, long>>? FromReportJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Object
                || !features.TryGetProperty("counts", out var counts) || counts.ValueKind != JsonValueKind.Object)
                return null;
            return counts.EnumerateObject()
                .Where(p => p.Name.StartsWith(KeyPrefix, StringComparison.Ordinal) && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out _))
                .Select(p => new KeyValuePair<string, long>(p.Name, p.Value.GetInt64()))
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
