// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Plugins;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>What the suggestion's primary action does.</summary>
public static class AccelerationPackActions
{
    /// <summary>The pack is not installed: open its store detail view, the existing install flow (approval, signature check, licences).</summary>
    public const string Install = "install";

    /// <summary>The pack is installed but not active: open its row in "Plugin assemblies" where it is approved and activated.</summary>
    public const string Activate = "activate";

    /// <summary>The pack cannot be installed here (installing packages is off, or no verified download): a link to its documentation.</summary>
    public const string Docs = "docs";
}

/// <summary>A GPU or NPU of this machine and the official acceleration pack that serves it but is not installed or not active.</summary>
/// <param name="Key">The pack and the device (<c>&lt;plugin id&gt;|&lt;kind&gt;:&lt;vendor&gt;:&lt;name&gt;</c>): what a dismissal is stored under.</param>
/// <param name="DeviceName">The device as the detection names it ("NVIDIA GeForce RTX 5080").</param>
/// <param name="DeviceKind">gpu or npu.</param>
/// <param name="Vendor">nvidia, amd, intel, apple, qualcomm or other.</param>
/// <param name="Action"><see cref="AccelerationPackActions"/>.</param>
/// <param name="Link">The store detail view (install), the installed row (activate) or null (docs: the page builds the link from the pack id).</param>
public sealed record AccelerationPackSuggestion(string Key, string DeviceName, string DeviceKind, string Vendor, string PluginId, string PackName, string Action, string? Link)
{
    /// <summary>The bucket usage counts use: nvidia, amd, intel, npu or other (never a name).</summary>
    public string Bucket => AccelerationPackSuggestionUsage.BucketOf(DeviceKind, Vendor);
}

/// <summary>The dismissal states of <see cref="AccelerationPackSuggestionView.Dismissal"/>.</summary>
public static class AccelerationPackDismissalStates
{
    /// <summary>Not dismissed: the suggestion is shown.</summary>
    public const string None = "none";

    /// <summary>"Not now": hidden until <see cref="AccelerationPackSuggestionView.DismissedUntil"/>.</summary>
    public const string NotNow = "not-now";

    /// <summary>"Don't suggest again for this device": hidden until it is reset.</summary>
    public const string ForGood = "for-good";
}

/// <summary>A suggestion with the calling user's dismissal state (HTTP API and CLI).</summary>
/// <param name="Key">The suggestion's key (what dismiss takes).</param>
/// <param name="Dismissal"><see cref="AccelerationPackDismissalStates"/>.</param>
/// <param name="DismissedUntil">When a "not now" ends; null otherwise.</param>
public sealed record AccelerationPackSuggestionView(string Key, string DeviceName, string DeviceKind, string Vendor, string PluginId, string PackName, string Action,
    string? Link, string Dismissal, DateTimeOffset? DismissedUntil);

/// <summary>A user's request to dismiss a suggestion (HTTP API and CLI).</summary>
/// <param name="Key">The suggestion's key (<see cref="AccelerationPackSuggestionView.Key"/>).</param>
/// <param name="Forever">True: "Don't suggest again for this device"; false: "Not now" (hidden for a week).</param>
public sealed record AccelerationPackDismissRequest(string? Key, bool Forever);

/// <summary>The suggestions to show and how many a dismissal hides (the "show again" action appears when it is above zero).</summary>
public sealed record AccelerationPackSuggestionList(IReadOnlyList<AccelerationPackSuggestion> Suggestions, int Hidden)
{
    public static AccelerationPackSuggestionList None { get; } = new([], 0);
}

