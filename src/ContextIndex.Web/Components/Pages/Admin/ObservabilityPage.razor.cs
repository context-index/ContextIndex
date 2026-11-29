using System.Globalization;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class ObservabilityPage
{
    private string? GrafanaGuide => DocumentationLinks.ForPage(this.Options.Documentation.BaseUrl,
        "administration/observability", CultureInfo.CurrentUICulture) is { } page ? page + "#grafana" : null;
}
