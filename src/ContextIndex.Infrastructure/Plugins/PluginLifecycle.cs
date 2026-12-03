// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>The next administrative decision for the installed package. An installed update still needs approval.</summary>
public sealed record PluginLifecycle(string State, string? NextStep, IReadOnlyList<PluginLifecycleContribution> Contributions, string? UpdateVersion)
{
    public static PluginLifecycle NotInstalled { get; } = new("not-installed", "install", [], null);

    public static PluginLifecycle Describe(PluginInfo plugin, IReadOnlyList<PluginLifecycleContribution> contributions, string? updateVersion = null)
    {
        var (state, step) = plugin.Status switch
        {
            PluginStatuses.NotApproved or PluginStatuses.Changed or PluginStatuses.UpdateAvailable => ("needs-approval", "approve"),
            PluginStatuses.PermissionsPending => ("needs-permissions", "permissions"),
            PluginStatuses.PermissionsDenied => ("denied", "permissions"),
            PluginStatuses.Failed => ("failed", "technical"),
            PluginStatuses.RequiresRestart => ("needs-restart", null),
            PluginStatuses.BlockedByConfiguration => ("blocked", "settings"),
            _ when LicenceState(plugin) == "needed" => ("needs-licence", "licence"),
            PluginStatuses.Approved => ("needs-activation", "activate"),
            PluginStatuses.Active when contributions.Count > 0 && contributions.All(c => !c.InUse)
                && plugin.Contributions.All(entry => contributions.Any(c => entry.StartsWith(c.Point + ":", StringComparison.Ordinal))) => ("switched-off", "switch-on"),
            PluginStatuses.Active when updateVersion is not null => ("update-available", "update"),
            PluginStatuses.Active => ("in-use", null),
            _ => ("failed", "technical"),
        };
        return new(state, step, contributions, updateVersion);
    }

    public static string LicenceState(PluginInfo plugin)
    {
        var licence = plugin.License;
        if (plugin.Free)
        {
            // While the ContextIndex Cloud is on a free plugin needs its free licence (the plugin's own report or the host's verdict).
            if (!plugin.FreeLicenseRequired) return "free";
            return licence?.Status is { IsUsable: true } || licence?.HostState is { } verdict && PluginLicenseStates.IsUsable(verdict) ? "licensed" : "needed";
        }
        if (licence?.Status is { IsUsable: true } reported) return reported.Trial ? "trial" : "licensed";
        if (licence?.Status is null && licence?.HostState is { } host && PluginLicenseStates.IsUsable(host)) return "licensed";
        return licence is { Licensed: true } or { Installed: true } || plugin.Pricing?.Model == PluginPricingModels.Paid ? "needed" : "free";
    }
}
