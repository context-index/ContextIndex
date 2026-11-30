using System.Text.Json;
namespace ContextIndex.Web.Components.Pages.Monitoring;

public partial class MonitoringSettingsPage
{
    private string? savedDraft;
    private bool IsDirty => this.edit is not null && this.savedDraft != JsonSerializer.Serialize(this.edit);

}
