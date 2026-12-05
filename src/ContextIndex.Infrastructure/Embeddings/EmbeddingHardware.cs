// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json.Serialization;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// The hardware a local (ONNX) embedding model runs on, as an administrator chooses it: automatic, the CPU, or one GPU by its stable id
/// (<c>gpu:&lt;id&gt;</c>, the same ids the chat models' device pins use). A profile's own choice may also be null: it follows the default.
/// </summary>
public static class EmbeddingDeviceChoices
{
    /// <summary>
    /// The best device: a usable discrete GPU for every model that runs well there (fp32, fp16 and 4-bit models), the CPU for int8 models (their
    /// dynamic quantization makes GPU vectors depend on the batch, and one text per GPU call is slower than the CPU) and when no GPU is usable.
    /// A vector space whose vectors were made on another device keeps that device (<see cref="EmbeddingHardwareReasons.VectorSpace"/>).
    /// </summary>
    public const string Auto = "auto";
    /// <summary>Always the CPU.</summary>
    public const string Cpu = "cpu";
    /// <summary>Prefix of a GPU choice: <c>gpu:&lt;stable id&gt;</c>.</summary>
    public const string GpuPrefix = "gpu:";

    public static string Gpu(EmbeddingGpu gpu) => GpuPrefix + gpu.StableId;

    /// <summary>The stable device id of a GPU choice, else null.</summary>
    public static string? DeviceIdOf(string? choice) =>
        choice is { Length: > 4 } c && c.StartsWith(GpuPrefix, StringComparison.Ordinal) ? c[GpuPrefix.Length..] : null;

    /// <summary>"auto", "cpu" or a well-formed GPU choice (an id without spaces or control characters, at most 200 characters).</summary>
    public static bool IsValid(string? choice) =>
        choice is Auto or Cpu || DeviceIdOf(choice) is { Length: <= 200 } id && !id.Any(char.IsControl) && !id.Contains(' ');

    /// <summary>Trims the choice and lower-cases the keywords ("Auto", " CPU "); null and blanks stay null.</summary>
    public static string? Normalize(string? choice)
    {
        if (string.IsNullOrWhiteSpace(choice)) return null;
        var trimmed = choice.Trim();
        return trimmed.Equals(Auto, StringComparison.OrdinalIgnoreCase) ? Auto
            : trimmed.Equals(Cpu, StringComparison.OrdinalIgnoreCase) ? Cpu
            : trimmed;
    }
}

/// <summary>A profile's own hardware choice and the name of the GPU when it was chosen (shown when that GPU is missing).</summary>
public sealed record EmbeddingDeviceSetting
{
    public required string Device { get; init; }
    public string? DeviceName { get; init; }
}

/// <summary>
/// The administrators' hardware choices for local embedding models (management database, <c>ci_settings</c> key <c>embedding-hardware</c>):
/// the default of all models and the own choice of single embedding profiles. <c>ContextIndex:Embeddings</c> stays the deployment's
/// default and limit (<see cref="EmbeddingAcceleration.Cpu"/> allows only the CPU whatever is chosen here).
/// </summary>
public sealed record EmbeddingHardwareSettings
{
    public string Default { get; init; } = EmbeddingDeviceChoices.Auto;
    /// <summary>The GPU's name when <see cref="Default"/> is a GPU.</summary>
    public string? DefaultDeviceName { get; init; }
    /// <summary>Own choices by embedding profile id (a profile without an entry follows <see cref="Default"/>).</summary>
    public IReadOnlyDictionary<string, EmbeddingDeviceSetting> Profiles { get; init; } = new Dictionary<string, EmbeddingDeviceSetting>(StringComparer.Ordinal);

    /// <summary>
    /// Minutes without use after which a loaded local model is unloaded (0: never); null: <c>ContextIndex:Embeddings:IdleUnloadMinutes</c>.
    /// </summary>
    public int? IdleUnloadMinutes { get; init; }

    /// <summary>
    /// What happens when a model must run on another device than the one that made its vector space's vectors and the two devices'
    /// vectors differ (<see cref="EmbeddingFallbackPolicies"/>); null: <see cref="EmbeddingFallbackPolicies.Default"/> (pause).
    /// </summary>
    public string? FallbackPolicy { get; init; }

    /// <summary>
    /// Minimum cosine similarity (over the fixed probe texts) at which two devices count as producing the same vectors; null:
    /// <see cref="EmbeddingConsistency.DefaultThreshold"/> (0.999).
    /// </summary>
    public double? ConsistencyThreshold { get; init; }

    /// <summary>ONNX Runtime sessions per GPU (1-4); null: automatic (<see cref="EmbeddingSessionPolicy"/>).</summary>
    public int? SessionsPerGpu { get; init; }

    /// <summary>
    /// Hours between the spot checks of a loaded local model (its probe texts embedded again on its device and compared with the vectors its
    /// space holds; 0: off); null: <see cref="EmbeddingVectorChecks.DefaultSpotCheckHours"/> (a week). A driver, ONNX Runtime, operating
    /// system or machine change measures the probes again whatever this is.
    /// </summary>
    public int? SpotCheckHours { get; init; }

    /// <summary>
    /// Days the device that made a space's vectors may be missing before the administrators are asked to re-embed here, continue and mark, or
    /// keep waiting; null: <see cref="EmbeddingVectorChecks.DefaultDeviceGoneDays"/> (7). On another machine they are asked at once.
    /// </summary>
    public int? DeviceGoneDays { get; init; }

    /// <summary>Placement strategies of placement plugins (capability <c>embedding-placement</c>) by embedding profile id.</summary>
    public IReadOnlyDictionary<string, EmbeddingPlacementSetting> Placement { get; init; } = new Dictionary<string, EmbeddingPlacementSetting>(StringComparer.Ordinal);

    /// <summary>The policy that applies.</summary>
    public string Policy => EmbeddingFallbackPolicies.IsValid(FallbackPolicy) ? FallbackPolicy! : EmbeddingFallbackPolicies.Default;

    /// <summary>The spot check interval that applies (hours; 0: off).</summary>
    public int SpotCheckInterval => EmbeddingVectorChecks.IsValidSpotCheckHours(SpotCheckHours) ? SpotCheckHours ?? EmbeddingVectorChecks.DefaultSpotCheckHours
        : EmbeddingVectorChecks.DefaultSpotCheckHours;