/// <summary>
/// The per-user dismissals of the suggestions (document <c>acceleration-pack-suggestions.dismissals</c>): user → suggestion key → the dismissal.
/// Kept per user like the dismissals of the plugin teasers.
/// </summary>
public sealed class AccelerationPackDismissals
{
    public Dictionary<string, Dictionary<string, AccelerationPackDismissal>> Users { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>One dismissal: "Not now" (until a date) or "Don't suggest again for this GPU" (no date).</summary>
public sealed class AccelerationPackDismissal
{
    public DateTimeOffset At { get; set; }

    /// <summary>When the suggestion comes back; null: never until it is reset.</summary>
    public DateTimeOffset? Until { get; set; }
}

/// <summary>The suggestions of the acceleration packs (Administration → Embedding models → Hardware, and AI models).</summary>
public interface IAccelerationPackSuggestions
{
    /// <summary>The suggestions for this machine that this user has not dismissed.</summary>
    Task<AccelerationPackSuggestionList> ListAsync(AccessScope scope, CancellationToken cancellationToken);

    /// <summary>Every suggestion for this machine with this user's dismissal state (HTTP API and CLI).</summary>
    Task<IReadOnlyList<AccelerationPackSuggestionView>> ListAllAsync(AccessScope scope, CancellationToken cancellationToken);

    /// <summary>Dismisses a suggestion for this user: for a while ("Not now") or for good ("Don't suggest again for this GPU"). Audited.</summary>
    Task DismissAsync(AccessScope scope, string key, bool forever, CancellationToken cancellationToken);

    /// <summary>Shows every dismissed suggestion of this user again. Audited.</summary>
    Task ResetAsync(AccessScope scope, CancellationToken cancellationToken);
}

/// <summary>
/// Suggests the official acceleration pack when the hardware detection finds a GPU or NPU that a pack in the catalogs serves and the pack is not
/// installed or not active. Data-driven: the pack that serves a device is the one whose <c>requirements.hardware</c> (kind, vendors, operating
/// systems) matches it, so a new pack or vendor needs only its manifest; no plugin id appears in code. Nothing is suggested while plugins are off,
/// for a pack that is active, or for a pack that does not fit this operating system and architecture (the catalogs list only compatible packs).
/// Approval, signature checks and licences stay with the store's install flow: the suggestion only opens it.
/// </summary>
public sealed class AccelerationPackSuggestionService(IPluginOffers offers, ExtensionStateStore state, IAuditLog audit, PluginRuntime? runtime,
    AccelerationPackSuggestionUsage? usage = null, TimeProvider? time = null, Func<PluginHostPlatform>? platform = null) : IAccelerationPackSuggestions
{
    public const string DismissalsDocument = "acceleration-pack-suggestions.dismissals";

    /// <summary>"Not now" hides the suggestion for this long.</summary>
    public static readonly TimeSpan Snooze = TimeSpan.FromDays(7);

    private const int MaxDismissalsPerUser = 200;

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<AccelerationPackSuggestionList> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var all = await FindAsync(scope, cancellationToken);
        if (all.Count == 0) return AccelerationPackSuggestionList.None;
        var dismissed = (await state.GetAsync<AccelerationPackDismissals>(DismissalsDocument, cancellationToken)).Users.GetValueOrDefault(UserOf(scope));
        var now = clock.GetUtcNow();
        var visible = all.Where(s => !IsDismissed(dismissed, s.Key, now)).ToArray();
        return new AccelerationPackSuggestionList(visible, all.Count - visible.Length);
    }

    public async Task<IReadOnlyList<AccelerationPackSuggestionView>> ListAllAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var all = await FindAsync(scope, cancellationToken);
        var dismissed = (await state.GetAsync<AccelerationPackDismissals>(DismissalsDocument, cancellationToken)).Users.GetValueOrDefault(UserOf(scope));
        var now = clock.GetUtcNow();
        return all.Select(s =>
        {
            var d = dismissed?.GetValueOrDefault(s.Key);
            var active = IsDismissed(dismissed, s.Key, now);
            return new AccelerationPackSuggestionView(s.Key, s.DeviceName, s.DeviceKind, s.Vendor, s.PluginId, s.PackName, s.Action, s.Link,
                !active ? AccelerationPackDismissalStates.None : d!.Until is null ? AccelerationPackDismissalStates.ForGood : AccelerationPackDismissalStates.NotNow,
                active ? d!.Until : null);
        }).ToList();
    }

