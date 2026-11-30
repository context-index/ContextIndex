namespace ContextIndex.Web.Components.Pages.Account;

public partial class MyNotificationsPage
{
    private (bool, string?, string?, string?, string?) savedSettings;
    private (bool, string?, string?, string?, string?) SettingsDraft =>
        (this.quietEnabled, this.quietStart, this.quietEnd, this.timeZone, this.language);

    private void DiscardSettings()
    {
        this.FieldErrors.Clear();
        this.BindSettings(this.view!);
    }

    private void DiscardPreferences()
    {
        this.FieldErrors.Clear();
        this.pending.Clear();
    }

}
