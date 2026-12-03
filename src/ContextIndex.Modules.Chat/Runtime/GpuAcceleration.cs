// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Modules.Chat.Models;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>Values of <see cref="ChatSettings.GpuAcceleration"/>.</summary>
public static class GpuAccelerationModes
{
    /// <summary>Use a Vulkan GPU when one is available, otherwise the CPU.</summary>
    public const string Auto = "auto";
    /// <summary>CPU only: the GPU backend is never loaded.</summary>
    public const string Off = "off";

    public static readonly IReadOnlyList<string> All = [Auto, Off];

    public static bool IsKnown(string? mode) => mode is not null && All.Contains(mode, StringComparer.Ordinal);
}

/// <summary>The compute backend of the local runtime.</summary>
public static class GpuBackends
{
    public const string Metal = "metal";
    public const string Cuda = "cuda";
    public static bool IsGpu(string? backend) => backend is Vulkan or Metal or Cuda;

    public const string Vulkan = "vulkan";
    public const string Cpu = "cpu";
}

/// <summary>Vulkan's physical device types (<c>VkPhysicalDeviceType</c>, same values).</summary>
public enum GpuDeviceKind
{
    Other = 0,
    Integrated = 1,
    Discrete = 2,
    Virtual = 3,
    Cpu = 4,
}

/// <summary>A Vulkan device found by the GPU probe.</summary>
public sealed record GpuDevice
{
    /// <summary>Position in the Vulkan loader's device list (the index llama.cpp's <c>GGML_VK_VISIBLE_DEVICES</c> uses).</summary>
    public string Backend { get; init; } = GpuBackends.Vulkan;
    public required int Index { get; init; }
    public required string Name { get; init; }
    public GpuDeviceKind Kind { get; init; }
    public uint VendorId { get; init; }
    public uint DeviceId { get; init; }
    /// <summary>The driver's version number (vendor-specific encoding; part of the self-test key: a new driver is tested again).</summary>
    public uint DriverVersion { get; init; }
    /// <summary>Highest Vulkan version the device supports ("1.4.325").</summary>
    public string? ApiVersion { get; init; }
    /// <summary>Size of the largest device-local memory heap (the video memory of a discrete GPU, the carve-out of an integrated one).</summary>
    public long MemoryBytes { get; init; }
    /// <summary>Memory this process may still allocate on that heap (VK_EXT_memory_budget); null when the driver does not report it.</summary>
    public long? FreeMemoryBytes { get; init; }
    /// <summary>The device can run llama.cpp's Vulkan backend (Vulkan 1.2 or later, a real GPU and not a software renderer).</summary>
    public bool Supported { get; init; } = true;
    /// <summary>
    /// The Vulkan device UUID (<c>VkPhysicalDeviceIDProperties.deviceUUID</c>, 32 hex digits): the same for the device across processes, driver
    /// versions and reboots. Null when the driver reports none (Vulkan 1.0, or all zeros).
    /// </summary>
    public string? Uuid { get; init; }
    /// <summary>The driver's UUID (<c>driverUUID</c>; informational: it changes with driver updates).</summary>
    public string? DriverUuid { get; init; }
    /// <summary>The PCI address <c>domain:bus:device.function</c> (<c>VK_EXT_pci_bus_info</c>), when the driver reports it.</summary>
    public string? PciAddress { get; init; }
    /// <summary>
    /// The Windows adapter LUID (<c>deviceLUID</c> when the driver marks it valid; <see cref="DeviceIdentity.Luid"/> format): the same value
    /// DXGI and Direct3D report for the adapter, so DirectML adapters are matched to this device by it. It changes on reboot: never stored.
    /// </summary>
    public string? Luid { get; init; }
    /// <summary>1 for the first device with this name without UUID and PCI address, 2 for the second, ...: tells identical cards apart then.</summary>
    public int NameOrdinal { get; init; } = 1;
    /// <summary>
    /// A CUDA device (<see cref="Backend"/> <c>cuda</c>) whose name nothing confirmed (a DRM card of the NVIDIA driver has no product name): it is
    /// matched to llama.cpp's <c>CUDA0</c>, <c>CUDA1</c>, ... device by its position (<see cref="Index"/>) instead of by name.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool MatchByIndex { get; init; }

    /// <summary>
    /// The stable identity of the device for settings that pin a model to it: <c>uuid:&lt;hex&gt;</c>, else <c>pci:&lt;address&gt;</c>, else
    /// <c>name:&lt;vendor&gt;:&lt;device&gt;:&lt;name&gt;</c>. Never the loader's <see cref="Index"/>, which changes when devices or drivers change.
    /// </summary>
    public string StableId => DeviceIdentity.Of(this);

