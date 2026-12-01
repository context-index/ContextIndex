// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// The vendor-neutral GPU/NPU inventory with fake readers: Windows adapters + counters + NVML, Linux sysfs trees (DRM, accel, fdinfo,
/// hwmon, pci.ids) + NVML, macOS IOKit statistics; multi-vendor, iGPU + dGPU, NPU only, no GPU and NVIDIA de-duplication.
/// </summary>
public sealed class GpuDevicesTests : IDisposable
{
    private const string Amd = "0x00000000_0x00028dca";
    private const string Nvidia = "0x00000000_0x00016cc4";
    private const string Npu = "0x00000000_0x0002e416";
    private const string BasicRender = "0x00000000_0x00028cd1";
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-gpu-" + Guid.NewGuid().ToString("N")[..8]);

    private static readonly WindowsAdapterInfo AmdAdapter = new(Amd, "AMD Radeon(TM) 890M Graphics", 0x1002, 0x150E, "32.0.13062.3005", 302_563_328, 16_706_361_344,
        Integrated: true, PciAddress: "0000:65:00.0");
    private static readonly WindowsAdapterInfo NvidiaAdapter = new(Nvidia, "NVIDIA GeForce RTX 5080 Laptop GPU", 0x10DE, 0x2C59, "32.0.15.9184", 16_780_361_728,
        16_706_361_344, Integrated: false, PciAddress: "0000:64:00.0");
    private static readonly WindowsAdapterInfo NpuAdapter = new(Npu, "NPU Compute Accelerator Device", 0x1022, 0x17F0, null, null, 16_706_361_344, Npu: true,
        PciAddress: "0000:66:00.1");
    private static readonly WindowsAdapterInfo BasicRenderAdapter = new(BasicRender, "Microsoft Basic Render Driver", 0x1414, 0x8C, "10.0.26100.9818", null,
        16_706_361_344, Hardware: false);

    private static List<WindowsGpu.Adapter> Counters(params (string Luid, double? Utilization, GpuEngineMetrics[] Engines, long? Dedicated, long? Shared)[] adapters) =>
        adapters.Select(a => new WindowsGpu.Adapter(a.Luid, a.Utilization, a.Engines, a.Dedicated, a.Shared)).ToList();

    private static readonly Dictionary<string, double?> NoTemperatures = new(StringComparer.Ordinal);

    // ---------------------------------------------------------------- Windows

    [Fact]
    public void Windows_lists_igpu_dgpu_and_npu_of_different_vendors_and_skips_software_adapters()
    {
        var counters = Counters(
            (Nvidia, 42, [new("3d", 42), new("copy", 3)], 3_600_000_000, 90_000_000),
            (Amd, 7, [new("3d", 7), new("compute", 2)], 233_472, 524_288),
            (Npu, 15, [new("compute", 15)], 0, 520_503_296),
            (BasicRender, 0, [new("3d", 0)], 0, 0));
        var temperatures = new Dictionary<string, double?>(StringComparer.Ordinal) { [Nvidia] = 72.5, [Amd] = 76, [Npu] = null };
        var gpus = GpuCollector.MergeWindows([AmdAdapter, NvidiaAdapter, NpuAdapter, BasicRenderAdapter], counters, [], temperatures);

        Assert.Equal(["AMD Radeon(TM) 890M Graphics", "NVIDIA GeForce RTX 5080 Laptop GPU", "NPU Compute Accelerator Device"], gpus.Select(g => g.Name));
        Assert.Equal([GpuDeviceTypes.Integrated, GpuDeviceTypes.Discrete, GpuDeviceTypes.Npu], gpus.Select(g => g.DeviceType));
        Assert.Equal([GpuKinds.Gpu, GpuKinds.Gpu, GpuKinds.Npu], gpus.Select(g => g.Kind));
        Assert.Equal([GpuVendorCodes.Amd, GpuVendorCodes.Nvidia, GpuVendorCodes.Amd], gpus.Select(g => g.Vendor));
        Assert.Equal(["luid:" + Amd, "luid:" + Nvidia, "luid:" + Npu], gpus.Select(g => g.Id));
        Assert.All(gpus, g => Assert.True(g.HasUtilization));
        // Task Manager's value: the busiest engine of each adapter.
        Assert.Equal([7.0, 42.0, 15.0], gpus.Select(g => g.UtilizationPercent!.Value));
        Assert.Equal("dxcore+pdh+kmt", gpus[0].Source);
        Assert.Equal(76, gpus[0].TemperatureCelsius);
        Assert.Equal(302_563_328, gpus[0].MemoryTotalBytes);
        Assert.Equal(524_288, gpus[0].SharedMemoryUsedBytes);
        Assert.Equal(16_706_361_344, gpus[0].SharedMemoryTotalBytes);
        Assert.Equal("32.0.13062.3005", gpus[0].DriverVersion);
        // The NPU has no memory of its own: no dedicated figure, only shared memory.
        Assert.Null(gpus[2].MemoryUsedBytes);
        Assert.Null(gpus[2].MemoryTotalBytes);
        Assert.Equal(520_503_296, gpus[2].SharedMemoryUsedBytes);
        // The busiest GPU of the snapshot ignores NPUs.
        var snapshot = Snapshot(gpus);
        Assert.Equal(42, snapshot.GpuUtilizationPercent);
    }

