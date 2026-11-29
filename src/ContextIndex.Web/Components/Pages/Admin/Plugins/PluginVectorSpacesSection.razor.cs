namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginVectorSpacesSection
{
    private string? backendQuery;

    private bool MatchesBackend(string name, string source) =>
        this.searchPoint is not { Contributions.Count: > 9 } || string.IsNullOrWhiteSpace(this.backendQuery)
        || name.Contains(this.backendQuery, StringComparison.CurrentCultureIgnoreCase)
        || source.Contains(this.backendQuery, StringComparison.CurrentCultureIgnoreCase);
}
