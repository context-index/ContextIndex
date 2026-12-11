// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace ContextIndex.Web.Components.Layout;

public partial class ShellBreadcrumbs
{
    private IReadOnlyList<Crumb> Crumbs
    {
        get
        {
            var relative = this.Navigation.ToBaseRelativePath(this.Navigation.Uri);
            var crumbs = new List<Crumb>();
            if (NavCatalog.Find(relative) is { } match)
            {
                crumbs.Add(new Crumb(this.L[match.Section.LabelKey]));
                var path = relative.Split('?', '#')[0].Trim('/');
                var isEntryPage = string.Equals(path, match.Entry.Href.Trim('/'), StringComparison.OrdinalIgnoreCase);
                if (isEntryPage && this.Shell.Leaf is null) crumbs.Add(new Crumb(this.L[match.Entry.LabelKey]));
                else
                {
                    crumbs.Add(new Crumb(this.L[match.Entry.LabelKey], match.Entry.Href));
                    crumbs.AddRange(this.Shell.Trail);
                    if (this.Shell.Leaf is not null) crumbs.Add(new Crumb(this.Shell.Leaf));
                }
            }
            else if (relative.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase))
            {
                // A plugin's page (extension point ui-contributions): "Plugin pages / <title>".
                crumbs.Add(new Crumb(this.L["NavPluginPages"]));
                if (this.Shell.Leaf is not null) crumbs.Add(new Crumb(this.Shell.Leaf));
            }
            else
            {
                crumbs.Add(new Crumb(this.L["NavWorkspace"]));
                crumbs.Add(new Crumb(this.Shell.Leaf ?? this.L["Account"]));
            }
            return crumbs;
        }
    }

    protected override void OnInitialized()
    {
        this.Shell.Changed += this.Refresh;
        this.Navigation.LocationChanged += this.OnLocationChanged;
    }

    private void Refresh() => this.InvokeAsync(this.StateHasChanged);
    private void OnLocationChanged(object? sender, LocationChangedEventArgs args) => this.Refresh();

    public void Dispose()
    {
        this.Shell.Changed -= this.Refresh;
        this.Navigation.LocationChanged -= this.OnLocationChanged;
    }

}
