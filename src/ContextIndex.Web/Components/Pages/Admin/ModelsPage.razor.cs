using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class ModelsPage
{
    private string providerQuery = "";
    private string profileQuery = "";
    private string? focusedAddress;
    private string? previousTab;

    protected override string PageKey => "models";
    protected override TabItem[] PageTabs =>
    [
        new(ModelsTab, this.L["EmbeddingModels"]),
        new("providers", this.L["ModelTabsProviders"]),
        new(HardwareTab, this.L["PluginStoreCategory_acceleration"]),
        new(ProjectsTab, this.L["VectorSpacesTitle"], this.overview?.Projects.Count)
    ];

    protected override string? LegacyTab(string value) => value switch
    {
        "hardware" or "plugin-acceleration" => HardwareTab,
        "projects" or "vector-spaces" or "embedding-fallback-policy" => ProjectsTab,
        "catalog" or "profiles" => ModelsTab,
        "providers" => "providers",
        _ => null
    };

    protected override void SelectTab(string key)
    {
        var uri = this.Navigation.GetUriWithQueryParameters(new Dictionary<string, object?>
        {
            ["tab"] = key,
            ["q"] = key == ProjectsTab ? this.search : null,
            ["model"] = key == ProjectsTab ? this.modelFilter : null
        });
        this.Navigation.NavigateTo(uri.Split('#')[0]);
    }

    private IEnumerable<IEmbeddingProviderFactory> VisibleFactories => this.Embeddings.Factories
        .Where(f => ProviderLabel(f).Contains(this.providerQuery, StringComparison.OrdinalIgnoreCase)
            || f.ProviderId.Contains(this.providerQuery, StringComparison.OrdinalIgnoreCase)
            || this.L[IsBuiltIn(f) ? "ExtensionPointBuiltIn" : "Plugin"].Value.Contains(this.providerQuery, StringComparison.CurrentCultureIgnoreCase))
        .OrderBy(f => ProviderLabel(f), StringComparer.CurrentCultureIgnoreCase);

    private IReadOnlyList<EmbeddingProfile> VisibleProfiles => this.profiles
        .Where(p => p.DisplayName.Contains(this.profileQuery, StringComparison.OrdinalIgnoreCase)
            || p.Model.Contains(this.profileQuery, StringComparison.OrdinalIgnoreCase)
            || p.Provider.Contains(this.profileQuery, StringComparison.OrdinalIgnoreCase)).ToList();

    private static bool IsBuiltIn(IEmbeddingProviderFactory factory) =>
        factory is OnnxEmbeddingProviderFactory or OllamaEmbeddingProviderFactory or OpenAiCompatibleEmbeddingProviderFactory;

    private static string ProviderLabel(IEmbeddingProviderFactory factory) => factory switch
    {
        OnnxEmbeddingProviderFactory => "ONNX Runtime",
        OllamaEmbeddingProviderFactory => "Ollama",
        OpenAiCompatibleEmbeddingProviderFactory => "OpenAI API (LM Studio, llama.cpp, vLLM)",
        _ => factory.DisplayName
    };

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (this.Fragment.Length == 0 || this.focusedAddress == this.Navigation.Uri) return;
        var js = this.PageServices.GetRequiredService<IJSRuntime>();
        var address = this.Navigation.Uri;
        try
        {
            if (await js.InvokeAsync<bool>("ci.goToFragment", this.Fragment, false))
                this.focusedAddress = address;
        }
        catch (JSDisconnectedException) { }
    }
}
