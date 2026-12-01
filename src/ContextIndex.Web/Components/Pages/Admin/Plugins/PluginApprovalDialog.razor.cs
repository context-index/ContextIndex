// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginApprovalDialog
{
    [Parameter]
    public EventCallback<bool> OnChanged { get; set; }

    private PluginInfo? approving;
    private bool approveOpen;

    public void Open(PluginInfo plugin)
    {
        this.approving = plugin;
        this.approveOpen = true;
        StateHasChanged();
    }

    private void Close()
    {
        this.approveOpen = false;
        this.approving = null;
    }
}
