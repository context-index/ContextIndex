// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;

namespace ContextIndex.Core.Usage;

/// <summary>
/// The allow-list of the feature usage counts of the anonymous usage statistics (report schema 2, section <c>features</c>). A key is
/// <c>category:name</c>; categories and names come from <c>feature-usage-keys.json</c> next to this file (an embedded resource), never
/// from user input: page keys are route templates (<c>/projects/{id}</c>), never addresses with ids. Anything not on the list is not
/// counted. The receiver's list keeps every key of this one, the same settings, and the keys retired here; FeatureUsageTests pins both.
/// </summary>
public static partial class FeatureUsageKeys
{
    public const string Page = "page";
    public const string Feature = "feature";
    public const string Mcp = "mcp";
    public const string Api = "api";
    public const string Cli = "cli";
    public const string Error = "error";
    public const string Theme = "theme";
    public const string Language = "language";

    /// <summary>The categories in the order of the documentation.</summary>
    public static readonly IReadOnlyList<string> Categories = [Page, Feature, Mcp, Api, Cli, Error, Theme, Language];

    /// <summary>The largest count of one key in one report (larger counts are capped; the receiver refuses more).</summary>
    public const long MaxCount = 1_000_000_000;

    private static readonly Lazy<FeatureUsageAllowList> List = new(Load);

    /// <summary>The allowed names per category.</summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> Allowed => List.Value.Names;

    /// <summary>The kinds of notification channels <c>settings.notificationChannels</c> may contain.</summary>
    public static IReadOnlySet<string> NotificationChannelKinds => List.Value.NotificationChannels;

    /// <summary>The ranges of <c>settings.projects</c>, <c>settings.users</c> and <c>settings.plugins</c>.</summary>
    public static IReadOnlyList<string> Ranges => List.Value.Ranges;

    public static string Key(string category, string name) => category + ":" + name;

    /// <summary>True when <paramref name="key"/> is <c>category:name</c> with a category and name from the allow-list.</summary>
    public static bool IsAllowed(string? key)
    {
        if (key is null) return false;
        var colon = key.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 && List.Value.Names.TryGetValue(key[..colon], out var names) && names.Contains(key[(colon + 1)..]);
    }

    /// <summary>
    /// A page key from a route template: lowercase, parameters without constraints (<c>/chat/{ConversationId:guid}</c> →
    /// <c>/chat/{conversationid}</c>). Null for an empty template.
    /// </summary>
    public static string? PageTemplate(string? template)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var text = template.Trim();
        if (!text.StartsWith('/')) text = "/" + text;
        text = RouteParameter().Replace(text, m => "{" + m.Groups[1].Value.ToLowerInvariant() + "}");
        text = text.ToLowerInvariant();
        return text.Length > 1 ? text.TrimEnd('/') : text;
    }

    /// <summary>
    /// The range of a count that could otherwise single out a small installation: <c>0</c>, <c>1</c>, <c>2-5</c>, <c>6-20</c>, <c>21-100</c>,
    /// <c>101-500</c>, <c>501+</c>.
    /// </summary>
    public static string Range(long count) => count switch
    {
        <= 0 => "0",
        1 => "1",
        <= 5 => "2-5",
        <= 20 => "6-20",
        <= 100 => "21-100",
        <= 500 => "101-500",
        _ => "501+",
    };

    /// <summary>The feature of a usage event (search by mode, explorers, impact analysis, documents), or null. MCP tool calls are <c>mcp:</c> keys.</summary>
    public static string? FromUsageEvent(UsageEvent usage)
    {
        if (usage.Channel is "evaluation") return null;
        if (usage.Operation.StartsWith("tool:", StringComparison.Ordinal)) return Key(Mcp, usage.Operation["tool:".Length..]);
        // Tool calls of MCP clients are counted per tool (above), not again as the features they use.
        if (usage.Channel is "mcp") return null;
        var name = usage.Operation switch
        {
            "search" => "search." + (usage.Mode is "hybrid" or "keyword" or "semantic" ? usage.Mode : "none"),
            "quick_search" => "quick-search",
            "get_document" => "document.open",
            "get_json_value" => "document.json-value",
            "get_entity" => "knowledge-explorer.entity",
            "trace_dependencies" => "knowledge-explorer.dependencies",
            "get_table_details" => "knowledge-explorer.table",
            "analyze_impact" => "impact-analysis",
            var op when op.StartsWith("graph_explorer_", StringComparison.Ordinal) => "graph-explorer." + op["graph_explorer_".Length..].Replace('_', '-'),
            _ => null,
        };
        return name is null ? null : Key(Feature, name);
    }

    /// <summary>An AI chat answer: <c>chat.local</c> (a model run by ContextIndex itself) or <c>chat.remote</c> (Ollama, OpenAI-compatible).</summary>
    public static string Chat(string? modelReference) =>
        Key(Feature, modelReference is null || modelReference.StartsWith("local:", StringComparison.Ordinal) ? "chat.local" : "chat.remote");

    /// <summary>A finished index run by its trigger.</summary>
    public static string IndexRun(IndexTrigger trigger) => Key(Feature, "index." + trigger switch
    {
        IndexTrigger.Manual => "manual",
        IndexTrigger.Schedule => "schedule",
        IndexTrigger.Watch => "watch",
        IndexTrigger.Startup => "startup",
        IndexTrigger.Api => "api",
        IndexTrigger.Cli => "cli",
        IndexTrigger.ConfigurationChange => "configuration-change",
        IndexTrigger.StorageMigration => "storage-migration",
        IndexTrigger.ClientSync => "client-sync",
        _ => "other",
    });

    [GeneratedRegex(@"\{\**([A-Za-z0-9_]+)[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteParameter();

    private sealed record FeatureUsageAllowList(
        IReadOnlyDictionary<string, IReadOnlySet<string>> Names, IReadOnlySet<string> NotificationChannels, IReadOnlyList<string> Ranges);

    private static FeatureUsageAllowList Load()
    {
        using var stream = typeof(FeatureUsageKeys).Assembly.GetManifestResourceStream("ContextIndex.Core.Usage.feature-usage-keys.json")
                           ?? throw new InvalidOperationException("The embedded feature usage allow-list is missing.");
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        var names = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var category in Categories)
            names[category] = root.GetProperty("keys").GetProperty(category).EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
        var settings = root.GetProperty("settings");
        return new FeatureUsageAllowList(names,
            settings.GetProperty("notificationChannels").EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal),
            settings.GetProperty("ranges").EnumerateArray().Select(e => e.GetString()!).ToList());
    }
}

