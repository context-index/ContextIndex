// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

public static partial class PluginCapabilities
{
    /// <summary>The capability names of the generic extension points (plugin API 1.3, <see cref="PluginExtensionPoints"/>).</summary>
    public static IReadOnlyList<string> ExtensionPoints { get; } = PluginExtensionPoints.All.Select(p => p.Name).ToList();

    /// <summary>Every capability a manifest may declare: <see cref="All"/> and <see cref="ExtensionPoints"/>.</summary>
    public static IReadOnlyList<string> Known => [.. All, .. ExtensionPoints.Where(e => !All.Contains(e))];

    /// <summary>True for a capability this SDK knows.</summary>
    public static bool IsKnown(string capability) => All.Contains(capability) || ExtensionPoints.Contains(capability);

    /// <summary>
    /// The plugin API revision that introduced a capability: <see cref="MinorVersionOf"/> for the capabilities of <see cref="All"/>,
    /// the point's <see cref="PluginExtensionPoint.Revision"/> for the extension points (<see cref="PluginApiRevisions.ExtensionPoints"/> for those of 1.3,
    /// 1.6 for <c>search-reranker</c> and <c>ui-contributions</c>).
    /// </summary>
    public static int RevisionOf(string capability) =>
        ExtensionPoints.Contains(capability) && !All.Contains(capability)
            ? PluginExtensionPoints.Find(capability)?.Revision ?? PluginApiRevisions.ExtensionPoints
            : MinorVersionOf(capability);
}