    [Fact]
    public void Windows_adapters_without_counters_are_listed_without_utilization()
    {
        var gpus = GpuCollector.MergeWindows([AmdAdapter, NvidiaAdapter], null, [], NoTemperatures);
        Assert.Equal(2, gpus.Count);
        Assert.All(gpus, g => Assert.False(g.HasUtilization));
        Assert.All(gpus, g => Assert.Null(g.UtilizationPercent));
        Assert.All(gpus, g => Assert.Equal("dxcore", g.Source));
        // An adapter the counters do not cover (old WDDM 1.x driver) while others are covered.
        var partial = GpuCollector.MergeWindows([AmdAdapter, NvidiaAdapter], Counters((Nvidia, 5, [new("3d", 5)], 1, 1)), [], NoTemperatures);
        Assert.False(partial[0].HasUtilization);
        Assert.True(partial[1].HasUtilization);
    }

    [Fact]
    public void Windows_first_sample_has_no_rates_and_an_idle_adapter_reads_zero_afterwards()
    {
        // First collection: rate counters have no valid values yet (no engines anywhere): utilization unknown, not 0.
        var warmup = GpuCollector.MergeWindows([AmdAdapter, NvidiaAdapter], Counters((Amd, null, [], 233_472, 524_288), (Nvidia, null, [], 1, 1)), [], NoTemperatures);
        Assert.All(warmup, g => Assert.Null(g.UtilizationPercent));
        Assert.All(warmup, g => Assert.True(g.HasUtilization));
        // Later: no process uses the iGPU (no engine instances), the dGPU is busy: the iGPU is idle at 0 %.
        var later = GpuCollector.MergeWindows([AmdAdapter, NvidiaAdapter], Counters((Amd, null, [], 233_472, 524_288), (Nvidia, 30, [new("3d", 30)], 1, 1)), [], NoTemperatures);
        Assert.Equal(0, later[0].UtilizationPercent);
        Assert.Equal(30, later[1].UtilizationPercent);
    }

    [Fact]
    public void Windows_nvidia_from_nvml_and_dxcore_is_one_device_matched_by_pci_address()
    {
        var nvml = new NvidiaDevice("NVIDIA GeForce RTX 5080 Laptop GPU", "7b95b3936e068fbc27dd9fc1446c2fa9", "0000:64:00.0", 99, 3_000_000_000, 17_094_934_528, 70, 19.4);
        var gpus = GpuCollector.MergeWindows([AmdAdapter, NvidiaAdapter], Counters((Nvidia, 12, [new("3d", 12)], 3_600_000_000, 1), (Amd, 1, [new("3d", 1)], 1, 1)),
            [nvml], new Dictionary<string, double?>(StringComparer.Ordinal) { [Nvidia] = 72.5 });
        Assert.Equal(2, gpus.Count);
        var nvidia = Assert.Single(gpus, g => g.Vendor == GpuVendorCodes.Nvidia);
        Assert.Equal("dxcore+pdh+kmt+nvml", nvidia.Source);
        // Utilization and memory stay Task Manager's (counters, DXCore); power and the UUID come from NVML, the temperature from Windows.
        Assert.Equal(12, nvidia.UtilizationPercent);
        Assert.Equal(16_780_361_728, nvidia.MemoryTotalBytes);
        Assert.Equal(3_600_000_000, nvidia.MemoryUsedBytes);
        Assert.Equal(72.5, nvidia.TemperatureCelsius);
        Assert.Equal(19.4, nvidia.PowerWatts);
        Assert.Equal("7b95b3936e068fbc27dd9fc1446c2fa9", nvidia.Uuid);
    }

