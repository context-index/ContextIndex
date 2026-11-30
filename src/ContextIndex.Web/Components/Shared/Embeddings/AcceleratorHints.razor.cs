using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class AcceleratorHints
{
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    [Parameter]
    public bool NeedsDriver { get; set; }

    [Parameter]
    public bool Chat { get; set; }

    [Parameter]
    public IReadOnlyList<PluginOffer> Offers { get; set; } = [];

    private bool showedDriver;
    private bool showedOffers;

    protected override void OnParametersSet()
    {
        var counters = this.Services.GetService<FeatureUsageCounters>();
        if (this.NeedsDriver && !this.showedDriver) counters?.Count(FeatureUsageKeys.Feature, "accelerators.vulkan-hint.shown");
        if (this.Offers.Count > 0 && !this.showedOffers) counters?.Count(FeatureUsageKeys.Feature, "accelerators.suggestions.shown");
        this.showedDriver = this.NeedsDriver;
        this.showedOffers = this.Offers.Count > 0;
    }

    private void CountClick() => this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "accelerators.store.opened");
}
