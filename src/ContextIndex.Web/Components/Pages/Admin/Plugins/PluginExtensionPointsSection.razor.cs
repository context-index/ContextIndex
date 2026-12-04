// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginExtensionPointsSection
{
    private static readonly string[] Filters = ["all", "changed", "choices", "attention"];
    private static readonly Dictionary<string, string[]> Groups = new()
    {
        ["appearance"] = ["ui-contributions", "branding", "top-bar-indicators"],
        ["search"] = ["vector-search", "search-reranker", "embedding-cache", "vector-space-builder"],
        ["indexing"] = ["indexing-schedule", "indexing-analytics", "project-partitioning", "feature-map"],
        ["hardware"] = ["execution-providers", "npu-acceleration"],
        ["integrations"] = ["mcp-tools", "notification-types", "savings-report"],
    };

    [Inject]
    private IJSRuntime JS { get; set; } = default!;
    [Parameter]
    public EventCallback OnChanged { get; set; }
    [Parameter]
    public string? Focus { get; set; }

    private IReadOnlyList<ExtensionPointInfo> points = [];
    private IReadOnlyList<UiContributionView> items = [];
    private string filter = "all";
    private string query = "";
    private string? revealed;
    private string? lastFocus;
    private bool technical;
    private PluginOffer? offer;
    private bool offerOpen;
    private PluginApprovalDialog? approval;
    private PluginInfo? licence;
    private string licenceId = "";

    private IEnumerable<ExtensionPointInfo> Visible => this.points.Where(p => MatchesFilter(p, this.filter) && MatchesSearch(p));

    private bool MatchesFilter(ExtensionPointInfo p, string kind) => kind switch
    {
        "changed" => p.Effective.Count > 0,
        "choices" => p.Contributions.Count + p.Pending.Count > 0 || (p.Name == PluginExtensionPoints.VectorSearch && this.offer is not null),
        "attention" => p.Pending.Count > 0 || p.Contributions.Any(c => !c.Usable) || p.Selected.Except(p.Effective).Any(),
        _ => true,
    };

    private bool MatchesSearch(ExtensionPointInfo point)
    {
        var words = this.query.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        var group = Groups.First(g => g.Value.Contains(point.Name)).Key;
        var terms = new List<string> { point.Name, L["ExtensionPoint_" + point.Name], L["ExtensionPointDefault_" + point.Name], L["ExtensionPointGroup_" + group] };
        terms.AddRange(point.Contributions.Select(c => $"{c.PluginName} {c.DisplayName} {c.Key}"));
        terms.AddRange(point.Pending.Select(c => $"{c.PluginName} {c.PluginId}"));
        terms.AddRange(this.items.Where(i => i.Point == point.Name).Select(i => i.Title));
        return words.All(w => terms.Any(t => t.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
    }

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync();
        if (this.Focus is null && this.points.Any(p => MatchesFilter(p, "choices"))) this.filter = "choices";
    }

    protected override void OnParametersSet()
    {
        if (this.Focus == this.lastFocus) return;
        this.lastFocus = this.Focus;
        this.revealed = null;
        this.filter = "all";
        this.query = "";
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (firstRender)
            {
                CountFeature("plugins.features.view");
                this.technical = await JS.InvokeAsync<bool>("ci.pluginFeatures.technical");
                StateHasChanged();
            }
            if (this.Focus is { Length: > 0 } focus && this.revealed != focus && this.points.Any(p => p.Name == focus))
            {
                this.revealed = focus;
                CountFeature("plugins.features.deep-link");
                await JS.InvokeAsync<bool>("ci.reveal", PluginStoreLinks.PointId(focus));
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException) { }
    }

    private async Task SetTechnicalAsync(bool value)
    {
        this.technical = value;
        CountFeature("plugins.features.technical-names");
        try { await JS.InvokeVoidAsync("ci.pluginFeatures.setTechnical", value); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException) { }
    }

    private void Search(string? value)
    {
        if (this.query.Length == 0 && !string.IsNullOrWhiteSpace(value)) CountFeature("plugins.features.search.used");
        this.query = value?.TrimStart() ?? "";
    }

    private void SetFilter(string kind)
    {
        this.filter = kind;
        CountFeature("plugins.features.filter." + kind);
    }

    private async Task LoadAsync()
    {
        await TryAsync(async () => this.points = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<ExtensionPointHost>().DescribeAsync(scope, ct)));
        await TryAsync(async () => this.items = await QueryAdminAsync((sp, scope, ct) =>
            sp.GetService<IUiContributions>()?.ListAsync(scope, true, ct) ?? Task.FromResult<IReadOnlyList<UiContributionView>>([])));
    }

    private FeatureSelectionChange? undo;
    private string? saved;
    private bool busy;

    private async Task ApplyAsync(FeatureSelectionChange change, bool undoing = false)
    {
        if (this.busy || change.Before.SequenceEqual(change.After)) return;
        this.busy = true;
        try
        {
            if (change.Point.Name == PluginExtensionPoints.McpTools && change.After.Except(change.Before).Any()
                && !await Confirm.AskAsync(L["ExtensionPoint_mcp-tools"], L["ExtensionPointsMcpConfirm"], L["ExtensionPointEnable"], L["Cancel"])) return;

            bool applied = false;
            if (!await TryAsync(async () => applied = await QueryAdminAsync((sp, scope, ct) =>
                sp.GetRequiredService<ExtensionPointHost>().TryChangeFeatureAsync(scope, change.Point.Name, change.Before, change.After, ct)))) return;

            await ChangedAsync();
            this.undo = null;
            if (!applied)
            {
                this.saved = L["PluginFeaturesChoiceChanged"];
                return;
            }
            CountFeature(undoing ? "plugins.features.undo" : "plugins.features.choice");
            var point = this.points.First(p => p.Name == change.Point.Name);
            var names = point.Effective.Select(k => point.Contributions.FirstOrDefault(c => c.Key == k)?.DisplayName ?? k);
            this.saved = L["ExtensionPointSavedNamed", L["ExtensionPoint_" + point.Name], point.Effective.Count == 0 ? L["ExtensionPointBuiltIn"].Value : string.Join(", ", names)];
            if (!undoing) this.undo = new(point, change.After, change.Before);
        }
        finally { this.busy = false; }
    }

    private async Task ChangedAsync()
    {
        await LoadAsync();
        await OnChanged.InvokeAsync();
    }

    /// <summary>
    /// The installed package behind a plugin id of this page. A waiting package is listed under its manifest's id, which the plugin overview
    /// does not know before the plugin is loaded (it names the package after its assembly): such a package is found by its file.
    /// </summary>
    private async Task<PluginInfo?> FindPluginAsync(string id)
    {
        var path = this.points.SelectMany(p => p.Pending).FirstOrDefault(p => p.PluginId == id)?.PackagePath;
        var plugins = await QueryAdminAsync(async (sp, scope, ct) =>
            (await sp.GetRequiredService<PluginAdministrationService>().GetOverviewAsync(scope, ct)).Plugins.Where(p => p.FileOnDisk).ToList());
        return plugins.FirstOrDefault(p => PluginInstalledList.IdOf(p) == id) ?? plugins.FirstOrDefault(p => p.Path == path);
    }

    private async Task OpenApproveAsync(string id)
    {
        PluginInfo? plugin = null;
        if (!await TryAsync(async () => plugin = await FindPluginAsync(id))) return;
        if (plugin is null)
        {
            // The package is gone: the list shows what is there now.
            await LoadAsync();
        }
        else if (plugin.Lifecycle.NextStep == "approve")
        {
            CountFeature("plugins.features.approve");
            // Also for a package this installation refuses: the dialog says why.
            this.approval?.Open(plugin);
        }
        else
        {
            // Approved but not running (permissions to decide, not loaded yet) or plugin loading is off: the plugin's page has the next step.
            Navigation.NavigateTo(PluginStoreLinks.Installed(PluginInstalledList.IdOf(plugin)));
        }
    }

    private async Task OpenLicenceAsync(string id)
    {
        CountFeature("plugins.features.licence");
        this.licenceId = id;
        await TryAsync(async () => this.licence = await FindPluginAsync(id));
    }

    private async Task RefreshLicenceAsync()
    {
        if (this.licence is not null)
            await TryAsync(async () => this.licence = await FindPluginAsync(this.licenceId));
        await LoadAsync();
    }

    protected override Task OnPluginsChangedAsync() => LoadAsync();
}