/// <summary>
/// In-memory feature usage counts of one process: a dictionary update per use (thread-safe), no database write. The counts are moved into
/// the management database every few minutes (<c>FeatureUsageStore</c>) and from there into the next report; only allow-listed keys are
/// counted, at most <see cref="MaxKeys"/> of them, each capped at <see cref="FeatureUsageKeys.MaxCount"/>, so the memory stays bounded
/// also while the server is offline for a long time.
/// </summary>
public sealed class FeatureUsageCounters
{
    /// <summary>Distinct keys kept in memory (the allow-list is smaller; this is a second bound).</summary>
    public const int MaxKeys = 4096;

    private readonly ConcurrentDictionary<string, long> counts = new(StringComparer.Ordinal);
    private volatile bool enabled = true;

    /// <summary>False while usage statistics or their feature usage are off: nothing is counted (set from the stored setting).</summary>
    public bool Enabled
    {
        get => enabled;
        set
        {
            enabled = value;
            if (!value) counts.Clear();
        }
    }

    /// <summary>Counts one use of <c>category:name</c>; ignored unless the key is allow-listed.</summary>
    public void Count(string category, string name) => Add(FeatureUsageKeys.Key(category, name), 1);

    /// <summary>Counts one use of <paramref name="key"/> (<c>category:name</c>); ignored unless it is allow-listed.</summary>
    public void Count(string? key) => Add(key, 1);

    /// <summary>Adds <paramref name="value"/> uses; false when the key was not counted (not allow-listed, off, or the memory bound reached).</summary>
    public bool Add(string? key, long value)
    {
        if (!enabled || value <= 0 || !FeatureUsageKeys.IsAllowed(key)) return false;
        if (counts.Count >= MaxKeys && !counts.ContainsKey(key!)) return false;
        counts.AddOrUpdate(key!, Math.Min(value, FeatureUsageKeys.MaxCount), (_, current) => Math.Min(FeatureUsageKeys.MaxCount, current + value));
        return true;
    }

    /// <summary>Takes every count out of memory (counts added meanwhile stay for the next call).</summary>
    public IReadOnlyDictionary<string, long> Drain()
    {
        var taken = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var key in counts.Keys)
            if (counts.TryRemove(key, out var value) && value > 0) taken[key] = value;
        return taken;
    }

    /// <summary>Puts counts back after they could not be stored (bounded like <see cref="Add"/>).</summary>
    public void Restore(IReadOnlyDictionary<string, long> values)
    {
        foreach (var (key, value) in values) Add(key, value);
    }

    /// <summary>The counts in memory (not yet stored), for diagnostics and tests.</summary>
    public IReadOnlyDictionary<string, long> Snapshot() => new SortedDictionary<string, long>(counts, StringComparer.Ordinal);

    public void Clear() => counts.Clear();
}
