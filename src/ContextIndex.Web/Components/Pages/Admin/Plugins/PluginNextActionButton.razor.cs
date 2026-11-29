using ContextIndex.Infrastructure.Plugins;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginNextActionButton
{
    [Parameter, EditorRequired]
    public PluginInfo Plugin { get; set; } = default!;
    [Parameter, EditorRequired]
    public EventCallback<string> OnAction { get; set; }
    [Parameter, EditorRequired]
    public string UiId { get; set; } = string.Empty;
}
