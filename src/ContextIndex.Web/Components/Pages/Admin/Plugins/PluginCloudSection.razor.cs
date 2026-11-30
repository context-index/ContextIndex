namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginCloudSection
{
    private void DiscardEmail()
    {
        this.FieldErrors.Remove("licenseEmail");
        this.licenseEmail = this.overview?.LicenseEmail;
    }

}
