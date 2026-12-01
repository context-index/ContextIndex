// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.UI;

public partial class PageTabs : IDisposable
{
    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private IStringLocalizer<SharedResource> L { get; set; } = default!;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    [CascadingParameter]
    private Task<AuthenticationState>? Authentication { get; set; }

    [Parameter, EditorRequired]
    public string PageId { get; set; } = "";

    [Parameter, EditorRequired]
    public string Label { get; set; } = "";

    [Parameter, EditorRequired]
    public IReadOnlyList<PageTab> Items { get; set; } = [];

    [Parameter, EditorRequired]
    public RenderFragment<string> ChildContent { get; set; } = default!;

    [Parameter]
    public EventCallback<string> Viewed { get; set; }

    // Editors whose drafts survive tab switches also support looking up arbitrary anchors in their DOM.
    [Parameter]
    public bool KeepMounted { get; set; }

    [Parameter]
    public string PanelClass { get; set; } = "ci-page-tabpanel";

    [Parameter]
    public string? IdPrefix { get; set; }

    [Parameter]
    public string? PanelId { get; set; }

    [Parameter]
    public string? UsagePrefix { get; set; }

    [Parameter]
    public Func<string, string?>? LegacyTab { get; set; }

    [Parameter]
    public Func<string, string>? SelectionUrl { get; set; }

    [Parameter]
    public bool FocusHeading { get; set; }

    [Parameter]
    public Func<string, string?>? PrepareAnchor { get; set; }

    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    private string TabIdPrefix => this.IdPrefix ?? this.PageId;
    private string SharedPanelId => this.PanelId ?? this.PageId + "-panel";
    private string UiId(string key) => this.PageId + ".tab." + key;

    private IReadOnlyList<TabItem> labels = [];
    private string active = "";
    private string? notified;
    private Uri? location;
    private string? user;
    private string? focus;
    private bool pending;
    private int revision;
    private int readyRevision;

    protected override void OnInitialized() => this.Navigation.LocationChanged += this.LocationChanged;

    protected override async Task OnParametersSetAsync()
    {
        this.labels = this.Items.Select(tab => new TabItem(tab.Key, this.L[tab.LabelKey], tab.Count, tab.Icon,
            this.UiId(tab.Key), this.KeepMounted ? this.UiId(tab.Key) + "-panel" : null)).ToArray();
        this.ReadLocation();
        var authentication = this.Authentication;
        var principal = authentication is null ? null : (await authentication).User;
        if (authentication != this.Authentication) return;
        var userId = principal?.Identity?.IsAuthenticated == true
            ? principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub") : null;
        if (this.user != userId)
        {
            this.user = userId;
            this.location = null;
            this.notified = null;
        }
        this.ReadLocation();
    }

    private void ReadLocation()
    {
        var uri = this.Navigation.ToAbsoluteUri(this.Navigation.Uri);
        if (this.location?.AbsoluteUri == uri.AbsoluteUri) return;
        this.location = uri;
        this.revision++;
        this.pending = true;
        var fragment = Uri.UnescapeDataString(uri.Fragment.TrimStart('#'));
        var section = this.LegacyTab?.Invoke(fragment) ?? this.Items.FirstOrDefault(t => t.ContainsAnchor(fragment))?.Key;
        var query = QueryHelpers.ParseQuery(uri.Query).GetValueOrDefault("tab").FirstOrDefault();
        this.active = section ?? (query is null ? null : this.LegacyTab?.Invoke(query)
            ?? this.Items.FirstOrDefault(t => t.Key == query)?.Key) ?? this.Items[0].Key;
        this.focus = section is null ? null : fragment;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var uri = this.location;
        if (uri is null) return;
        var version = this.revision;
        try
        {
            if (this.pending)
            {
                this.pending = false;
                var key = this.active;
                var fragment = Uri.UnescapeDataString(uri.Fragment.TrimStart('#'));
                if (this.KeepMounted && fragment.Length > 0)
                {
                    var owner = await this.JS.InvokeAsync<string?>("ci.pageTabs.anchorTab", fragment);
                    if (version != this.revision) return;
                    if (this.Items.Any(tab => tab.Key == owner))
                    {
                        key = owner!;
                        this.focus = fragment;
                    }
                }
                if (this.focus is null && this.user is not null && !QueryHelpers.ParseQuery(uri.Query).ContainsKey("tab"))
                {
                    var saved = await this.JS.InvokeAsync<string?>("ci.pageTabs.read", this.PageId, this.user);
                    if (version != this.revision) return;
                    if (this.Items.Any(tab => tab.Key == saved)) key = saved!;
                }
                if (key != this.active && this.SelectionUrl is not null && this.focus is null)
                {
                    this.Select(key);
                    return;
                }
                this.readyRevision = version;
                if (this.active != key)
                {
                    this.active = key;
                    this.StateHasChanged();
                    return;
                }
            }
            // Another render can finish while a browser storage read for this location is still pending.
            if (this.readyRevision != version) return;
            if (this.notified != this.active)
            {
                var key = this.active;
                this.notified = key;
                this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature,
                    (this.UsagePrefix ?? this.PageId + ".tab.") + key);
                if (this.user is not null)
                    await this.JS.InvokeVoidAsync("ci.pageTabs.write", this.PageId, this.user, key);
                if (version != this.revision) return;
                await this.Viewed.InvokeAsync(key);
            }
            if (version == this.revision && this.focus is { } id)
            {
                this.focus = null;
                if (!await this.FocusAsync(id) && version == this.revision) this.focus = id;
            }
        }
        catch (Exception ex) when (ex is JSDisconnectedException or TaskCanceledException)
        {
            // The circuit closed during navigation.
        }
    }

    private async Task<bool> FocusAsync(string id)
    {
        var tab = this.Items.First(t => t.Key == this.active);
        var target = id == tab.Key && !tab.Anchors.Contains(id) && this.LegacyTab?.Invoke(id) is null
            ? (this.KeepMounted ? this.UiId(id) + "-panel" : this.SharedPanelId) : id;
        if (this.PrepareAnchor is not null)
        {
            target = this.PrepareAnchor(target);
            if (target is null) return false;
        }
        try
        {
            return await this.JS.InvokeAsync<bool>("ci.pageTabs.focus", target, this.location!.AbsoluteUri,
                this.TabIdPrefix + "-" + this.active, this.FocusHeading);
        }
        catch (JSDisconnectedException) { return false; }
    }

    public void Select(string key)
    {
        if (this.active == key) return;
        var url = this.SelectionUrl?.Invoke(key) ?? this.Navigation.GetUriWithQueryParameter("tab", key);
        this.Navigation.NavigateTo(url.Split('#')[0]);
    }

    private void LocationChanged(object? sender, LocationChangedEventArgs args) => _ = this.InvokeAsync(() =>
    {
        if (this.location?.AbsolutePath != this.Navigation.ToAbsoluteUri(args.Location).AbsolutePath) return;
        this.ReadLocation();
        this.StateHasChanged();
    });

    public void Dispose()
    {
        this.revision++;
        this.Navigation.LocationChanged -= this.LocationChanged;
    }
}
