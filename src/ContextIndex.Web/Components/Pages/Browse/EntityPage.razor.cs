using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Browse;

public partial class EntityPage
{
    private string? memberQuery;
    private string? traceQuery;

    private string? definitionQuery;

    internal static readonly PageTab[] Views =
    [
        new("overview", "NavOverview", "definitions", "children"),
        new("relationships", "Relationships", "incoming", "outgoing"),
        new("trace", "Trace"),
        new("impact", "Impact"),
        new("diagram", "Diagram")
    ];
}
