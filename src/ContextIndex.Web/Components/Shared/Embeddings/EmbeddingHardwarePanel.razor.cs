using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class EmbeddingHardwarePanel
{
    private string profileSearch = "";

    [Parameter]
    public bool ShowConsistency { get; set; } = true;

    [Parameter]
    public bool VectorSpacesOnly { get; set; }
}
