using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Monitoring;

public partial class SystemMonitorPage
{
    internal static readonly PageTab[] MonitorTabs =
    [
        new("overview", "NavOverview", "network", "sensors"),
        new("processor", "Processor", "cpu", "process"),
        new("memory", "MonMemory", "memory", "container"),
        new("gpu", "Gpu", "gpu", "gpu-more-title"),
        new("disk", "MonDisk", "disks"),
    ];
}
