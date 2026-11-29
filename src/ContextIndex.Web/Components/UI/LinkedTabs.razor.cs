using System.Security.Claims;
using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.UI;

public partial class LinkedTabs : IDisposable
{
    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    [CascadingParameter]
    private Task<AuthenticationState>? Authentication { get; set; }

    [Parameter, EditorRequired]
    public string PageId { get; set; } = "";

    [Parameter, EditorRequired]
    public string Label { get; set; } = "";

    [Parameter, EditorRequired]
    public IReadOnlyList<TabItem> Items { get; set; } = [];

    [Parameter]
    public IReadOnlyDictionary<string, string>? Anchors { get; set; }

    [Parameter, EditorRequired]
    public RenderFragment<string> ChildContent { get; set; } = default!;

    private string active = "";
    private string? remembered;
    private string? storageKey;
    private string? location;
    private string? focusId;
    private string? recorded;
    private string PanelId => this.PageId + "-panel";

    protected override void OnInitialized() => this.Navigation.LocationChanged += this.LocationChanged;

    protected override void OnParametersSet() => this.ReadLocation();

    private void LocationChanged(object? sender, LocationChangedEventArgs args) =>
        _ = InvokeAsync(() =>
        {
            if (new Uri(args.Location).AbsolutePath != new Uri(this.location!).AbsolutePath) return;
            this.ReadLocation();
            StateHasChanged();
        });

    private void ReadLocation()
    {
        var uri = this.Navigation.ToAbsoluteUri(this.Navigation.Uri);
        if (this.location == uri.AbsoluteUri) return;
        this.location = uri.AbsoluteUri;
        var fragment = Uri.UnescapeDataString(uri.Fragment.TrimStart('#'));
        this.focusId = null;
        var requested = QueryHelpers.ParseQuery(uri.Query).GetValueOrDefault("tab").FirstOrDefault();
        if (this.Anchors?.TryGetValue(fragment, out var tab) == true)
        {
            this.focusId = fragment;
            requested = tab;
        }
        this.active = this.Items.Any(i => i.Key == requested) ? requested! :
            requested is null && this.Items.Any(i => i.Key == this.remembered) ? this.remembered! : this.Items[0].Key;
    }

    private void SelectTab(string key)
    {
        var url = this.Navigation.GetUriWithQueryParameter("tab", key).Split('#')[0];
        this.Navigation.NavigateTo(url);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (firstRender)
            {
                var user = this.Authentication is null ? null : (await this.Authentication).User;
                var id = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user?.FindFirst("sub")?.Value;
                this.storageKey = $"ci-page-tab:{id}:{this.PageId}";
                this.remembered = await this.JS.InvokeAsync<string?>("ci.pageTabs.read", this.storageKey);
                var initial = this.active;
                this.location = null;
                this.ReadLocation();
                if (this.active != initial) StateHasChanged();
            }
            if (this.recorded != this.active && this.storageKey is not null)
            {
                this.recorded = this.remembered = this.active;
                this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, this.PageId + ".tab." + this.active);
                await this.JS.InvokeVoidAsync("ci.pageTabs.write", this.storageKey, this.active);
            }
            if (this.focusId is { } target && await this.JS.InvokeAsync<bool>("ci.goToFragment", target, false) && this.focusId == target)
                this.focusId = null;
        }
        catch (JSDisconnectedException)
        {
            // The browser closed the circuit while the tab preference or focus was being updated.
        }
    }

    public void Dispose() => this.Navigation.LocationChanged -= this.LocationChanged;
}
