namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginCatalogSection
{
    private bool IsDirty => this.catalog is { } saved && (this.enabled != saved.Enabled || this.url != saved.Url);

    private void Discard()
    {
        this.FieldErrors.Clear();
        this.enabled = this.catalog?.Enabled ?? false;
        this.url = this.catalog?.Url;
    }

}
