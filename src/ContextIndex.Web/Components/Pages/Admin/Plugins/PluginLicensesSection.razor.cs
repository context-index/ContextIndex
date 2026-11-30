namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginLicensesSection
{
    private bool IsDirty => this.settings is { Options: var options } &&
        (this.warningDays != options.ExpiryWarningDays.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
         this.emailRule != options.EmailRule || this.userId != options.UserId);

    private void Discard()
    {
        this.FieldErrors.Clear();
        if (this.settings is not null) this.Apply(this.settings);
    }

}
