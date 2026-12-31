// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class ModelsPage
{
    private string providerQuery = "";
    private string profileQuery = "";
    private string? viewedTab;
    private string ActiveTab => this.viewedTab ?? ModelsTab;

    private bool AwaitingCalibration => this.ActiveTab == HardwareTab && this.hardwareError is null &&
        this.hardware?.Profiles.Any(p => p.Running?.Calibration?.State is "calibrating" or "inconclusive") == true;

    [SupplyParameterFromQuery(Name = "tab")]
    public string? RequestedTab { get; set; }

    private PageTab[] TabsWithCount => [.. Views[..^1], Views[^1] with { Count = this.overview?.Projects.Count }];

    internal static readonly PageTab[] Views =
    [
        new(ModelsTab, "EmbeddingModels"),
        new("providers", "ModelTabsProviders"),
        new(HardwareTab, "PluginStoreCategory_acceleration"),
        new(ProjectsTab, "VectorSpacesTitle")
    ];

    internal static string? LegacyTab(string value) => value switch
    {
        "hardware" or "plugin-acceleration" => HardwareTab,
        "projects" or "vector-spaces" or "embedding-fallback-policy" => ProjectsTab,
        "catalog" or "profiles" => ModelsTab,
        "providers" => "providers",
        _ => null
    };

    private async Task TabViewedAsync(string key)
    {
        var previous = this.viewedTab;
        this.viewedTab = key;
        if (this.AwaitingCalibration) this.StartPolling();
        if (key == ProjectsTab && !this.overviewLoading && (this.overview is null || previous != key)) await this.LoadOverviewAsync();
        if (key == HardwareTab && previous is not null && previous != key) await this.LoadHardwareAsync(refresh: false);
    }

    private string TabUrl(string key)
    {
        return this.Navigation.GetUriWithQueryParameters(new Dictionary<string, object?>
        {
            ["tab"] = key,
            ["q"] = key == ProjectsTab ? this.search : null,
            ["model"] = key == ProjectsTab ? this.modelFilter : null
        });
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

    // ---- The catalog card list: not-yet-downloaded models always shown first, downloaded ones collapsed with "Load more" ----
    internal const int DownloadedModelsPageSize = 3;
    private int downloadedModelsShown = DownloadedModelsPageSize;

    private bool IsDownloaded(CatalogModel model) => (this.states.GetValueOrDefault(model.Id) ?? this.Downloads.GetState(model.Id)).Installed;

    private IReadOnlyList<CatalogModel> DownloadedModels => ModelCatalog.Models.Where(this.IsDownloaded).ToList();

    private IEnumerable<CatalogModel> VisibleCatalogModels() => VisibleCatalogModels(ModelCatalog.Models, this.IsDownloaded, this.downloadedModelsShown);

    private void ShowMoreDownloadedModels() => this.downloadedModelsShown += DownloadedModelsPageSize;

    /// <summary>
    /// Every not-yet-downloaded model (so there is always at least one new model to try, never buried below the downloaded ones), followed by
    /// at most <paramref name="downloadedShown"/> of the already-downloaded models.
    /// </summary>
    internal static IEnumerable<CatalogModel> VisibleCatalogModels(IReadOnlyList<CatalogModel> catalog, Func<CatalogModel, bool> isDownloaded, int downloadedShown) =>
        catalog.Where(m => !isDownloaded(m)).Concat(catalog.Where(isDownloaded).Take(downloadedShown));
}
