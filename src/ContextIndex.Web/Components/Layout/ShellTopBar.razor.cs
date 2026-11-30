using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Layout;

public partial class ShellTopBar
{
    [Parameter]
    public bool Collapsed { get; set; }

    [Parameter]
    public bool IsAdministrator { get; set; }

    [Parameter]
    public bool DrawerOpen { get; set; }

    [Parameter]
    public string UserName { get; set; } = "";

    [Parameter]
    public string? Role { get; set; }

    [Parameter]
    public EventCallback ToggleCollapse { get; set; }

    [Parameter]
    public EventCallback OpenDrawer { get; set; }

    protected override void OnInitialized() => this.WhatsNew.Changed += this.NewsChanged;
    private void NewsChanged() => this.InvokeAsync(this.StateHasChanged);
    public void Dispose() => this.WhatsNew.Changed -= this.NewsChanged;

}