    [Fact]
    public void Windows_two_identical_nvidia_cards_get_their_own_nvml_figures_and_are_never_listed_twice()
    {
        var first = NvidiaAdapter with { Luid = "0x0_0x1", Name = "NVIDIA RTX A4000", PciAddress = "0000:01:00.0" };
        var second = NvidiaAdapter with { Luid = "0x0_0x2", Name = "NVIDIA RTX A4000", PciAddress = "0000:02:00.0" };
        NvidiaDevice Device(string pci, double power) => new("NVIDIA RTX A4000", null, pci, 0, 1, 2, 50, power);
        var gpus = GpuCollector.MergeWindows([first, second], [], [Device("0000:02:00.0", 20), Device("0000:01:00.0", 10)], NoTemperatures);
        Assert.Equal([10.0, 20.0], gpus.Select(g => g.PowerWatts!.Value));

        // Without PCI addresses and with equal names the devices cannot be told apart: no figures are mixed up and nothing is added.
        var unknown = GpuCollector.MergeWindows([first with { PciAddress = null }, second with { PciAddress = null }], [], [Device(null!, 10), Device(null!, 20)], NoTemperatures);
        Assert.Equal(2, unknown.Count);
        Assert.All(unknown, g => Assert.Null(g.PowerWatts));

        // A unique name matches without a PCI address.
        var named = GpuCollector.MergeWindows([NvidiaAdapter with { PciAddress = null }], [], [new NvidiaDevice("NVIDIA GeForce RTX 5080 Laptop GPU", null, null, 5, 1, 2, 60, 15)], NoTemperatures);
        Assert.Equal("dxcore+nvml", Assert.Single(named).Source);

        // A GPU only the driver library knows (TCC compute mode, no display adapter) is added once.
        var tcc = GpuCollector.MergeWindows([AmdAdapter], [], [new NvidiaDevice("NVIDIA A100", "abc", "0000:81:00.0", 55, 1, 2, 40, 250)], NoTemperatures);
        Assert.Equal(["AMD Radeon(TM) 890M Graphics", "NVIDIA A100"], tcc.Select(g => g.Name));
        Assert.Equal("nvml", tcc[1].Source);
        Assert.Equal("pci:0000:81:00.0", tcc[1].Id);
        Assert.Equal(55, tcc[1].UtilizationPercent);
    }

    [Fact]
    public void Windows_npu_only_and_no_gpu_at_all()
    {
        var npuOnly = GpuCollector.MergeWindows([NpuAdapter, BasicRenderAdapter], Counters((Npu, 80, [new("compute", 80)], 0, 1)), [], NoTemperatures);
        var npu = Assert.Single(npuOnly);
        Assert.Equal(GpuKinds.Npu, npu.Kind);
        Assert.Equal(80, npu.UtilizationPercent);
        Assert.Null(Snapshot(npuOnly).GpuUtilizationPercent);

        Assert.Empty(GpuCollector.MergeWindows([BasicRenderAdapter], [], [], NoTemperatures));
        var collector = new GpuCollector(new SystemMonitorOptions(), new GpuSources { Platform = "windows", WindowsAdapters = new FakeAdapters([]), WindowsCounters = () => [] });
        var (none, status) = collector.Sample(Stopwatch.GetTimestamp());
        Assert.Empty(none);
        Assert.Equal("available", status);
    }

    [Fact]
    public void Windows_collector_resolves_adapters_only_the_counters_know_and_keeps_devices_when_counters_fail()
    {
        // The inventory misses the NPU (older Windows without the NPU hardware type); the LUID lookup finds it.
        var adapters = new FakeAdapters([AmdAdapter, NvidiaAdapter]) { Extra = { [Npu] = NpuAdapter } };
        List<WindowsGpu.Adapter>? counters = Counters((Amd, 1, [new("3d", 1)], 1, 1), (Nvidia, 2, [new("3d", 2)], 1, 1), (Npu, 3, [new("compute", 3)], 0, 1));
        var collector = new GpuCollector(new SystemMonitorOptions { AdapterQueryIntervalSeconds = 1 },
            new GpuSources { Platform = "windows", WindowsAdapters = adapters, WindowsCounters = () => counters ?? throw new InvalidOperationException("PDH failed") });
        var (gpus, _) = collector.Sample(Stopwatch.GetTimestamp());
        Assert.Equal(["AMD Radeon(TM) 890M Graphics", "NVIDIA GeForce RTX 5080 Laptop GPU", "NPU Compute Accelerator Device"], gpus.Select(g => g.Name));
        Assert.Equal(66, gpus[0].TemperatureCelsius);
        Assert.Equal(1, adapters.LookUps);

        // The counters fail on a later sample: every device stays, without utilization (never only the NVIDIA one).
        counters = null;
        var (after, _) = collector.Sample(Stopwatch.GetTimestamp());
        Assert.Equal(3, after.Count);
        Assert.All(after, g => Assert.False(g.HasUtilization));
    }

    // ---------------------------------------------------------------- Linux