    public string Vendor => VendorId switch
    {
        0x10DE => "NVIDIA",
        0x1002 or 0x1022 => "AMD",
        0x8086 => "Intel",
        0x13B5 => "ARM",
        0x5143 => "Qualcomm",
        0x106B => "Apple",
        0x10005 => "Mesa",
        _ => VendorId == 0 ? "" : "0x" + VendorId.ToString("X4", CultureInfo.InvariantCulture),
    };
}

/// <summary>
/// Stable device identities (<see cref="GpuDevice.StableId"/>) and how a pinned device is found again: by its id; a pin recorded with a
/// name-only id also matches the single device of that name that has no hardware id. A device is never matched by its loader index.
/// </summary>
public static class DeviceIdentity
{
    public const string UuidPrefix = "uuid:";
    public const string PciPrefix = "pci:";
    public const string NamePrefix = "name:";

    public static string Of(GpuDevice device)
    {
        if (device.Uuid is { Length: > 0 } uuid) return UuidPrefix + uuid.ToLowerInvariant();
        if (device.PciAddress is { Length: > 0 } pci) return PciPrefix + pci.ToLowerInvariant();
        var name = string.Concat(device.Name.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-'));
        return string.Create(CultureInfo.InvariantCulture, $"{NamePrefix}{device.VendorId:x4}:{device.DeviceId:x4}:{name}{(device.NameOrdinal > 1 ? "#" + device.NameOrdinal : "")}");
    }

    /// <summary>A hardware id (UUID or PCI address), not derived from the name.</summary>
    public static bool IsHardwareId(string? id) => id is not null && (id.StartsWith(UuidPrefix, StringComparison.Ordinal) || id.StartsWith(PciPrefix, StringComparison.Ordinal));

    /// <summary>The device with the stable id (null: not present). A name-based id also matches a name-only device of the same name.</summary>
    public static GpuDevice? Find(IReadOnlyList<GpuDevice> devices, string? id, string? name = null)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (devices.FirstOrDefault(d => string.Equals(d.StableId, id, StringComparison.Ordinal)) is { } exact) return exact;
        if (IsHardwareId(id) || string.IsNullOrWhiteSpace(name)) return null;
        var sameName = devices.Where(d => !IsHardwareId(d.StableId) && string.Equals(d.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return sameName.Count == 1 ? sameName[0] : null;
    }

    /// <summary>Numbers devices that share a name and have no hardware id (<see cref="GpuDevice.NameOrdinal"/>).</summary>
    public static IReadOnlyList<GpuDevice> Number(IReadOnlyList<GpuDevice> devices)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        return devices.Select(d =>
        {
            if (d.Uuid is { Length: > 0 } || d.PciAddress is { Length: > 0 }) return d;
            var key = $"{d.VendorId}:{d.DeviceId}:{d.Name.Trim()}";
            var ordinal = seen[key] = seen.GetValueOrDefault(key) + 1;
            return d with { NameOrdinal = ordinal };
        }).ToList();
    }

    /// <summary>A Windows LUID as "0x0000000a_0x0001b2c3" (high part, low part; lower case), as Windows' GPU performance counters name adapters.</summary>
    public static string Luid(long value) =>
        string.Create(CultureInfo.InvariantCulture, $"0x{(uint)(value >> 32):x8}_0x{(uint)value:x8}");

    /// <summary>"0000:01:00.0".</summary>
    public static string Pci(uint domain, uint bus, uint device, uint function) =>
        string.Create(CultureInfo.InvariantCulture, $"{domain:x4}:{bus:x2}:{device:x2}.{function:x}");

    /// <summary>32 hex digits, null for an all-zero UUID.</summary>
    public static string? Hex(ReadOnlySpan<byte> uuid)
    {
        foreach (var b in uuid)
            if (b != 0) return Convert.ToHexString(uuid).ToLowerInvariant();
        return null;
    }
}

/// <summary>A model's own device setting (<see cref="ModelRuntimeOverride.Device"/>): automatic, CPU only, or one GPU by its stable id.</summary>
public static class ModelDevicePins
{
    /// <summary>CPU only.</summary>
    public const string Cpu = "cpu";
    /// <summary>Prefix of a GPU pin: <c>gpu:&lt;stable id&gt;</c>.</summary>
    public const string GpuPrefix = "gpu:";

    public static string Gpu(GpuDevice device) => GpuPrefix + device.StableId;

    /// <summary>The stable id of a GPU pin, else null.</summary>
    public static string? DeviceIdOf(string? pin) => pin is { Length: > 4 } p && p.StartsWith(GpuPrefix, StringComparison.Ordinal) ? p[GpuPrefix.Length..] : null;

    public static bool IsValid(string? pin) => pin is null || pin == Cpu || (DeviceIdOf(pin) is { Length: <= 200 } id && !id.Any(char.IsControl) && !id.Contains(' '));
}

/// <summary>What the Vulkan probe found (or why it found nothing).</summary>
public sealed record GpuProbeResult
{
    /// <summary>The Vulkan loader (vulkan-1.dll, libvulkan.so.1) is installed with the GPU driver.</summary>
    public bool LoaderFound { get; init; }
    /// <summary>Why a Linux NVIDIA GPU visible to the host is missing from Vulkan, even when another adapter is available.</summary>
    public string? NvidiaVulkanReason { get; init; }
    public string? InstanceVersion { get; init; }
    public IReadOnlyList<GpuDevice> Devices { get; init; } = [];
    /// <summary><see cref="GpuFallbackReasons"/> code when no device could be listed.</summary>
    public string? Reason { get; init; }
    /// <summary>Technical detail for the log and the status (English).</summary>
    public string? Detail { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;

    public static GpuProbeResult Unavailable(string reason, string? detail = null) => new() { Reason = reason, Detail = detail };
}

/// <summary>Lists the Vulkan devices of this machine (abstracted so that tests can fake the native layer).</summary>
public interface IGpuProbe
{
    /// <summary>The last result, or null before the first probe.</summary>
    GpuProbeResult? Last { get; }

    /// <summary>Probes once per process (cached; <paramref name="refresh"/> probes again); never throws and never blocks longer than a few seconds.</summary>
    Task<GpuProbeResult> ProbeAsync(bool refresh = false, CancellationToken cancellationToken = default);
}

/// <summary>Why the local runtime does not use the GPU as configured (codes; the UI localizes them).</summary>
public static class GpuFallbackReasons
{
    /// <summary>GPU acceleration is switched off in the settings.</summary>
    public const string Off = "off";
    /// <summary>This build has no GPU backend for the operating system or architecture (macOS, ARM64, the container image).</summary>
    public const string NoBackend = "no-backend";
    /// <summary>No Vulkan loader: the GPU driver (or its Vulkan part) is not installed.</summary>
    public const string NoLoader = "no-loader";
    /// <summary>The Vulkan loader is installed, but no Vulkan instance could be created (driver problem).</summary>
    public const string ProbeFailed = "probe-failed";
    /// <summary>Vulkan works but lists no GPU that can run llama.cpp (none, a software renderer, or older than Vulkan 1.2).</summary>
    public const string NoDevice = "no-device";
    /// <summary>The configured GPU was not found; the automatic choice is used instead.</summary>
    public const string DeviceMissing = "device-missing";
    /// <summary>Not a single layer fits into the free memory of the GPU.</summary>
    public const string NoMemory = "no-memory";
    /// <summary>
    /// An integrated GPU (it shares the system memory) has too little free SYSTEM memory for a single layer, although the GPU itself would
    /// report enough: its usable memory is capped by the free system memory minus a reserve for the operating system.
    /// </summary>
    public const string NoSystemMemory = "no-system-memory";
    /// <summary>The Vulkan build of llama.cpp could not be loaded; the CPU build was loaded instead.</summary>
    public const string LibraryFailed = "library-failed";
    /// <summary>llama.cpp's Vulkan backend did not offer the selected GPU (device initialization failed).</summary>
    public const string DeviceInitFailed = "device-init-failed";
    /// <summary>Loading the model onto the GPU failed (e.g. out of video memory); it runs on the CPU.</summary>
    public const string LoadFailed = "load-failed";
    /// <summary>The native runtime was started without the GPU backend in this process (GPU switched on later): restart to use the GPU.</summary>
    public const string RestartRequired = "restart-required";
    /// <summary>An earlier GPU initialization did not complete (the process ended during it); the GPU stays off until an administrator retries.</summary>
    public const string PreviousAttemptFailed = "previous-attempt-failed";
    /// <summary>The probe did not answer in time.</summary>
    public const string ProbeTimeout = "probe-timeout";
    /// <summary>Less than half of the layers fit into the free video memory: a small partial offload is rarely faster than the CPU.</summary>
    public const string FewLayers = "few-layers";
    /// <summary>The GPU self-test (a short load and generation) failed on this device.</summary>
    public const string SelfTestFailed = "self-test-failed";
    /// <summary>The GPU self-test generated clearly slower than the CPU on this device.</summary>
    public const string SlowerThanCpu = "slower-than-cpu";
    /// <summary>The GPU failed during a generation (device lost, driver reset, eGPU unplugged); the CPU is used until an administrator retries.</summary>
    public const string DeviceLost = "device-lost";
    /// <summary>An administrator pinned the model to the CPU (not a failure).</summary>
    public const string PinnedCpu = "pinned-cpu";

    public static readonly IReadOnlyList<string> All =
    [
        Off, NoBackend, NoLoader, ProbeFailed, NoDevice, DeviceMissing, NoMemory, NoSystemMemory, LibraryFailed, DeviceInitFailed, LoadFailed, RestartRequired, PreviousAttemptFailed,
        ProbeTimeout, FewLayers, SelfTestFailed, SlowerThanCpu, DeviceLost, PinnedCpu,
    ];
}

/// <summary>
/// The device one load must use (a model's own device setting or a placement plan): one GPU, or the CPU only. Without a choice the
/// automatic choice applies (the global <see cref="ChatSettings.GpuDevice"/> first).
/// </summary>
/// <param name="Pinned">An administrator chose it for this model (the status says "pinned").</param>
public sealed record DeviceChoice(GpuDevice? Device, bool CpuOnly = false, bool Pinned = true)
{
    public static DeviceChoice Cpu { get; } = new(null, CpuOnly: true);
}

/// <summary>The memory of the machine (for integrated GPUs, whose "video memory" is system memory).</summary>
/// <param name="TotalBytes">Physical memory (or the container limit).</param>
/// <param name="FreeBytes">Memory not in use right now.</param>
public sealed record SystemMemory(long TotalBytes, long FreeBytes)
{
    /// <summary>Kept for the operating system and other programs when an integrated GPU takes system memory: 20 %, at least 2 GB.</summary>
    public long ReserveBytes => Math.Max(2L * 1024 * 1024 * 1024, (long)(TotalBytes * 0.2));

    public static SystemMemory Current()
    {
        var info = GC.GetGCMemoryInfo();
        return new SystemMemory(info.TotalAvailableMemoryBytes, Math.Max(0, info.TotalAvailableMemoryBytes - info.MemoryLoadBytes));
    }
}

/// <summary>The result of the GPU self-test on one device (a short generation on the GPU and on the CPU).</summary>
public sealed record GpuSelfTest
{
    public required string Device { get; init; }
    /// <summary>The model the test ran with (the result applies to the device: other models are not tested again).</summary>
    public string? Model { get; init; }
    /// <summary>The whole model was on the GPU (a partial offload is tested separately).</summary>
    public bool AllLayers { get; init; }
    public bool Passed { get; init; }
    /// <summary><see cref="GpuFallbackReasons.SelfTestFailed"/> or <see cref="GpuFallbackReasons.SlowerThanCpu"/> when not passed.</summary>
    public string? Reason { get; init; }
    public string? Detail { get; init; }
    public double GpuTokensPerSecond { get; init; }
    public double CpuTokensPerSecond { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>The GPU must not generate slower than the CPU by more than this share (measurements vary by a few percent).</summary>
    public const double Tolerance = 0.9;

    /// <summary>
    /// Tokens (after the first one) a measurement needs before "slower than the CPU" may be decided from it; a shorter answer (the model stopped
    /// early) keeps the GPU.
    /// </summary>
    public const int MinimumMeasuredTokens = 8;

    /// <summary>
    /// Tokens per second from the times between tokens (seconds): one token per median time, so a few stalls (a kernel compiled on first use,
    /// a busy moment) do not count, while a GPU that is slow on every token stays slow. 0 without any time.
    /// </summary>
    public static double TokensPerSecond(IReadOnlyList<double> gaps)
    {
        if (gaps.Count == 0) return 0;
        var sorted = gaps.Order().ToArray();
        var middle = sorted.Length / 2;
        var median = sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
        return median > 0 ? 1 / median : 0;
    }

    /// <param name="conclusive">
    /// Both measurements had enough tokens (<see cref="MinimumMeasuredTokens"/>): without, a slower GPU is kept (passed, with the figures in the
    /// detail), never sent to the CPU on too little evidence.
    /// </param>
    public static GpuSelfTest Compare(string device, bool allLayers, double gpuTokensPerSecond, double cpuTokensPerSecond, bool conclusive = true) =>
        gpuTokensPerSecond >= cpuTokensPerSecond * Tolerance || !conclusive
            ? new GpuSelfTest
            {
                Device = device, AllLayers = allLayers, Passed = true, GpuTokensPerSecond = gpuTokensPerSecond, CpuTokensPerSecond = cpuTokensPerSecond,
                Detail = gpuTokensPerSecond >= cpuTokensPerSecond * Tolerance ? null
                    : string.Create(CultureInfo.InvariantCulture, $"{device}: too few tokens to compare ({gpuTokensPerSecond:0.0} tokens/s on the GPU, {cpuTokensPerSecond:0.0} tokens/s on the CPU); the GPU is kept."),
            }
            : new GpuSelfTest
            {
                Device = device, AllLayers = allLayers, Reason = GpuFallbackReasons.SlowerThanCpu, GpuTokensPerSecond = gpuTokensPerSecond, CpuTokensPerSecond = cpuTokensPerSecond,
                Detail = string.Create(CultureInfo.InvariantCulture, $"{device}: {gpuTokensPerSecond:0.0} tokens/s on the GPU, {cpuTokensPerSecond:0.0} tokens/s on the CPU."),
            };
}

/// <summary>The size of a model as far as GPU offloading is concerned (repeating layers, cache and the output layer).</summary>
/// <param name="Layers">Repeating (transformer) layers; 0 when unknown.</param>
/// <param name="WeightBytes">The GGUF file size (weights).</param>
/// <param name="KeyValueCacheBytes">Key/value cache of all layers at the configured context length.</param>
public sealed record ModelShape(int Layers, long WeightBytes, long KeyValueCacheBytes)
{
    /// <summary>Weights of one repeating layer (the token embeddings stay on the CPU, the output layer is about one layer: file / (layers + 1)).</summary>
    public long LayerWeightBytes => Layers > 0 ? WeightBytes / (Layers + 1) : WeightBytes;
    public long LayerCacheBytes => Layers > 0 ? KeyValueCacheBytes / Layers : KeyValueCacheBytes;
    public long LayerBytes => LayerWeightBytes + LayerCacheBytes;
    /// <summary>Everything on the GPU: all layers, their cache and the output layer.</summary>
    public long AllBytes => Layers > 0 ? LayerBytes * Layers + LayerWeightBytes : WeightBytes + KeyValueCacheBytes;

    /// <summary>A catalog model (architecture figures from its config.json).</summary>
    public static ModelShape Of(ChatCatalogModel model, long fileBytes, int contextLength) =>
        new(model.Layers, fileBytes, ChatModelResources.KeyValueCacheBytes(model with { SizeBytes = fileBytes }, Math.Min(contextLength, Math.Max(1, model.ContextLength))));

    /// <summary>A model with architecture figures from its GGUF header (or none: then the cache is estimated as 15 % of the weights per 8k tokens).</summary>
    public static ModelShape Of(long fileBytes, int contextLength, int layers, int keyValueHeads, int headDimension)
    {
        var cache = layers > 0 && keyValueHeads > 0 && headDimension > 0
            ? 2L * keyValueHeads * headDimension * 2 * layers * contextLength
            : (long)(fileBytes * 0.15 * contextLength / 8192.0);
        return new ModelShape(Math.Max(0, layers), fileBytes, cache);
    }
}

/// <summary>Where a model will run: the backend, the device, how many layers go to the GPU and how many CPU threads generate.</summary>
public sealed record GpuPlan
{
    public required string Backend { get; init; }
    public GpuDevice? Device { get; init; }
    /// <summary>Layers given to llama.cpp (<c>n_gpu_layers</c>): <see cref="ModelShape.Layers"/> + 1 offloads the output layer as well.</summary>
    public int GpuLayers { get; init; }
    /// <summary>Repeating layers of the model (0 when unknown).</summary>
    public int TotalLayers { get; init; }
    /// <summary>The whole model (all layers and the output layer) is on the GPU.</summary>
    public bool AllLayers { get; init; }
    /// <summary>Estimated video memory for the offloaded part (weights, cache, compute buffers).</summary>
    public long EstimatedGpuBytes { get; init; }
    /// <summary>CPU threads for the generation.</summary>
    public int Threads { get; init; }
    /// <summary><see cref="GpuFallbackReasons"/>: why the GPU is not used (or, with a GPU, why not the configured one).</summary>
    public string? Reason { get; init; }
    public string? Detail { get; init; }

    public bool UsesGpu => GpuBackends.IsGpu(Backend) && GpuLayers > 0;
}

/// <summary>
/// Chooses the device and the number of offloaded layers (pure: the probe result and the model shape come from outside, so the selection is
/// unit-tested without a GPU).
/// </summary>
public static class GpuPlanner
{
    /// <summary>Kept free on the GPU for the driver and other programs: <see cref="ReserveShare"/> of the free memory, at least this much.</summary>
    public const long ReserveBytes = 512L * 1024 * 1024;
    public const double ReserveShare = 0.10;
    /// <summary>llama.cpp's compute buffers on the GPU (the logits of one 512-token batch alone are 0.3 GB for a 150k vocabulary).</summary>
    public const long ComputeBytes = 384L * 1024 * 1024;
    /// <summary>A partial offload needs at least this share of the layers on the GPU; fewer are rarely faster than the CPU (transfers, sync).</summary>
    public const double MinimumPartialShare = 0.5;
    /// <summary>Without a reported free budget only this share of the device memory is assumed free.</summary>
    public const double UnknownFreeShare = 0.7;
    /// <summary>Generation threads when the whole model runs on the GPU (the CPU only samples and feeds the GPU).</summary>
    public const int GpuThreads = 4;

    /// <summary>
    /// The device to use: the configured one by name (case-insensitive) when it is found and usable, otherwise the automatic choice by Vulkan
    /// device type — discrete before integrated before virtual and others — then the most free memory, then the loader's order. Names are
    /// never interpreted (vendors and models are not special-cased).
    /// </summary>
    public static GpuDevice? Choose(IReadOnlyList<GpuDevice> devices, string? preferred, out bool preferredMissing)
    {
        preferredMissing = false;
        var usable = devices.Where(d => d.Supported).ToList();
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            var match = usable.FirstOrDefault(d => string.Equals(d.Name, preferred.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
            preferredMissing = true;
        }
        return usable.OrderBy(d => Rank(d.Kind)).ThenByDescending(Free).ThenBy(d => d.Index).FirstOrDefault();
    }

    /// <summary>Free memory of a device: the reported budget, else a conservative share of its heap.</summary>
    public static long Free(GpuDevice device) => device.FreeMemoryBytes ?? (long)(device.MemoryBytes * UnknownFreeShare);

    /// <summary>Integrated GPUs (and unknown types) share the system memory.</summary>
    public static bool SharesSystemMemory(GpuDeviceKind kind) => kind is not GpuDeviceKind.Discrete;

    private static int Rank(GpuDeviceKind kind) => kind switch
    {
        GpuDeviceKind.Discrete => 0,
        GpuDeviceKind.Integrated => 1,
        GpuDeviceKind.Virtual => 2,
        GpuDeviceKind.Other => 3,
        _ => 4,
    };

    /// <summary>
    /// Memory the model's layers and cache may use on the device: its free memory (never the total) minus the reserve (10 %, at least 512 MB)
    /// and the compute buffers. An integrated GPU takes system memory: then at most the free system memory minus 20 % (at least 2 GB) of it.
    /// </summary>
    public static long Usable(GpuDevice device, long? freeBytes = null, SystemMemory? system = null)
    {
        var free = freeBytes is > 0 ? freeBytes.Value : Free(device);
        var usable = free - Math.Max(ReserveBytes, (long)(free * ReserveShare)) - ComputeBytes;
        if (SharesSystemMemory(device.Kind) && system is not null) usable = Math.Min(usable, system.FreeBytes - system.ReserveBytes - ComputeBytes);
        return Math.Max(0, usable);
    }

    /// <summary>
    /// Layers that fit into <paramref name="usableBytes"/>: <c>layers + 1</c> when everything fits (the output layer too), else the repeating
    /// layers that fit. Models without a known layer count go to the GPU only as a whole.
    /// </summary>
    public static int LayersThatFit(ModelShape shape, long usableBytes)
    {
        if (shape.Layers <= 0) return shape.AllBytes <= usableBytes ? int.MaxValue : 0;
        if (shape.AllBytes <= usableBytes) return shape.Layers + 1;
        return (int)Math.Clamp(usableBytes / Math.Max(1, shape.LayerBytes), 0, shape.Layers);
    }

    /// <summary>Generation threads: the configured number, else few when the whole model is on the GPU, else the physical cores.</summary>
    public static int Threads(int configured, int physicalCores, bool allLayersOnGpu) =>
        configured > 0 ? configured : allLayersOnGpu ? Math.Clamp(Math.Min(GpuThreads, physicalCores), 1, GpuThreads) : Math.Max(1, physicalCores);

    /// <summary>The plan for a model under the settings and the probe result (null: not probed, e.g. while the chat is off).</summary>
    /// <param name="choice">
    /// The model's own device (pinned, or from a placement plan): CPU only, or that GPU when the probe lists it as usable. A GPU that is not
    /// listed (removed, or left out after a failure) falls back to the automatic choice with <see cref="GpuFallbackReasons.DeviceMissing"/>.
    /// </param>
    public static GpuPlan Plan(ChatSettings settings, GpuProbeResult? probe, ModelShape shape, int physicalCores, long? freeBytes = null, SystemMemory? system = null,
        DeviceChoice? choice = null)
    {
        GpuPlan Cpu(string reason, string? detail = null) => new()
        {
            Backend = GpuBackends.Cpu, TotalLayers = shape.Layers, Threads = Threads(settings.Threads, physicalCores, false), Reason = reason, Detail = detail,
        };

        if (choice is { CpuOnly: true }) return Cpu(GpuFallbackReasons.PinnedCpu, "Pinned to the CPU.");
        if (settings.GpuAcceleration == GpuAccelerationModes.Off) return Cpu(GpuFallbackReasons.Off);
        if (probe is null) return Cpu(GpuFallbackReasons.NoDevice, "The GPU has not been probed.");
        if (probe.Reason is { } failed && probe.Devices.Count == 0) return Cpu(failed, probe.Detail);
        GpuDevice? device;
        bool missing;
        string? missingDetail = null;
        if (choice?.Device is { } wanted)
        {
            device = probe.Devices.FirstOrDefault(d => d.Supported && d.StableId == wanted.StableId);
            missing = device is null;
            if (missing)
            {
                device = Choose(probe.Devices.Where(d => d.StableId != wanted.StableId).ToList(), settings.GpuDevice, out _);
                missingDetail = $"The pinned GPU '{wanted.Name}' ({wanted.StableId}) is not available; automatic placement" + (device is null ? "." : $" uses {device.Name}.");
                if (device is null) return Cpu(GpuFallbackReasons.DeviceMissing, missingDetail);
            }
        }
        else
        {
            device = Choose(probe.Devices, settings.GpuDevice, out missing);
            if (missing) missingDetail = $"'{settings.GpuDevice}' was not found; using {device?.Name}.";
        }
        if (device is null) return Cpu(GpuFallbackReasons.NoDevice, probe.Devices.Count == 0 ? "Vulkan lists no device." : "Only devices llama.cpp cannot use: " +
            string.Join(", ", probe.Devices.Select(d => $"{d.Name} ({d.Kind}, Vulkan {d.ApiVersion})")));
        var usable = Usable(device, freeBytes, system);
        var fit = LayersThatFit(shape, usable);
        // An explicit number of layers is the administrator's decision (a failing load still falls back to the CPU).
        var layers = settings.GpuLayers > 0 ? Math.Min(settings.GpuLayers, shape.Layers > 0 ? shape.Layers + 1 : int.MaxValue) : fit;
        // An integrated GPU capped by the free system memory (it would fit into what the GPU reports): say that the limit is the system memory.
        if (layers <= 0 && SharesSystemMemory(device.Kind) && system is not null && LayersThatFit(shape, Usable(device, freeBytes)) > 0)
            return Cpu(GpuFallbackReasons.NoSystemMemory,
                $"{device.Name} (integrated GPU, shares the system memory): {Gb(usable)} usable of the free system memory ({Gb(system.FreeBytes)} free of " +
                $"{Gb(system.TotalBytes)}, {Gb(system.ReserveBytes)} kept for the system; {Gb(freeBytes ?? Free(device))} GPU-visible); about " +
                $"{Gb(shape.LayerBytes)} needed for one layer.") with { Device = device };
        if (layers <= 0)
            return Cpu(GpuFallbackReasons.NoMemory,
                $"{device.Name}: about {Gb(shape.LayerBytes)} needed for one layer, {Gb(usable)} usable of {Gb(freeBytes ?? Free(device))} free.") with { Device = device };
        if (settings.GpuLayers == 0 && shape.Layers > 0 && layers <= shape.Layers && layers < shape.Layers * MinimumPartialShare)
            return Cpu(GpuFallbackReasons.FewLayers,
                $"{device.Name}: only {layers} of {shape.Layers} layers fit into {Gb(usable)} of usable video memory.") with { Device = device };
        var all = shape.Layers <= 0 ? layers == int.MaxValue : layers > shape.Layers;
        var offloaded = shape.Layers <= 0 ? shape.AllBytes : all ? shape.AllBytes : shape.LayerBytes * layers;
        return new GpuPlan
        {
            Backend = device.Backend, Device = device, GpuLayers = layers, TotalLayers = shape.Layers, AllLayers = all,
            EstimatedGpuBytes = offloaded + ComputeBytes, Threads = Threads(settings.Threads, physicalCores, all),
            Reason = missing ? GpuFallbackReasons.DeviceMissing : null, Detail = missing ? missingDetail : null,
        };
    }

    private static string Gb(long bytes) => (bytes / 1024.0 / 1024 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
}

/// <summary>The effective (or planned) acceleration of the local runtime, for the status views.</summary>
public sealed record AccelerationStatus
{
    /// <summary><see cref="ChatSettings.GpuAcceleration"/>.</summary>
    public string Mode { get; init; } = GpuAccelerationModes.Auto;
    /// <summary><see cref="GpuBackends"/> of the loaded model, or of the plan for the next load when nothing is loaded.</summary>
    public string Backend { get; init; } = GpuBackends.Cpu;
    /// <summary>A model is loaded with this state (false: planned for the next load).</summary>
    public bool Effective { get; init; }
    public string? DeviceName { get; init; }
    public GpuDeviceKind? DeviceKind { get; init; }
    /// <summary>Layers on the GPU (including the output layer) and the model's layers (repeating + output), when known.</summary>
    public int LayersOffloaded { get; init; }
    public int TotalLayers { get; init; }
    /// <summary>Video memory used by the loaded model (measured: free memory before loading minus free memory while generating).</summary>
    public long? VramUsedBytes { get; init; }
    public long? VramTotalBytes { get; init; }
    public long? VramFreeBytes { get; init; }
    /// <summary>Estimated video memory of the plan.</summary>
    public long? EstimatedVramBytes { get; init; }
    public int? Threads { get; init; }
    /// <summary><see cref="GpuFallbackReasons"/>.</summary>
    public string? Reason { get; init; }
    public string? ReasonDetail { get; init; }
    /// <summary>The native llama.cpp build in use ("llama.cpp Vulkan", "llama.cpp CPU (AVX512)").</summary>
    public string? NativeLibrary { get; init; }
    /// <summary>The Vulkan devices of this machine (empty before the first probe).</summary>
    public IReadOnlyList<GpuDevice> Devices { get; init; } = [];
    public string? NvidiaVulkanReason { get; init; }
    public bool Probed { get; init; }
    /// <summary>The self-test of the device in use (or the one that sent it back to the CPU).</summary>
    public GpuSelfTest? SelfTest { get; init; }
    /// <summary>"Retry GPU" can help: a remembered failure (crash, self-test, device lost) keeps the CPU.</summary>
    public bool CanRetry { get; init; }

    public bool UsesGpu => GpuBackends.IsGpu(Backend) && LayersOffloaded > 0;
}

/// <summary>Display names of GPUs ("NVIDIA GeForce RTX 5080 Laptop GPU" → "RTX 5080") and the accelerator label of an answer.</summary>
public static partial class GpuNames
{
    /// <summary>Stored with an answer: <c>vulkan:&lt;device&gt;</c> or <c>cpu</c>.</summary>
    public static string Accelerator(string backend, string? device) =>
        GpuBackends.IsGpu(backend) && !string.IsNullOrWhiteSpace(device) ? backend + ":" + device : GpuBackends.Cpu;

    /// <summary>The device of an accelerator label, or null for the CPU.</summary>
    public static string? DeviceOf(string? accelerator) =>
        accelerator?.IndexOf(':') is > 0 and var separator && separator + 1 < accelerator.Length && GpuBackends.IsGpu(accelerator[..separator])
            ? accelerator[(separator + 1)..] : null;

    /// <summary>Vendor and marketing words removed: "RTX 5080", "Radeon 890M", "Arc A770".</summary>
    public static string Short(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var value = Marks().Replace(name, " ");
        value = Vendor().Replace(value, " ");
        value = Suffix().Replace(value.Trim(), "");
        value = Spaces().Replace(value, " ").Trim();
        return value.Length == 0 ? name.Trim() : value;
    }

    [GeneratedRegex(@"\((TM|R|C)\)|[®™]", RegexOptions.IgnoreCase)]
    private static partial Regex Marks();

    [GeneratedRegex(@"\b(NVIDIA|GeForce|AMD|ATI|Intel|Corporation)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Vendor();

    [GeneratedRegex(@"(\s+(Laptop|Mobile))?(\s+(GPU|Graphics))?(\s+(Laptop|Mobile))?$", RegexOptions.IgnoreCase)]
    private static partial Regex Suffix();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
