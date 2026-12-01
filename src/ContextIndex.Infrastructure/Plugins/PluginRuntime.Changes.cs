// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>What changed in the plugin administration (<see cref="PluginRuntime.StateChanged"/>).</summary>
public static class PluginChangeReasons
{
    public const string Installed = "installed";
    public const string Uninstalled = "uninstalled";
    public const string Approved = "approved";
    public const string Revoked = "revoked";
    public const string Rescanned = "rescanned";
    public const string Licence = "licence";
    public const string Permissions = "permissions";
    /// <summary>The active extension-point contributions changed (an activation, a revocation, an unload).</summary>
    public const string Extensions = "extensions";
    /// <summary>An extension-point selection changed.</summary>
    public const string Selection = "selection";
}

/// <summary>A change of the plugin administration: why, and the plugin when one is concerned.</summary>
public sealed record PluginStateChange(string Reason, string? PluginId);

public sealed partial class PluginRuntime
{
    /// <summary>
    /// Raised after anything an administrator sees under Administration → Plugins or in the plugin store changed: a package installed or
    /// removed, an approval given or revoked, a re-scan, a licence uploaded or removed, permissions decided, the active contributions
    /// (<see cref="ExtensionsChanged"/>) or an extension-point selection. Open pages reload their sections live; the handlers run in the
    /// background (never on the caller's thread), and a failing one is logged.
    /// </summary>
    public event Action<PluginStateChange>? StateChanged;

    /// <summary>Tells the listeners of <see cref="StateChanged"/>.</summary>
    public void NotifyStateChanged(string reason, string? pluginId = null)
    {
        var handlers = StateChanged;
        if (handlers is null) return;
        var change = new PluginStateChange(reason, pluginId);
        _ = Task.Run(() =>
        {
            foreach (var handler in handlers.GetInvocationList().Cast<Action<PluginStateChange>>())
            {
                try { handler(change); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "A listener of the plugin state failed"); }
            }
        });
    }

    /// <summary>
    /// Raises <see cref="StateChanged"/> when the returned scope ends - after the operation, also when it failed (the listeners only reload, so a
    /// change that did not happen costs one reload).
    /// </summary>
    public IDisposable NotifyWhenDone(string reason, string? pluginId = null) => new ChangeScope(this, reason, pluginId);

    /// <summary>
    /// The plugins installed in the plugins directory that are not active (no version of them is): not approved yet, waiting for their
    /// permissions or a restart, or failed to load. Plugin id → display name. A directory that cannot be read lists none.
    /// </summary>
    public IReadOnlyDictionary<string, string> InstalledNotActive()
    {
        try
        {
            var active = Describe().Where(r => r.State == PluginRuntimeState.Active && !r.RevokedPendingRestart).Select(r => r.PluginId).OfType<string>()
                .ToHashSet(StringComparer.Ordinal);
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var package in Scan().Packages)
            {
                var id = package.Manifest?.Id ?? package.ExpectedPluginId;
                if (string.IsNullOrEmpty(id) || active.Contains(id)) continue;
                result.TryAdd(id, package.Manifest?.Name ?? package.DisplayName ?? id);
            }
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogDebug(ex, "The installed plugin packages could not be read");
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private sealed class ChangeScope(PluginRuntime runtime, string reason, string? pluginId) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) runtime.NotifyStateChanged(reason, pluginId);
        }
    }
}
