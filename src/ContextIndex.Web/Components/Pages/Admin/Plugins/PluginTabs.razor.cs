// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Extensions;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginTabs
{
    [Parameter]
    public string Active { get; set; } = string.Empty;

    private static readonly (string Key, string Label, string Href)[] Tabs =
    [
        ("installed", "PluginsTabInstalled", PluginStoreLinks.Plugins),
        ("store", "PluginsTabStore", PluginStoreLinks.Store),
        ("features", "PluginFeatures", PluginStoreLinks.Features),
        ("settings", "PluginsTabSettings", PluginStoreLinks.Settings),
    ];
}
