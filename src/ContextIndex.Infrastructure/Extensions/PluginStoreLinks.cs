// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The links into the plugin store (Administration → Plugin store), one helper for every place that offers a plugin: the Dark Mode dialog and
/// notice, the NPU hints, the licence panel's "buy", the GPU acceleration hint and the cloud's notifications.
/// <see cref="For"/> opens the store filtered to that plugin with its detail view open (the store opens the details when the link names a
/// plugin it lists, and says why when it lists none).
/// </summary>
public static class PluginStoreLinks
{
    /// <summary>The store page.</summary>
    public const string Store = "/admin/plugins/store";

    /// <summary>The ContextIndex Cloud section of the store page (account, licences, purchases).</summary>
    public const string Cloud = Store + "#plugin-cloud";

    /// <summary>Administration → Plugins.</summary>
    public const string Plugins = "/admin/plugins";

    public const string Settings = Plugins + "/settings";

    public const string Features = Plugins + "/features";

    /// <summary>The query parameter of <see cref="Installed"/>: the plugin whose row in "Plugin assemblies" is shown and highlighted.</summary>
    public const string InstalledParameter = "installed";

    /// <summary>The query parameter of <see cref="ExtensionPoint"/>: the extension point whose row is shown and highlighted.</summary>
    public const string PointParameter = "point";

    /// <summary>The store with the plugin's detail view open.</summary>
    public static string For(string pluginId) => Store + "?plugin=" + Uri.EscapeDataString(pluginId);

    /// <summary>The element id of an installed plugin's row in "Plugin assemblies".</summary>
    public static string RowId(string pluginId) => "plugin-row-" + Slug(pluginId);

    /// <summary>The element id of an extension point's row under Extension points.</summary>
    public static string PointId(string point) => "plugin-extension-point-" + Slug(point);

    /// <summary>
    /// The installed plugin's row in "Plugin assemblies" (Administration → Plugins): the page clears the list's filters, turns to the row's page,
    /// opens its details, scrolls to it and highlights it - where an installed but not approved plugin is approved.
    /// </summary>
    public static string Installed(string pluginId)
    {
        var prefix = pluginId.ToLowerInvariant() is "store" or "settings" or "features" ? "/details/" : "/";
        return Plugins + prefix + Uri.EscapeDataString(pluginId);
    }

    /// <summary>The extension point's row under Extension points (scrolled to and highlighted), e.g. the ui-contributions selector of a theme plugin.</summary>
    public static string ExtensionPoint(string point) => Features + "?" + PointParameter + "=" + Uri.EscapeDataString(point) + "#" + PointId(point);

    /// <summary>Lower-case letters and digits; anything else becomes "-" (plugin ids contain "." and "_").</summary>
    public static string Slug(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.ToLowerInvariant()) builder.Append(c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-');
        return builder.ToString();
    }
}
