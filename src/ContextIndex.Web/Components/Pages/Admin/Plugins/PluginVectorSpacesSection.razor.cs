// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginVectorSpacesSection
{
    private string? backendQuery;

    private bool MatchesBackend(string name, string source) =>
        this.searchPoint is not { Contributions.Count: > 9 } || string.IsNullOrWhiteSpace(this.backendQuery)
        || name.Contains(this.backendQuery, StringComparison.CurrentCultureIgnoreCase)
        || source.Contains(this.backendQuery, StringComparison.CurrentCultureIgnoreCase);
}