    [Fact]
    public void Linux_reads_amd_apu_intel_npu_and_nvidia_through_nvml_without_duplicates()
    {
        // amdgpu APU (no mem_busy_percent): device-wide busy share, VRAM carve-out, GTT, hwmon.
        Card("card0", "amdgpu", "0000:c4:00.0", "1002:150E", files: new()
        {
            ["gpu_busy_percent"] = "37", ["mem_info_vram_used"] = "268435456", ["mem_info_vram_total"] = "536870912",
            ["mem_info_gtt_used"] = "1073741824", ["mem_info_gtt_total"] = "8589934592", ["hwmon/hwmon3/temp1_input"] = "51000",
            ["hwmon/hwmon3/power1_average"] = "12500000",
        });
        // NVIDIA proprietary driver: sysfs has no figures; NVML has them (matched by PCI address).
        Card("card1", "nvidia", "0000:01:00.0", "10DE:2C59");
        // A connector entry and a firmware framebuffer are not GPUs.
        Directory.CreateDirectory(Path.Combine(root, "sys/class/drm/card1-HDMI-A-1"));
        Card("card2", "simpledrm", null, null);
        // AMD XDNA NPU (no utilization interface) and Intel NPU (busy time).
        Accel("accel0", "amdxdna", "0000:c5:00.1", "1022:17F0", new());
        Accel("accel1", "intel_vpu", "0000:00:0b.0", "8086:7D1D", new() { ["npu_busy_time_us"] = "1000000", ["npu_memory_utilization"] = "4096" });
        File.WriteAllLines(Directory.CreateDirectory(Path.Combine(root, "usr/share/hwdata")).FullName + "/pci.ids",
        [
            "# pci.ids", "1002  Advanced Micro Devices, Inc. [AMD/ATI]", "\t150e  Strix [Radeon 880M / 890M]", "\t\t1043 39c8  sub", "10de  NVIDIA Corporation",
            "\t2c59  GB203M [GeForce RTX 5080 Max-Q / Mobile]", "8086  Intel Corporation", "\t7d1d  Meteor Lake NPU",
        ]);
        var nvml = new FakeNvidia(new NvidiaDevice("NVIDIA GeForce RTX 5080 Laptop GPU", "uuid1", "0000:01:00.0", 64, 2_000_000_000, 17_094_934_528, 61, 40.2));
        var collector = new GpuCollector(new SystemMonitorOptions(), new GpuSources { Platform = "linux", Linux = new LinuxGpus(root), Nvidia = nvml });
        var t0 = Stopwatch.GetTimestamp();
        collector.Sample(t0);
        File.WriteAllText(Path.Combine(root, "sys/class/accel/accel1/device/npu_busy_time_us"), "1250000");
        var (gpus, status) = collector.Sample(t0 + Stopwatch.Frequency);

        Assert.Equal("available", status);
        Assert.Equal(["AMD Radeon 880M / 890M", "NVIDIA GeForce RTX 5080 Laptop GPU", "AMD (accel0)", "Intel Meteor Lake NPU"], gpus.Select(g => g.Name));
        var amd = gpus[0];
        Assert.Equal(GpuDeviceTypes.Integrated, amd.DeviceType);
        Assert.Equal(37, amd.UtilizationPercent);
        Assert.Equal(268_435_456, amd.MemoryUsedBytes);
        Assert.Equal(1_073_741_824, amd.SharedMemoryUsedBytes);
        Assert.Equal(51, amd.TemperatureCelsius);
        Assert.Equal(12.5, amd.PowerWatts);
        Assert.Equal("pci:0000:c4:00.0", amd.Id);
        var nvidia = gpus[1];
        Assert.Equal("sysfs+nvml", nvidia.Source);
        Assert.Equal(GpuDeviceTypes.Discrete, nvidia.DeviceType);
        Assert.Equal(64, nvidia.UtilizationPercent);
        Assert.Equal(17_094_934_528, nvidia.MemoryTotalBytes);
        Assert.True(nvidia.HasUtilization);
        Assert.False(gpus[2].HasUtilization);
        Assert.Equal(GpuKinds.Npu, gpus[2].Kind);
        Assert.Equal(GpuVendorCodes.Amd, gpus[2].Vendor);
        // 250 ms busy in one second.
        Assert.Equal(25, gpus[3].UtilizationPercent);
        Assert.Equal(GpuVendorCodes.Intel, gpus[3].Vendor);
    }

    [Fact]
    public void Linux_intel_gpu_gets_the_busiest_engine_from_fdinfo_client_times()
    {
        Card("card0", "i915", "0000:00:02.0", "8086:7D55");
        // Two clients of the iGPU (one shared by two processes) and one of another device.
        Client(100, 4, "i915", "0000:00:02.0", "7", "drm-engine-render: 1000000000 ns", "drm-engine-video: 0 ns", "drm-engine-capacity-video: 2");
        Client(101, 5, "i915", "0000:00:02.0", "7", "drm-engine-render: 1000000000 ns", "drm-engine-video: 0 ns", "drm-engine-capacity-video: 2");
        Client(102, 3, "i915", "0000:00:02.0", "9", "drm-engine-render: 0 ns", "drm-engine-copy: 0 ns");
        var linux = new LinuxGpus(root);
        var t0 = Stopwatch.GetTimestamp();
        var first = Assert.Single(linux.Read(t0));
        Assert.True(first.HasUtilization);
        Assert.Null(first.UtilizationPercent); // the first sample has no rates
        Assert.Equal(GpuDeviceTypes.Integrated, first.DeviceType);

        Client(100, 4, "i915", "0000:00:02.0", "7", "drm-engine-render: 1400000000 ns", "drm-engine-video: 600000000 ns", "drm-engine-capacity-video: 2");
        Client(101, 5, "i915", "0000:00:02.0", "7", "drm-engine-render: 1400000000 ns", "drm-engine-video: 600000000 ns", "drm-engine-capacity-video: 2");
        Client(102, 3, "i915", "0000:00:02.0", "9", "drm-engine-render: 200000000 ns", "drm-engine-copy: 100000000 ns");
        var gpu = Assert.Single(linux.Read(t0 + Stopwatch.Frequency));
        Assert.Equal("sysfs+fdinfo", gpu.Source);
        // render: client 7 0.4 s + client 9 0.2 s = 60 %; video: 0.6 s over 2 engines = 30 %; copy 10 %.
        Assert.Equal(60, gpu.UtilizationPercent);
        Assert.Equal([new GpuEngineMetrics("3d", 60), new GpuEngineMetrics("copy", 10), new GpuEngineMetrics("video-decode", 30)], gpu.Engines);
    }

