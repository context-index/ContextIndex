using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The GPU section of the System monitor with every kind of device (<see cref="MultiVendorGpuProbe"/>): an integrated AMD GPU next to a
/// discrete NVIDIA GPU, two identical discrete cards, an NPU with figures and an NPU without utilization data — the same page on any
/// machine the tests run on.
/// </summary>
public sealed class GpuMonitorTests(GpuMonitorTests.GpuServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<GpuMonitorTests.GpuServerFixture>(fixture, playwright), IClassFixture<GpuMonitorTests.GpuServerFixture>
{
    public sealed class GpuServerFixture : SeededServerFixture
    {
        protected override AppServerOptions Options => new()
        {
            ConfigureServices = services => services.AddSingleton<IResourceProbe>(sp =>
                new MultiVendorGpuProbe(new ResourceProbe(sp.GetRequiredService<MonitoringOptions>().SystemMonitor))),
        };
    }

    [Fact]
    public async Task Every_gpu_and_npu_of_every_vendor_has_a_card_with_its_kind_and_figures()
    {
        await GotoAsync("/monitoring/system#gpu");
        await WaitForLoadedAsync();
        var section = Page.Locator("[data-ui-id='monitoring.system.gpu']");
        var cards = section.Locator("[data-ui-id='monitoring.system.gpu.card']");
        await Expect(cards).ToHaveCountAsync(MultiVendorGpuProbe.Devices.Count);
        foreach (var device in MultiVendorGpuProbe.Devices)
            await Expect(section.Locator($"[data-ui-key='{device.Id}']").First).ToContainTextAsync(device.Name);

        var amd = section.Locator("[data-ui-key='luid:0x00000000_0x00028dca']").First;
        await Expect(amd.GetByTestId("gpu-kind")).ToHaveTextAsync("Integrated GPU");
        await Expect(amd.GetByTestId("gpu-vendor")).ToHaveTextAsync("AMD");
        await Expect(amd).ToContainTextAsync("32.0.13062.3005");
        await Expect(amd).ToContainTextAsync("Shared memory");
        var nvidia = section.Locator("[data-ui-key='luid:0x00000000_0x00016cc4']").First;
        await Expect(nvidia.GetByTestId("gpu-kind")).ToHaveTextAsync("Discrete GPU");
        await Expect(nvidia).ToContainTextAsync("19.4 W");
        var npu = section.Locator("[data-ui-key='luid:0x00000000_0x0002e416']").First;
        await Expect(npu.GetByTestId("gpu-kind")).ToHaveTextAsync("NPU · AI accelerator");
        await Expect(npu).Not.ToContainTextAsync("Dedicated memory");
        // Listed by the operating system without utilization figures: still shown, with the reason.
        var silent = section.Locator("[data-ui-key='accel:accel0']").First;
        await Expect(silent.GetByTestId("gpu-no-utilization")).ToHaveTextAsync("No utilization data on this system");
        // One live line per device with figures (the two identical cards are numbered).
        var legend = Page.GetByTestId("gpu-chart").Locator(".ci-linechart-legend li");
        await Expect(legend).ToHaveCountAsync(5);
        await Expect(legend.Filter(new() { HasText = "NVIDIA RTX A4000 (2)" })).ToHaveCountAsync(1);
        // The tile counts GPUs and NPUs.
        await Expect(Page.GetByTestId("gpu-tile")).ToContainTextAsync("4 GPUs and 2 NPUs, busiest GPU engine");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_api_and_the_page_list_the_same_devices()
    {
        var source = Server.Services.GetRequiredService<IGpuUtilizationSource>();
        Server.Services.GetRequiredService<ResourceMonitor>().SampleNow();
        Assert.Equal(MultiVendorGpuProbe.Devices.Select(d => d.Id), source.Current.Devices.Select(d => d.Id));
        await GotoAsync("/");
        var response = await Page.APIRequest.GetAsync("/api/v1/admin/monitoring/resources/gpus?window=60");
        Assert.True(response.Ok, $"{response.Status} {await response.TextAsync()}");
        var json = await response.JsonAsync();
        var devices = json!.Value.GetProperty("devices").EnumerateArray().Select(d => d.GetProperty("id").GetString()).ToList();
        Assert.Equal(MultiVendorGpuProbe.Devices.Select(d => d.Id), devices);
    }

    [Fact]
    public async Task Gpu_cards_in_arabic_are_right_to_left_and_fit_a_phone()
    {
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fmonitoring%2Fsystem");
        await WaitForInteractiveAsync();
        await WaitForLoadedAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        var section = Page.Locator("[data-ui-id='monitoring.system.gpu']");
        await Expect(section.Locator("[data-ui-key='luid:0x00000000_0x00028dca'] [data-testid=gpu-kind]").First).ToHaveTextAsync("وحدة GPU مدمجة");
        await Expect(section.Locator("[data-ui-key='accel:accel0'] [data-testid=gpu-no-utilization]").First).ToHaveTextAsync("لا تتوفر بيانات الاستخدام على هذا النظام");
        await Page.SetViewportSizeAsync(390, 844);
        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"/monitoring/system GPU cards (Arabic, 390 px) scroll horizontally by {overflow}px");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }
}

/// <summary>The real resource probe with a fixed multi-vendor GPU/NPU list instead of the machine's own devices.</summary>
public sealed class MultiVendorGpuProbe(IResourceProbe inner) : IResourceProbe
{
    public static readonly IReadOnlyList<GpuMetrics> Devices =
    [
        new()
        {
            Id = "luid:0x00000000_0x00028dca", Name = "AMD Radeon(TM) 890M Graphics", Source = "dxcore+pdh+kmt", DeviceType = GpuDeviceTypes.Integrated,
            Vendor = GpuVendorCodes.Amd, VendorId = 0x1002, DriverVersion = "32.0.13062.3005", UtilizationPercent = 6, Engines = [new("3d", 6), new("compute", 1)],
            MemoryUsedBytes = 233_472, MemoryTotalBytes = 302_563_328, SharedMemoryUsedBytes = 524_288, SharedMemoryTotalBytes = 16_706_361_344, TemperatureCelsius = 58,
        },
        new()
        {
            Id = "luid:0x00000000_0x00016cc4", Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Source = "dxcore+pdh+kmt+nvml", DeviceType = GpuDeviceTypes.Discrete,
            Vendor = GpuVendorCodes.Nvidia, VendorId = 0x10DE, DriverVersion = "32.0.15.9184", UtilizationPercent = 41, Engines = [new("3d", 12), new("compute", 41)],
            MemoryUsedBytes = 3_600_000_000, MemoryTotalBytes = 16_780_361_728, SharedMemoryUsedBytes = 90_000_000, SharedMemoryTotalBytes = 16_706_361_344,
            TemperatureCelsius = 63, PowerWatts = 19.4,
        },
        new()
        {
            Id = "pci:0000:01:00.0", Name = "NVIDIA RTX A4000", Source = "sysfs+nvml", DeviceType = GpuDeviceTypes.Discrete, Vendor = GpuVendorCodes.Nvidia,
            UtilizationPercent = 20, MemoryUsedBytes = 1L << 30, MemoryTotalBytes = 16L << 30, TemperatureCelsius = 50, PowerWatts = 60,
        },
        new()
        {
            Id = "pci:0000:02:00.0", Name = "NVIDIA RTX A4000", Source = "sysfs+nvml", DeviceType = GpuDeviceTypes.Discrete, Vendor = GpuVendorCodes.Nvidia,
            UtilizationPercent = 80, MemoryUsedBytes = 2L << 30, MemoryTotalBytes = 16L << 30, TemperatureCelsius = 70, PowerWatts = 120,
        },
        new()
        {
            Id = "luid:0x00000000_0x0002e416", Name = "NPU Compute Accelerator Device", Source = "dxcore+pdh", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu,
            Vendor = GpuVendorCodes.Amd, VendorId = 0x1022, UtilizationPercent = 15, Engines = [new("compute", 15)], SharedMemoryUsedBytes = 520_503_296,
            SharedMemoryTotalBytes = 16_706_361_344,
        },
        new()
        {
            Id = "accel:accel0", Name = "AMD (accel0)", Source = "sysfs", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu, Vendor = GpuVendorCodes.Amd,
            HasUtilization = false,
        },
    ];

    public ResourceSnapshot Sample(string dataDirectory) => inner.Sample(dataDirectory) with { Gpus = Devices, GpuStatus = "available" };

    public void Dispose() => inner.Dispose();
}