    /// <summary>The days that apply before a missing device asks for a decision.</summary>
    public int DeviceGoneAfter => EmbeddingVectorChecks.IsValidDeviceGoneDays(DeviceGoneDays) ? DeviceGoneDays ?? EmbeddingVectorChecks.DefaultDeviceGoneDays
        : EmbeddingVectorChecks.DefaultDeviceGoneDays;

    /// <summary>The threshold that applies.</summary>
    public double Threshold => ConsistencyThreshold is { } value && EmbeddingConsistency.IsValidThreshold(value) ? value : EmbeddingConsistency.DefaultThreshold;

    /// <summary>The profile's own choice, or null when it follows the default.</summary>
    public string? For(string profileId) => Profiles.TryGetValue(profileId, out var own) ? own.Device : null;

    /// <summary>The idle time that applies: the administrators' value, else the configured one (clamped into range).</summary>
    public int IdleMinutes(EmbeddingOptions configured) => IdleUnloadMinutes ?? EmbeddingIdlePolicy.Clamp(configured.IdleUnloadMinutes);
}

/// <summary>A profile's embedding placement strategy (a plugin's, capability <c>embedding-placement</c>) and the values of its settings fields.</summary>
public sealed record EmbeddingPlacementSetting
{
    public required string Strategy { get; init; }
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>The ONNX Runtime execution provider a GPU option uses.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EmbeddingGpuBackend>))]
public enum EmbeddingGpuBackend
{
    /// <summary>DirectML (Windows): one device per DXGI adapter.</summary>
    DirectML = 0,
    /// <summary>
    /// CoreML (macOS on Apple Silicon): one device for the whole system; CoreML itself distributes the work over the GPU, the Neural Engine
    /// and the CPU. Not verified on real hardware yet.
    /// </summary>
    CoreML = 1,
    /// <summary>
    /// An NPU through its execution provider (VitisAI, OpenVINO, QNN, CoreML on the Neural Engine; Npu/NpuExecutionProviders.cs): a model
    /// prepared for it runs in sessions compiled for fixed input shapes.
    /// </summary>
    Npu = 2,
    /// <summary>
    /// A GPU only an acceleration pack can use (extension point <c>execution-providers</c>; Linux has no built-in GPU provider): CUDA, MIGraphX
    /// or OpenVINO from the pack, never a built-in fallback on the GPU (the CPU instead).
    /// </summary>
    ExecutionProvider = 3,
    /// <summary>Native ONNX Runtime WebGPU via Dawn and Vulkan.</summary>
    WebGPU = 4,
}

/// <summary>
/// A GPU an execution provider can use: a DirectML adapter, with the matching Vulkan device of the chat runtime when there is one, or the
/// single CoreML device of a Mac with Apple Silicon.
/// </summary>
public sealed record EmbeddingGpu
{
    /// <summary>The stable id of the CoreML device (one per Mac).</summary>
    public const string CoreMlStableId = "coreml";

    /// <summary>The CoreML device of a Mac with Apple Silicon (its memory is the system's; 0: unknown, never a limit).</summary>
    public static EmbeddingGpu CoreMl { get; } = new()
    {
        StableId = CoreMlStableId, Name = "Apple GPU / Neural Engine (CoreML)", AdapterIndex = 0, Kind = GpuDeviceKind.Integrated,
        VendorId = 0x106B, Backend = EmbeddingGpuBackend.CoreML,
        // CoreML ships with macOS: its version is the "driver" of this device.
        DriverVersion = OperatingSystem.IsMacOS() ? "macOS " + Environment.OSVersion.Version.ToString(3) : null,
    };

    /// <summary>The execution provider (DirectML or CoreML).</summary>
    public EmbeddingGpuBackend Backend { get; init; }
    /// <summary>The id stored in choices: the Vulkan device's <see cref="GpuDevice.StableId"/> when the adapter was matched (by LUID), else a name-based id.</summary>
    public required string StableId { get; init; }
    public required string Name { get; init; }
    /// <summary>DirectML's device id: the adapter's position in DXGI's enumeration (may differ from the Vulkan order of the chat runtime).</summary>
    public int AdapterIndex { get; init; }
    /// <summary>The device's index in the Vulkan list of the chat runtime, when it was matched.</summary>
    public int? VulkanIndex { get; init; }
    public GpuDeviceKind Kind { get; init; }
    public uint VendorId { get; init; }
    public uint DeviceId { get; init; }
    /// <summary>Dedicated video memory (DXGI): a discrete GPU's VRAM, an integrated GPU's carve-out of the system memory.</summary>
    public long DedicatedMemoryBytes { get; init; }
    public long SharedMemoryBytes { get; init; }
    /// <summary>
    /// The GPU driver's version (DirectML: the adapter's user-mode driver, e.g. <c>32.0.15.6094</c>; CoreML: the macOS version); null when
    /// unknown. Part of the identity of the vector-space probes: a driver update measures the probes again.
    /// </summary>
    public string? DriverVersion { get; init; }
    /// <summary>
    /// Linux: the NVIDIA driver (NVML, <c>/proc/driver/nvidia</c>) lists this GPU but Vulkan does not (no Vulkan driver, a compute-only container, WSL 2):
    /// llama.cpp's Vulkan backend and WebGPU cannot use it, an acceleration pack (NVIDIA CUDA) can. Its <see cref="StableId"/> is
    /// <c>nvidia:&lt;uuid&gt;</c> (or <c>nvidia:&lt;index&gt;</c> in PCI bus order, the <c>CUDA_DEVICE_ORDER=PCI_BUS_ID</c> order).
    /// </summary>
    public bool NvmlOnly { get; init; }

    /// <summary>The adapter LUID (DXGI; the Windows GPU counters name the adapter by it, so its live load is matched exactly). Changes on reboot: never stored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Luid { get; init; }