    [Fact]
    public void Linux_npu_only_unknown_vendors_and_types_are_listed_without_guessing()
    {
        // A server with only an NPU (Qualcomm Cloud AI on PCI, no DRM card).
        Accel("accel0", "qaic", "0000:41:00.0", "17CB:A100", new());
        var npu = Assert.Single(new LinuxGpus(root).Read(Stopwatch.GetTimestamp()));
        Assert.Equal(GpuKinds.Npu, npu.Kind);
        Assert.Equal(GpuVendorCodes.Qualcomm, npu.Vendor);
        Assert.False(npu.HasUtilization);

        // An unknown vendor and driver on PCI: listed, vendor "other", type unknown (nothing is guessed).
        Card("card0", "mystery_gpu", "0000:05:00.0", "1AB8:0001");
        // amdgpu without the attributes that tell an APU from a dGPU (no busy share): unknown.
        Card("card1", "amdgpu", "0000:06:00.0", "1002:73BF");
        // amdgpu with VRAM chips of its own: discrete. Old radeon and nouveau: unknown.
        Card("card2", "amdgpu", "0000:07:00.0", "1002:744C", files: new() { ["gpu_busy_percent"] = "3", ["mem_info_vram_vendor"] = "samsung", ["mem_busy_percent"] = "1" });
        Card("card3", "radeon", "0000:08:00.0", "1002:9830");
        Card("card4", "nouveau", "0000:09:00.0", "10DE:1C82");
        // A GPU of a system on chip (no PCI address): integrated.
        Card("card5", "panthor", null, null);
        var gpus = new LinuxGpus(root).Read(Stopwatch.GetTimestamp()).Where(g => g.Kind == GpuKinds.Gpu).ToList();
        Assert.Equal(6, gpus.Count);
        Assert.Equal(GpuVendorCodes.Other, gpus[0].Vendor);
        Assert.Equal(0x1AB8, gpus[0].VendorId);
        Assert.Equal(
            [GpuDeviceTypes.Unknown, GpuDeviceTypes.Unknown, GpuDeviceTypes.Discrete, GpuDeviceTypes.Unknown, GpuDeviceTypes.Unknown, GpuDeviceTypes.Integrated],
            gpus.Select(g => g.DeviceType));
        Assert.Equal("drm:card5", gpus[5].Id);
        Assert.Equal(GpuVendorCodes.Arm, gpus[5].Vendor);
    }

    [Fact]
    public void Windows_unknown_vendor_and_unknown_type_are_listed_as_such()
    {
        var unknown = new WindowsAdapterInfo("0x00000000_0x00099999", "Moore Threads MTT S80", 0x1ED5, 0x0101, "1.0.0.0", 16L << 30, 8L << 30, Integrated: null);
        var gpu = Assert.Single(GpuCollector.MergeWindows([unknown], Counters(("0x00000000_0x00099999", 9, [new("3d", 9)], 1, 1)), [], NoTemperatures));
        Assert.Equal(GpuVendorCodes.Other, gpu.Vendor);
        Assert.Equal(GpuDeviceTypes.Unknown, gpu.DeviceType);
        Assert.Equal(9, gpu.UtilizationPercent);
    }

    [Fact]
    public void Linux_xe_cycles_and_no_gpu_at_all()
    {
        var before = new Dictionary<(string, string, string), (double, double)> { [("0000:03:00.0", "1", "rcs")] = (1000, 10_000) };
        var after = new Dictionary<(string, string, string), (double, double)> { [("0000:03:00.0", "1", "rcs")] = (6000, 20_000) };
        var rates = DrmClients.Rates(before, after, new(), 1);
        Assert.Equal(50, Assert.Single(rates["0000:03:00.0"]).Percent);

        Directory.CreateDirectory(root);
        var collector = new GpuCollector(new SystemMonitorOptions(), new GpuSources { Platform = "linux", Linux = new LinuxGpus(root) });
        var (gpus, status) = collector.Sample(Stopwatch.GetTimestamp());
        Assert.Empty(gpus);
        Assert.Equal("available", status);
        Assert.Equal("GPU metrics are disabled.", new GpuCollector(new SystemMonitorOptions { CollectGpu = false }, new GpuSources { Platform = "linux" }).Sample(0).Status);
    }

