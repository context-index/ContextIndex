// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace ContextIndex.Web.Components.UI;

/// <summary>
/// A side-nav link that is active only when its entry is the MOST SPECIFIC catalog entry for the current page
/// (<see cref="NavCatalog.Find"/>). With plain prefix matching, "/admin/plugins" would also be active on "/admin/plugins/store",
/// and two entries would be highlighted at once.
/// </summary>
public sealed class CatalogNavLink : NavLink
{
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    protected override bool ShouldMatch(string uriAbsolute)
    {
        if (!base.ShouldMatch(uriAbsolute)) return false;
        var href = AdditionalAttributes?.TryGetValue("href", out var value) == true ? value?.ToString() : null;
        if (string.IsNullOrEmpty(href)) return true;
        var found = NavCatalog.Find(Navigation.ToBaseRelativePath(uriAbsolute));
        return found is null || string.Equals(found.Value.Entry.Href, href, StringComparison.OrdinalIgnoreCase);
    }
}
