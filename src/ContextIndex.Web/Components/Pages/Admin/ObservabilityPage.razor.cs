using System.Text.Json;
using ContextIndex.Web.Components.UI;
using System.Globalization;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class ObservabilityPage
{
    private bool IsDirty => this.saved is not null && (this.HeadersToSave is not null || JsonSerializer.Serialize(this.saved) != JsonSerializer.Serialize(this.edit));

    internal static readonly PageTab[] Views =
    [
        new("status", "Status"),
        new("export", "ObsExportTitle"),
        new("exported", "ObsExportedTitle"),
        new("grafana", "ObsGrafanaSetup"),
    ];

    private string? GrafanaGuide => DocumentationLinks.ForPage(this.Options.Documentation.BaseUrl,
        "administration/observability", CultureInfo.CurrentUICulture) is { } page ? page + "#grafana" : null;
}
