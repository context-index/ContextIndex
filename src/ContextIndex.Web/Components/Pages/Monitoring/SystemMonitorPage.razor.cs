using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Monitoring;

public partial class SystemMonitorPage
{
    internal static readonly IReadOnlyDictionary<string, string> MonitorAnchors = new Dictionary<string, string>
    {
        ["cpu"] = "processor", ["process"] = "processor", ["memory"] = "memory", ["container"] = "memory",
        ["gpu"] = "gpu", ["gpu-more-title"] = "gpu", ["disks"] = "disk", ["network"] = "overview", ["sensors"] = "overview",
    };

    internal static IReadOnlyList<TabItem> MonitorTabs(Microsoft.Extensions.Localization.IStringLocalizer<SharedResource> localizer) =>
    [
        new("overview", localizer["NavOverview"]),
        new("processor", localizer["Processor"]),
        new("memory", localizer["MonMemory"]),
        new("gpu", localizer["Gpu"]),
        new("disk", localizer["MonDisk"]),
    ];
}
