using Microsoft.AspNetCore.Components;
using ContextIndex.Modules.Knowledge;

namespace ContextIndex.Web.Components.Shared;

public partial class RelationshipTable
{
    [Parameter]
    public bool Searchable { get; set; }

    private string? query;

    private IReadOnlyList<RelationshipItem> Filtered => !this.Searchable || this.Items.Count <= 10 || string.IsNullOrWhiteSpace(this.query)
        ? this.Items : this.Items.Where(r => r.Kind.Contains(this.query, StringComparison.OrdinalIgnoreCase)
            || r.OtherKey.Contains(this.query, StringComparison.OrdinalIgnoreCase)
            || r.OtherName?.Contains(this.query, StringComparison.CurrentCultureIgnoreCase) == true).ToList();
}
