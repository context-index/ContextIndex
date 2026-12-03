// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Usage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// The keys of the plugin usage channel (plugin API 1.6) in the feature usage allow-list (category <c>feature</c>).
/// </summary>
public static class PluginUsageKeys
{
    /// <summary>The prefix of every plugin meter key: <c>plugin.</c>.</summary>
    public const string Prefix = "plugin.";

    /// <summary>The publisher prefix of first-party plugin ids, left out of their keys (<c>contextindex.dark-mode</c> → <c>plugin.dark-mode.</c>).</summary>
    public const string FirstPartyIdPrefix = "contextindex.";

    /// <summary>The totals of every third-party plugin's meters (no plugin and no meter name is ever reported for them).</summary>
    public const string ThirdPartyCount = "plugin.third-party.count";
    /// <summary>Daily states (<see cref="IPluginUsage.Set"/>) of third-party plugins: one per plugin, meter and class per day.</summary>
    public const string ThirdPartyState = "plugin.third-party.state";
    /// <summary>Third-party plugins that recorded a declared meter: one per plugin per day.</summary>
    public const string ThirdPartyPluginDays = "plugin.third-party.plugin-days";

    /// <summary>A malformed name, class or amount.</summary>
    public const string DroppedInvalid = "plugin-usage.dropped.invalid";
    /// <summary>A name the manifest does not declare.</summary>
    public const string DroppedUndeclared = "plugin-usage.dropped.undeclared";
    /// <summary>A declared name of a first-party plugin that this ContextIndex's allow-list does not know (a newer plugin).</summary>
    public const string DroppedNotAllowListed = "plugin-usage.dropped.not-allow-listed";
    /// <summary>A name beyond the per-plugin cap (<see cref="PluginUsageMeters.MaxNamesPerPlugin"/>).</summary>
    public const string DroppedLimit = "plugin-usage.dropped.limit";

    /// <summary>The channel's own keys (all on the allow-list).</summary>
    public static IReadOnlyList<string> ChannelKeys { get; } =
        [ThirdPartyCount, ThirdPartyState, ThirdPartyPluginDays, DroppedInvalid, DroppedUndeclared, DroppedNotAllowListed, DroppedLimit];

    /// <summary>
    /// Whether the plugin's meters are reported by name: the package is signed with a first-party publisher key (<paramref name="signedFirstParty"/>,
    /// the key check of the version lockstep: <see cref="PluginCompatibility.IsFirstParty(PluginPackageVerificationInfo?)"/>) <b>and</b> its id
    /// has the ContextIndex prefix (<c>contextindex.</c>) that names its keys. An id alone never makes a plugin first-party: a third-party plugin
    /// that calls itself <c>contextindex.*</c> is counted in the third-party totals like any other.
    /// </summary>
    public static bool IsFirstParty(string pluginId, bool signedFirstParty) => signedFirstParty && HasFirstPartyId(pluginId);

    /// <summary>Whether the id has the ContextIndex publisher prefix (<c>contextindex.</c>) and a short form that can name a key.</summary>
    public static bool HasFirstPartyId(string pluginId) =>
        pluginId.StartsWith(FirstPartyIdPrefix, StringComparison.Ordinal) && pluginId.Length > FirstPartyIdPrefix.Length
        && pluginId[FirstPartyIdPrefix.Length..] is not "third-party";

    /// <summary>
    /// The feature key of a first-party plugin's meter (<c>plugin.dark-mode.mode.selected</c>, without the category), or null for third-party
    /// plugins (not signed with a first-party key, or an id without the ContextIndex prefix) and for ids whose short form would collide with the
    /// channel's own names.
    /// </summary>
    public static string? FirstPartyName(string pluginId, string meter, bool signedFirstParty) =>
        IsFirstParty(pluginId, signedFirstParty) ? Prefix + pluginId[FirstPartyIdPrefix.Length..] + "." + meter : null;
}