    [Fact]
    public void Linux_nvml_without_sysfs_lists_the_gpu_once()
    {
        // Containers with the NVIDIA runtime often have no /sys/class/drm: NVML alone.
        Directory.CreateDirectory(root);
        var collector = new GpuCollector(new SystemMonitorOptions(), new GpuSources
        {
            Platform = "linux", Linux = new LinuxGpus(root), Nvidia = new FakeNvidia(new NvidiaDevice("NVIDIA L4", "u", "0000:00:03.0", 10, 1, 2, 40, 30)),
        });
        var gpu = Assert.Single(collector.Sample(Stopwatch.GetTimestamp()).Gpus);
        Assert.Equal("nvml", gpu.Source);
        Assert.Equal("pci:0000:00:03.0", gpu.Id);
    }

    [Theory]
    [InlineData("00000000:01:00.0", "0000:01:00.0")]
    [InlineData("0000:C4:00.0", "0000:c4:00.0")]
    [InlineData("garbage", null)]
    [InlineData(null, null)]
    public void Nvml_bus_ids_become_pci_addresses(string? busId, string? expected) => Assert.Equal(expected, Nvml.NormalizePciBusId(busId));

    [Fact]
    public void Pci_ids_lookup_takes_the_bracketed_short_names()
    {
        string[] lines = ["1002  Advanced Micro Devices, Inc. [AMD/ATI]", "\t150e  Strix [Radeon 880M / 890M]", "\t1681  Rembrandt [Radeon 680M]", "1022  Advanced Micro Devices, Inc. [AMD]"];
        Assert.Equal("AMD Radeon 680M", LinuxGpus.LookupPciIds(lines, 0x1002, 0x1681));
        Assert.Null(LinuxGpus.LookupPciIds(lines, 0x1002, 0x9999));
        Assert.Equal("NVIDIA AD104 GeForce RTX 4070", LinuxGpus.LookupPciIds(["10de  NVIDIA Corporation", "\t2786  AD104 GeForce RTX 4070"], 0x10DE, 0x2786));
    }

    // ---------------------------------------------------------------- macOS

    [Fact]
    public void Mac_maps_apple_silicon_and_discrete_amd_accelerators()
    {
        var mac = new FakeMac(
            new MacAccelerator("100000a2b", "Apple M3 Pro", null, "AGXAcceleratorG15X", new Dictionary<string, long>
            {
                ["Device Utilization %"] = 34, ["Renderer Utilization %"] = 30, ["Tiler Utilization %"] = 12, ["In use system memory"] = 1_500_000_000,
            }),
            new MacAccelerator("100000c00", "AMD Radeon Pro 5500M", 0x1002, "AMDRadeonX6000_AMDNavi14GraphicsAccelerator",
                new Dictionary<string, long> { ["Device Utilization %"] = 5, ["vramUsedBytes"] = 1_000_000_000, ["vramFreeBytes"] = 3_000_000_000 }),
            new MacAccelerator("100000d00", null, 0x8086, "IntelAccelerator", new Dictionary<string, long>()));
        var (gpus, status) = new GpuCollector(new SystemMonitorOptions(), new GpuSources { Platform = "macos", Mac = mac }).Sample(0);
        Assert.Equal("available", status);
        Assert.Equal(["Apple M3 Pro", "AMD Radeon Pro 5500M", "IntelAccelerator"], gpus.Select(g => g.Name));
        Assert.Equal([GpuDeviceTypes.Integrated, GpuDeviceTypes.Discrete, GpuDeviceTypes.Integrated], gpus.Select(g => g.DeviceType));
        Assert.Equal([GpuVendorCodes.Apple, GpuVendorCodes.Amd, GpuVendorCodes.Intel], gpus.Select(g => g.Vendor));
        Assert.Equal(34, gpus[0].UtilizationPercent);
        Assert.Equal([new GpuEngineMetrics("3d", 30), new GpuEngineMetrics("other", 12)], gpus[0].Engines);
        Assert.Equal(1_500_000_000, gpus[0].SharedMemoryUsedBytes);
        Assert.Equal(4_000_000_000, gpus[1].MemoryTotalBytes);
        Assert.False(gpus[2].HasUtilization);
        Assert.Equal("iokit:100000a2b", gpus[0].Id);
    }

    // ---------------------------------------------------------------- shared

    [Theory]
    [InlineData(0x10DE, null, null, GpuVendorCodes.Nvidia)]
    [InlineData(0x1022, null, null, GpuVendorCodes.Amd)]
    [InlineData(0x4D4F4351, null, null, GpuVendorCodes.Qualcomm)]
    [InlineData(null, null, "intel_vpu", GpuVendorCodes.Intel)]
    [InlineData(null, null, "panthor", GpuVendorCodes.Arm)]
    [InlineData(null, "Snapdragon X Elite - X1E80100 - Qualcomm Adreno", null, GpuVendorCodes.Qualcomm)]
    [InlineData(null, "Something", null, GpuVendorCodes.Other)]
    public void Vendors_come_from_the_pci_id_the_driver_or_the_name(int? vendorId, string? name, string? driver, string expected) =>
        Assert.Equal(expected, GpuVendorCodes.Of(vendorId, name, driver));

