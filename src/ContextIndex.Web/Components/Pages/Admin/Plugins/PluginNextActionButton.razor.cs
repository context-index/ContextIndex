// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Plugins;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginNextActionButton
{
    [Parameter, EditorRequired]
    public PluginInfo Plugin { get; set; } = default!;
    [Parameter, EditorRequired]
    public EventCallback<string> OnAction { get; set; }
    [Parameter, EditorRequired]
    public string UiId { get; set; } = string.Empty;
}