/// <summary>
/// The host side of the plugin usage channel (<see cref="IPluginHost.Usage"/>, plugin API 1.6). A plugin's meters become feature usage counts
/// (<see cref="FeatureUsageCounters"/>), so they share everything the core's meters have: nothing is recorded while usage statistics or their
/// feature usage are off, the counts are stored every few minutes, the settings preview shows them and the report carries them within its
/// limits (allow-listed keys only, at most <see cref="FeatureUsageCounters.MaxKeys"/>, each capped).
/// <list type="bullet">
/// <item>A name must be declared in the manifest (<see cref="PluginManifest.UsageMeters"/>) and follow the grammar; otherwise it is dropped and
/// only <c>plugin-usage.dropped.*</c> is counted.</item>
/// <item>First-party plugins (signed with a first-party publisher key, the key check of the version lockstep, and with an id <c>contextindex.*</c>)
/// are counted as <c>feature:plugin.&lt;short id&gt;.&lt;name&gt;</c>, only for keys on the allow-list (the receiver keeps the same list).</item>
/// <item>Third-party plugins (every other plugin, also one that only calls itself <c>contextindex.*</c>) are aggregated for privacy: their uses add to <c>plugin.third-party.count</c>, their daily states to
/// <c>plugin.third-party.state</c>, and each plugin that recorded something adds one <c>plugin.third-party.plugin-days</c> per day.</item>
/// <item>Each plugin records at most <see cref="PluginUsageMeters.MaxNamesPerPlugin"/> distinct names per process.</item>
/// <item>A plugin whose "Share this plugin's usage statistics" switch is off (<see cref="PluginUsageSharing"/>) counts nothing: no
/// meter, no state, not even in the third-party totals (its current states are remembered and counted again once the switch is on).</item>
/// </list>
/// Memory is bounded: per plugin the distinct names (capped) and the current states; per day the states and plugins already counted.
/// </summary>
public sealed class PluginUsageChannel(FeatureUsageCounters counters, TimeProvider? time = null, ILogger<PluginUsageChannel>? logger = null,
    PluginUsageSharing? sharing = null)
{
    /// <summary>Warnings about dropped names logged per process (plugin authors see why a meter is missing; more are not logged).</summary>
    public const int MaxWarnings = 50;

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ILogger logger = (ILogger?)logger ?? NullLogger.Instance;
    private readonly ConcurrentDictionary<string, PluginMeters> plugins = new(StringComparer.Ordinal);
    private readonly object daySync = new();
    private DateOnly day;
    private ConcurrentDictionary<string, byte> countedToday = new(StringComparer.Ordinal);
    private int warnings;

    /// <summary>True while meters are recorded (usage statistics and their feature usage on).</summary>
    public bool IsEnabled => counters.Enabled;

    /// <summary>Whether the plugin's own switch allows recording (it is not excluded from the usage statistics).</summary>
    public bool IsShared(string pluginId) => sharing?.IsShared(pluginId) ?? true;

    /// <summary>
    /// The usage channel of one plugin with its manifest's declarations. <paramref name="signedFirstParty"/>: the loaded package is signed with a
    /// first-party publisher key (<see cref="PluginCompatibility.IsFirstParty(PluginPackageVerificationInfo?)"/>); only then can its meters be
    /// reported by name.
    /// </summary>
    public IPluginUsage For(string pluginId, IReadOnlyList<string>? declarations, bool signedFirstParty = false) =>
        new Scoped(this, pluginId, declarations ?? [], signedFirstParty);

    /// <summary>Records <paramref name="by"/> uses of <paramref name="name"/> for <paramref name="pluginId"/>; false when nothing was recorded.</summary>
    public bool Count(string pluginId, IReadOnlyList<string>? declarations, string? name, long by = 1, bool signedFirstParty = false)
    {
        if (!counters.Enabled || !IsShared(pluginId)) return false;
        if (by is < 1 or > PluginUsageMeters.MaxCountPerCall || !PluginUsageMeters.IsValidName(name)) return Drop(pluginId, name, PluginUsageKeys.DroppedInvalid);
        if (Admit(pluginId, declarations, name!) is { } dropped) return Drop(pluginId, name, dropped);
        if (PluginUsageKeys.FirstPartyName(pluginId, name!, signedFirstParty) is { } own)
            return counters.Add(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, own), by) || Drop(pluginId, name, PluginUsageKeys.DroppedNotAllowListed);
        PluginDay(pluginId);
        return counters.Add(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, PluginUsageKeys.ThirdPartyCount), by);
    }

    /// <summary>Makes <c>name.classValue</c> the plugin's current state for <paramref name="name"/> and counts it once for today.</summary>
    public bool Set(string pluginId, IReadOnlyList<string>? declarations, string? name, string? classValue, bool signedFirstParty = false)
    {
        if (!counters.Enabled) return false;
        if (!PluginUsageMeters.IsValidName(name) || !PluginUsageMeters.IsValidClass(classValue)) return Drop(pluginId, name, PluginUsageKeys.DroppedInvalid);
        var meter = name + "." + classValue;
        if (!PluginUsageMeters.IsValidName(meter)) return Drop(pluginId, meter, PluginUsageKeys.DroppedInvalid);
        if (Admit(pluginId, declarations, meter) is { } dropped) return Drop(pluginId, meter, dropped);
        var meters = Meters(pluginId);
        if (!meters.States.ContainsKey(name!) && meters.States.Count >= PluginUsageMeters.MaxNamesPerPlugin) return Drop(pluginId, meter, PluginUsageKeys.DroppedLimit);
        meters.FirstParty = signedFirstParty;
        meters.States[name!] = meter;
        return CountState(pluginId, meter, signedFirstParty);
    }

    /// <summary>
    /// Counts every current state again for the new day (called once a day by the web host; <see cref="Set"/> counts the day of a change itself).
    /// While usage statistics are off the remembered states are forgotten, so nothing from that time is reported later.
    /// </summary>
    public void DailySnapshot()
    {
        if (!counters.Enabled)
        {
            foreach (var meters in plugins.Values) meters.States.Clear();
            return;
        }
        foreach (var (pluginId, meters) in plugins)
            foreach (var meter in meters.States.Values)
                CountState(pluginId, meter, meters.FirstParty);
    }

    /// <summary>The plugins and the names they recorded in this process (diagnostics and tests).</summary>
    public IReadOnlyDictionary<string, IReadOnlyCollection<string>> Snapshot() =>
        plugins.ToDictionary(p => p.Key, p => (IReadOnlyCollection<string>)p.Value.Names.Keys.Order(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);

    private bool CountState(string pluginId, string meter, bool signedFirstParty)
    {
        if (!IsShared(pluginId)) return false;
        if (!Today().TryAdd(pluginId + "|" + meter, 0)) return false;
        if (PluginUsageKeys.FirstPartyName(pluginId, meter, signedFirstParty) is { } own)
            return counters.Add(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, own), 1) || Drop(pluginId, meter, PluginUsageKeys.DroppedNotAllowListed);
        PluginDay(pluginId);
        return counters.Add(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, PluginUsageKeys.ThirdPartyState), 1);
    }

    /// <summary>Null when the name may be recorded, else the drop reason (undeclared or beyond the cap).</summary>
    private string? Admit(string pluginId, IReadOnlyList<string>? declarations, string name)
    {
        if (!PluginUsageMeters.IsDeclared(declarations, name)) return PluginUsageKeys.DroppedUndeclared;
        var names = Meters(pluginId).Names;
        if (names.ContainsKey(name)) return null;
        lock (names)
        {
            if (names.ContainsKey(name)) return null;
            if (names.Count >= PluginUsageMeters.MaxNamesPerPlugin) return PluginUsageKeys.DroppedLimit;
            names[name] = 0;
            return null;
        }
    }

    private void PluginDay(string pluginId)
    {
        if (Today().TryAdd("plugin|" + pluginId, 0))
            counters.Add(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, PluginUsageKeys.ThirdPartyPluginDays), 1);
    }

    private bool Drop(string pluginId, string? name, string reason)
    {
        counters.Add(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, reason), 1);
        if (Interlocked.Increment(ref warnings) <= MaxWarnings)
            logger.LogWarning("The usage meter '{Meter}' of the plugin {PluginId} was dropped ({Reason}); see the plugin SDK, usage meters",
                Clip(name), pluginId, reason[(reason.LastIndexOf('.') + 1)..]);
        return false;
    }

    private static string Clip(string? value) => value is null ? "" : new string(value.Take(80).Where(c => !char.IsControl(c)).ToArray());

    private PluginMeters Meters(string pluginId) => plugins.GetOrAdd(pluginId, _ => new PluginMeters());

    /// <summary>The states and plugins counted on the current UTC day (a new day starts an empty set).</summary>
    private ConcurrentDictionary<string, byte> Today()
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (today == day) return countedToday;
        lock (daySync)
        {
            if (today != day)
            {
                countedToday = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
                day = today;
            }
            return countedToday;
        }
    }

    private sealed class PluginMeters
    {
        public ConcurrentDictionary<string, byte> Names { get; } = new(StringComparer.Ordinal);
        public ConcurrentDictionary<string, string> States { get; } = new(StringComparer.Ordinal);

        /// <summary>Whether the loaded package is signed with a first-party key (its daily states are counted by name again each day).</summary>
        public volatile bool FirstParty;
    }

    private sealed class Scoped(PluginUsageChannel channel, string pluginId, IReadOnlyList<string> declarations, bool signedFirstParty) : IPluginUsage
    {
        public bool IsEnabled => channel.IsEnabled;
        public void Count(string name, long by = 1) => channel.Count(pluginId, declarations, name, by, signedFirstParty);
        public void Set(string name, string classValue) => channel.Set(pluginId, declarations, name, classValue, signedFirstParty);
    }
}
