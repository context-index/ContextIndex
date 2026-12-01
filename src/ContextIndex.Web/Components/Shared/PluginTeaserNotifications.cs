// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Shared;

/// <summary>Updates other mounted anchors in the same user circuit after a dismissal commits.</summary>
public sealed class PluginTeaserNotifications
{
    public event Action<string>? Dismissed;

    public void NotifyDismissed(string pluginId) => this.Dismissed?.Invoke(pluginId);
}
