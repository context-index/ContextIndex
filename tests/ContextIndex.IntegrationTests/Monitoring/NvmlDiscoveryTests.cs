// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// Finding NVIDIA GPUs on Linux without Vulkan: NVML first (a fake answer here), then <c>/proc/driver/nvidia</c> and nvidia-smi; a missing, failing
/// or hanging library never crashes or blocks (bounded time, a stuck question is not asked twice); WSL 2 by <c>/dev/dxg</c>, the kernel and the
/// Windows interop; NVML's GPUs are merged into the Vulkan list by PCI address (never twice) and a GPU only the driver lists says so.
/// </summary>
public sealed class NvmlDiscoveryTests : IDisposable
{
    private const string Uuid = "5f2c0d1e9a8b7c6d5e4f3a2b1c0d9e8f";
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-nvml-" + Guid.NewGuid().ToString("N")[..8]);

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

    private LinuxGpuEnvironment Environment(Func<NvmlAnswer?>? nvml, List<string>? smiRuns = null, string? smi = null) =>
        new(Directory.CreateDirectory(root).FullName, (program, _) =>
        {
            smiRuns?.Add(program);
            return smi;
        }, nvml ?? (() => null));

    private static LinuxNvidiaGpu Gpu(int index, string name, string? uuid, string? pci, long gb = 24, string? driver = "580.95.05", string source = "nvml") =>
        new(index, name, uuid, pci, gb << 30, 1L << 30, null, driver, source);