    public async Task DismissAsync(AccessScope scope, string key, bool forever, CancellationToken cancellationToken)
    {
        var suggestion = (await FindAsync(scope, cancellationToken)).FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.Ordinal))
                         ?? throw new NotFoundException("There is no acceleration pack suggestion for this device.");
        var user = UserOf(scope);
        var now = clock.GetUtcNow();
        string? before = null;
        var after = forever ? "dismissed for good" : "not now";
        await state.UpdateAsync<AccelerationPackDismissals>(DismissalsDocument, scope.DisplayName, document =>
        {
            if (!document.Users.TryGetValue(user, out var mine)) document.Users[user] = mine = new(StringComparer.Ordinal);
            before = Describe(mine.GetValueOrDefault(suggestion.Key), now);
            if (before == after) return null;
            if (mine.Count >= MaxDismissalsPerUser && !mine.ContainsKey(suggestion.Key)) mine.Remove(mine.OrderBy(d => d.Value.At).First().Key);
            mine[suggestion.Key] = new AccelerationPackDismissal { At = now, Until = forever ? null : now + Snooze };
            return document;
        }, cancellationToken);
        if (before == after) return;
        await PluginAccess.AuditAsync(audit, scope, AuditActionNames.Dismissed, $"{suggestion.PluginId} · {suggestion.DeviceName}", true,
            AuditChanges.Describe(("suggestion", before ?? "shown", after))!, cancellationToken);
        usage?.Dismissed(forever);
    }

    public async Task ResetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var user = UserOf(scope);
        var count = 0;
        await state.UpdateAsync<AccelerationPackDismissals>(DismissalsDocument, scope.DisplayName, document =>
        {
            if (!document.Users.TryGetValue(user, out var mine) || mine.Count == 0) return null;
            count = mine.Count;
            document.Users.Remove(user);
            return document;
        }, cancellationToken);
        if (count == 0) return;
        await PluginAccess.AuditAsync(audit, scope, AuditActionNames.Reset, "acceleration pack suggestions", true,
            AuditChanges.Describe(("dismissed suggestions", count, 0))!, cancellationToken);
        usage?.Reset();
    }

    /// <summary>The device → pack mapping of this machine, before any dismissal.</summary>
    private async Task<IReadOnlyList<AccelerationPackSuggestion>> FindAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator || runtime is not { Options.Enabled: true }) return [];
        var host = (platform ?? PluginHostPlatformProvider.Current)();
        if (host.Devices.Count == 0) return [];
        var packs = await offers.AcceleratorPacksAsync(scope, cancellationToken);
        if (packs.Count == 0) return [];
        var active = runtime.Describe().Where(p => p.State == PluginRuntimeState.Active && p.PluginId is not null).Select(p => p.PluginId!).ToHashSet(StringComparer.Ordinal);
        return Suggest(host, packs, active);
    }

    /// <summary>
    /// The suggestions for the devices of <paramref name="host"/> from the packs of the catalogs (pure): one per device and pack whose hardware
    /// declaration matches the device, leaving out the packs that are <paramref name="activePacks"/> (they already serve their devices).
    /// </summary>
    public static IReadOnlyList<AccelerationPackSuggestion> Suggest(PluginHostPlatform host, IReadOnlyList<AcceleratorPack> packs, IReadOnlySet<string> activePacks)
    {
        var suggestions = new List<AccelerationPackSuggestion>();
        foreach (var device in host.Devices.DistinctBy(DeviceKey))
        foreach (var pack in packs.Where(p => !activePacks.Contains(p.PluginId) && Serves(p.Requirements, host, device)))
        {
            var (action, link) = pack.Installed ? (AccelerationPackActions.Activate, PluginStoreLinks.Installed(pack.PluginId))
                : pack.CanInstall ? (AccelerationPackActions.Install, pack.StoreLink)
                : (AccelerationPackActions.Docs, (string?)null);
            suggestions.Add(new AccelerationPackSuggestion(pack.PluginId + "|" + DeviceKey(device), device.Name, device.Kind, device.Vendor, pack.PluginId, pack.Name, action, link));
        }
        return suggestions;
    }

    /// <summary>Whether a pack's declared hardware serves this device on this machine (kind and vendor; entries limited to other operating systems do not count).</summary>
    public static bool Serves(PluginRequirements requirements, PluginHostPlatform host, PluginHostDevice device) =>
        PluginPlatformCompatibility.Evaluate(requirements with { Hardware = null }, host).Compatible
        && (requirements.Hardware ?? []).Any(h => string.Equals(h.Kind, device.Kind, StringComparison.Ordinal)
            && (h.Vendors is not { Count: > 0 } vendors || vendors.Contains(device.Vendor, StringComparer.Ordinal))
            && (h.OperatingSystems is not { Count: > 0 } systems || systems.Contains(host.OperatingSystem, StringComparer.Ordinal)));

    /// <summary>A stable identity of a device: kind, vendor and its name (lower case, single spaces).</summary>
    public static string DeviceKey(PluginHostDevice device)
    {
        var name = new StringBuilder();
        foreach (var part in device.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) name.Append(name.Length > 0 ? " " : "").Append(part.ToLowerInvariant());
        return $"{device.Kind}:{device.Vendor}:{(name.Length > 120 ? name.ToString(0, 120) : name.ToString())}";
    }

    private static string UserOf(AccessScope scope) => scope.UserId is { Length: > 0 } user ? user : "instance";

    private static bool IsDismissed(Dictionary<string, AccelerationPackDismissal>? dismissed, string key, DateTimeOffset now) =>
        dismissed?.GetValueOrDefault(key) is { } d && (d.Until is null || d.Until > now);

    private static string? Describe(AccelerationPackDismissal? dismissal, DateTimeOffset now) =>
        dismissal is null || (dismissal.Until is { } until && until <= now) ? null : dismissal.Until is null ? "dismissed for good" : "not now";
}

