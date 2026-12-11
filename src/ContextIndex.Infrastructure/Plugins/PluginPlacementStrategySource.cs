// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// The placement strategies of the active <c>model-placement</c> plugins for the chat model runtime: each with the plugin's host services
/// (its own license check) and the latest license status the plugin reported to the host. A plugin that is revoked, disabled or unloaded
/// disappears from the list at once; the runtime then falls back to automatic placement for the models that used it.
/// </summary>
public sealed class PluginPlacementStrategySource(PluginRuntime plugins) : IModelPlacementStrategySource
{
    public IReadOnlyList<PlacementStrategyRegistration> Strategies =>
        plugins.PlacementStrategies.Select(c => new PlacementStrategyRegistration(c.PluginId, c.PluginName, c.Strategy, c.Host, plugins.RequiresLicense(c.PluginId),
            () => plugins.LicenseStatus(c.PluginId))).ToList();
}
