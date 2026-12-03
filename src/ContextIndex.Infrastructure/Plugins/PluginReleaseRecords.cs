// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Versioning;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>The status of a first-party plugin version in the signed catalog.</summary>
public static class PluginVersionStatuses
{
    public const string Active = "active";
    /// <summary>Revoked (a security problem): blocked everywhere, also when it is installed and approved.</summary>
    public const string Revoked = "revoked";
    /// <summary>Withdrawn by the owner: blocked everywhere.</summary>
    public const string Withdrawn = "withdrawn";
}

/// <summary>
/// One version of a first-party plugin in a signed catalog (<c>versions[]</c> of a plugin entry): the ContextIndex versions it was verified
/// with by the release job (the contract and smoke tests of the previous plugin versions against every new ContextIndex) and its status.
/// </summary>
/// <param name="Version">The plugin version (first-party plugins: the ContextIndex version it was released with).</param>
/// <param name="VerifiedHosts">The ContextIndex versions it was tested with.</param>
/// <param name="Status"><see cref="PluginVersionStatuses"/>; null = active.</param>
public sealed record PluginVersionRecord(string? Version, IReadOnlyList<string>? VerifiedHosts = null, string? Status = null);

/// <summary>
/// What the signed catalogs say about the versions of one first-party plugin: the lowest version that may run (<c>minimumVersion</c>, after a
/// security fix) and the records of its versions. Only ever built from a catalog whose signature verified, never from a package.
/// </summary>
public sealed record PluginReleaseInfo(string PluginId, string? MinimumVersion, IReadOnlyList<PluginVersionRecord> Versions)
{
    /// <summary>The record of <paramref name="version"/> (build metadata ignored), null when the catalog does not list it.</summary>
    public PluginVersionRecord? Find(string? version) =>
        SemanticVersion.TryParse(version, out var wanted)
            ? Versions.FirstOrDefault(v => SemanticVersion.TryParse(v.Version, out var listed) && listed == wanted)
            : null;

    /// <summary>The release info of a catalog entry, null when the entry says nothing about its versions.</summary>
    public static PluginReleaseInfo? From(string? pluginId, string? minimumVersion, IReadOnlyList<PluginVersionRecord>? versions) =>
        pluginId is { Length: > 0 } && (minimumVersion is not null || versions is { Count: > 0 })
            ? new PluginReleaseInfo(pluginId, SemanticVersion.TryParse(minimumVersion, out var min) ? min.Core : null,
                (versions ?? []).Where(v => SemanticVersion.TryParse(v.Version, out _)).Take(200)
                    .Select(v => v with { VerifiedHosts = (v.VerifiedHosts ?? []).Where(h => SemanticVersion.TryParse(h, out _)).Take(100).ToList() }).ToList())
            : null;

    /// <summary>
    /// Two sources about the same plugin (the cloud catalog and the plugin catalog): the stricter answer wins (the higher minimum version, a
    /// revocation or withdrawal from either), the verified hosts are joined.
    /// </summary>
    public static PluginReleaseInfo Merge(PluginReleaseInfo first, PluginReleaseInfo second)
    {
        var minimum = new[] { first.MinimumVersion, second.MinimumVersion }.Select(v => SemanticVersion.TryParse(v, out var p) ? p : null).OfType<SemanticVersion>()
            .Order().LastOrDefault()?.Core;
        var versions = first.Versions.Concat(second.Versions)
            .GroupBy(v => SemanticVersion.Parse(v.Version!).Core, StringComparer.Ordinal)
            .Select(g => new PluginVersionRecord(g.Key, g.SelectMany(v => v.VerifiedHosts ?? []).Distinct(StringComparer.Ordinal).ToList(),
                g.Select(v => v.Status).FirstOrDefault(s => s is PluginVersionStatuses.Revoked) ??
                g.Select(v => v.Status).FirstOrDefault(s => s is PluginVersionStatuses.Withdrawn)))
            .ToList();
        return new PluginReleaseInfo(first.PluginId, minimum, versions);
    }
}

/// <summary>
/// The release records of the first-party plugins from the verified catalogs (the cloud catalog of this ContextIndex version and a plugin
/// catalog signed with a first-party key), per source. The runtime asks it before it loads a plugin, the installer before it installs one.
/// </summary>
public sealed class PluginReleaseRecords
{
    public const string CloudSource = "cloud";
    public const string CatalogSource = "catalog";

    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, PluginReleaseInfo>> sources = new(StringComparer.Ordinal);

    /// <summary>Replaces what <paramref name="source"/> says (after its catalog verified, or at startup from the stored verified catalogs).</summary>
    public void Replace(string source, IEnumerable<PluginReleaseInfo> releases)
    {
        var map = new Dictionary<string, PluginReleaseInfo>(StringComparer.Ordinal);
        foreach (var release in releases) map[release.PluginId] = map.TryGetValue(release.PluginId, out var known) ? PluginReleaseInfo.Merge(known, release) : release;
        sources[source] = map;
    }

    /// <summary>The release records of a verified cloud catalog (signed with the cloud's licence key; its plugins are first-party).</summary>
    public static IReadOnlyList<PluginReleaseInfo> FromCloud(Cloud.CloudCatalogState catalog) =>
        catalog.Plugins.Select(p => PluginReleaseInfo.From(p.Id, p.MinimumVersion, p.Versions)).OfType<PluginReleaseInfo>().ToList();

    /// <summary>
    /// The release records of a verified plugin catalog, only when it is signed with a first-party key (a catalog of another publisher never
    /// speaks for first-party plugins). Entries of the same plugin are merged.
    /// </summary>
    public static IReadOnlyList<PluginReleaseInfo> FromCatalog(Extensions.PluginCatalogDocument document, PluginCompatibility compatibility) =>
        !compatibility.IsFirstParty(document.Fingerprint) ? []
        : document.Entries.Select(e => PluginReleaseInfo.From(e.Id, e.MinimumVersion, e.Versions)).OfType<PluginReleaseInfo>()
            .GroupBy(r => r.PluginId, StringComparer.Ordinal).Select(g => g.Aggregate(PluginReleaseInfo.Merge)).ToList();

    /// <summary>What the verified catalogs say about <paramref name="pluginId"/>, null when none lists its versions.</summary>
    public PluginReleaseInfo? Find(string? pluginId)
    {
        if (pluginId is null) return null;
        PluginReleaseInfo? found = null;
        foreach (var source in sources.Values)
            if (source.TryGetValue(pluginId, out var release)) found = found is null ? release : PluginReleaseInfo.Merge(found, release);
        return found;
    }
}
