// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class ExtensionPointCard
{
    [Parameter, EditorRequired]
    public ExtensionPointInfo Point { get; set; } = default!;
    [Parameter]
    public IReadOnlyList<UiContributionView> Items { get; set; } = [];
    [Parameter]
    public bool Technical { get; set; }
    [Parameter]
    public bool Focused { get; set; }
    [Parameter]
    public bool Busy { get; set; }
    [Parameter]
    public bool HasOffer { get; set; }
    [Parameter]
    public EventCallback OpenOffer { get; set; }
    [Parameter]
    public EventCallback<string> OnApprove { get; set; }
    [Parameter]
    public EventCallback<string> OnLicence { get; set; }
    [Parameter]
    public EventCallback<FeatureSelectionChange> OnSelection { get; set; }
    [Parameter]
    public EventCallback OnVisibility { get; set; }

    private bool expanded;
    private string? search;
    private string Using => Names(Point.Effective);
    private string Names(IReadOnlyList<string> keys) => keys.Count == 0 ? L["ExtensionPointBuiltIn"] :
        string.Join(", ", keys.Select(k => Point.Contributions.FirstOrDefault(c => c.Key == k)?.DisplayName ?? k));
    private bool GroupByPlugin => Point.Name is PluginExtensionPoints.UiContributions or PluginExtensionPoints.TopBarIndicators;
    private List<IGrouping<string, ExtensionContributionInfo>> Rows => Point.Contributions.GroupBy(c => GroupByPlugin ? c.PluginId : c.Key).ToList();
    private IEnumerable<IGrouping<string, ExtensionContributionInfo>> VisibleRows => this.expanded
        ? Rows.Where(g => g.Any(c => $"{c.DisplayName} {c.PluginName} {c.Key}".Contains(this.search ?? "", StringComparison.CurrentCultureIgnoreCase)))
        : Rows.Take(5);
    private IReadOnlyList<UiOption<string>> Options => [new("", L["ExtensionPointBuiltIn"]), .. Point.Contributions.Select(c =>
        new UiOption<string>(c.Key, c.DisplayName, c.PluginName, Disabled: !c.Usable))];

    private Task ToggleAsync(IEnumerable<ExtensionContributionInfo> group, bool on)
    {
        var keys = group.Where(c => !on || c.Usable).Select(c => c.Key);
        return ChangeAsync((on ? Point.Selected.Union(keys) : Point.Selected.Except(keys)).ToArray());
    }

    private Task ChangeAsync(IReadOnlyList<string> keys) => OnSelection.InvokeAsync(new FeatureSelectionChange(Point, Point.Selected, keys));
}
