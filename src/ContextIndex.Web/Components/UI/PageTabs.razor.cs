using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using System.Security.Claims;

namespace ContextIndex.Web.Components.UI;

public partial class PageTabs : IDisposable
{
    [Inject]
    private NavigationManager Navigation { get; set; } = default!;
    [Inject]
    private IJSRuntime JS { get; set; } = default!;
    [Inject]
    private IStringLocalizer<SharedResource> L { get; set; } = default!;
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

    private string active = "";
    private string? location;
    private string? notified;
    private string? anchor;
    private bool restore;
    private IReadOnlyList<TabItem> labels = [];

    protected override void OnInitialized() => this.Navigation.LocationChanged += this.LocationChanged;

    protected override void OnParametersSet()
    {
        this.labels = this.Items.Select(item => new TabItem(item.Key, this.L[item.LabelKey])).ToArray();
        this.ReadLocation();
    }

    private void ReadLocation()
    {
        if (this.location == this.Navigation.Uri) return;
        this.location = this.Navigation.Uri;
        var uri = new Uri(this.location);
        var fragment = Uri.UnescapeDataString(uri.Fragment.TrimStart('#'));
        var section = this.Items.FirstOrDefault(tab => tab.ContainsAnchor(fragment));
        var query = QueryHelpers.ParseQuery(uri.Query);
        var requested = query.GetValueOrDefault("tab").ToString();
        this.anchor = section is null ? null : fragment;
        this.restore = section is null && requested.Length == 0;
        this.active = section?.Key ?? this.Items.FirstOrDefault(tab => tab.Key == requested)?.Key ?? this.Items[0].Key;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            var current = this.location;
            var user = this.Authentication is null ? null : (await this.Authentication).User.FindFirstValue(ClaimTypes.NameIdentifier);
            var storage = $"ci.page-tab.{user}.{this.PageId}";
            if (this.location != current) return;
            if (this.restore)
            {
                this.restore = false;
                var remembered = await this.JS.InvokeAsync<string?>("ci.pageTabs.read", storage);
                if (this.location != current) return;
                if (this.Items.Any(tab => tab.Key == remembered) && remembered != this.active)
                {
                    this.active = remembered!;
                    this.StateHasChanged();
                    return;
                }
            }
            if (this.anchor is { } id)
            {
                this.anchor = null;
                await this.JS.InvokeVoidAsync("ci.reveal", this.Items.Any(tab => tab.Key == id) ? this.PageId + "-panel" : id);
            }
            if (this.notified != this.active)
            {
                this.notified = this.active;
                await this.JS.InvokeVoidAsync("ci.pageTabs.write", storage, this.active);
                await this.Viewed.InvokeAsync(this.active);
            }
        }
        catch (Exception ex) when (ex is JSDisconnectedException or TaskCanceledException)
        {
            // The circuit closed while navigation was settling.
        }
    }

    private void Select(string key)
    {
        var url = this.Navigation.GetUriWithQueryParameter("tab", key).Split('#')[0];
        this.Navigation.NavigateTo(url);
    }

    private void LocationChanged(object? sender, LocationChangedEventArgs args) => _ = this.InvokeAsync(() =>
    {
        this.ReadLocation();
        this.StateHasChanged();
    });

    public void Dispose() => this.Navigation.LocationChanged -= this.LocationChanged;
}
