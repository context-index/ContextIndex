namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class HfEmbeddingSection
{
    private bool showUnusable;

    private async Task ShowUnusableChangedAsync()
    {
        CountFeature("models.hf.show-unusable.toggled");
        if (this.hits is not null) await SearchAsync();
    }

    private void CountSupportRequest() => CountFeature("models.hf.support-request.opened");
}
