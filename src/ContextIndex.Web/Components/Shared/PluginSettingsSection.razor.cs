namespace ContextIndex.Web.Components.Shared;

public partial class PluginSettingsSection
{
    private bool IsDirty => this.view?.Form.Fields.Any(f => !f.Values.SequenceEqual(this.draft[f.Key])) == true;
    private string FirstInvalidId => this.Contribution.UiId + "-" + this.FieldErrors.Keys.FirstOrDefault();

    private void Discard()
    {
        this.FieldErrors.Clear();
        if (this.view is null) return;
        foreach (var field in this.view.Form.Fields) this.draft[field.Key] = [.. field.Values];
    }

}