/// <summary>The audit actions of the suggestions (in <see cref="AuditActions"/>).</summary>
internal static class AuditActionNames
{
    public const string Dismissed = "plugin.acceleration-suggestion-dismissed";
    public const string Reset = "plugin.acceleration-suggestion-reset";
}

/// <summary>
/// Usage counts of the suggestions (<c>feature:accelerators.pack-suggestion.*</c>): shown (once per device and pack per day), install clicked,
/// dismissed. Only the bucket nvidia, amd, intel, npu or other is counted: never a device name or a plugin id.
/// </summary>
public sealed class AccelerationPackSuggestionUsage(ExtensionUsageMeter meter, TimeProvider? time = null)
{
    public static readonly IReadOnlyList<string> Buckets = ["nvidia", "amd", "intel", "npu", "other"];

    private const string Prefix = "accelerators.pack-suggestion.";

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, DateOnly> shown = new(StringComparer.Ordinal);

    /// <summary>Every key this class can count (they are in feature-usage-keys.json; a test checks it).</summary>
    public static IEnumerable<string> Names =>
        Buckets.Select(b => Prefix + "shown." + b).Concat(Buckets.Select(b => Prefix + "install-clicked." + b))
            .Concat([Prefix + "docs-clicked", Prefix + "not-now", Prefix + "dismissed", Prefix + "reset"]);

    public static string BucketOf(string kind, string vendor) =>
        kind == "npu" ? "npu" : vendor is "nvidia" or "amd" or "intel" ? vendor : "other";

    /// <summary>The suggestion was shown: counted once per device and pack and day (not on every render or page visit).</summary>
    public void Shown(AccelerationPackSuggestion suggestion)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (shown.TryGetValue(suggestion.Key, out var last) && last == today) return;
        shown[suggestion.Key] = today;
        if (shown.Count > 512) shown.Clear();
        meter.Count(Prefix + "shown." + suggestion.Bucket);
    }

    public void InstallClicked(AccelerationPackSuggestion suggestion) => meter.Count(Prefix + "install-clicked." + suggestion.Bucket);

    public void DocsClicked() => meter.Count(Prefix + "docs-clicked");

    public void Dismissed(bool forever) => meter.Count(Prefix + (forever ? "dismissed" : "not-now"));

    public void Reset() => meter.Count(Prefix + "reset");
}
