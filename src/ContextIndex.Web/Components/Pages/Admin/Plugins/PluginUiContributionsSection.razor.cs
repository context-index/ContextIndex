// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginUiContributionsSection
{
    [Parameter]
    public IReadOnlyList<UiContributionView> Items { get; set; } = [];
    [Parameter]
    public EventCallback OnChanged { get; set; }
    private bool busy;

    private async Task ToggleAsync(UiContributionView item)
    {
        if (this.busy) return;
        this.busy = true;
        try
        {
            if (await TryAsync(() => ExecuteAdminAsync((sp, scope, ct) => sp.GetRequiredService<IUiContributions>()
                .SetHiddenAsync(scope, new UiVisibilityRequest(item.Key, !item.Hidden), ct)), L[item.Hidden ? "UiContribShownToast" : "UiContribHiddenToast", item.Title]))
            {
                CountFeature("plugins.features.visibility");
                await OnChanged.InvokeAsync();
            }
        }
        finally { this.busy = false; }
    }
}
