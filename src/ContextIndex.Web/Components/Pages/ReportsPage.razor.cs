using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages;

public partial class ReportsPage
{
    internal static readonly IReadOnlyDictionary<string, string> ReportAnchors =
        new Dictionary<string, string> { ["report-period"] = "search", ["per-project"] = "indexing", ["searches"] = "search" };

    private string projectSearch = "";
    private string operationSearch = "";
    internal static IReadOnlyList<TabItem> ReportTabs(Microsoft.Extensions.Localization.IStringLocalizer<SharedResource> localizer) =>
    [
        new("search", localizer["Search"]),
        new("indexing", localizer["Indexing"]),
        new("knowledge", localizer["ReportTabKnowledge"]),
        new("api-mcp", localizer["ReportTabApiMcp"]),
    ];
}
