// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.Shared;

public partial class PluginSettingField
{
    [Microsoft.AspNetCore.Components.Parameter]
    public string? UiId { get; set; }

    [Microsoft.AspNetCore.Components.Parameter]
    public string? ControlId { get; set; }

}