    /// <summary>The device for the resource limits (<see cref="Core.Resources.GpuBudget"/>): its LUID, the Vulkan identity it was matched to, its name.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Core.Resources.GpuDeviceRef DeviceRef => new(Luid,
        StableId.StartsWith("pci:", StringComparison.Ordinal) ? StableId[4..] : null,
        StableId.StartsWith("uuid:", StringComparison.Ordinal) ? StableId[5..] : null, Name);

    /// <summary>A discrete GPU, or one of unknown kind with at least 2 GB of its own memory.</summary>
    public bool DiscreteLike => Kind == GpuDeviceKind.Discrete || (Kind is GpuDeviceKind.Other && DedicatedMemoryBytes >= 2L << 30);

    /// <summary>Memory a model can use: a discrete GPU's video memory; an integrated GPU also shares the system memory.</summary>
    public long UsableMemoryBytes => DiscreteLike ? DedicatedMemoryBytes : DedicatedMemoryBytes + SharedMemoryBytes;

    /// <summary>
    /// An integrated GPU used through DirectML: Windows resets a GPU whose work takes longer than its timeout (TDR, 2 s), and measured on a
    /// Radeon 890M the fp16 model did exactly that (DXGI_ERROR_DEVICE_HUNG). The CoreML device is not affected (macOS schedules it itself).
    /// </summary>
    public bool ResetRisk => Backend == EmbeddingGpuBackend.DirectML && !DiscreteLike;
}

/// <summary>Why a local embedding model does not run on the GPU (or not on the chosen one). The UI localizes the codes.</summary>
public static class EmbeddingHardwareReasons
{
    /// <summary>The CPU was chosen (not a failure).</summary>
    public const string ChosenCpu = "chosen-cpu";
    /// <summary>
    /// Automatic: this model runs fastest on the CPU - an int8 model (dynamically quantized: on a GPU its vectors would depend on the other texts
    /// of a batch, and one text per GPU call is slower than the CPU), or a model outside the catalog. Its GPU variant can be chosen instead.
    /// </summary>
    public const string AutoCpu = "auto-cpu";
    /// <summary>
    /// Automatic keeps the device that made this vector space's vectors: the planned device's vectors differ from them (measured with the probe
    /// texts below the consistency threshold). Moving to that device means re-embedding (switching the vector space).
    /// </summary>
    public const string VectorSpace = "vector-space";
    /// <summary>The deployment configuration (<c>ContextIndex:Embeddings:Acceleration = Cpu</c>) allows only the CPU.</summary>
    public const string ConfigurationCpu = "configuration-cpu";
    /// <summary>
    /// GPU embeddings use DirectML (Windows) or CoreML (macOS on Apple Silicon); other systems (Linux: CUDA would need extra installs) embed on
    /// the CPU.
    /// </summary>
    public const string UnsupportedOs = "unsupported-os";
    /// <summary>This build of ContextIndex has no GPU support for embeddings (ONNX Runtime without DirectML).</summary>
    public const string NoDirectMl = "no-directml";
    /// <summary>DirectML is available, but there is no GPU adapter (only the software renderer).</summary>
    public const string NoWebGpu = "no-webgpu";
    public const string NoDevice = "no-device";
    /// <summary>The chosen GPU was not found; the automatic GPU is used instead.</summary>
    public const string DeviceMissing = "device-missing";
    /// <summary>Creating or testing the model on the GPU failed; it runs on the CPU (the detail says why).</summary>
    public const string LoadFailed = "load-failed";
    /// <summary>The GPU failed during embedding (driver reset, device removed); the CPU is used until the hardware choice changes.</summary>
    public const string DeviceLost = "device-lost";
    /// <summary>The model does not fit into the GPU's memory (estimated: the weights twice, for two sessions, plus working memory).</summary>
    public const string GpuMemory = "gpu-memory";
    /// <summary>Automatic uses only discrete GPUs (an integrated GPU is usually slower than the CPU); it can be chosen explicitly.</summary>
    public const string AutoNoDiscrete = "auto-no-discrete";
    /// <summary>
    /// The DirectML library Windows provides is missing or older than ONNX Runtime needs (<see cref="DirectMlRuntime.MinimumVersion"/>; Windows
    /// 10 and older Windows 11 versions): Windows 11 brings a new enough one, or the DirectML redistributable can be installed.
    /// </summary>
    public const string DirectMlOutdated = "directml-outdated";
    /// <summary>This build's ONNX Runtime has no CoreML execution provider (macOS on Apple Silicon).</summary>
    public const string NoCoreMl = "no-coreml";
    /// <summary>
    /// A half-precision (fp16) model on an integrated GPU (DirectML) is not allowed: its batches can exceed Windows' GPU timeout and reset the
    /// GPU (measured on a Radeon 890M). int8 models may still use it.
    /// </summary>
    public const string IntegratedFp16 = "integrated-fp16";
    /// <summary>
    /// The chat models loaded on the planned GPU need its memory: the embedding model was loaded on the CPU instead (chat models keep the GPU;
    /// <see cref="EmbeddingOptions.ShareGpuWithChat"/>). Decided when the model loads; it moves to the GPU at a later load when there is room.
    /// </summary>
    public const string GpuChatMemory = "gpu-chat-memory";

    public static readonly IReadOnlyList<string> All =
    [
        ChosenCpu, AutoCpu, ConfigurationCpu, UnsupportedOs, NoWebGpu, NoDirectMl, NoDevice, DeviceMissing, LoadFailed, DeviceLost, GpuMemory, AutoNoDiscrete,
        DirectMlOutdated, NoCoreMl, IntegratedFp16, GpuChatMemory, VectorSpace,
    ];

    /// <summary>The reasons that mean "a GPU was wanted but is not used" (a fallback), as opposed to a CPU that was chosen or is the better choice.</summary>
    public static bool IsFallback(string? reason) =>
        reason is UnsupportedOs or NoWebGpu or NoDirectMl or NoDevice or DeviceMissing or LoadFailed or DeviceLost or GpuMemory or DirectMlOutdated or NoCoreMl or IntegratedFp16
            or GpuChatMemory;

    /// <summary>The reasons the whole machine or build cannot embed on a GPU (no GPU option can be chosen).</summary>
    public static bool IsPlatform(string? reason) => reason is UnsupportedOs or NoDirectMl or DirectMlOutdated or NoCoreMl or NoWebGpu;

