using ContextIndex.Web.Components.Pages.Monitoring;
using ContextIndex.Web;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using System.Globalization;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.Shared.SystemMonitor;
using ContextIndex.Web.Components.UI;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>System monitor building blocks: stacked bar, per-core grid, area/stacked/table charts and the section panels.</summary>
public sealed class SystemMonitorUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset T0 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    public SystemMonitorUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    [Theory]
    [InlineData("", "overview")]
    [InlineData("?tab=disk", "disk")]
    [InlineData("#cpu", "processor")]
    [InlineData("#container", "memory")]
    [InlineData("#sensors", "overview")]
    public void Monitor_tabs_resolve_resource_links_in_arabic(string suffix, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var localizer = this.context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        this.context.Services.GetRequiredService<NavigationManager>().NavigateTo("/monitoring/system" + suffix);
        var cut = this.context.Render<LinkedTabs>(p => p
            .Add(c => c.PageId, "monitoring.system")
            .Add(c => c.Label, localizer["NavSystemMonitor"].Value)
            .Add(c => c.Items, SystemMonitorPage.MonitorTabs(localizer))
            .Add(c => c.Anchors, SystemMonitorPage.MonitorAnchors)
            .Add(c => c.ChildContent, key => builder => builder.AddContent(0, key)));
        Assert.Equal("monitoring.system.tab." + expected, cut.Find("[role=tab][tabindex='0']").GetAttribute("data-ui-id"));
        Assert.Equal("المعالج", cut.Find("[data-ui-id='monitoring.system.tab.processor']").TextContent.Trim());
        Assert.Equal(5, cut.FindAll("[data-ci-roving-item]").Count);
    }

    private static ResourceSnapshot Snapshot(DateTimeOffset at, double host = 40, double process = 10, Action<Dictionary<string, string>>? unavailable = null)
    {
        var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
        unavailable?.Invoke(reasons);
        return new ResourceSnapshot
        {
            Timestamp = at, Platform = "windows", Architecture = "x64", OperatingSystem = "Windows", Runtime = ".NET 10",
            Cpu = new CpuMetrics
            {
                Model = "Test CPU", PhysicalCores = 2, LogicalCores = 4, HostPercent = host, ProcessPercent = process, FrequencyMhz = 3700, BaseFrequencyMhz = 2000,
                Cores = [new(0, 95, 4800), new(1, 70), new(2, 30), new(3, 5)], UserPercent = 30, KernelPercent = 8, InterruptPercent = 1,
            },
            Memory = new MemoryMetrics
            {
                HostTotalBytes = 16L << 30, HostAvailableBytes = 6L << 30, HostFreeBytes = 2L << 30, HostCachedBytes = 5L << 30, CommittedBytes = 20L << 30,
                CommitLimitBytes = 32L << 30, SwapTotalBytes = 16L << 30, SwapUsedBytes = 4L << 30, ProcessWorkingSetBytes = 1L << 30, ProcessPrivateBytes = 800L << 20,
                GcHeapBytes = 200L << 20,
            },
            System = new SystemMetrics { Processes = 300, Threads = 4000, Handles = 120_000, UptimeSeconds = 7200 },
            Disk = new DiskMetrics { Volume = @"C:\", TotalBytes = 1000L << 30, FreeBytes = 100L << 30, ReadBytesPerSecond = 1 << 20, WriteBytesPerSecond = 2 << 20 },
            Disks = [new DiskDeviceMetrics { Name = "0 C:", ActivePercent = 12, ReadBytesPerSecond = 1 << 20, WriteBytesPerSecond = 2 << 20, ReadsPerSecond = 10, WritesPerSecond = 20, QueueLength = 0.1, LatencyMilliseconds = 0.5, HoldsDataDirectory = true }],
            Volumes = [new VolumeMetrics { Name = @"C:\", Label = "OS", Format = "NTFS", TotalBytes = 1000L << 30, FreeBytes = 100L << 30, IsDataVolume = true }],
            Network = [new NetworkInterfaceMetrics { Name = "Ethernet", Description = "Realtek USB GbE", Kind = "ethernet", ReceiveBytesPerSecond = 125_000, SendBytesPerSecond = 12_500, ReceivePacketsPerSecond = 100, SendPacketsPerSecond = 50, ErrorsPerSecond = 0, DiscardsPerSecond = 0, LinkSpeedBitsPerSecond = 1_000_000_000 }],
            Gpus =
            [
                new GpuMetrics
                {
                    Id = "luid:0x0_0x1", Name = "NVIDIA GeForce", Source = "dxcore+pdh+kmt+nvml", DeviceType = GpuDeviceTypes.Discrete, Vendor = GpuVendorCodes.Nvidia, VendorId = 0x10DE,
                    DriverVersion = "32.0.15.9184", UtilizationPercent = 60, Engines = [new("3d", 60), new("copy", 5)], MemoryUsedBytes = 4L << 30, MemoryTotalBytes = 16L << 30,
                    TemperatureCelsius = 65, PowerWatts = 40.5,
                },
                new GpuMetrics
                {
                    Id = "luid:0x0_0x2", Name = "AMD Radeon(TM) 890M Graphics", Source = "dxcore+pdh+kmt", DeviceType = GpuDeviceTypes.Integrated, Vendor = GpuVendorCodes.Amd,
                    VendorId = 0x1002, UtilizationPercent = 12, Engines = [new("3d", 12)], MemoryUsedBytes = 200L << 20, MemoryTotalBytes = 512L << 20,
                    SharedMemoryUsedBytes = 1L << 30, SharedMemoryTotalBytes = 8L << 30, TemperatureCelsius = 58,
                },
                new GpuMetrics
                {
                    Id = "luid:0x0_0x3", Name = "NPU Compute Accelerator Device", Source = "dxcore+pdh", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu,
                    Vendor = GpuVendorCodes.Amd, UtilizationPercent = 0, Engines = [new("compute", 0)], SharedMemoryUsedBytes = 500L << 20,
                },
                new GpuMetrics
                {
                    Id = "accel:accel0", Name = "Qualcomm Cloud AI 100", Source = "sysfs", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu,
                    Vendor = GpuVendorCodes.Qualcomm, HasUtilization = false,
                },
            ],
            GpuStatus = "available",
            Temperatures = [new TemperatureMetrics { Name = @"\_TZ.THRM", Source = "acpi", Celsius = 55 }],
            Process = new ProcessMetrics { Id = 42, Threads = 50, Handles = 900, Version = "1.0.0-dev" },
            Unavailable = reasons,
        };
    }

    private static MonitorView View(bool tables = false, bool bits = true, Action<Dictionary<string, string>>? unavailable = null)
    {
        var live = Enumerable.Range(0, 10).Select(i => Snapshot(T0.AddSeconds(i), host: 30 + i, process: 5 + i, unavailable)).ToList();
        return new MonitorView { Current = live[^1], Live = live, Tables = tables, Bits = bits };
    }

    [Fact]
    public void StackedBar_shows_every_part_as_text_and_has_a_summary()
    {
        var cut = context.Render<StackedBar>(p => p
            .Add(c => c.Label, "CPU use")
            .Add(c => c.Total, 100)
            .Add(c => c.Segments, [new StackSegment("ContextIndex", 10, "10 %", 1), new StackSegment("Other programs", 30, "30 %", 2), new StackSegment("Idle", 60, "60 %", 0)]));
        var track = One(cut, ".ci-stackbar-track[role=img]");
        Assert.Equal("CPU use: ContextIndex 10 % (10 %), Other programs 30 % (30 %), Idle 60 % (60 %)", track.GetAttribute("aria-label"));
        Assert.Equal(["inline-size:10%", "inline-size:30%", "inline-size:60%"], All(cut, ".ci-stackbar-seg").Select(s => s.GetAttribute("style")));
        Assert.Equal(3, All(cut, ".ci-stackbar-legend li").Count);
        Assert.Contains("Other programs", All(cut, ".ci-stackbar-legend li")[1].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_large_processor_grid_can_be_filtered_and_restored()
    {
        var cores = Enumerable.Range(0, 16).Select(index => new CoreMetrics(index, 25)).ToList();
        var cut = this.context.Render<CoreGrid>(p => p.Add(c => c.Cores, cores));
        cut.Find("input[type=search]").Input("12");
        Assert.Equal("12", Assert.Single(cut.FindAll(".ci-core-index")).TextContent);
        cut.Find("input[type=search]").Input("");
        Assert.Equal(16, cut.FindAll(".ci-core-index").Count);
    }

    [Fact]
    public void CoreGrid_names_every_processor_with_load_and_clock()
    {
        var cut = context.Render<CoreGrid>(p => p.Add(c => c.Cores, [new CoreMetrics(0, 95, 4800), new CoreMetrics(1, 40), new CoreMetrics(2, 10)]));
        var cores = All(cut, "li.ci-core");
        Assert.Equal(3, cores.Count);
        Assert.Equal("Processor 0: 95 % at 4.80 GHz", cores[0].GetAttribute("aria-label"));
        Assert.Equal("Processor 1: 40 %", cores[1].GetAttribute("aria-label"));
        // Load bands (tint) plus the fill height; the value is always text too.
        Assert.Contains("ci-core-hot", cores[0].ClassName, StringComparison.Ordinal);
        Assert.Contains("ci-core-mid", cores[1].ClassName, StringComparison.Ordinal);
        Assert.Contains("ci-core-low", cores[2].ClassName, StringComparison.Ordinal);
        Assert.Equal("--ci-core-load:95%", cores[0].GetAttribute("style"));
        Assert.Equal("Load of 3 logical processors", One(cut, "ul.ci-cores").GetAttribute("aria-label"));
    }

    [Fact]
    public void LineChart_stacks_areas_and_offers_a_visible_table_alternative()
    {
        ChartSeries Series(string name, params double[] values) => new(name, values.Select((v, i) => new ChartPoint(T0.AddSeconds(i), v)).ToList());
        var stacked = context.Render<LineChart>(p => p
            .Add(c => c.Title, "Memory")
            .Add(c => c.Stacked, true)
            .Add(c => c.Series, [Series("In use", 4, 4, 4), Series("Cache", 2, 2, 2)]));
        Assert.Equal(2, All(stacked, "polygon.ci-linechart-area").Count);
        // The second line is drawn on top of the first (4 + 2 = 6 is the top of the axis).
        Assert.Equal("6", All(stacked, ".ci-linechart-axis span")[0].TextContent);
        // The summary still reports the series' own values.
        Assert.Contains("Cache: minimum 2, average 2, maximum 2, latest 2.", One(stacked, "svg[role=img]").GetAttribute("aria-label")!, StringComparison.Ordinal);

        var table = context.Render<LineChart>(p => p
            .Add(c => c.Title, "CPU")
            .Add(c => c.ShowTable, true)
            .Add(c => c.Series, [Series("Host", 10, 20, 30)]));
        Assert.Empty(All(table, "svg"));
        var region = One(table, ".ci-linechart-table[role=region]");
        Assert.Equal("CPU", region.GetAttribute("aria-label"));
        var rows = All(table, ".ci-linechart-table tbody tr");
        Assert.Equal(3, rows.Count);
        // Newest first.
        Assert.Equal("30", rows[0].QuerySelectorAll("td")[0].TextContent);
    }

    [Fact]
    public void CpuPanel_separates_the_whole_computer_contextindex_and_other_programs()
    {
        var cut = context.Render<CpuPanel>(p => p.Add(c => c.View, View()));
        Assert.Equal("39 %", One(cut, "[data-testid=cpu-host] .ci-mon-figure-value").TextContent);
        Assert.Equal("14 %", One(cut, "[data-testid=cpu-process] .ci-mon-figure-value").TextContent);
        Assert.Equal("25 %", One(cut, "[data-testid=cpu-others] .ci-mon-figure-value").TextContent);
        Assert.StartsWith("CPU use: ContextIndex 14 %", One(cut, "[data-testid=cpu-share] [role=img]").GetAttribute("aria-label"), StringComparison.Ordinal);
        Assert.Equal(4, All(cut, "li.ci-core").Count);
        Assert.Contains("3.70 GHz", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("user 30 % · kernel 8 % · interrupts 1 %", cut.Markup, StringComparison.Ordinal);
        // Windows has no load average: the reason is shown instead of a number.
        var view = View(unavailable: r => r[MetricGroups.LoadAverage] = UnavailableReasons.Platform);
        var windows = context.Render<CpuPanel>(p => p.Add(c => c.View, view));
        Assert.Contains("Not available on this operating system.", One(windows, "[data-testid=processor-facts]").TextContent, StringComparison.Ordinal);
        // The live chart: whole computer and ContextIndex, ten samples each.
        Assert.Equal(10, All(windows, "[data-testid=cpu-chart] .visually-hidden tbody tr").Count);
    }

    [Fact]
    public void CpuPanel_without_per_core_values_explains_why()
    {
        var view = View(unavailable: r => r[MetricGroups.CpuCores] = UnavailableReasons.Warmup);
        var current = view.Current with { Cpu = view.Current.Cpu with { Cores = [] } };
        var cut = context.Render<CpuPanel>(p => p.Add(c => c.View, new MonitorView { Current = current, Live = view.Live }));
        Assert.Equal("Waiting for the second sample (rates need two).", One(cut, "[data-testid=cores-unavailable]").TextContent);
    }

    [Fact]
    public void MemoryPanel_breaks_memory_down_into_parts_of_the_total()
    {
        var cut = context.Render<MemoryPanel>(p => p.Add(c => c.View, View()));
        // 16 GB: in use 10 (ContextIndex 1, others 9), available cache 4 (6 available − 2 free), free 2.
        var summary = One(cut, "[data-testid=memory-breakdown] [role=img]").GetAttribute("aria-label")!;
        Assert.Equal("Memory: ContextIndex 1.0 GB (6.3 %), Other programs 9.0 GB (56 %), Cache (available) 4.0 GB (25 %), Free 2.0 GB (13 %)", summary);
        Assert.Contains("20.0 GB of 32.0 GB", One(cut, "[data-testid=memory-facts]").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, All(cut, "[data-testid=memory-chart] polygon.ci-linechart-area").Count);
    }

    [Fact]
    public void DisksPanel_marks_the_data_directory_and_lists_volumes()
    {
        var cut = context.Render<DisksPanel>(p => p.Add(c => c.View, View()).Add(c => c.DatabaseProvider, "Sqlite").Add(c => c.DatabaseSizeBytes, 1L << 20));
        var disk = One(cut, "[data-testid=disk-table] tbody tr");
        Assert.Contains("0 C:", disk.TextContent, StringComparison.Ordinal);
        Assert.Contains("Data directory", disk.TextContent, StringComparison.Ordinal);
        Assert.Contains("12 %", disk.TextContent, StringComparison.Ordinal);
        var volume = One(cut, "[data-testid=volume-table] tbody tr");
        Assert.Contains("90 %", volume.TextContent, StringComparison.Ordinal);
        Assert.Contains("Data directory", volume.TextContent, StringComparison.Ordinal);
        Assert.Equal("1.0 MB", One(cut, "[data-testid=database-size]").TextContent);
    }

    /// <summary>
    /// Names the host reports can be very long (macOS mount points, Kubernetes volume mounts, volume GUID paths, adapter descriptions):
    /// every table cell with one cuts it off with the full name as its tooltip (css/tables.css), so no table widens its page; the file
    /// system column gives way first and its value moves under the volume name.
    /// </summary>
    [Fact]
    public void Long_host_names_are_cut_off_with_the_full_name_as_tooltip()
    {
        const string mount = "/Library/Developer/CoreSimulator/Cryptex/Images/bundle/SimRuntimeBundle-8F2C4E1A-6B3D-4A5E-9C7F-1D2E3F4A5B6C";
        const string device = "luks-3f1c0b8a-9d2e-4f6a-8b0c-1d2e3f4a5b6c";
        const string adapter = "Intel(R) Ethernet Controller (3) I225-V #2 - Hyper-V-Virtual-Switch-Extension-Adapter-0000";
        const string sensor = "nvme-pci-0400/Composite(Samsung_SSD_990_PRO_with_Heatsink_4TB)";
        var view = View();
        var current = view.Current with
        {
            Volumes = [.. view.Current.Volumes, new VolumeMetrics { Name = mount, Label = "Simulator runtime", Format = "apfs", TotalBytes = 17L << 30, FreeBytes = 1L << 30 }],
            Disks = [.. view.Current.Disks, new DiskDeviceMetrics { Name = device, ActivePercent = 3 }],
            Network = [.. view.Current.Network, new NetworkInterfaceMetrics { Name = "br-3f1c0b8a9d2e", Description = adapter, Kind = "virtual" }],
            Temperatures = [.. view.Current.Temperatures, new TemperatureMetrics { Name = sensor, Source = "hwmon", Celsius = 41 }],
        };
        var longNames = new MonitorView { Current = current, Live = [current] };
        static void CutOff(AngleSharp.Dom.IElement row, string text) =>
            Assert.Contains(row.QuerySelectorAll(".ci-clip"), clip => clip.GetAttribute("title") == text && clip.TextContent.Trim() == text);

        var disks = context.Render<DisksPanel>(p => p.Add(c => c.View, longNames));
        var volume = All(disks, "[data-testid=volume-table] tbody tr")[1];
        CutOff(volume, mount);
        CutOff(volume, "Simulator runtime");
        Assert.Contains(volume.QuerySelectorAll(".ci-merge-md .ci-clip"), clip => clip.TextContent.Trim() == "apfs");
        Assert.Equal("ci-col-md", volume.QuerySelectorAll("td")[^1].ClassName);
        Assert.Contains("ci-col-md", All(disks, "[data-testid=volume-table] thead th")[^1].ClassName, StringComparison.Ordinal);
        CutOff(All(disks, "[data-testid=disk-table] tbody tr")[1], device);
        CutOff(All(context.Render<NetworkPanel>(p => p.Add(c => c.View, longNames)), "[data-testid=network-table] tbody tr")[1], adapter);
        CutOff(All(context.Render<SensorsPanel>(p => p.Add(c => c.View, longNames)), "[data-testid=sensor-table] tbody tr")[1], sensor);
    }

    [Fact]
    public void NetworkPanel_switches_between_bits_and_bytes()
    {
        var unit = (bool?)null;
        var cut = context.Render<NetworkPanel>(p => p.Add(c => c.View, View()).Add(c => c.BitsChanged, (bool bits) => unit = bits));
        var row = One(cut, "[data-testid=network-table] tbody tr");
        Assert.Contains("1.0 Mbit/s", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("100 kbit/s", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("1 Gbit/s", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("Ethernet", row.TextContent, StringComparison.Ordinal);
        All(cut, "[data-testid=network-unit] button")[1].Click();
        Assert.False(unit);

        var bytes = context.Render<NetworkPanel>(p => p.Add(c => c.View, View(bits: false)));
        Assert.Contains("122.1 KB/s", One(bytes, "[data-testid=network-table] tbody tr").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void GpuPanel_shows_engines_memory_npus_or_the_reason()
    {
        var cut = context.Render<GpuPanel>(p => p.Add(c => c.View, View()));
        var cards = All(cut, "[data-testid=gpu-cards] > [data-testid=gpu-card]");
        Assert.Equal(2, cards.Count);
        Assert.Contains("3D", cards[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("4.0 GB of 16.0 GB", cards[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("65 °C", cards[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("40.5 W", cards[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("NPU", All(cut, "[data-testid=gpu-row]")[0].TextContent, StringComparison.Ordinal);

        var view = View();
        var none = context.Render<GpuPanel>(p => p.Add(c => c.View, new MonitorView
        {
            Current = view.Current with { Gpus = [], GpuStatus = "GPU metrics are disabled." },
        }));
        Assert.Contains("Unavailable: GPU metrics are disabled.", One(none, "[data-testid=gpu-unavailable]").TextContent, StringComparison.Ordinal);
        var empty = context.Render<GpuPanel>(p => p.Add(c => c.View, new MonitorView { Current = view.Current with { Gpus = [], GpuStatus = "available" } }));
        Assert.Contains("No GPU found.", One(empty, "[data-testid=gpu-unavailable]").TextContent, StringComparison.Ordinal);
        Assert.Equal("monitoring.system.gpu.unavailable", One(empty, "[data-testid=gpu-unavailable]").GetAttribute("data-ui-id"));
    }

    [Fact]
    public void GpuPanel_says_when_the_GPUs_are_those_of_Windows_in_WSL_2_also_in_arabic()
    {
        var view = View();
        Assert.Empty(All(context.Render<GpuPanel>(p => p.Add(c => c.View, view)), "[data-testid=gpu-environment]"));
        var native = new MonitorView { Current = view.Current with { Platform = "linux", GpuEnvironment = GpuEnvironments.Native }, Live = view.Live };
        Assert.Empty(All(context.Render<GpuPanel>(p => p.Add(c => c.View, native)), "[data-testid=gpu-environment]"));

        // WSL 2: the note under the GPU cards (the NVIDIA GPU that only nvidia-smi listed, without utilization), and also without any GPU.
        var wslGpu = new GpuMetrics
        {
            Id = "pci:0000:01:00.0", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Source = "nvidia-smi", DeviceType = GpuDeviceTypes.Discrete, Vendor = GpuVendorCodes.Nvidia,
            VendorId = 0x10DE, DriverVersion = "591.84", HasUtilization = false, MemoryTotalBytes = 16303L << 20, PciAddress = "0000:01:00.0",
        };
        var wsl = new MonitorView { Current = view.Current with { Platform = "linux", GpuEnvironment = GpuEnvironments.Wsl2, Gpus = [wslGpu] }, Live = view.Live };
        var cut = context.Render<GpuPanel>(p => p.Add(c => c.View, wsl));
        var note = One(cut, "[data-testid=gpu-environment]");
        Assert.Equal("monitoring.system.gpu.environment", note.GetAttribute("data-ui-id"));
        Assert.Contains("WSL 2 (Windows Subsystem for Linux)", note.TextContent, StringComparison.Ordinal);
        Assert.Contains("/dev/dxg", note.TextContent, StringComparison.Ordinal);
        Assert.Contains("NVIDIA GeForce RTX 5080 Laptop GPU", One(cut, "[data-testid=gpu-card]").TextContent, StringComparison.Ordinal);
        var empty = context.Render<GpuPanel>(p => p.Add(c => c.View, new MonitorView { Current = wsl.Current with { Gpus = [], GpuStatus = "available" } }));
        Assert.Single(All(empty, "[data-testid=gpu-environment]"));

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var arabic = One(context.Render<GpuPanel>(p => p.Add(c => c.View, wsl)), "[data-testid=gpu-environment]").TextContent;
        Assert.Contains("نظام Windows الفرعي لـ Linux", arabic, StringComparison.Ordinal);
        Assert.Contains("/dev/dxg", arabic, StringComparison.Ordinal);
    }

    [Fact]
    public void GpuPanel_lists_every_vendor_with_kind_vendor_driver_and_devices_without_utilization()
    {
        var cut = context.Render<GpuPanel>(p => p.Add(c => c.View, View()));
        // Busiest first: two cards, the other devices (the idle NPU, the one without figures) as compact rows (opened here to see their cards).
        var cards = All(cut, "[data-testid=gpu-cards] > [data-testid=gpu-card]");
        Assert.Equal(["luid:0x0_0x1", "luid:0x0_0x2"], cards.Select(c => c.GetAttribute("data-ui-key")));
        var rows = All(cut, "[data-testid=gpu-row]");
        Assert.Equal(["luid:0x0_0x3", "accel:accel0"], rows.Select(r => r.GetAttribute("data-ui-key")));
        var row = rows[1];
        Assert.Equal("monitoring.system.gpu.row", row.GetAttribute("data-ui-id"));
        Assert.Contains("No data", row.QuerySelector("[data-testid=gpu-row-utilization]")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("NPU · AI accelerator", row.QuerySelector("[data-testid=gpu-kind]")!.TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=gpu-row] [data-testid=gpu-card]"));
        cut.FindAll("[data-testid=gpu-row-toggle]")[0].Click();
        cut.FindAll("[data-testid=gpu-row-toggle]")[1].Click();
        Assert.All(cut.FindAll("[data-testid=gpu-row-toggle]"), t => Assert.Equal("true", t.GetAttribute("aria-expanded")));
        cards = All(cut, "[data-testid=gpu-card]");
        Assert.Equal(["discrete", "integrated", "npu", "npu"], cards.Select(c => c.GetAttribute("data-kind")));
        Assert.All(cards, c => Assert.Equal("monitoring.system.gpu.card", c.GetAttribute("data-ui-id")));
        // Kind badge with its explanation, vendor and driver version.
        Assert.Equal(["Discrete GPU", "Integrated GPU", "NPU · AI accelerator", "NPU · AI accelerator"], cards.Select(c => c.QuerySelector("[data-testid=gpu-kind]")!.TextContent.Trim()));
        Assert.Equal("Integrated GPU: part of the processor; it uses the system memory (shared memory).", cards[1].QuerySelector("[data-testid=gpu-kind]")!.GetAttribute("title"));
        Assert.Equal(["NVIDIA", "AMD", "AMD", "Qualcomm"], cards.Select(c => c.QuerySelector("[data-testid=gpu-vendor]")!.TextContent));
        Assert.Contains("32.0.15.9184", cards[0].TextContent, StringComparison.Ordinal);
        // Integrated GPU: dedicated carve-out and shared system memory; NPU: no dedicated memory row, shared memory only.
        Assert.Contains("200.0 MB of 512.0 MB", cards[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("1.0 GB of 8.0 GB", cards[1].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Dedicated memory", cards[2].TextContent, StringComparison.Ordinal);
        Assert.Contains("Shared memory", cards[2].TextContent, StringComparison.Ordinal);
        // A device the operating system lists without utilization figures is still shown, with the reason.
        var noData = cards[3].QuerySelector("[data-testid=gpu-no-utilization]")!;
        Assert.Equal("No utilization data on this system", noData.TextContent.Trim());
        Assert.Equal("monitoring.system.gpu.card.no-utilization", noData.GetAttribute("data-ui-id"));
        Assert.Empty(cards[3].QuerySelectorAll("[data-testid=gpu-utilization]"));
        Assert.Equal("12 %", cards[1].QuerySelector("[data-testid=gpu-utilization]")!.TextContent);
        // Live: every card has its own chart, processing and memory in use (dedicated for the discrete GPU, shared for the integrated one).
        Assert.Equal(["Processing", "Dedicated memory in use"], Legend(cards[0]));
        Assert.Equal(["Processing", "Shared memory in use"], Legend(cards[1]));
        Assert.Equal("monitoring.system.gpu.card.chart", cards[0].QuerySelector("[data-testid=gpu-device-chart]")!.ParentElement!.GetAttribute("data-ui-id"));
        // Four devices: a sort control (busiest, memory in use, name).
        Assert.Equal(3, All(cut, "[data-testid=gpu-sort] [role=radio]").Count);
        // The AMD GPU and the NPUs have no power figure: the hint explains where temperature and power come from.
        Assert.Contains("Temperature and power appear where the driver reports them", One(cut, "[data-testid=gpu-driver-hint]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void GpuPanel_sorts_by_memory_or_name_and_shows_two_devices_without_a_sort()
    {
        var cut = context.Render<GpuPanel>(p => p.Add(c => c.View, View()));
        var sort = cut.FindAll("[data-testid=gpu-sort] [role=radio]");
        Assert.Equal(["Busiest", "Memory in use", "Name"], sort.Select(b => b.TextContent.Trim()));
        sort[1].Click();
        // Memory: discrete 25 % dedicated, integrated 12.5 % shared, NPUs without a size last.
        Assert.Equal(["luid:0x0_0x1", "luid:0x0_0x2"], All(cut, "[data-testid=gpu-cards] > [data-testid=gpu-card]").Select(c => c.GetAttribute("data-ui-key")));
        Assert.Equal(["luid:0x0_0x3", "accel:accel0"], All(cut, "[data-testid=gpu-row]").Select(r => r.GetAttribute("data-ui-key")));
        cut.FindAll("[data-testid=gpu-sort] [role=radio]")[2].Click();
        Assert.Equal(["luid:0x0_0x2", "luid:0x0_0x3"], All(cut, "[data-testid=gpu-cards] > [data-testid=gpu-card]").Select(c => c.GetAttribute("data-ui-key")));
        Assert.Equal(["luid:0x0_0x1", "accel:accel0"], All(cut, "[data-testid=gpu-row]").Select(r => r.GetAttribute("data-ui-key")));

        // Three devices (the owner's machine): two cards, the third a compact row, with the sort control.
        var view = View();
        var three = context.Render<GpuPanel>(p => p.Add(c => c.View, new MonitorView { Current = view.Current with { Gpus = view.Current.Gpus.Take(3).ToList() }, Live = view.Live }));
        Assert.Equal(["luid:0x0_0x1", "luid:0x0_0x2"], All(three, "[data-testid=gpu-cards] > [data-testid=gpu-card]").Select(c => c.GetAttribute("data-ui-key")));
        Assert.Equal("luid:0x0_0x3", One(three, "[data-testid=gpu-row]").GetAttribute("data-ui-key"));
        One(three, "[data-testid=gpu-sort]");

        var two = context.Render<GpuPanel>(p => p.Add(c => c.View, new MonitorView { Current = view.Current with { Gpus = view.Current.Gpus.Take(2).ToList() }, Live = view.Live }));
        Assert.Equal(2, All(two, "[data-testid=gpu-card]").Count);
        Assert.Empty(All(two, "[data-testid=gpu-row]"));
        Assert.Empty(All(two, "[data-testid=gpu-sort]"));
    }

    [Fact]
    public void GpuPanel_charts_the_stored_history_of_each_device()
    {
        var view = View();
        var keys = GpuDeviceHistory.Keys(view.Current.Gpus);
        var at = T0.AddHours(-1);
        var history = new ContextIndex.Modules.Monitoring.Analytics.ResourceHistory
        {
            Range = "1h", From = at, To = T0, ResolutionMinutes = 1, Instance = "test",
            Series =
            [
                new(GpuDeviceHistory.Utilization(keys["luid:0x0_0x1"]), [new(at, 50, 10, 90, 60), new(at.AddMinutes(1), 70, 60, 80, 60)]),
                new(GpuDeviceHistory.Memory(keys["luid:0x0_0x1"]), [new(at, 20, 20, 25, 60), new(at.AddMinutes(1), 25, 25, 25, 60)]),
            ],
        };
        var cut = context.Render<GpuPanel>(p => p.Add(c => c.View, new MonitorView { Current = view.Current, History = history }));
        var card = All(cut, "[data-testid=gpu-cards] > [data-testid=gpu-card]")[0];
        Assert.Equal(["Processing", "Dedicated memory in use"], Legend(card));
        // A device without stored figures in the range says so instead of an empty chart.
        Assert.Contains("No stored figures of this device in this range yet.", All(cut, "[data-testid=gpu-cards] > [data-testid=gpu-card]")[1].TextContent, StringComparison.Ordinal);
    }

    private static string[] Legend(AngleSharp.Dom.IElement card) =>
        card.QuerySelectorAll("[data-testid=gpu-device-chart] .ci-linechart-legend li").Select(li => li.QuerySelector("span")!.TextContent.Trim()).ToArray();

    [Fact]
    public void GpuPanel_shows_an_unknown_vendor_and_type_as_unknown_never_guessed()
    {
        var view = View();
        var unknown = new GpuMetrics
        {
            Id = "drm:card3", Name = "Vendor 1ab8 GPU", Source = "sysfs", Vendor = GpuVendorCodes.Other, DeviceType = GpuDeviceTypes.Unknown, HasUtilization = false,
        };
        var cut = context.Render<GpuPanel>(p => p.Add(c => c.View, new MonitorView { Current = view.Current with { Gpus = [unknown] } }));
        var card = One(cut, "[data-testid=gpu-card]");
        var kind = card.QuerySelector("[data-testid=gpu-kind]")!;
        Assert.Equal("GPU, type unknown", kind.TextContent.Trim());
        Assert.Equal("The operating system does not report whether this GPU is integrated or discrete.", kind.GetAttribute("title"));
        Assert.Equal("monitoring.system.gpu.card.kind", kind.GetAttribute("data-ui-id"));
        // No vendor name is invented for an unknown vendor; the device stays listed with the not-available state.
        Assert.Null(card.QuerySelector("[data-testid=gpu-vendor]"));
        Assert.Equal("No utilization data on this system", card.QuerySelector("[data-testid=gpu-no-utilization]")!.TextContent.Trim());
        // Neither utilization nor memory figures: no chart.
        Assert.Null(card.QuerySelector("[data-testid=gpu-device-chart]"));
    }

    [Theory]
    [InlineData("en", 2, 1, "2 GPUs and 1 NPU, busiest GPU engine")]
    [InlineData("en", 1, 2, "1 GPU and 2 NPUs, busiest GPU engine")]
    [InlineData("de", 2, 1, "2 GPUs und 1 NPU, ausgelastetste GPU-Engine")]
    [InlineData("ar", 2, 1, "وحدتا GPU ووحدة NPU واحدة، محرك GPU الأكثر انشغالًا")]
    public void Gpu_tile_hint_counts_gpus_and_npus_in_every_language(string language, int gpus, int npus, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var localizer = (Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>)context.Services.GetService(typeof(Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>))!;
        Assert.Equal(expected, localizer["MonGpuTileHintNpu", gpus, npus].Value);
    }

    [Fact]
    public void GpuPanel_keeps_identical_devices_apart_and_shows_rtl_text()
    {
        var view = View();
        var twin = view.Current.Gpus[0] with { Id = "luid:0x0_0x9" };
        var current = view.Current with { Gpus = [view.Current.Gpus[0], twin] };
        var cut = context.Render<GpuPanel>(p => p.Add(c => c.View, new MonitorView { Current = current, Live = [current] }));
        Assert.Equal(["NVIDIA GeForce (1): processing and memory over time", "NVIDIA GeForce (2): processing and memory over time"],
            All(cut, "[data-testid=gpu-device-chart] caption").Select(c => c.TextContent.Trim()));

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var arabic = context.Render<GpuPanel>(p => p.Add(c => c.View, View()));
        // Two cards; the NPUs are compact rows, opened here.
        arabic.FindAll("[data-testid=gpu-row-toggle]")[0].Click();
        arabic.FindAll("[data-testid=gpu-row-toggle]")[1].Click();
        var cards = All(arabic, "[data-testid=gpu-card]");
        Assert.Equal("وحدة GPU مدمجة", cards[1].QuerySelector("[data-testid=gpu-kind]")!.TextContent.Trim());
        Assert.Equal("لا تتوفر بيانات الاستخدام على هذا النظام", cards[3].QuerySelector("[data-testid=gpu-no-utilization]")!.TextContent.Trim());
        // The driver version keeps its left-to-right order inside right-to-left text.
        Assert.NotEmpty(cards[0].QuerySelectorAll("bdi"));
    }

    [Fact]
    public void SensorsPanel_lists_sensors_and_gpu_temperatures_or_the_reason()
    {
        var cut = context.Render<SensorsPanel>(p => p.Add(c => c.View, View()));
        var rows = All(cut, "[data-testid=sensor-table] tbody tr");
        Assert.Equal(3, rows.Count);
        Assert.Contains(@"\_TZ.THRM", rows[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("NVIDIA GeForce", rows[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("AMD Radeon(TM) 890M Graphics", rows[2].TextContent, StringComparison.Ordinal);

        var view = View(unavailable: r => r[MetricGroups.Sensors] = UnavailableReasons.Container);
        var none = context.Render<SensorsPanel>(p => p.Add(c => c.View, new MonitorView
        {
            Current = view.Current with { Temperatures = [], Gpus = [] },
        }));
        Assert.Contains("Not visible inside this container.", One(none, "[data-testid=sensors-unavailable]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ContainerPanel_compares_limits_with_the_host()
    {
        var cut = context.Render<ContainerPanel>(p => p.Add(c => c.Container, new ContainerMetrics
        {
            InContainer = true, CgroupVersion = 2, CpuLimitCores = 2, CpuUsageCores = 0.5, MemoryLimitBytes = 4L << 30, MemoryUsageBytes = 1L << 30,
            HostLogicalCores = 16, HostMemoryBytes = 64L << 30, PidsCurrent = 30, PidsLimit = 1000,
        }));
        var text = cut.Markup;
        Assert.Contains("2 cores (host: 16 cores)", text, StringComparison.Ordinal);
        Assert.Contains("4.0 GB (host: 64.0 GB)", text, StringComparison.Ordinal);
        Assert.Contains("1.0 GB of 4.0 GB", text, StringComparison.Ordinal);
        Assert.Contains("30 of 1000", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Panels_render_tables_instead_of_charts_on_request()
    {
        var cut = context.Render<CpuPanel>(p => p.Add(c => c.View, View(tables: true)));
        Assert.Empty(All(cut, "[data-testid=cpu-chart] svg[role=img]"));
        Assert.Equal(10, All(cut, "[data-testid=cpu-chart] .ci-linechart-table tbody tr").Count);
    }

    [Fact]
    public void History_ranges_use_the_stored_buckets()
    {
        var history = new ResourceHistory
        {
            Range = "1h", From = T0.AddHours(-1), To = T0, ResolutionMinutes = 1, Instance = "host",
            Series = [new MetricSeries(ResourceMetrics.HostCpuPercent, [new MetricPoint(T0.AddMinutes(-2), 50, 40, 60, 60), new MetricPoint(T0.AddMinutes(-1), 70, 65, 80, 60)])],
        };
        var view = new MonitorView { Current = Snapshot(T0), History = history };
        Assert.False(view.IsLive);
        Assert.Equal(T0.AddHours(-1), view.From);
        Assert.Equal([50.0, 70.0], view.Series("Host", s => s.Cpu.HostPercent, ResourceMetrics.HostCpuPercent).Points.Select(p => p.Value));
        Assert.Empty(view.Series("Per GPU", s => 1, null).Points);
        Assert.Equal(TimeSpan.FromMinutes(3), view.MaxGap);
    }

    [Fact]
    public void Network_and_clock_units_scale_automatically()
    {
        Assert.Equal("800 bit/s", MonitoringUi.BitsPerSecond(100));
        Assert.Equal("8.0 kbit/s", MonitoringUi.BitsPerSecond(1000));
        Assert.Equal("1.0 Mbit/s", MonitoringUi.BitsPerSecond(125_000));
        Assert.Equal("2.5 Gbit/s", MonitoringUi.BitsPerSecond(312_500_000));
        Assert.Equal("1 Gbit/s", MonitoringUi.LinkSpeed(1_000_000_000));
        Assert.Equal("3.73 GHz", MonitoringUi.Frequency(3733));
        Assert.Equal("800 MHz", MonitoringUi.Frequency(800));
        Assert.Equal("–", MonitoringUi.BitsPerSecond(null));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
