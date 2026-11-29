using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Shared;

public partial class EdgeTable
{
    [Parameter]
    public bool Searchable { get; set; }

    private string? query;
}