    /// <summary>The English text of a code (logs and the provider's status line; the UI shows its own translation).</summary>
    public static string Describe(string? reason) => reason switch
    {
        ChosenCpu => "the CPU was chosen",
        AutoCpu => "this model runs fastest on the CPU",
        VectorSpace => "the vectors of this vector space were made on another device, whose vectors differ from this one's",
        ConfigurationCpu => "the configuration allows only the CPU (ContextIndex:Embeddings:Acceleration = Cpu)",
        UnsupportedOs => "GPU embeddings require Windows with DirectML, Apple Silicon with CoreML, or Linux with Vulkan",
        NoDirectMl => "this build does not include DirectML (it was built with -p:ContextIndexDirectML=false)",
        DirectMlOutdated => $"the DirectML of this Windows is missing or older than {DirectMlRuntime.MinimumVersion.ToString(3)} (Windows 11 or the DirectML redistributable needed)",
        NoCoreMl => "this build's ONNX Runtime has no CoreML execution provider",
        IntegratedFp16 => "half-precision (fp16) models are not run on integrated GPUs (risk of a GPU reset)",
        NoWebGpu => "no usable WebGPU adapter; check the Vulkan loader, driver and device access",
        NoDevice => "no GPU adapter was found",
        DeviceMissing => "the chosen GPU was not found; the automatic GPU is used",
        LoadFailed => "loading the model on the GPU failed",
        DeviceLost => "the GPU failed during embedding",
        GpuMemory => "the model does not fit into the GPU's memory",
        AutoNoDiscrete => "automatic uses only discrete GPUs",
        GpuChatMemory => "the chat models loaded on the GPU need its memory",
        _ => reason ?? "",
    };
}

/// <summary>Where the choice that applies to a profile comes from.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EmbeddingDeviceSource>))]
public enum EmbeddingDeviceSource
{
    /// <summary>The default of all local embedding models.</summary>
    Default = 0,
    /// <summary>The profile's own choice.</summary>
    Profile = 1,
}

/// <summary>What the machine and this build offer for local embedding models (detected once per process; refreshed on request).</summary>
public sealed record EmbeddingHardwareEnvironment
{
    public string? NvidiaVulkanReason { get; init; }
    public bool HasVulkanAdapter { get; init; }
    /// <summary>Linux: where the host runs as far as the GPUs are concerned (<c>native</c>, <c>wsl2</c> or <c>container</c>); null elsewhere.</summary>
    public string? GpuEnvironment { get; init; }
    /// <summary>
    /// Why this build or operating system cannot run embeddings on a GPU at all (<see cref="EmbeddingHardwareReasons.IsPlatform"/>:
    /// unsupported-os, no-directml, directml-outdated, no-coreml); null when DirectML or CoreML is available.
    /// </summary>
    public string? GpuUnsupported { get; init; }
    /// <summary>
    /// The GPUs: DirectML's hardware adapters in DXGI order (also listed, but not selectable, when Windows' DirectML is too old), or the single
    /// CoreML device of a Mac with Apple Silicon; empty otherwise.
    /// </summary>
    public IReadOnlyList<EmbeddingGpu> Gpus { get; init; } = [];
    /// <summary>
    /// Every GPU of the machine, also those this build or operating system cannot use for embeddings: <see cref="Gpus"/> when there are
    /// any, else the DXGI adapters (Windows: a build without DirectML) or the chat runtime's Vulkan devices (Linux, Intel Macs). Shown on
    /// the Hardware tab with the reason they are not used (<see cref="GpuUnsupported"/>); never offered as a choice.
    /// </summary>
    public IReadOnlyList<EmbeddingGpu> SystemGpus { get; init; } = [];
    /// <summary>The DirectML library this process uses or would load (Windows builds with DirectML), else null.</summary>
    public DirectMlLibrary? DirectMl { get; init; }
    /// <summary>The execution provider of the GPUs (DirectML or CoreML) when the platform has one (also with a too old DirectML), else null.</summary>
    public EmbeddingGpuBackend? Backend { get; init; }
    /// <summary><c>ContextIndex:Embeddings:Acceleration</c>: the deployment's default and limit.</summary>
    public EmbeddingAcceleration Configured { get; init; } = EmbeddingAcceleration.Auto;
    /// <summary><c>ContextIndex:Embeddings:DeviceId</c>: the DXGI adapter the automatic choice uses (null: the most capable GPU).</summary>
    public int? ConfiguredAdapter { get; init; }
    /// <summary>CPU inference threads of the local provider.</summary>
    public int CpuThreads { get; init; } = OnnxEmbeddingProvider.DefaultParallelism;

    /// <summary>A GPU can be chosen: the build and the operating system support it, the configuration allows it and a GPU was found.</summary>
    public bool GpuSelectable => GpuUnsupported is null && Configured != EmbeddingAcceleration.Cpu && Gpus.Count > 0;

    /// <summary>
    /// The GPUs the automatic choice may use, best first: the configured adapter (any kind), else the discrete GPUs by video memory. An
    /// integrated GPU is never used automatically: measured, it embeds several times slower than the CPU and can hit Windows' GPU timeout.
    /// </summary>
    public IEnumerable<EmbeddingGpu> AutomaticCandidates =>
        ConfiguredAdapter is { } adapter && Gpus.FirstOrDefault(g => g.AdapterIndex == adapter) is { } configured
            ? [configured]
            : Gpus.Where(g => g.DiscreteLike || g.Backend == EmbeddingGpuBackend.WebGPU).OrderByDescending(g => g.DiscreteLike).ThenByDescending(g => g.DedicatedMemoryBytes).ThenBy(g => g.AdapterIndex);

    /// <summary>The GPU of the automatic choice (ignoring the model's size).</summary>
    public EmbeddingGpu? AutomaticGpu => AutomaticCandidates.FirstOrDefault();
}