    [Fact]
    public void NVML_is_asked_first_and_replaces_procfs_and_nvidia_smi_so_no_process_is_started()
    {
        File("proc/driver/nvidia/version", "NVRM version: NVIDIA UNIX x86_64 Kernel Module  570.1.1  Tue Sep 23 12:00:00 UTC 2025\n");
        File("proc/driver/nvidia/gpus/gpu9/information", "Model: Old name\nBus Location: 0000:09:00.0\n");
        var runs = new List<string>();
        var report = Environment(() => new NvmlAnswer([Gpu(0, "NVIDIA L4", Uuid, "0000:00:03.0")], "580.95.05"), runs, smi: "0, X, GPU-1, 00000000:01:00.0, 1, 1, 1, 1\n").Detect();

        var gpu = Assert.Single(report.Nvidia);
        Assert.Equal(("NVIDIA L4", Uuid, "0000:00:03.0", "nvml"), (gpu.Name, gpu.Uuid, gpu.PciAddress, gpu.Source));
        Assert.Equal("580.95.05", report.DriverVersion);
        Assert.Contains("nvml", report.Sources);
        Assert.Empty(runs);
        Assert.True(report.NvidiaDriver);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_an_NVML_answer_procfs_and_nvidia_smi_stay_the_fallback(bool nvmlFails)
    {
        File("proc/driver/nvidia/version", "NVRM version: NVIDIA UNIX Open Kernel Module for x86_64  580.95.05  Release Build\n");
        File("proc/driver/nvidia/gpus/gpu0/information", $"Model: NVIDIA GeForce RTX 4090\nGPU UUID: GPU-{Uuid[..8]}-{Uuid.Substring(8, 4)}-{Uuid.Substring(12, 4)}-{Uuid.Substring(16, 4)}-{Uuid[20..]}\nBus Location: 0000:01:00.0\n");
        var report = Environment(nvmlFails ? () => throw new InvalidOperationException("broken library") : null).Detect(withNvidiaSmi: false);
        var gpu = Assert.Single(report.Nvidia);
        Assert.Equal(("NVIDIA GeForce RTX 4090", Uuid, "0000:01:00.0", "procfs"), (gpu.Name, gpu.Uuid, gpu.PciAddress, gpu.Source));
        Assert.Equal("580.95.05", report.DriverVersion);
        Assert.DoesNotContain("nvml", report.Sources);
    }

    [Fact]
    public void NVML_with_no_device_is_no_answer()
    {
        var report = Environment(() => new NvmlAnswer([], "580.95.05")).Detect(withNvidiaSmi: false);
        Assert.Empty(report.Nvidia);
        Assert.False(report.NvidiaDriver);
    }

    [Fact]
    public void A_missing_or_failing_library_is_no_answer_and_a_hanging_one_is_bounded_and_not_asked_twice()
    {
        Assert.Null(NvmlDiscovery.Query(() => null));
        Assert.Null(NvmlDiscovery.Query(() => throw new DllNotFoundException("libnvidia-ml.so.1")));
        var answer = new NvmlAnswer([Gpu(0, "NVIDIA L4", Uuid, "0000:00:03.0")], "580.95.05");
        Assert.Same(answer, NvmlDiscovery.Query(() => answer));

        using var release = new ManualResetEventSlim();
        var calls = 0;
        var clock = Stopwatch.StartNew();
        Assert.Null(NvmlDiscovery.Query(() =>
        {
            Interlocked.Increment(ref calls);
            release.Wait();
            return answer;
        }, TimeSpan.FromMilliseconds(150)));
        Assert.InRange(clock.Elapsed, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(5));

        // The first question is stuck in the driver: the next one does not start another thread.
        Assert.Null(NvmlDiscovery.Query(() =>
        {
            Interlocked.Increment(ref calls);
            return answer;
        }));
        Assert.Equal(1, calls);

        // The driver answers at last: the library is asked again.
        release.Set();
        SpinWait.SpinUntil(() => NvmlDiscovery.Query(() => answer) is not null, TimeSpan.FromSeconds(5));
        Assert.Same(answer, NvmlDiscovery.Query(() => answer));
    }

    [Theory]
    [InlineData("dev/dxg", null, GpuEnvironments.Wsl2)]
    [InlineData(null, "Linux version 6.6.87.2-microsoft-standard-WSL2 (root@machine) #1 SMP", GpuEnvironments.Wsl2)]
    [InlineData("proc/sys/fs/binfmt_misc/WSLInterop", "Linux version 6.6.0-generic (builder) #1 SMP", GpuEnvironments.Wsl2)]
    [InlineData("proc/sys/fs/binfmt_misc/WSLInterop-late", null, GpuEnvironments.Wsl2)]
    // WSL 1 has the interop too, but no GPU at all: not WSL 2.
    [InlineData("proc/sys/fs/binfmt_misc/WSLInterop", "Linux version 4.4.0-19041-Microsoft (Microsoft@Microsoft.com) (gcc 5.4.0) #1-Microsoft", GpuEnvironments.Native)]
    [InlineData(null, "Linux version 6.8.0-45-generic (buildd@lcy02) #45-Ubuntu SMP", GpuEnvironments.Native)]
    public void WSL_2_is_told_by_dxg_the_kernel_and_the_Windows_interop(string? marker, string? version, string expected)
    {
        if (marker is not null) File(marker);
        if (version is not null) File("proc/version", version);
        var environment = Environment(null).Environment();
        Assert.Equal(expected, environment);
        Assert.Equal(expected == GpuEnvironments.Wsl2, Environment(null).Detect(withNvidiaSmi: false).Wsl2);
    }

    [Theory]
    [InlineData(true, false, false, false, true, NvidiaVulkanDiagnostic.Wsl2)]
    // WSL 2 wins over the container answers: nothing of the Linux side changes what Vulkan sees there.
    [InlineData(true, false, false, true, true, NvidiaVulkanDiagnostic.Wsl2)]
    [InlineData(true, false, false, true, false, NvidiaVulkanDiagnostic.MissingGraphics)]
    [InlineData(true, false, false, false, false, NvidiaVulkanDiagnostic.HostDriver)]
    [InlineData(true, false, true, false, true, null)]
    [InlineData(false, false, false, false, true, null)]
    public void The_NVIDIA_Vulkan_reason_names_WSL_2_before_the_driver_package(bool hostGpu, bool nvmlGpu, bool vulkanGpu, bool container, bool wsl2, string? reason) =>
        Assert.Equal(reason, NvidiaVulkanDiagnostic.Diagnose(hostGpu, nvmlGpu, vulkanGpu, container, "compute,utility", false, wsl2));

    // ---- the merge with the Vulkan list ----

    private static GpuDevice Vulkan(int index, string name, uint vendor = 0x10DE, string? uuid = null, string? pci = null, long memory = 8L << 30, GpuDeviceKind kind = GpuDeviceKind.Discrete,
        bool supported = true) =>
        new() { Index = index, Name = name, VendorId = vendor, Uuid = uuid, PciAddress = pci, MemoryBytes = memory, Kind = kind, Supported = supported };

    [Fact]
    public void The_driver_s_GPUs_are_paired_with_Vulkan_by_PCI_address_then_UUID_then_the_only_one_left_in_PCI_bus_order()
    {
        var driver = new[]
        {
            Gpu(0, "B", "bb", "0000:81:00.0"), Gpu(1, "A", "aa", "0000:01:00.0"), Gpu(2, "C", "cc", "0000:c1:00.0"),
        };
        var vulkan = new[]
        {
            Vulkan(0, "A by uuid", uuid: "cc"), Vulkan(1, "B by pci", pci: "0000:81:00.0"), Vulkan(2, "AMD", vendor: 0x1002, pci: "0000:01:00.0"),
        };
        var pairs = EmbeddingHardwareResolver.PairNvidia(vulkan, driver);
        Assert.Equal(["A", "B", "C"], pairs.Select(p => p.Driver.Name));
        Assert.Equal([null, "B by pci", "A by uuid"], pairs.Select(p => p.Vulkan?.Name));

        // An old Vulkan driver with neither a UUID nor an address: the single NVIDIA GPU on both sides is the same one.
        var single = EmbeddingHardwareResolver.PairNvidia([Vulkan(0, "Tesla T4")], [Gpu(0, "Tesla T4", null, null)]);
        Assert.Equal("Tesla T4", Assert.Single(single).Vulkan!.Name);
        // Two on one side, one on the other without any identity: unknown, nothing is paired (never a wrong pairing).
        Assert.All(EmbeddingHardwareResolver.PairNvidia([Vulkan(0, "T4")], [Gpu(0, "T4", null, null), Gpu(1, "T4", null, null)]), p => Assert.Null(p.Vulkan));
        // A software renderer is no NVIDIA GPU.
        Assert.All(EmbeddingHardwareResolver.PairNvidia([Vulkan(0, "llvmpipe", vendor: 0x10005, kind: GpuDeviceKind.Cpu)], [Gpu(0, "L4", "aa", "0000:00:03.0")]), p => Assert.Null(p.Vulkan));
    }

    [Fact]
    public void Merging_keeps_what_only_Vulkan_knows_adds_NVML_s_memory_and_driver_and_never_lists_a_GPU_twice()
    {
        var vulkanGpu = Vulkan(3, "NVIDIA GeForce RTX 4090", uuid: Uuid, pci: "0000:01:00.0", memory: 0);
        var listed = EmbeddingHardwareResolver.FromVulkan([vulkanGpu]);
        var report = new LinuxGpuReport(GpuEnvironments.Native, true, "580.95.05", null,
            [Gpu(0, "NVIDIA GeForce RTX 4090", Uuid, "0000:01:00.0"), Gpu(1, "NVIDIA L4", "dd", "0000:02:00.0", driver: "580.95.05")], ["nvml"]);

        var system = EmbeddingHardwareResolver.MergeNvidiaDriver(listed, [vulkanGpu], report, addMissing: true);
        Assert.Equal(["uuid:" + Uuid, "nvidia:dd"], system.Select(g => g.StableId));
        Assert.Equal((3, false, 24L << 30, "580.95.05"), (system[0].VulkanIndex, system[0].NvmlOnly, system[0].DedicatedMemoryBytes, system[0].DriverVersion));
        Assert.Equal((true, "NVIDIA L4", 24L << 30, -1), (system[1].NvmlOnly, system[1].Name, system[1].DedicatedMemoryBytes, system[1].AdapterIndex));

        // The same merge again changes nothing (no duplicate), and the list of selectable GPUs never gets a GPU Vulkan cannot drive.
        Assert.Equal(system, EmbeddingHardwareResolver.MergeNvidiaDriver(system, [vulkanGpu], report, addMissing: true));
        Assert.Equal(["uuid:" + Uuid], EmbeddingHardwareResolver.MergeNvidiaDriver(listed, [vulkanGpu], report, addMissing: false).Select(g => g.StableId));

        // Vulkan's own memory and driver number win when it reports them.
        var full = Vulkan(0, "T4", uuid: "aa", memory: 15L << 30) with { DriverVersion = 123 };
        var kept = EmbeddingHardwareResolver.MergeNvidiaDriver(EmbeddingHardwareResolver.FromVulkan([full]), [full],
            new LinuxGpuReport(GpuEnvironments.Native, true, "580", null, [Gpu(0, "T4", "aa", null, gb: 16)], ["nvml"]), addMissing: true);
        Assert.Equal((15L << 30, "123"), (Assert.Single(kept).DedicatedMemoryBytes, kept[0].DriverVersion));

        // Other systems and a machine without NVIDIA GPUs: the list is returned as it is.
        Assert.Same(listed, EmbeddingHardwareResolver.MergeNvidiaDriver(listed, [vulkanGpu], null, addMissing: true));
        Assert.Same(listed, EmbeddingHardwareResolver.MergeNvidiaDriver(listed, [vulkanGpu], LinuxGpuReport.None, addMissing: true));
    }

    [Fact]
    public void A_Vulkan_GPU_that_cannot_run_llama_cpp_is_not_listed_twice_next_to_the_driver_s_entry()
    {
        // Vulkan lists the GPU (Vulkan 1.1 only: not supported) but FromVulkan leaves it out: the driver's entry is the one listed, once.
        var old = Vulkan(0, "GeForce GTX 750", uuid: Uuid, supported: false);
        var system = EmbeddingHardwareResolver.MergeNvidiaDriver(EmbeddingHardwareResolver.FromVulkan([old]), [old],
            new LinuxGpuReport(GpuEnvironments.Native, true, "470", null, [Gpu(0, "GeForce GTX 750", Uuid, "0000:01:00.0", gb: 2)], ["nvml"]), addMissing: true);
        var gpu = Assert.Single(system);
        Assert.Equal(("nvidia:" + Uuid, true), (gpu.StableId, gpu.NvmlOnly));
    }
    // ---- Kaggle run 5 (2x Tesla T4, no Vulkan, the NVIDIA pack's CUDA devices): every GPU once ----

    private const string T4A = "81a33d1e5d090367a3ff79ee64c26efe";
    private const string T4B = "f63091e4c7cab45b93faa4180e23b084";

    private static LinuxGpuReport KaggleReport { get; } = new(GpuEnvironments.Container, true, "580.178.04", null,
        [Gpu(0, "Tesla T4", T4A, "0000:00:04.0", gb: 15, driver: "580.178.04"), Gpu(1, "Tesla T4", T4B, "0000:00:05.0", gb: 15, driver: "580.178.04")], ["nvml"]);

    private static GpuDevice Cuda(int index, string? uuid, string? pci, int ordinal = 0) =>
        Vulkan(index, "Tesla T4", uuid: uuid, pci: pci, memory: 15L << 30) with { Backend = GpuBackends.Cuda, NameOrdinal = ordinal };

    [Fact]
    public void A_GPU_the_pack_and_the_driver_both_list_is_listed_once_and_name_only_copies_of_listed_GPUs_are_dropped()
    {
        // What run 5 listed after the restart: both T4 by their UUID (the pack's CUDA devices) and again by their name only.
        var chat = new[] { Cuda(0, T4A, "0000:00:04.0"), Cuda(1, T4B, "0000:00:05.0"), Cuda(2, null, null, 1), Cuda(3, null, null, 2) };
        var listed = EmbeddingHardwareResolver.FromVulkan(chat);
        Assert.Equal(["uuid:" + T4A, "uuid:" + T4B, "name:10de:0000:tesla-t4", "name:10de:0000:tesla-t4#2"], listed.Select(g => g.StableId));

        foreach (var addMissing in new[] { true, false })
        {
            var merged = EmbeddingHardwareResolver.MergeNvidiaDriver(listed, chat, KaggleReport, addMissing);
            Assert.Equal(["uuid:" + T4A, "uuid:" + T4B], merged.Select(g => g.StableId));
            // Found without Vulkan (the pack's CUDA devices): the overview says so.
            Assert.All(merged, g => Assert.True(g.NvmlOnly));
        }

        // The first detection after the pack became active: the pack's two CUDA devices, the driver's two GPUs: two GPUs, not four.
        var first = EmbeddingHardwareResolver.MergeNvidiaDriver(EmbeddingHardwareResolver.FromVulkan(chat[..2]), chat[..2], KaggleReport, addMissing: true);
        Assert.Equal(["uuid:" + T4A, "uuid:" + T4B], first.Select(g => g.StableId));
        // A list built from an earlier result (no devices to pair with): matched by the UUID in the id, still two.
        Assert.Equal(first.Select(g => g.StableId), EmbeddingHardwareResolver.MergeNvidiaDriver(first, [], KaggleReport, addMissing: true).Select(g => g.StableId));
    }

    [Fact]
    public void GPUs_a_source_knows_by_name_only_are_paired_with_the_driver_s_GPUs_of_that_name_in_order()
    {
        var chat = new[] { Cuda(0, null, null, 1), Cuda(1, null, null, 2) };
        var merged = EmbeddingHardwareResolver.MergeNvidiaDriver(EmbeddingHardwareResolver.FromVulkan(chat), chat, KaggleReport, addMissing: true);
        Assert.Equal(["name:10de:0000:tesla-t4", "name:10de:0000:tesla-t4#2"], merged.Select(g => g.StableId));
        Assert.All(merged, g => Assert.Equal("580.178.04", g.DriverVersion));

        // One known by name, the driver lists two: the other is added once by the driver's id.
        var one = EmbeddingHardwareResolver.MergeNvidiaDriver(EmbeddingHardwareResolver.FromVulkan(chat[..1]), chat[..1], KaggleReport, addMissing: true);
        Assert.Equal(["name:10de:0000:tesla-t4", "nvidia:" + T4B], one.Select(g => g.StableId));
    }
}
