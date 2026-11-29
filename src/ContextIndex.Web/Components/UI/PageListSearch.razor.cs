using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.UI;

public partial class PageListSearch
{
    [Parameter, EditorRequired]
    public string Label { get; set; } = "";

    [Parameter, EditorRequired]
    public string UiId { get; set; } = "";

    [Parameter]
    public string Value { get; set; } = "";

    [Parameter]
    public EventCallback<string> ValueChanged { get; set; }

    private Task InputAsync(ChangeEventArgs args) => this.ValueChanged.InvokeAsync(args.Value?.ToString() ?? "");

    private void CountSearch() => this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, this.UiId);
}
