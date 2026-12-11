// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// NVIDIA GPUs on Linux beyond the DRM inventory, with faked probes (a fake root tree and a fake nvidia-smi): WSL 2 with an NVIDIA GPU
/// (<c>/dev/dxg</c>, the Windows driver's <c>libcuda.so</c> in <c>/usr/lib/wsl/lib</c>, nvidia-smi), native Linux with the NVIDIA kernel driver
/// (<c>/proc/driver/nvidia</c>), no GPU; the System monitor lists them once (never next to NVML's or a DRM card's), and the environment is counted.
/// </summary>
public sealed class LinuxGpuEnvironmentTests : IDisposable
{
    private const string Smi = "0, NVIDIA GeForce RTX 5080 Laptop GPU, GPU-5f2c0d1e-9a8b-7c6d-5e4f-3a2b1c0d9e8f, 00000000:01:00.0, 16303, 1203, 4, 591.84\n";
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-linuxgpu-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly List<(string Program, string Arguments)> runs = [];

    public void Dispose()
    {
        try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
        catch (IOException) { }
    }

    private void File(string relative, string content = "")
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
    }

    private LinuxGpuEnvironment Probe(string? smi) => new(Directory.CreateDirectory(root).FullName, (program, arguments) =>
    {
        runs.Add((program, arguments));
        return smi;
    });

    [Theory]
    [InlineData("1002", "150e", "amdgpu", "amd")]
    [InlineData("8086", "56a0", "xe", "intel")]
    [InlineData("10de", "2c59", "nvidia", "nvidia")]
    public void Native_DRM_cards_supply_the_store_inventory_before_monitoring(string vendor, string device, string driver, string expected)
    {
        this.File("sys/class/drm/card0/device/uevent", $"DRIVER={driver}\nPCI_ID={vendor}:{device}\nPCI_SLOT_NAME=0000:01:00.0\n");
        var card = Assert.Single(this.Probe(null).Cards());
        Assert.Equal(expected, card.Vendor);
        Assert.Equal("pci:0000:01:00.0", card.Id);
        Assert.Empty(this.runs);
    }

    [Fact]
    public void WSL_2_with_an_NVIDIA_GPU_is_found_through_dxg_libcuda_and_nvidia_smi()
    {
        File("dev/dxg");
        File("usr/lib/wsl/lib/libcuda.so.1");
        File("usr/lib/wsl/lib/nvidia-smi");
        File("proc/version", "Linux version 6.6.87.2-microsoft-standard-WSL2 (root@machine) #1 SMP PREEMPT_DYNAMIC");
        var report = Probe(Smi).Detect();
        Assert.Equal(GpuEnvironments.Wsl2, report.Environment);
        Assert.True(report.Wsl2);
        Assert.True(report.NvidiaDriver);
        Assert.Equal("591.84", report.DriverVersion);
        Assert.Equal("/usr/lib/wsl/lib/libcuda.so.1", report.CudaLibrary);
        Assert.Equal(["dxg", "libcuda", "nvidia-smi"], report.Sources);
        var gpu = Assert.Single(report.Nvidia);
        Assert.Equal(("NVIDIA GeForce RTX 5080 Laptop GPU", "5f2c0d1e9a8b7c6d5e4f3a2b1c0d9e8f", "0000:01:00.0", "nvidia-smi"), (gpu.Name, gpu.Uuid, gpu.PciAddress, gpu.Source));
        Assert.Equal((16303L << 20, 1203L << 20, 4.0), (gpu.MemoryTotalBytes!.Value, gpu.MemoryUsedBytes!.Value, gpu.UtilizationPercent!.Value));
        var (program, arguments) = Assert.Single(runs);
        Assert.EndsWith("nvidia-smi", program, StringComparison.Ordinal);
        Assert.Equal(LinuxGpuEnvironment.NvidiaSmiArguments, arguments);
        Assert.Equal("WSL 2", GpuEnvironments.DisplayName(report.Environment));

        // nvidia-smi does not answer (or is not asked): the Windows driver's CUDA library is there only with an NVIDIA GPU.
        var quiet = Probe(null).Detect();
        Assert.Equal(("NVIDIA GPU", "dxg"), (quiet.Nvidia.Single().Name, quiet.Nvidia.Single().Source));
        var noSmi = Probe(Smi).Detect(withNvidiaSmi: false);
        Assert.Equal("dxg", noSmi.Nvidia.Single().Source);
        Assert.Equal(2, runs.Count);
    }

    [Fact]
    public void WSL_2_without_an_NVIDIA_GPU_and_the_kernel_name_alone()
    {
        // An AMD or Intel GPU in Windows: /dev/dxg, but no NVIDIA driver library.
        File("dev/dxg");
        var amd = Probe(null).Detect();
        Assert.Equal(GpuEnvironments.Wsl2, amd.Environment);
        Assert.False(amd.NvidiaDriver);
        Assert.Empty(amd.Nvidia);
        Assert.Null(amd.CudaLibrary);

        // A WSL 2 kernel without the GPU device (GPU support off): still WSL 2.
        System.IO.File.Delete(Path.Combine(root, "dev/dxg"));
        File("proc/version", "Linux version 5.15.167.4-microsoft-standard-WSL2 (root@machine)");
        Assert.Equal(GpuEnvironments.Wsl2, Probe(null).Environment());
    }

    [Fact]
    public void Native_Linux_with_the_NVIDIA_kernel_driver_lists_its_GPUs_and_prefers_nvidia_smi()
    {
        File("proc/version", "Linux version 6.8.0-49-generic (buildd@lcy02) #49-Ubuntu SMP");
        File("proc/driver/nvidia/version", "NVRM version: NVIDIA UNIX Open Kernel Module for x86_64  580.95.05  Release Build  (dvs-builder@U16-I3-B03-4-3)  Tue Sep 23 2025\nGCC version:  gcc version 13.3.0");
        // The kernel names the folder by the PCI address (a colon is not allowed in a Windows file name: the test uses another name).
        File("proc/driver/nvidia/gpus/gpu0/information", "Model: \t\t NVIDIA GeForce RTX 4090\nIRQ:   \t\t 186\nGPU UUID: \t GPU-0a1b2c3d-4e5f-6a7b-8c9d-0e1f2a3b4c5d\nBus Location: \t 0000:01:00.0");
        File("usr/lib/x86_64-linux-gnu/libcuda.so.1");
        var procfs = Probe(null).Detect();
        Assert.Equal(GpuEnvironments.Native, procfs.Environment);
        Assert.Equal(("580.95.05", "/usr/lib/x86_64-linux-gnu/libcuda.so.1"), (procfs.DriverVersion, procfs.CudaLibrary));
        var gpu = Assert.Single(procfs.Nvidia);
        Assert.Equal(("NVIDIA GeForce RTX 4090", "0a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d", "0000:01:00.0", "procfs"), (gpu.Name, gpu.Uuid, gpu.PciAddress, gpu.Source));
        Assert.Equal(["libcuda", "procfs"], procfs.Sources);

        var smi = Probe("0, NVIDIA GeForce RTX 4090, GPU-0a1b2c3d-4e5f-6a7b-8c9d-0e1f2a3b4c5d, 00000000:01:00.0, 24564, [N/A], [Not Supported], 580.95.05").Detect();
        Assert.Equal("nvidia-smi", smi.Nvidia.Single().Source);
        Assert.Equal(24564L << 20, smi.Nvidia.Single().MemoryTotalBytes);
        Assert.Null(smi.Nvidia.Single().MemoryUsedBytes);
        Assert.Null(smi.Nvidia.Single().UtilizationPercent);
    }

    [Theory]
    [InlineData(true, false, false, true, "compute,utility", false, NvidiaVulkanDiagnostic.MissingGraphics)]
    [InlineData(false, true, false, true, null, true, NvidiaVulkanDiagnostic.MissingGraphics)]
    [InlineData(true, false, false, true, "", false, NvidiaVulkanDiagnostic.MissingGraphics)]
    [InlineData(false, true, false, true, "all", false, NvidiaVulkanDiagnostic.MissingContainerIcd)]
    [InlineData(true, false, false, true, "compute, utility, graphics", true, NvidiaVulkanDiagnostic.ContainerDriver)]
    [InlineData(true, false, false, false, "compute,utility", false, NvidiaVulkanDiagnostic.HostDriver)]
    [InlineData(false, false, false, true, "compute,utility", false, null)]
    [InlineData(true, true, true, true, "compute,utility", false, null)]
    public void Nvidia_Vulkan_hint_requires_host_evidence_and_a_missing_Vulkan_device(bool host, bool nvml,
        bool vulkan, bool container, string? capabilities, bool icd, string? reason)
    {
        Assert.Equal(reason, NvidiaVulkanDiagnostic.Diagnose(host, nvml, vulkan, container, capabilities, icd));
    }

    [Fact]
    public void Nvidia_ICD_can_be_in_either_loader_directory_and_an_explicit_manifest_takes_precedence()
    {
        this.File("usr/share/vulkan/icd.d/mesa.json", """{"ICD":{"library_path":"libvulkan_intel.so"}}""");
        Assert.False(NvidiaVulkanDiagnostic.HasNvidiaIcd(this.root, null));
        foreach (var directory in new[] { "etc/vulkan/icd.d", "usr/share/vulkan/icd.d" })
        {
            var relative = directory + "/vendor.json";
            this.File(relative, """{"ICD":{"library_path":"libGLX_nvidia.so.0"}}""");
            Assert.True(NvidiaVulkanDiagnostic.HasNvidiaIcd(this.root, null));
            Assert.False(NvidiaVulkanDiagnostic.HasNvidiaIcd(this.root, Path.Combine(this.root, "usr/share/vulkan/icd.d/mesa.json")));
            System.IO.File.Delete(Path.Combine(this.root, relative));
        }
    }

    [Fact]
    public void Nvidia_inventory_works_with_only_smi_or_procfs_gpu_information()
    {
        this.File("usr/bin/nvidia-smi");
        Assert.Equal("nvidia-smi", Assert.Single(this.Probe(Smi).Detect().Nvidia).Source);
        this.File("proc/driver/nvidia/gpus/gpu0/information", "Model: Tesla T4");
        Assert.Equal("Tesla T4", Assert.Single(this.Probe(null).Detect(false).Nvidia).Name);
    }

    [Fact]
    public void No_GPU_reports_nothing_and_starts_no_process()
    {
        File("proc/version", "Linux version 6.8.0-49-generic");
        var report = Probe(Smi).Detect();
        Assert.Equal(GpuEnvironments.Native, report.Environment);
        Assert.False(report.NvidiaDriver);
        Assert.Empty(report.Nvidia);
        Assert.Empty(report.Sources);
        Assert.Empty(runs);
        File(".dockerenv");
        Assert.Equal(GpuEnvironments.Container, Probe(null).Environment());
    }

    [Theory]
    [InlineData("NVRM version: NVIDIA UNIX x86_64 Kernel Module  550.54.14  Thu Feb 22 01:44:30 UTC 2024", "550.54.14")]
    [InlineData("NVRM version: NVIDIA UNIX Open Kernel Module for x86_64  580.95.05  Release Build", "580.95.05")]
    [InlineData("garbage", null)]
    public void Kernel_module_versions_are_read(string text, string? expected) => Assert.Equal(expected, LinuxGpuEnvironment.ModuleVersion(text));

    [Fact]
    public void The_collector_lists_the_GPU_only_nvidia_smi_found_once_and_only_without_NVML()
    {
        Directory.CreateDirectory(root);
        var gpu = new LinuxNvidiaGpu(0, "NVIDIA GeForce RTX 5080 Laptop GPU", "5f2c0d1e9a8b7c6d5e4f3a2b1c0d9e8f", "0000:01:00.0", 16303L << 20, 1203L << 20, 4, "591.84", "nvidia-smi");
        var report = new LinuxGpuReport(GpuEnvironments.Wsl2, true, "591.84", "/usr/lib/wsl/lib/libcuda.so.1", [gpu], ["dxg", "libcuda", "nvidia-smi"]);
        var asked = new List<bool>();
        var collector = new GpuCollector(new SystemMonitorOptions(), new GpuSources
        {
            Platform = "linux", Linux = new LinuxGpus(root), LinuxEnvironment = withSmi =>
            {
                asked.Add(withSmi);
                return report;
            },
        });
        var listed = Assert.Single(collector.Sample(Stopwatch.GetTimestamp()).Gpus);
        Assert.Equal(("pci:0000:01:00.0", "nvidia-smi", GpuVendorCodes.Nvidia, GpuDeviceTypes.Discrete), (listed.Id, listed.Source, listed.Vendor, listed.DeviceType));
        // Figures of a process started once a minute would be old: the size only, no utilization.
        Assert.False(listed.HasUtilization);
        Assert.Null(listed.UtilizationPercent);
        Assert.Equal(16303L << 20, listed.MemoryTotalBytes);
        Assert.Equal(GpuEnvironments.Wsl2, collector.Environment);
        collector.Sample(Stopwatch.GetTimestamp());
        Assert.Equal([true], asked); // cached for a minute

        // NVML reports the GPU (WSL 2 maps the Windows driver's libnvidia-ml.so.1 in): listed once, from NVML; nvidia-smi is not asked.
        asked.Clear();
        var withNvml = new GpuCollector(new SystemMonitorOptions(), new GpuSources
        {
            Platform = "linux", Linux = new LinuxGpus(root), Nvidia = new FakeNvidia(new NvidiaDevice(gpu.Name, gpu.Uuid, gpu.PciAddress, 7, 1, 2, 50, 20)),
            LinuxEnvironment = withSmi =>
            {
                asked.Add(withSmi);
                return report;
            },
        });
        var nvml = Assert.Single(withNvml.Sample(Stopwatch.GetTimestamp()).Gpus);
        Assert.Equal(("nvml", 7.0), (nvml.Source, nvml.UtilizationPercent!.Value));
        Assert.Equal([false], asked);
        Assert.Equal(GpuEnvironments.Wsl2, withNvml.Environment);
    }

    [Fact]
    public void Usage_counts_the_environment_once_and_each_GPU_only_a_fallback_found()
    {
        Assert.Equal(42, GpuUsage.Names.Count());
        Assert.All(GpuUsage.Names, name => Assert.True(ContextIndex.Core.Usage.FeatureUsageKeys.IsAllowed("feature:" + name), name));
        var counters = new ContextIndex.Core.Usage.FeatureUsageCounters { Enabled = true };
        var counted = new HashSet<string>(StringComparer.Ordinal);
        var gpu = GpuCollector.FromReport(new LinuxNvidiaGpu(0, "NVIDIA GPU", null, null, null, null, null, null, "dxg"));
        var snapshot = new ResourceSnapshot
        {
            Platform = "linux", Architecture = "x64", OperatingSystem = "test", Runtime = "test", Cpu = new CpuMetrics(), Memory = new MemoryMetrics(),
            Process = new ProcessMetrics(), Gpus = [gpu], GpuEnvironment = GpuEnvironments.Wsl2,
        };
        GpuUsage.Count(counters, snapshot, counted);
        GpuUsage.Count(counters, snapshot, counted);
        var counts = counters.Drain();
        Assert.Equal(1, counts["feature:monitoring.gpu.environment.wsl2"]);
        Assert.Equal(1, counts["feature:monitoring.gpu.nvidia-fallback.dxg"]);
        Assert.Equal(1, counts["feature:monitoring.gpu.discrete.nvidia"]);
        Assert.Equal(1, counts["feature:monitoring.gpu.no-utilization.linux"]);
        Assert.Equal("nvidia:0", gpu.Id);
    }

    private sealed class FakeNvidia(params NvidiaDevice[] devices) : INvidiaLibrary
    {
        public IReadOnlyList<NvidiaDevice> Sample() => devices;
    }
}
