// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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
    public async Task Every_gpu_and_npu_of_every_vendor_is_listed_the_busiest_as_cards_with_their_own_chart()
    {
        await GotoAsync("/monitoring/system#gpu");
        await WaitForLoadedAsync();
        var section = Page.Locator("[data-ui-id='monitoring.system.gpu']");
        var cards = section.Locator("[data-testid=gpu-cards] > [data-ui-id='monitoring.system.gpu.card']");
        var rows = section.Locator("[data-ui-id='monitoring.system.gpu.row']");
        // Six devices: the two busiest as cards (busiest first), the others as compact rows.
        await Expect(cards).ToHaveCountAsync(2);
        await Expect(rows).ToHaveCountAsync(MultiVendorGpuProbe.Devices.Count - 2);
        foreach (var device in MultiVendorGpuProbe.Devices)
            await Expect(section.Locator($"[data-ui-key='{device.Id}']").First).ToContainTextAsync(device.Name);
        Assert.Equal(["pci:0000:02:00.0", "luid:0x00000000_0x00016cc4"], await KeysAsync(cards));
        Assert.Equal(["pci:0000:01:00.0", "luid:0x00000000_0x0002e416", "luid:0x00000000_0x00028dca", "accel:accel0"], await KeysAsync(rows));

        // Every card has its own line chart with processing and memory in use.
        var nvidia = cards.Nth(1);
        await Expect(nvidia.GetByTestId("gpu-kind")).ToHaveTextAsync("Discrete GPU");
        await Expect(nvidia).ToContainTextAsync("19.4 W");
        await Expect(nvidia.GetByTestId("gpu-device-chart").Locator(".ci-linechart-legend li")).ToHaveCountAsync(2);
        await Expect(nvidia.GetByTestId("gpu-device-chart")).ToContainTextAsync("Processing");
        await Expect(nvidia.GetByTestId("gpu-device-chart")).ToContainTextAsync("Dedicated memory in use");
        await Expect(nvidia.GetByTestId("gpu-memory")).ToContainTextAsync("3.4 GB of 15.6 GB");

        // A compact row shows the figures without opening; opening it shows the full card (vendor, driver, shared memory).
        var amd = rows.Nth(2);
        await Expect(amd.GetByTestId("gpu-kind")).ToHaveTextAsync("Integrated GPU");
        await Expect(amd.GetByTestId("gpu-row-utilization")).ToContainTextAsync("6 %");
        await Expect(amd.GetByTestId("gpu-row-memory")).ToContainTextAsync("Shared memory");
        await Expect(amd.Locator("[data-ui-id='monitoring.system.gpu.card']")).ToHaveCountAsync(0);
        var toggle = amd.GetByTestId("gpu-row-toggle");
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");
        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        var amdCard = amd.Locator("[data-ui-id='monitoring.system.gpu.card']");
        await Expect(amdCard.GetByTestId("gpu-vendor")).ToHaveTextAsync("AMD");
        await Expect(amdCard).ToContainTextAsync("32.0.13062.3005");
        await Expect(amdCard.GetByTestId("gpu-device-chart")).ToContainTextAsync("Shared memory in use");
        await toggle.ClickAsync();
        await Expect(amd.Locator("[data-ui-id='monitoring.system.gpu.card']")).ToHaveCountAsync(0);

        var npu = rows.Nth(1);
        await Expect(npu.GetByTestId("gpu-kind")).ToHaveTextAsync("NPU · AI accelerator");
        await npu.GetByTestId("gpu-row-toggle").ClickAsync();
        await Expect(npu.Locator("[data-ui-id='monitoring.system.gpu.card']")).Not.ToContainTextAsync("Dedicated memory");
        // Listed by the operating system without utilization figures: still shown, with the reason.
        var silent = rows.Nth(3);
        await Expect(silent.GetByTestId("gpu-row-utilization")).ToContainTextAsync("No data");
        await silent.GetByTestId("gpu-row-toggle").ClickAsync();
        await Expect(silent.GetByTestId("gpu-no-utilization")).ToHaveTextAsync("No utilization data on this system");

        // Sorted by name on request: the cards follow.
        await section.GetByTestId("gpu-sort").GetByRole(AriaRole.Radio, new() { Name = "Name" }).ClickAsync();
        await Expect(cards.First).ToHaveAttributeAsync("data-ui-key", "accel:accel0");
        Assert.Equal(["accel:accel0", "luid:0x00000000_0x00028dca"], await KeysAsync(cards));
        // The tile counts GPUs and NPUs.
        await OpenTabAsync("monitoring.system", "overview");
        await Expect(Page.GetByTestId("gpu-tile")).ToContainTextAsync("4 GPUs and 2 NPUs, busiest GPU engine");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// The memory values ("228.0 KB of 288.5 MB") are never cut off next to their bar, and the section fits the width: English and Arabic,
    /// light and dark, 1280 and 390 px. Screenshots with CONTEXTINDEX_E2E_SCREENSHOTS.
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Memory_values_are_never_clipped_and_the_section_fits_every_width(string culture)
    {
        await Page.GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fmonitoring%2Fsystem");
        await WaitForInteractiveAsync();
        await WaitForLoadedAsync();
        await OpenTabAsync("monitoring.system", "gpu");
        var section = Page.Locator("[data-ui-id='monitoring.system.gpu']");
        await Expect(section.Locator("[data-testid=gpu-cards] > [data-ui-id='monitoring.system.gpu.card']")).ToHaveCountAsync(2);
        // Open the integrated GPU (its dedicated memory is the 228 KB window of the report).
        var integrated = section.Locator("[data-ui-key='luid:0x00000000_0x00028dca']").First;
        await integrated.GetByTestId("gpu-row-toggle").ClickAsync();
        await Expect(integrated.GetByTestId("gpu-memory")).ToBeVisibleAsync();
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        foreach (var width in new[] { 1280, 390 })
        {
            await Page.SetViewportSizeAsync(width, 900);
            await section.ScrollIntoViewIfNeededAsync();
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                if (string.IsNullOrEmpty(directory)) continue;
                Directory.CreateDirectory(directory);
                await Page.WaitForTimeoutAsync(300);
                await section.ScreenshotAsync(new() { Path = Path.Combine(directory, $"gpu-{culture}-{width}-{theme}.png") });
            }
            var clipped = await Page.EvaluateAsync<string[]>("""
                () => [...document.querySelectorAll("[data-ui-id='monitoring.system.gpu'] .ci-num")]
                  .filter(e => e.offsetParent !== null && !e.closest('.visually-hidden'))
                  .filter(e => {
                    const r = e.getBoundingClientRect();
                    const card = (e.closest('.ci-mon-card, .ci-mon-gpu-row') ?? e.closest('.ci-section')).getBoundingClientRect();
                    return e.scrollWidth > e.clientWidth + 1 || r.left < card.left - 0.5 || r.right > card.right + 0.5;
                  })
                  .map(e => e.textContent.trim())
                """);
            Assert.True(clipped.Length == 0, $"Clipped values at {width} px ({culture}): {string.Join(" | ", clipped)}");
            var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
            Assert.True(overflow <= 0, $"/monitoring/system GPU section ({culture}, {width} px) scrolls horizontally by {overflow}px");
        }
        await Expect(integrated.GetByTestId("gpu-memory")).ToContainTextAsync("228.0 KB");
        await Page.EvaluateAsync("() => window.ci.theme.set('light')");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }

    private static async Task<string?[]> KeysAsync(Microsoft.Playwright.ILocator items)
    {
        var keys = new List<string?>();
        for (var i = 0; i < await items.CountAsync(); i++) keys.Add(await items.Nth(i).GetAttributeAsync("data-ui-key"));
        return [.. keys];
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
        // The key of each device's stored history (the per-device charts of 1 h, 24 h and 7 d).
        var keys = json.Value.GetProperty("historyKeys");
        var expected = GpuDeviceHistory.Keys(MultiVendorGpuProbe.Devices);
        Assert.Equal(MultiVendorGpuProbe.Devices.Select(d => expected[d.Id]), MultiVendorGpuProbe.Devices.Select(d => keys.GetProperty(d.Id).GetString()));
    }

    [Fact]
    public async Task Gpu_cards_in_arabic_are_right_to_left_and_fit_a_phone()
    {
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fmonitoring%2Fsystem");
        await WaitForInteractiveAsync();
        await WaitForLoadedAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await OpenTabAsync("monitoring.system", "gpu");
        var section = Page.Locator("[data-ui-id='monitoring.system.gpu']");
        await Expect(section.Locator("[data-ui-key='luid:0x00000000_0x00028dca'] [data-testid=gpu-kind]").First).ToHaveTextAsync("وحدة GPU مدمجة");
        await section.Locator("[data-ui-key='accel:accel0'] [data-testid=gpu-row-toggle]").ClickAsync();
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
