using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.UI;

public partial class UserMenu
{
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    private static string PerformanceUrl => $"https://performance.contextindex.ch/{UiLanguages.Current.Code}/";

    private void CountPerformanceOpen() =>
        this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "user-menu.performance-report.opened");
}
