// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginAccelerationSection
{
    private string packSearch = "";

    private bool MatchesPack(string text) => text.Contains(this.packSearch, StringComparison.OrdinalIgnoreCase);
}