/// <summary>Where a profile's model is to run, and why not on the GPU (or not on the chosen one).</summary>
public sealed record EmbeddingDevicePlan
{
    /// <summary>The choice that applies ("auto", "cpu" or "gpu:&lt;id&gt;").</summary>
    public required string Choice { get; init; }
    public EmbeddingDeviceSource Source { get; init; }
    /// <summary>The GPU to load the model on; null: the CPU.</summary>
    public EmbeddingGpu? Gpu { get; init; }
    public bool UsesGpu => Gpu is not null;
    /// <summary><see cref="EmbeddingHardwareReasons"/>: why the CPU (or, with <see cref="EmbeddingHardwareReasons.DeviceMissing"/>, why another GPU).</summary>
    public string? Reason { get; init; }
    /// <summary>The model is one the catalog marks for the GPU (fp16); int8 models are made for the CPU.</summary>
    public bool GpuRecommended { get; init; }
    /// <summary>Estimated GPU memory the model needs (0: unknown, a model outside the catalog).</summary>
    public long GpuMemoryBytes { get; init; }
    /// <summary>Technical detail of <see cref="Reason"/> (English), e.g. the chat models that use the GPU; null when there is none.</summary>
    public string? Detail { get; init; }
    /// <summary>ONNX Runtime sessions on <see cref="Gpu"/> (the CPU shares one session between its threads).</summary>
    public int Sessions { get; init; } = EmbeddingSessionPolicy.DefaultSessions;
    /// <summary>
    /// Further GPUs with their own sessions (replicas from an <c>embedding-placement</c> plugin's plan; the core plans one device). Each must
    /// produce the vector space's vectors (the consistency check) before it gets work.
    /// </summary>
    public IReadOnlyList<EmbeddingReplicaPlan> Replicas { get; init; } = [];
    /// <summary>
    /// The provider of an acceleration pack that runs the model on <see cref="Gpu"/> (<c>cuda</c>, <c>tensorrt-rtx</c>, <c>migraphx</c>, <c>openvino</c>),
    /// null for the built-in execution (DirectML, CoreML, WebGPU) and on the CPU.
    /// </summary>
    public string? Provider { get; init; }
    /// <summary>The name of the pack that serves <see cref="Provider"/> ("NVIDIA acceleration"), null without one.</summary>
    public string? ProviderPack { get; init; }
    /// <summary>The placement strategy that made the plan (<c>core.automatic</c> unless a plugin's).</summary>
    public string Strategy { get; init; } = EmbeddingPlacementHost.CoreStrategyId;
    /// <summary>Why the profile's plugin strategy was not used (null: it was, or the profile has none).</summary>
    public EmbeddingPlacementFallback? StrategyFallback { get; init; }

    /// <summary>
    /// Identifies the placement: a session loaded for one key is reloaded when the key changes ("cpu", "gpu:&lt;adapter&gt;" or "coreml", with
    /// a session count other than the usual one - 2 on a discrete GPU, 1 on an integrated one - and the replicas).
    /// </summary>
    public string PlacementKey => (Gpu is { } gpu ? PlacementDevice(gpu) : "cpu")
                                  + (Gpu is { } device && Sessions != (device.DiscreteLike ? EmbeddingSessionPolicy.DefaultSessions : 1) ? $"x{Sessions}" : "")
                                  + string.Concat(Replicas.Select(r => $"+{PlacementDevice(r.Gpu)}x{r.Sessions}"));

    private static string PlacementDevice(EmbeddingGpu gpu) => gpu.Backend switch
    {
        EmbeddingGpuBackend.CoreML => "coreml",
        EmbeddingGpuBackend.Npu => gpu.StableId,
        EmbeddingGpuBackend.WebGPU => $"webgpu:{gpu.StableId}:{gpu.AdapterIndex}",
        _ => $"gpu:{gpu.AdapterIndex}",
    };

    /// <summary>The device the vectors come from (<see cref="EmbeddingDevices"/>): the GPU, or the CPU.</summary>
    public string Device => EmbeddingDevices.Of(Gpu);
}

/// <summary>A further GPU of a plan (a replica) and its sessions.</summary>
public sealed record EmbeddingReplicaPlan(EmbeddingGpu Gpu, int Sessions);

/// <summary>
/// What the placement needs to know about a model that is not (yet) resolvable by <see cref="ModelCatalog.Find"/>: a Hugging Face export before
/// its download (its files' size and whether its precision is made for the GPU).
/// </summary>
/// <param name="Precision"><see cref="EmbeddingPrecisions"/> of the weights (null: unknown).</param>
public sealed record EmbeddingModelTraits(bool GpuRecommended, long Bytes, string? Precision = null)
{
    /// <summary>
    /// Automatic puts the model on a GPU: every precision except int8. int8 exports quantize activations dynamically per tensor, so padded
    /// GPU batches make a text's vector depend on its batch-mates, and one text per GPU call is slower than the CPU (measured: 14 vs 25-57
    /// chunks/s for multilingual-e5-small); their GPU variant is the better choice.
    /// </summary>
    public bool AutomaticGpu => GpuRecommended || Precision is not null && Precision != EmbeddingPrecisions.Int8;
}

/// <summary>Resolves a profile's placement from the choices, the configuration and what the machine and build offer (pure; unit-tested).</summary>
public static class EmbeddingHardwareResolver
{
    /// <summary>The traits of a known model (built-in or installed from Hugging Face); null for an unknown one.</summary>
    internal static EmbeddingModelTraits? TraitsOf(string? model) => model is null ? null : ModelCatalog.Find(model) is { } catalog
        ? new EmbeddingModelTraits(catalog.PreferGpu, catalog.TotalBytes, catalog.Precision)
        : null;

    public static EmbeddingDevicePlan Resolve(EmbeddingHardwareEnvironment environment, EmbeddingHardwareSettings settings, string profileId, string model)
    {
        var own = settings.For(profileId);
        return Resolve(environment, own ?? settings.Default, own is null ? EmbeddingDeviceSource.Default : EmbeddingDeviceSource.Profile, model,
            sessionsPerGpu: settings.SessionsPerGpu);
    }

