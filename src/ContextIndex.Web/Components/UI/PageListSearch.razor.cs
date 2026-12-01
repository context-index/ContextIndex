// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.UI;

public partial class PageListSearch
{
    [Parameter, EditorRequired]
    public string Label { get; set; } = "";

    [Parameter, EditorRequired]
    public string UiId { get; set; } = "";

    [Parameter]
    public string Value { get; set; } = "";

    [Parameter]
    public EventCallback<string> ValueChanged { get; set; }

    private Task InputAsync(ChangeEventArgs args) => this.ValueChanged.InvokeAsync(args.Value?.ToString() ?? "");

    private void CountSearch() => this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, this.UiId);
}
