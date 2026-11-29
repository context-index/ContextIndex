using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.UI;

public partial class Tabs : IDisposable
{
    [Parameter]
    public string? PageId { get; set; }

    [Parameter]
    public string? UserKey { get; set; }

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime Js { get; set; } = default!;

    private string? selected;
    private string? appliedUri;

    protected override void OnInitialized()
    {
        if (this.PageId is not null)
            this.Navigation.LocationChanged += LocationChanged;
    }

    private void LocationChanged(object? sender, LocationChangedEventArgs args) =>
        _ = InvokeAsync(StateHasChanged);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (this.PageId is null || this.items.Count == 0 || this.appliedUri == this.Navigation.Uri) return;
        var uri = new Uri(this.Navigation.Uri);
        this.appliedUri = uri.AbsoluteUri;
        var fragment = Uri.UnescapeDataString(uri.Fragment.TrimStart('#'));
        var query = QueryHelpers.ParseQuery(uri.Query).GetValueOrDefault("tab").FirstOrDefault();
        try
        {
            var anchorTab = fragment.Length == 0 ? null : await this.Js.InvokeAsync<string?>("ci.pageTabs.anchorTab", fragment);
            var key = anchorTab ?? query ?? await this.Js.InvokeAsync<string?>("ci.pageTabs.read", this.PageId, this.UserKey);
            if (this.items.All(item => item.Key != key)) key = this.items[0].Key;
            if (this.Navigation.Uri != uri.AbsoluteUri) return;
            await ApplyPageTabAsync(key!);
            if (anchorTab is not null) await this.Js.InvokeVoidAsync("ci.reveal", fragment);
        }
        catch (JSDisconnectedException) { /* The circuit closed during navigation. */ }
    }

    private async Task ApplyPageTabAsync(string key)
    {
        if (this.selected == key) return;
        this.selected = key;
        await this.ActiveChanged.InvokeAsync(key);
        try
        {
            await this.Js.InvokeVoidAsync("ci.pageTabs.write", this.PageId, this.UserKey, key);
        }
        catch (JSDisconnectedException) { /* The browser has already left. */ }
        StateHasChanged();
    }

    private async Task SelectPageTabAsync(string key)
    {
        var uri = new UriBuilder(this.Navigation.GetUriWithQueryParameter("tab", key)) { Fragment = "" };
        this.appliedUri = uri.Uri.AbsoluteUri;
        this.Navigation.NavigateTo(this.appliedUri);
        await ApplyPageTabAsync(key);
    }

    public void Dispose() => this.Navigation.LocationChanged -= LocationChanged;
}