    /// <summary>The placement of <paramref name="model"/> with <paramref name="choice"/>.</summary>
    /// <param name="sessionsPerGpu">The administrators' sessions per GPU (null: automatic), for the GPU memory the model needs.</param>
    public static EmbeddingDevicePlan Resolve(EmbeddingHardwareEnvironment environment, string choice, EmbeddingDeviceSource source, string model,
        EmbeddingModelTraits? traits = null, int? sessionsPerGpu = null)
    {
        traits ??= TraitsOf(model);
        var recommended = traits?.GpuRecommended == true;
        var bytes = traits?.Bytes ?? 0;
        EmbeddingDevicePlan Cpu(string reason) => new()
        {
            Choice = choice, Source = source, Reason = reason, GpuRecommended = recommended, GpuMemoryBytes = GpuMemoryNeeded(bytes),
        };
        EmbeddingDevicePlan On(EmbeddingGpu gpu, string? reason = null)
        {
            var sessions = EmbeddingSessionPolicy.Sessions(gpu, bytes, sessionsPerGpu);
            return new()
            {
                Choice = choice, Source = source, Gpu = gpu, Reason = reason, GpuRecommended = recommended, GpuMemoryBytes = GpuMemoryNeeded(bytes, sessions),
                Sessions = sessions,
            };
        }
        bool Fits(EmbeddingGpu gpu) => bytes == 0 || gpu.UsableMemoryBytes == 0 || GpuMemoryNeeded(bytes, 1) <= gpu.UsableMemoryBytes;

        if (choice == EmbeddingDeviceChoices.Cpu) return Cpu(EmbeddingHardwareReasons.ChosenCpu);
        var pinned = EmbeddingDeviceChoices.DeviceIdOf(choice);
        // Automatic: a GPU for every model that runs well there (not int8), unless the configuration asks for the GPU for every model.
        if (pinned is null && environment.Configured != EmbeddingAcceleration.DirectML && traits?.AutomaticGpu != true)
            return Cpu(environment.Configured == EmbeddingAcceleration.Cpu ? EmbeddingHardwareReasons.ConfigurationCpu : EmbeddingHardwareReasons.AutoCpu);
        if (environment.Configured == EmbeddingAcceleration.Cpu) return Cpu(EmbeddingHardwareReasons.ConfigurationCpu);
        if (environment.GpuUnsupported is { } unsupported) return Cpu(unsupported);
        if (environment.Gpus.Count == 0) return Cpu(EmbeddingHardwareReasons.NoDevice);
        // fp16 on an integrated GPU (DirectML) can reset the GPU: never, whatever was chosen.
        bool Resets(EmbeddingGpu gpu) => recommended && gpu.ResetRisk;
        if (pinned is not null && environment.Gpus.FirstOrDefault(g => string.Equals(g.StableId, pinned, StringComparison.Ordinal)) is { } chosen)
            return Resets(chosen) ? Cpu(EmbeddingHardwareReasons.IntegratedFp16) : Fits(chosen) ? On(chosen) : Cpu(EmbeddingHardwareReasons.GpuMemory);
        var candidates = environment.AutomaticCandidates.ToList();
        if (candidates.FirstOrDefault(g => Fits(g) && !Resets(g)) is { } automatic) return On(automatic, pinned is null ? null : EmbeddingHardwareReasons.DeviceMissing);
        return Cpu(pinned is not null ? EmbeddingHardwareReasons.DeviceMissing
            : candidates.Count == 0 ? EmbeddingHardwareReasons.AutoNoDiscrete
            : candidates.All(Resets) ? EmbeddingHardwareReasons.IntegratedFp16 : EmbeddingHardwareReasons.GpuMemory);
    }

    /// <summary>
    /// GPU memory a model needs: its weights once per session (each DirectML session holds its own copy; several sessions keep the GPU busy
    /// while the CPU prepares the next batch) plus 256 MB of working memory for the batches. 0 when the size is unknown. Two sessions: the
    /// weights twice plus 256 MB, as before session counts were configurable.
    /// </summary>
    public static long GpuMemoryNeeded(long modelBytes, int sessions = EmbeddingSessionPolicy.DefaultSessions) =>
        modelBytes <= 0 ? 0 : Math.Max(1, sessions) * modelBytes + (256L << 20);

    /// <summary>
    /// The options of a device choice for <paramref name="model"/> (null: the default of all models): automatic, the CPU and every detected
    /// GPU, each enabled only when it can work here (else with the reason), with a warning where it works but is not a good idea, and the
    /// placement it gives.
    /// </summary>
    public static IReadOnlyList<EmbeddingDeviceOption> Options(EmbeddingHardwareEnvironment environment, string? model, EmbeddingModelTraits? traits = null)
    {
        var probe = model ?? "";
        var catalog = traits ?? TraitsOf(model);
        var needed = GpuMemoryNeeded(catalog?.Bytes ?? 0);
        var source = model is null ? EmbeddingDeviceSource.Default : EmbeddingDeviceSource.Profile;
        var options = new List<EmbeddingDeviceOption>
        {
            new(EmbeddingDeviceChoices.Auto, null, true, null, null, model is null ? null : Resolve(environment, EmbeddingDeviceChoices.Auto, source, probe, catalog)),
            new(EmbeddingDeviceChoices.Cpu, null, true, null, null, model is null ? null : Resolve(environment, EmbeddingDeviceChoices.Cpu, source, probe, catalog)),
        };
        var blocked = environment.GpuUnsupported ?? (environment.Configured == EmbeddingAcceleration.Cpu ? EmbeddingHardwareReasons.ConfigurationCpu : null);
        foreach (var gpu in environment.Gpus)
        {
            var reason = blocked ?? (needed > 0 && gpu.UsableMemoryBytes > 0 && needed > gpu.UsableMemoryBytes ? EmbeddingHardwareReasons.GpuMemory : null)
                ?? (catalog?.GpuRecommended == true && gpu.ResetRisk ? EmbeddingHardwareReasons.IntegratedFp16 : null);
            string? warning = null;
            if (reason is null)
            {
                if (gpu.Backend == EmbeddingGpuBackend.CoreML) warning = EmbeddingDeviceWarnings.CoreMlUnverified;
                else if (!gpu.DiscreteLike) warning = EmbeddingDeviceWarnings.IntegratedGpu;
                else if (catalog is not null && !catalog.AutomaticGpu) warning = EmbeddingDeviceWarnings.CpuModel;
                else if (catalog is null && model is not null) warning = EmbeddingDeviceWarnings.UntestedModel;
            }
            var choice = EmbeddingDeviceChoices.Gpu(gpu);
            options.Add(new EmbeddingDeviceOption(choice, gpu, reason is null, reason, warning, model is null ? null : Resolve(environment, choice, source, probe, catalog)));
        }
        return options;
    }