    [Fact]
    public void Windows_ids_and_driver_versions_are_read_like_windows_shows_them()
    {
        Assert.Equal(0x2e416, WindowsGpu.ParseLuid("0x00000000_0x0002e416"));
        Assert.Equal((1L << 32) | 5, WindowsGpu.ParseLuid("0x00000001_0x00000005"));
        Assert.Null(WindowsGpu.ParseLuid("pid_1"));
        Assert.Equal("32.0.15.9184", WindowsGpu.DriverVersionText((32UL << 48) | (0UL << 32) | (15UL << 16) | 9184));
        Assert.Null(WindowsGpu.DriverVersionText(0));
    }

    [Fact]
    public void Utilization_source_averages_each_device_over_the_window()
    {
        GpuMetrics Gpu(string id, double? value) => new() { Id = id, Name = id, Source = "test", UtilizationPercent = value };
        var samples = new[]
        {
            Snapshot([Gpu("a", 80), Gpu("b", null)]),
            Snapshot([Gpu("a", 90), Gpu("b", 10)]),
            Snapshot([Gpu("a", 100)]),
        };
        var average = ResourceMonitorGpuSource.Average(samples);
        Assert.Equal(90, average["a"]);
        Assert.Equal(10, average["b"]);
        Assert.Equal(GpuUtilizationReading.None.Devices, new GpuUtilizationReading(null, [], "x").Devices);
        Assert.Equal("a", new GpuUtilizationReading(DateTimeOffset.UtcNow, samples[0].Gpus, "available").Device("a")!.Id);
    }

    [Fact]
    public void Usage_counts_each_device_class_once_per_process_with_allow_listed_keys()
    {
        Assert.Equal(42, GpuUsage.Names.Count());
        Assert.All(GpuUsage.Names, name => Assert.True(ContextIndex.Core.Usage.FeatureUsageKeys.IsAllowed("feature:" + name), name));
        var counters = new ContextIndex.Core.Usage.FeatureUsageCounters { Enabled = true };
        var counted = new HashSet<string>(StringComparer.Ordinal);
        var snapshot = Snapshot(GpuCollector.MergeWindows([AmdAdapter, NvidiaAdapter, NpuAdapter], null, [], NoTemperatures)) with { Platform = "windows" };
        GpuUsage.Count(counters, snapshot, counted);
        GpuUsage.Count(counters, snapshot, counted);
        var counts = counters.Drain();
        Assert.Equal(1, counts["feature:monitoring.gpu.integrated.amd"]);
        Assert.Equal(1, counts["feature:monitoring.gpu.discrete.nvidia"]);
        Assert.Equal(1, counts["feature:monitoring.gpu.npu.amd"]);
        // No counters: no utilization for all three.
        Assert.Equal(3, counts["feature:monitoring.gpu.no-utilization.windows"]);
    }

    // ---------------------------------------------------------------- helpers

    private static ResourceSnapshot Snapshot(IReadOnlyList<GpuMetrics> gpus) => new()
    {
        Platform = "test", Architecture = "x64", OperatingSystem = "test", Runtime = "test", Cpu = new CpuMetrics(), Memory = new MemoryMetrics(),
        Process = new ProcessMetrics(), Gpus = gpus,
    };

