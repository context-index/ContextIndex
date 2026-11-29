namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginAccelerationSection
{
    private string packSearch = "";

    private bool MatchesPack(string text) => text.Contains(this.packSearch, StringComparison.OrdinalIgnoreCase);
}