    /// <summary>
    /// The GPUs DirectML can use: the hardware adapters in DXGI order, each matched to the chat runtime's Vulkan device by LUID (or, without
    /// LUIDs, by vendor, device id and name when that is unambiguous), so both lists use the same stable id for the same GPU.
    /// </summary>
    public static IReadOnlyList<EmbeddingGpu> Match(IReadOnlyList<DxgiAdapter> adapters, IReadOnlyList<GpuDevice> vulkan)
    {
        var hardware = adapters.Where(a => !a.Software).ToList();
        // Name-based ids of adapters without a Vulkan match are numbered like the chat runtime numbers identical cards.
        var unmatched = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<EmbeddingGpu>(hardware.Count);
        foreach (var adapter in hardware)
        {
            var device = vulkan.FirstOrDefault(d => d.Luid is { } luid && string.Equals(luid, adapter.Luid, StringComparison.OrdinalIgnoreCase));
            if (device is null && vulkan.All(d => d.Luid is null))
            {
                var candidates = vulkan.Where(d => d.VendorId == adapter.VendorId && d.DeviceId == adapter.DeviceId && d.Kind != GpuDeviceKind.Cpu).ToList();
                if (candidates.Count == 1 && hardware.Count(a => a.VendorId == adapter.VendorId && a.DeviceId == adapter.DeviceId) == 1) device = candidates[0];
            }
            string stableId;
            if (device is not null) stableId = device.StableId;
            else
            {
                var key = $"{adapter.VendorId}:{adapter.DeviceId}:{adapter.Name}";
                var ordinal = unmatched[key] = unmatched.GetValueOrDefault(key) + 1;
                stableId = DeviceIdentity.Of(new GpuDevice { Index = adapter.Index, Name = adapter.Name, VendorId = adapter.VendorId, DeviceId = adapter.DeviceId, NameOrdinal = ordinal });
            }
            result.Add(new EmbeddingGpu
            {
                StableId = stableId, Name = adapter.Name, AdapterIndex = adapter.Index, VulkanIndex = device?.Index,
                Kind = device?.Kind ?? GpuDeviceKind.Other, VendorId = adapter.VendorId, DeviceId = adapter.DeviceId,
                DedicatedMemoryBytes = adapter.DedicatedVideoMemory, SharedMemoryBytes = adapter.SharedSystemMemory, Luid = adapter.Luid,
                DriverVersion = adapter.DriverVersion,
            });
        }
        return result;
    }

    /// <summary>
    /// The GPUs the chat runtime's Vulkan probe found (no DXGI: Linux, macOS), as the Hardware tab lists them where embeddings cannot use
    /// them: same stable ids as the chat models, no DirectML adapter (<see cref="EmbeddingGpu.AdapterIndex"/> -1). CPUs and software
    /// renderers (llvmpipe) are left out.
    /// </summary>
    public static IReadOnlyList<EmbeddingGpu> FromVulkan(IReadOnlyList<GpuDevice> vulkan) =>
        vulkan.Where(d => d.Kind != GpuDeviceKind.Cpu && d.Supported).Select(d => new EmbeddingGpu
        {
            StableId = d.StableId, Name = d.Name, AdapterIndex = -1, VulkanIndex = d.Index, Kind = d.Kind, VendorId = d.VendorId, DeviceId = d.DeviceId,
            DedicatedMemoryBytes = d.MemoryBytes, Luid = d.Luid,
            DriverVersion = d.DriverVersion == 0 ? null : d.DriverVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }).ToList();

    /// <summary>
    /// Pairs the NVIDIA GPUs of the driver (NVML, <c>/proc/driver/nvidia</c>; <see cref="LinuxGpuReport.Nvidia"/>) with the NVIDIA devices of the
    /// Vulkan list: by PCI address, else by UUID, else the only one left on each side. A GPU only the driver lists has no Vulkan device (null).
    /// The pairs are in PCI bus order (the <c>CUDA_DEVICE_ORDER=PCI_BUS_ID</c> order).
    /// </summary>
    internal static IReadOnlyList<(LinuxNvidiaGpu Driver, GpuDevice? Vulkan)> PairNvidia(IReadOnlyList<GpuDevice> vulkan, IReadOnlyList<LinuxNvidiaGpu> driver)
    {
        // The chat runtime's devices: Vulkan's, or an acceleration pack's CUDA devices where Vulkan lists none (they carry the driver's UUID).
        var free = vulkan.Where(d => d.VendorId == 0x10DE && d.Backend is GpuBackends.Vulkan or GpuBackends.Cuda && d.Kind != GpuDeviceKind.Cpu).ToList();
        var ordered = driver.OrderBy(g => g.PciAddress ?? "￿", StringComparer.Ordinal).ThenBy(g => g.Index).ToList();
        var pairs = new GpuDevice?[ordered.Count];
        for (var i = 0; i < ordered.Count; i++)
        {
            var g = ordered[i];
            var match = free.FirstOrDefault(d => g.PciAddress is { } pci && string.Equals(d.PciAddress, pci, StringComparison.OrdinalIgnoreCase))
                        ?? free.FirstOrDefault(d => g.Uuid is { } uuid && string.Equals(d.Uuid, uuid, StringComparison.OrdinalIgnoreCase));
            if (match is null) continue;
            pairs[i] = match;
            free.Remove(match);
        }
        // Neither side knows a PCI address or UUID (an old Vulkan driver): the single NVIDIA GPU on both sides is the same one.
        var open = Enumerable.Range(0, ordered.Count).Where(i => pairs[i] is null).ToList();
        if (open.Count == 1 && free.Count == 1) pairs[open[0]] = free[0];
        return ordered.Select((g, i) => (g, pairs[i])).ToList();
    }

