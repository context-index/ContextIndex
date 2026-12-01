// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

public sealed partial class LoadedPlugin
{
    /// <summary>Contributions to the generic extension points (plugin API 1.3), with the points each one implements.</summary>
    public List<(IPluginExtension Extension, IReadOnlyList<PluginExtensionPoint> Points)> Extensions { get; } = [];
}

public static partial class PluginLoader
{
    private sealed partial class Registration
    {
        /// <summary>
        /// A contribution to the generic extension points: it must implement at least one of them, carry a valid id and display name, implement
        /// a contract version this host knows, and not be registered twice; otherwise the activation fails with the reason.
        /// </summary>
        public void AddExtension(IPluginExtension extension)
        {
            ArgumentNullException.ThrowIfNull(extension);
            var points = PluginExtensionPoints.Of(extension);
            if (points.Count == 0)
                throw new PluginLoadException($"The extension '{Limit(extension.Id, 80)}' implements none of the extension points of this ContextIndex.");
            if (!PluginExtensionPoints.IsValidExtensionId(extension.Id))
                throw new PluginLoadException($"Invalid extension id '{Limit(extension.Id, 80)}' (lower-case letters and digits separated by '.', '-' or '/').");
            if (string.IsNullOrWhiteSpace(extension.DisplayName)) throw new PluginLoadException($"The extension '{extension.Id}' has no display name.");
            var version = extension.ContractVersion;
            foreach (var point in points.Where(p => version < 1 || version > p.ContractVersion))
                throw new PluginLoadException($"The extension '{extension.Id}' implements contract {version} of '{point.Name}'; this ContextIndex supports 1 to {point.ContractVersion}.");
            if (loaded.Extensions.Any(e => e.Extension.Id == extension.Id)) throw new PluginLoadException($"The extension '{extension.Id}' is registered twice.");
            loaded.Extensions.Add((extension, points));
            foreach (var point in points) Track(point.Name, extension.Id);
        }
    }
}

/// <summary>A contribution of an active plugin to an extension point, with the plugin's identity and host services.</summary>
public sealed record PluginExtensionContribution(string Point, string Key, string PluginId, string PluginName, string Version, IPluginExtension Extension, IPluginHost? Host);

public sealed partial class PluginRuntime
{
    private volatile IReadOnlyList<PluginExtensionContribution> extensionContributions = [];

    /// <summary>The extension-point contributions of the active plugins (published with the analyzers; no restart needed).</summary>
    public IReadOnlyList<PluginExtensionContribution> ExtensionContributions => extensionContributions;

    /// <summary>Raised after the active contributions changed (a plugin was activated, revoked or unloaded).</summary>
    public event Action? ExtensionsChanged;

    /// <summary>The plugin API revisions (<c>pluginApiMinorVersion</c>) the manifests of the active plugins need (usage statistics).</summary>
    public IReadOnlyList<int> ActiveManifestRevisions()
    {
        var active = Describe().Where(p => p.State == PluginRuntimeState.Active).Select(p => p.Sha256).ToHashSet(StringComparer.Ordinal);
        if (active.Count == 0) return [];
        return Scan().Packages.Where(p => active.Contains(p.Sha256) && p.Manifest is not null).Select(p => p.Manifest!.PluginApiMinorVersion).ToList();
    }

    private void PublishExtensions()
    {
        extensionContributions = entries.Values
            .Where(e => e.State == PluginRuntimeState.Active && e.Loaded is not null && !e.RevokedPendingRestart)
            .OrderBy(e => e.RelativePath, StringComparer.Ordinal)
            .SelectMany(e => e.Loaded!.Extensions.SelectMany(x => x.Points.Select(p => new PluginExtensionContribution(p.Name,
                PluginExtensionPoints.ContributionKey(e.PluginId ?? e.RelativePath, x.Extension.Id), e.PluginId ?? e.RelativePath,
                e.DisplayName ?? e.PluginId ?? e.RelativePath, e.Version ?? "", x.Extension, e.Loaded.Host))))
            .ToList();
        var handler = ExtensionsChanged;
        if (handler is not null) _ = Task.Run(() =>
        {
            try { handler(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "An extension-point listener failed"); }
        });
        NotifyStateChanged(PluginChangeReasons.Extensions);
    }
}

/// <summary>The administrator check of the plugin administration for other assemblies (extension-point endpoints).</summary>
public static class PluginAccessGuard
{
    /// <summary>Interactive administrators only (never API keys).</summary>
    public static void EnsureAdministrator(Core.Security.AccessScope scope) => PluginAccess.EnsureAdministrator(scope);
}
