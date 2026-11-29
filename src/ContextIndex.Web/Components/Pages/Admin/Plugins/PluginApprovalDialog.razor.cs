using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginApprovalDialog
{
    [Parameter]
    public EventCallback<bool> OnChanged { get; set; }

    private PluginInfo? approving;
    private bool approveOpen;

    public void Open(PluginInfo plugin)
    {
        this.approving = plugin;
        this.approveOpen = true;
        StateHasChanged();
    }

    private void Close()
    {
        this.approveOpen = false;
        this.approving = null;
    }
}
