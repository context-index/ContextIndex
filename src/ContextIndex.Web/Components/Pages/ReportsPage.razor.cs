using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages;

public partial class ReportsPage
{
    private string projectSearch = "";
    private string operationSearch = "";
    internal static readonly PageTab[] ReportTabs =
    [
        new("search", "Search", "report-period", "searches"),
        new("indexing", "Indexing", "per-project"),
        new("knowledge", "ReportTabKnowledge"),
        new("api-mcp", "ReportTabApiMcp"),
    ];
}