    private void Card(string name, string driver, string? pci, string? pciId, Dictionary<string, string>? files = null)
    {
        var device = Directory.CreateDirectory(Path.Combine(root, "sys/class/drm", name, "device")).FullName;
        var uevent = new List<string> { "DRIVER=" + driver };
        if (pci is not null) uevent.Add("PCI_SLOT_NAME=" + pci);
        if (pciId is not null) uevent.Add("PCI_ID=" + pciId);
        File.WriteAllLines(Path.Combine(device, "uevent"), uevent);
        foreach (var (file, content) in files ?? new())
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(device, file))!);
            File.WriteAllText(Path.Combine(device, file), content);
        }
    }

    private void Accel(string name, string driver, string pci, string pciId, Dictionary<string, string> files)
    {
        var device = Directory.CreateDirectory(Path.Combine(root, "sys/class/accel", name, "device")).FullName;
        File.WriteAllLines(Path.Combine(device, "uevent"), ["DRIVER=" + driver, "PCI_SLOT_NAME=" + pci, "PCI_ID=" + pciId]);
        foreach (var (file, content) in files) File.WriteAllText(Path.Combine(device, file), content);
    }

    private void Client(int pid, int fd, string driver, string pdev, string clientId, params string[] lines)
    {
        var process = Path.Combine(root, "proc", pid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(Path.Combine(process, "fd"));
        Directory.CreateDirectory(Path.Combine(process, "fdinfo"));
        File.WriteAllText(Path.Combine(process, "fd", fd.ToString(System.Globalization.CultureInfo.InvariantCulture)), "");
        File.WriteAllLines(Path.Combine(process, "fdinfo", fd.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ["pos:\t0", "drm-driver:\t" + driver, "drm-pdev:\t" + pdev, "drm-client-id:\t" + clientId, .. lines]);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
        catch (IOException) { }
    }

    // ---------------------------------------------------------------- Per-device history (System monitor charts over stored ranges)

    [Fact]
    public void Device_history_keys_survive_a_reboot_and_keep_identical_devices_apart()
    {
        GpuMetrics Device(string id, string name, string? pci = null, string? uuid = null, string kind = GpuKinds.Gpu) =>
            new() { Id = id, Name = name, Source = "test", Kind = kind, Vendor = GpuVendorCodes.Nvidia, PciAddress = pci, Uuid = uuid };
        var before = GpuDeviceHistory.Keys(
        [
            Device("luid:0x0_0x1", "NVIDIA RTX A4000", pci: "0000:01:00.0"), Device("luid:0x0_0x2", "NVIDIA RTX A4000", pci: "0000:02:00.0"),
            Device("luid:0x0_0x3", "Twin"), Device("luid:0x0_0x4", "Twin"), Device("uuid:abc", "NVIDIA L4", uuid: "ABC"), Device("accel:accel0", "NPU", kind: GpuKinds.Npu),
        ]);
        // After a reboot the Windows LUIDs are new: the keys stay (PCI address, UUID, position among identical devices, Linux name).
        var after = GpuDeviceHistory.Keys(
        [
            Device("luid:0x9_0x1", "NVIDIA RTX A4000", pci: "0000:01:00.0"), Device("luid:0x9_0x2", "NVIDIA RTX A4000", pci: "0000:02:00.0"),
            Device("luid:0x9_0x3", "Twin"), Device("luid:0x9_0x4", "Twin"), Device("uuid:abc", "NVIDIA L4", uuid: "abc"), Device("accel:accel0", "NPU", kind: GpuKinds.Npu),
        ]);
        Assert.Equal(before.Values, after.Values);
        Assert.Equal(6, before.Values.Distinct().Count());
        Assert.All(before.Values, key => Assert.Matches("^[0-9a-f]{12}$", key));
        // Never the name or the address in clear text.
        Assert.All(before.Values, key => Assert.DoesNotContain("0000", key, StringComparison.Ordinal));
        var metric = GpuDeviceHistory.Utilization(before["luid:0x0_0x1"]);
        Assert.True(GpuDeviceHistory.IsDeviceMetric(metric));
        Assert.True(GpuDeviceHistory.IsDeviceMetric(GpuDeviceHistory.Memory(before["luid:0x0_0x1"])));
        Assert.True(metric.Length <= 64, "The metric name must fit the 64-character column.");
        Assert.False(GpuDeviceHistory.IsDeviceMetric("gpu.device.ABC.utilization_percent"));
        Assert.False(GpuDeviceHistory.IsDeviceMetric("gpu.device.0123456789ab.temperature"));
    }

    [Fact]
    public void The_memory_figure_is_dedicated_for_discrete_gpus_and_shared_for_integrated_gpus_and_npus()
    {
        var discrete = new GpuMetrics { Name = "d", Source = "t", DeviceType = GpuDeviceTypes.Discrete, MemoryUsedBytes = 4L << 30, MemoryTotalBytes = 16L << 30,
            SharedMemoryUsedBytes = 1L << 30, SharedMemoryTotalBytes = 8L << 30 };
        Assert.Equal((25.0, 4L << 30, 16L << 30, false), GpuDeviceHistory.MemoryFigure(discrete));
        var integrated = discrete with { DeviceType = GpuDeviceTypes.Integrated, MemoryUsedBytes = 233_472, MemoryTotalBytes = 302_563_328 };
        Assert.Equal((12.5, 1L << 30, 8L << 30, true), GpuDeviceHistory.MemoryFigure(integrated));
        // Only the other figure is reported: that one; neither has a size: none.
        Assert.Equal(true, GpuDeviceHistory.MemoryFigure(discrete with { MemoryTotalBytes = null })?.Shared);
        Assert.Equal(false, GpuDeviceHistory.MemoryFigure(integrated with { SharedMemoryTotalBytes = null })?.Shared);
        Assert.Null(GpuDeviceHistory.MemoryFigure(new GpuMetrics { Name = "n", Source = "t", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu, SharedMemoryUsedBytes = 1 }));
    }

    private sealed class FakeAdapters(IReadOnlyList<WindowsAdapterInfo> adapters) : IWindowsAdapters
    {
        public Dictionary<string, WindowsAdapterInfo> Extra { get; } = new(StringComparer.Ordinal);
        public int LookUps { get; private set; }

        public IReadOnlyList<WindowsAdapterInfo> Enumerate() => adapters;

        public WindowsAdapterInfo? ByLuid(string luid)
        {
            LookUps++;
            return Extra.GetValueOrDefault(luid);
        }

        public double? TemperatureCelsius(string luid) => luid == Amd ? 66 : null;
    }

    private sealed class FakeNvidia(params NvidiaDevice[] devices) : INvidiaLibrary
    {
        public IReadOnlyList<NvidiaDevice> Sample() => devices;
    }

    private sealed class FakeMac(params MacAccelerator[] accelerators) : IMacAccelerators
    {
        public IReadOnlyList<MacAccelerator> Read() => accelerators;
    }
}
