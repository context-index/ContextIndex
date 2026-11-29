using System.Security.Claims;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.Pages.Admin;

public abstract class ModelTabsPageBase : AppComponentBase
{
    [Inject]
    private IJSRuntime TabStorage { get; set; } = default!;

    [CascadingParameter]
    private Task<AuthenticationState>? Authentication { get; set; }

    [SupplyParameterFromQuery(Name = "tab")]
    public string? RequestedTab { get; set; }

    protected abstract TabItem[] PageTabs { get; }
    protected abstract string PageKey { get; }
    protected virtual string? LegacyTab(string value) => null;

    protected string Fragment => Uri.UnescapeDataString(new Uri(this.Navigation.Uri).Fragment.TrimStart('#'));

    protected string ActiveTab => LegacyTab(this.Fragment) ?? LegacyTab(this.RequestedTab ?? "")
        ?? this.PageTabs.FirstOrDefault(t => t.Key == this.RequestedTab)?.Key ?? this.PageTabs[0].Key;

    protected virtual void SelectTab(string key)
    {
        var uri = this.Navigation.GetUriWithQueryParameter("tab", key);
        this.Navigation.NavigateTo(uri.Split('#')[0]);
    }

    private string? pagePath;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        this.pagePath = new Uri(this.Navigation.Uri).AbsolutePath;
        this.Navigation.LocationChanged += LocationChanged;
    }

    private void LocationChanged(object? sender, LocationChangedEventArgs args)
    {
        var uri = new Uri(args.Location);
        if (uri.AbsolutePath == this.pagePath && uri.Fragment.Length > 0)
            _ = InvokeAsync(StateHasChanged);
    }

    protected override void OnDispose()
    {
        this.Navigation.LocationChanged -= LocationChanged;
        base.OnDispose();
    }

    private string? lastTab;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        var active = this.ActiveTab;
        if (this.lastTab == active) return;
        this.lastTab = active;
        var user = this.Authentication is null ? null : (await this.Authentication).User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user is not null)
        {
            var storageKey = $"ci-tab:{user}:{this.PageKey}";
            try
            {
                if (firstRender && this.RequestedTab is null && this.Fragment.Length == 0)
                {
                    var saved = await this.TabStorage.InvokeAsync<string?>("ci.pageTabs.read", storageKey);
                    if (saved != active && this.PageTabs.Any(t => t.Key == saved) && this.RequestedTab is null && this.Fragment.Length == 0)
                    {
                        SelectTab(saved!);
                        return;
                    }
                }
                await this.TabStorage.InvokeVoidAsync("ci.pageTabs.write", storageKey, active);
            }
            catch (JSDisconnectedException) { return; }
        }
        CountFeature($"{this.PageKey}.tabs.{active}");
    }
}
