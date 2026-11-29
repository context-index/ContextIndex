using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Browse;

public partial class TablePage
{
    private string? columnQuery;

    private bool MatchesColumn(string name, string? type, string? description) =>
        string.IsNullOrWhiteSpace(this.columnQuery) || name.Contains(this.columnQuery, StringComparison.OrdinalIgnoreCase)
        || type?.Contains(this.columnQuery, StringComparison.OrdinalIgnoreCase) == true
        || description?.Contains(this.columnQuery, StringComparison.CurrentCultureIgnoreCase) == true;

    private string? definitionQuery;

    internal static readonly PageTab[] Views =
    [
        new("columns", "Columns", "section-columns"),
        new("relationships", "TableTabRelationships", "foreign-keys", "referenced-by", "indexes", "triggers", "used-by"),
        new("definitions", "Definitions", "documentation", "table-definitions")
    ];
}
