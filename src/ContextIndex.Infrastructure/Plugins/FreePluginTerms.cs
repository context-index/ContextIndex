// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// The terms of free plugins with free-plugin terms (manifest and catalog <c>pricing: { model: "free", mayBecomePaid: true }</c>): before a
/// download from the catalog or an install the administrator sees <see cref="Text"/> and confirms it; the acceptance (with
/// <see cref="Version"/> and the version of the ContextIndex Cloud's licence terms the text linked, when it linked them) is stored with the
/// plugin's install record (<see cref="FreePluginTermsStore"/>) and audited (<c>plugin.free-terms.accepted</c>). A changed text gets a new
/// version and must be accepted again.
/// </summary>
public static class FreePluginTerms
{
    /// <summary>The version of <see cref="Text"/> (a date; changes with the text).</summary>
    public const string Version = "2026-12-03";

    /// <summary>The hint shown before the download or install (English; the UI shows its resource text of the same version).</summary>
    public const string Text = "This plugin is free. It needs a free licence for this computer, which ContextIndex requests and renews automatically while you use the plugin.";

    /// <summary>Whether installing a plugin with this pricing requires accepting the terms.</summary>
    public static bool Required(PluginPricing? pricing) => pricing is { Model: PluginPricingModels.Free, MayBecomePaid: true };

    /// <summary>The validation message when the terms were not accepted (or an older version was).</summary>
    public static string Missing(string? pluginName) =>
        $"{(string.IsNullOrWhiteSpace(pluginName) ? "This plugin" : pluginName)} is a free plugin with free-plugin terms: confirm the free-plugin terms (version {Version}) to install it.";
}

/// <summary>An administrator's acceptance of the free-plugin terms for one plugin version.</summary>
/// <param name="TermsVersion">The accepted <see cref="FreePluginTerms.Version"/>.</param>
/// <param name="Source">catalog or upload.</param>
/// <param name="LicenseTermsVersion">The version of the ContextIndex Cloud's licence terms that the text linked when it was accepted; null when
/// no licence terms were shown (none published, the cloud off or unreachable, or the API without them).</param>
public sealed record FreePluginTermsAcceptance(string PluginId, string PluginVersion, string TermsVersion, string Text, string AcceptedBy, string? AcceptedById,
    DateTimeOffset AcceptedAt, string Source, string? PackageSha256, string? LicenseTermsVersion = null)
{
    /// <summary>The shown licence terms version from a request: trimmed, at most 40 characters, null when empty.</summary>
    public static string? CleanLicenseTermsVersion(string? version) => version?.Trim() is { Length: > 0 } v ? v[..Math.Min(v.Length, 40)] : null;
}

/// <summary>The acceptances per plugin (document <c>extension-points.plugin-terms</c>; the newest per plugin and the history of the last ten).</summary>
public sealed class FreePluginTermsDocument
{
    public Dictionary<string, List<FreePluginTermsAcceptance>> Plugins { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Stores and reads the free-plugin terms acceptances (the install record of free plugins).</summary>
public sealed class FreePluginTermsStore(ExtensionStateStore state)
{
    public const string Document = "plugin-terms";

    /// <summary>The newest acceptance of a plugin, null when none.</summary>
    public FreePluginTermsAcceptance? Latest(string pluginId) =>
        state.GetCached<FreePluginTermsDocument>(Document).Plugins.GetValueOrDefault(pluginId)?.LastOrDefault();

    public async Task<IReadOnlyDictionary<string, FreePluginTermsAcceptance>> AllAsync(CancellationToken cancellationToken) =>
        (await state.GetAsync<FreePluginTermsDocument>(Document, cancellationToken)).Plugins
        .Where(p => p.Value.Count > 0).ToDictionary(p => p.Key, p => p.Value[^1], StringComparer.Ordinal);

    public async Task RecordAsync(FreePluginTermsAcceptance acceptance, CancellationToken cancellationToken) =>
        await state.UpdateAsync<FreePluginTermsDocument>(Document, acceptance.AcceptedBy, document =>
        {
            if (!document.Plugins.TryGetValue(acceptance.PluginId, out var list)) document.Plugins[acceptance.PluginId] = list = [];
            list.Add(acceptance);
            if (list.Count > 10) list.RemoveRange(0, list.Count - 10);
            return document;
        }, cancellationToken);
}