    /// <summary>
    /// Linux: merges the NVIDIA GPUs of the driver into a GPU list (<see cref="PairNvidia"/>): a GPU the list has through Vulkan keeps what only
    /// Vulkan knows (its id, index, kind) and takes the video memory and the driver version from the driver where Vulkan reports none; a GPU the
    /// list lacks (<paramref name="addMissing"/>; the hardware overview, never the GPUs embedding models are offered) is added as
    /// <see cref="EmbeddingGpu.NvmlOnly"/> with the id <c>nvidia:&lt;uuid&gt;</c> (<c>nvidia:&lt;index&gt;</c>), the id the acceleration packs
    /// know it by. Never lists a GPU twice.
    /// </summary>
    internal static IReadOnlyList<EmbeddingGpu> MergeNvidiaDriver(IReadOnlyList<EmbeddingGpu> list, IReadOnlyList<GpuDevice> vulkan, LinuxGpuReport? report, bool addMissing)
    {
        if (report is null || report.Nvidia.Count == 0) return list;
        var result = list.ToList();
        var claimed = new HashSet<int>();
        var open = new List<(LinuxNvidiaGpu Driver, string Id)>();
        var index = 0;
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        foreach (var (driver, device) in PairNvidia(vulkan, report.Nvidia))
        {
            var id = "nvidia:" + (driver.Uuid ?? index.ToString(System.Globalization.CultureInfo.InvariantCulture));
            index++;
            // The same GPU by any of its ids: the paired device's, the driver's own, its UUID or PCI address (a list built from an earlier
            // result, a pack's CUDA device).
            var at = Find(g => (device is not null && g.StableId == device.StableId) || g.StableId == id
                || (driver.Uuid is { } uuid && Same(g.StableId, DeviceIdentity.UuidPrefix + uuid))
                || (driver.PciAddress is { } pci && Same(g.StableId, DeviceIdentity.PciPrefix + pci)));
            if (at >= 0) Merge(at, driver);
            else open.Add((driver, id));
        }
        // A source without a hardware id names the GPU by its name only (name:10de:0000:tesla-t4, #2): paired with the driver's GPUs of that
        // name in order. One the driver does not need any more (all its GPUs of that name are listed by a hardware id) is the same GPU listed
        // twice and is left out: never "4x Tesla T4" for two cards (Kaggle 2x Tesla T4, 2026-12-03).
        bool NameOnly(EmbeddingGpu g) => g.VendorId == 0x10DE && g.StableId.StartsWith(DeviceIdentity.NamePrefix, StringComparison.Ordinal);
        foreach (var (driver, id) in open)
        {
            var at = Find(g => NameOnly(g) && Same(g.Name.Trim(), driver.Name.Trim()));
            if (at >= 0) Merge(at, driver);
            else if (addMissing)
            {
                result.Add(new EmbeddingGpu
                {
                    StableId = id, Name = driver.Name, AdapterIndex = -1, Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE,
                    DedicatedMemoryBytes = driver.MemoryTotalBytes ?? 0, DriverVersion = driver.DriverVersion, NvmlOnly = true,
                });
                claimed.Add(result.Count - 1);
            }
        }
        var duplicates = Enumerable.Range(0, result.Count)
            .Where(i => NameOnly(result[i]) && !claimed.Contains(i) && report.Nvidia.Any(d => Same(d.Name.Trim(), result[i].Name.Trim()))).ToHashSet();
        return duplicates.Count == 0 ? result : result.Where((_, i) => !duplicates.Contains(i)).ToList();

        int Find(Func<EmbeddingGpu, bool> match)
        {
            for (var i = 0; i < result.Count; i++)
                if (!claimed.Contains(i) && match(result[i])) return i;
            return -1;
        }

        void Merge(int at, LinuxNvidiaGpu driver)
        {
            var known = result[at];
            result[at] = known with
            {
                // Found without Vulkan unless it is a Vulkan device (a pack's CUDA device or the driver's own entry is not).
                NvmlOnly = known.NvmlOnly || !vulkan.Any(v => v.Backend == GpuBackends.Vulkan && v.StableId == known.StableId),
                DedicatedMemoryBytes = known.DedicatedMemoryBytes > 0 ? known.DedicatedMemoryBytes : driver.MemoryTotalBytes ?? 0,
                DriverVersion = known.DriverVersion is { Length: > 0 } and not "0" ? known.DriverVersion : driver.DriverVersion,
            };
            claimed.Add(at);
        }
    }
}

/// <summary>Why an option works but may not be a good idea (the UI localizes the codes).</summary>
public static class EmbeddingDeviceWarnings
{
    /// <summary>
    /// An integrated GPU: it shares the system memory and is usually slower than the CPU for embeddings; half-precision (fp16) models are
    /// never run on it (<see cref="EmbeddingHardwareReasons.IntegratedFp16"/>).
    /// </summary>
    public const string IntegratedGpu = "integrated-gpu";
    /// <summary>The CoreML device (macOS): implemented, falls back to the CPU on any failure, but not verified on real hardware yet.</summary>
    public const string CoreMlUnverified = "coreml-unverified";
    /// <summary>A model made for the CPU (int8): a fast discrete GPU can still be faster, a small one is usually slower.</summary>
    public const string CpuModel = "cpu-model";
    /// <summary>A model outside the catalog: not tested on the GPU.</summary>
    public const string UntestedModel = "untested-model";
}

/// <summary>Codes of the risks of using a device in a device pool; the device stays usable.</summary>
public static class EmbeddingPoolWarnings
{
    /// <summary>An integrated GPU (DirectML): Windows resets it when its work takes longer than the GPU timeout.</summary>
    public const string IntegratedGpuReset = "integrated-gpu-reset";

    private const string IntegratedGpuResetText =
        "Windows resets an integrated GPU whose work takes longer than its timeout; ContextIndex sends it small batches and moves its work to the other devices if it resets.";

    /// <summary>The English text of a code (a pool device's <c>Warning</c> for schedulers, the API and the CLI; the UI shows its own translation).</summary>
    public static string Describe(string code) => code == IntegratedGpuReset ? IntegratedGpuResetText : code;

    /// <summary>The code of a pool device's warning text (null: no warning, or a text without a code).</summary>
    public static string? CodeOf(string? warning) => warning == IntegratedGpuResetText ? IntegratedGpuReset : null;
}

/// <summary>One option of a device choice: whether it can work here (else why not), a warning, and the placement it gives the model.</summary>
/// <param name="Choice">"auto", "cpu" or "gpu:&lt;id&gt;".</param>
/// <param name="Gpu">The GPU of a GPU option.</param>
/// <param name="Enabled">The option can work on this machine and build for the model.</param>
/// <param name="Reason"><see cref="EmbeddingHardwareReasons"/> when not enabled.</param>
/// <param name="Warning"><see cref="EmbeddingDeviceWarnings"/>: works, but is usually slower.</param>
/// <param name="Plan">Where the model runs with this option (null for the default of all models).</param>
public sealed record EmbeddingDeviceOption(string Choice, EmbeddingGpu? Gpu, bool Enabled, string? Reason, string? Warning, EmbeddingDevicePlan? Plan);
