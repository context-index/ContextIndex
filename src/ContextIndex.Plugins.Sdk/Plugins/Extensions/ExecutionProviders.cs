// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// Hardware acceleration beyond the built-in DirectML, CoreML and Vulkan (extension point <c>execution-providers</c>): ONNX Runtime execution
/// providers such as CUDA, TensorRT for RTX, MIGraphX or OpenVINO for local embedding models, and the native llama.cpp build for chat models.
/// Several packs can be active together (one per vendor: NVIDIA, AMD, Intel); the host asks each what it can use on this machine
/// (<see cref="Detect"/>), lets administrators choose the provider per GPU, configures the ONNX Runtime session of a GPU embedding model
/// with the chosen pack and falls back to its own execution provider when the pack declines or fails.
/// </summary>
/// <remarks>
/// <para>Contract 1: <see cref="Detect"/>, <see cref="ConfigureEmbeddingSession"/> (the pack adds its provider to the host's
/// <c>SessionOptions</c> itself) and <see cref="SelectChatBackend"/>.</para>
/// <para>Contract 2 (<see cref="IPluginExtension.ContractVersion"/> 2): the host applies the pack's plan (<see cref="PlanEmbeddingSession"/>)
/// and registers the provider libraries the detection names with its own ONNX Runtime (one ONNX Runtime per process), so a pack needs no
/// reference to ONNX Runtime; components are installed on an administrator's request (<see cref="InstallAsync"/>). Every method may throw
/// <see cref="PluginWorkRefusedException"/> (no usable licence): the host then keeps the built-in behaviour and every setting.</para>
/// </remarks>
public interface IExecutionProviderPack : IPluginExtension
{
    /// <summary>The execution providers the pack offers (for example <c>cuda</c>, <c>tensorrt-rtx</c>).</summary>
    IReadOnlyList<string> Providers { get; }

    /// <summary>
    /// What the pack can use on this machine (called when the administration page opens and before a model loads; keep it fast - no download,
    /// no network). With <see cref="ExecutionProviderDetectionRequest.Prepare"/> installed components are made loadable (local only) and their
    /// libraries are reported in <see cref="ExecutionProviderDetection.Libraries"/>.
    /// </summary>
    ExecutionProviderDetection Detect(ExecutionProviderDetectionRequest request);

    /// <summary>
    /// Configures the ONNX Runtime session of an embedding model for a GPU (contract 1). <see cref="EmbeddingSessionRequest.SessionOptions"/> is the
    /// <c>Microsoft.ML.OnnxRuntime.SessionOptions</c> of the host's ONNX Runtime. Returns <see cref="ExecutionProviderResult.Declined"/> to leave
    /// the device to the built-in execution provider, or a failure with the reason (the host then uses the built-in one). Packs of contract 2
    /// return <see cref="ExecutionProviderResult.Declined"/> here and answer <see cref="PlanEmbeddingSession"/>.
    /// </summary>
    ExecutionProviderResult ConfigureEmbeddingSession(EmbeddingSessionRequest request);

    /// <summary>
    /// The native llama.cpp build for chat models, or null for the built-in choice (Vulkan or the CPU). Asked once, before the first chat model
    /// loads in the process.
    /// </summary>
    ChatNativeBackend? SelectChatBackend(ChatBackendRequest request) => null;

    /// <summary>
    /// Contract 2: how the host configures the session of an embedding model on a GPU with the pack's provider (null: the pack declines and the
    /// host asks <see cref="ConfigureEmbeddingSession"/>). The host registers the provider's library (<see cref="ExecutionProviderDetection.Libraries"/>)
    /// with its ONNX Runtime and appends the provider with the ONNX Runtime device that matches the GPU (vendor, device id, adapter LUID).
    /// </summary>
    ExecutionProviderSessionPlan? PlanEmbeddingSession(EmbeddingSessionRequest request) => null;

    /// <summary>
    /// Contract 2: installs a component the detection listed with <see cref="ExecutionProviderComponent.CanInstall"/> (an administrator's
    /// explicit action; may download, verifies what it downloads). Returns the detection afterwards; throws with a plain reason on failure.
    /// </summary>
    Task<ExecutionProviderDetection> InstallAsync(ExecutionProviderInstallRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("This acceleration pack installs nothing.");
}

/// <summary>A GPU as the host sees it.</summary>
/// <param name="Id">The host's stable device id (the embedding device id: the Vulkan device's stable id when it was matched, else <c>dxgi:&lt;index&gt;</c>).</param>
/// <param name="AdapterIndex">The DXGI adapter index (Windows) or -1.</param>
/// <param name="Vendor">Vendor name when known (<c>NVIDIA</c>, <c>AMD</c>, <c>Intel</c>, <c>Apple</c>, <c>Qualcomm</c>).</param>
public sealed record ExecutionDevice(string Id, string Name, string? Vendor, int AdapterIndex, long MemoryBytes, bool Integrated)
{
    /// <summary>The PCI vendor id (0x10DE NVIDIA, 0x1002 AMD, 0x8086 Intel), 0 when unknown.</summary>
    public uint VendorId { get; init; }
    /// <summary>The PCI device id, 0 when unknown.</summary>
    public uint DeviceId { get; init; }
    /// <summary>The Windows adapter LUID (decimal, as ONNX Runtime reports it), when known.</summary>
    public string? Luid { get; init; }
    /// <summary>The GPU driver version, when known.</summary>
    public string? DriverVersion { get; init; }
}

/// <param name="Devices">The GPUs the host found.</param>
/// <param name="OperatingSystem">The host's description of the operating system (<c>RuntimeInformation.OSDescription</c>); see <see cref="Platform"/>.</param>
public sealed record ExecutionProviderDetectionRequest(IReadOnlyList<ExecutionDevice> Devices, string OperatingSystem, string ProcessArchitecture,
    string OnnxRuntimeVersion)
{
    /// <summary>windows, linux, macos or other.</summary>
    public string Platform { get; init; } = "other";
    /// <summary>The Windows build number (26100 = Windows 11 24H2), 0 elsewhere.</summary>
    public int OsBuild { get; init; }
    /// <summary>The pack's own folder in the data directory (downloaded runtimes, caches); created by the host.</summary>
    public string? DataDirectory { get; init; }
    /// <summary>The folder the plugin was installed into (its native files), when the host knows it.</summary>
    public string? PluginDirectory { get; init; }
    /// <summary>Provider libraries the administrators named (<c>ContextIndex:Acceleration:ProviderLibraries</c>), by provider name.</summary>
    public IReadOnlyDictionary<string, string> ConfiguredLibraries { get; init; } = new Dictionary<string, string>();
    /// <summary>Make installed components loadable (local only, never a download) and report their libraries.</summary>
    public bool Prepare { get; init; }
    /// <summary>The host is a container image (Docker): the GPU runtime comes from the image and the container toolkit.</summary>
    public bool Container { get; init; }
    /// <summary>The administrators allow vendor downloads (<c>ContextIndex:Acceleration:AllowDownloads</c>); false: offline, only what is installed or configured.</summary>
    public bool DownloadsAllowed { get; init; } = true;
    /// <summary>
    /// Plugin API 1.6: where the host runs as far as the GPUs are concerned (<see cref="ExecutionEnvironments"/>): <c>native</c>, <c>wsl2</c>
    /// (Windows Subsystem for Linux 2: the GPUs of Windows through <c>/dev/dxg</c>, no GPU kernel driver, no <c>/sys/class/drm</c>) or
    /// <c>container</c>. Older hosts leave <c>native</c>.
    /// </summary>
    public string Environment { get; init; } = ExecutionEnvironments.Native;
}

/// <summary>The values of <see cref="ExecutionProviderDetectionRequest.Environment"/> (plugin API 1.6).</summary>
public static class ExecutionEnvironments
{
    /// <summary>The operating system's own GPU drivers (Windows, macOS, Linux; also a virtual machine with a passed-through GPU).</summary>
    public const string Native = "native";
    /// <summary>
    /// Windows Subsystem for Linux 2 (also Docker Desktop's containers on Windows): the GPUs are reached through <c>/dev/dxg</c> and the Windows
    /// driver's libraries in <c>/usr/lib/wsl/lib</c>; ONNX Runtime's device discovery (which reads <c>/sys/class/drm</c>) finds no GPU there.
    /// </summary>
    public const string Wsl2 = "wsl2";
    /// <summary>A container on a native Linux kernel (the GPU runtime comes from the image and the vendor's container toolkit).</summary>
    public const string Container = "container";
}

/// <summary>The outcome of <see cref="IExecutionProviderPack.Detect"/>.</summary>
/// <param name="Usable">Device id → the execution provider the pack would use for it by default.</param>
/// <param name="Problems">Why the pack cannot help (missing driver, unsupported GPU); plain text, no secrets.</param>
public sealed record ExecutionProviderDetection(IReadOnlyDictionary<string, string> Usable, IReadOnlyList<string> Problems)
{
    public static ExecutionProviderDetection None(string reason) => new(new Dictionary<string, string>(), [reason]);

    /// <summary>Contract 2: every provider the pack offers per device, with its state (also the ones that need an install first).</summary>
    public IReadOnlyList<ExecutionProviderOffer> Offers { get; init; } = [];
    /// <summary>Contract 2: what the pack needs on this machine (vendor runtimes, Windows ML providers) and whether it is installed.</summary>
    public IReadOnlyList<ExecutionProviderComponent> Components { get; init; } = [];
    /// <summary>Contract 2: ONNX Runtime plugin libraries the host registers with its ONNX Runtime (provider name → library path).</summary>
    public IReadOnlyList<ExecutionProviderLibrary> Libraries { get; init; } = [];
}

/// <summary>The states of offers and components.</summary>
public static class ExecutionProviderStates
{
    /// <summary>Usable now.</summary>
    public const string Ready = "ready";
    /// <summary>Installed; made loadable by a detection with <see cref="ExecutionProviderDetectionRequest.Prepare"/> (local).</summary>
    public const string Installed = "installed";
    /// <summary>Available for this machine but not installed: <see cref="IExecutionProviderPack.InstallAsync"/>.</summary>
    public const string NotInstalled = "not-installed";
    /// <summary>Not available here (the detail says why).</summary>
    public const string Unavailable = "unavailable";
    /// <summary>Installing, preparing or loading it failed (the detail says why).</summary>
    public const string Failed = "failed";
}

/// <summary>A provider the pack can use for a device.</summary>
/// <param name="Provider">The pack's provider id (one of <see cref="IExecutionProviderPack.Providers"/>).</param>
/// <param name="State"><see cref="ExecutionProviderStates"/>.</param>
/// <param name="Components">The components it needs (<see cref="ExecutionProviderComponent.Id"/>).</param>
/// <param name="Detail">What an administrator can do, or why it cannot be used (English).</param>
public sealed record ExecutionProviderOffer(string DeviceId, string Provider, string DisplayName, string State, IReadOnlyList<string> Components, string? Detail);

/// <summary>Something the pack installs or uses: a vendor runtime it downloads, a Windows ML provider, a configured library.</summary>
/// <param name="Id">Stable id within the pack (<c>cuda-runtime</c>, <c>windows-ml:NvTensorRTRTXExecutionProvider</c>).</param>
/// <param name="Source">download, windows-ml, configured, container or built-in.</param>
/// <param name="State"><see cref="ExecutionProviderStates"/>.</param>
/// <param name="DownloadBytes">What an install downloads (0: nothing or unknown).</param>
/// <param name="Licenses">The vendor licences that apply to what is downloaded.</param>
/// <param name="RequiresLicenseAcceptance">The administrator must accept <paramref name="Licenses"/> before the install.</param>
/// <param name="CanInstall">An administrator can install it here now.</param>
/// <param name="Detail">Why it cannot be installed (offline, unsupported), or what it is (English).</param>
public sealed record ExecutionProviderComponent(string Id, string DisplayName, string Source, string State, string? Version, long DownloadBytes,
    IReadOnlyList<ExecutionProviderLicense> Licenses, bool RequiresLicenseAcceptance, bool CanInstall, string? Detail);

/// <summary>A vendor licence (name and where to read it).</summary>
public sealed record ExecutionProviderLicense(string Name, string Url);

/// <summary>An ONNX Runtime plugin execution-provider library (registered once per process with <c>RegisterExecutionProviderLibrary</c>).</summary>
/// <param name="Provider">The ONNX Runtime provider name the library registers (<c>CUDAExecutionProvider</c>, <c>NvTensorRTRTXExecutionProvider</c>).</param>
/// <param name="Path">The full path of the library.</param>
public sealed record ExecutionProviderLibrary(string Provider, string Path);

/// <param name="SessionOptions">The <c>Microsoft.ML.OnnxRuntime.SessionOptions</c> to add the execution provider to.</param>
/// <param name="Device">The GPU the host chose for the model.</param>
/// <param name="Model">The model name of the embedding profile.</param>
public sealed record EmbeddingSessionRequest(object SessionOptions, ExecutionDevice Device, string Model)
{
    /// <summary>The pack's provider the administrators chose for the device (null: the pack's default for it).</summary>
    public string? Provider { get; init; }
    /// <summary>A folder in the data directory for the provider's caches (compiled engines), when the host gives one.</summary>
    public string? CacheDirectory { get; init; }
    /// <summary>The pack's own folder in the data directory (<see cref="ExecutionProviderDetectionRequest.DataDirectory"/>).</summary>
    public string? DataDirectory { get; init; }
}

/// <summary>What <see cref="IExecutionProviderPack.ConfigureEmbeddingSession"/> did.</summary>
/// <param name="Provider">The execution provider that was added (null unless configured).</param>
public sealed record ExecutionProviderResult(bool Configured, string? Provider, string? Problem)
{
    public static ExecutionProviderResult Declined { get; } = new(false, null, null);
    public static ExecutionProviderResult Done(string provider) => new(true, provider, null);
    public static ExecutionProviderResult Failed(string problem) => new(false, null, problem);
}

/// <summary>How the host configures an embedding session with a pack's provider (contract 2).</summary>
/// <param name="Provider">The pack's provider id (statistics, status).</param>
/// <param name="OrtProvider">The ONNX Runtime provider name of its device (<c>CUDAExecutionProvider</c>).</param>
/// <param name="ProviderOptions">The provider's options.</param>
public sealed record ExecutionProviderSessionPlan(string Provider, string OrtProvider, IReadOnlyDictionary<string, string> ProviderOptions)
{
    /// <summary>Session configuration entries.</summary>
    public IReadOnlyDictionary<string, string> SessionConfig { get; init; } = new Dictionary<string, string>();
}

/// <summary>An administrator's install of a component (contract 2).</summary>
/// <param name="Detection">The current detection request (platform, devices, data directory).</param>
/// <param name="Component">The component id (<see cref="ExecutionProviderComponent.Id"/>).</param>
/// <param name="LicenseAccepted">The administrator accepted the component's vendor licences.</param>
public sealed record ExecutionProviderInstallRequest(ExecutionProviderDetectionRequest Detection, string Component, bool LicenseAccepted)
{
    /// <summary>Progress of downloads (bytes done, total; the host shows it).</summary>
    public IProgress<ExecutionProviderInstallProgress>? Progress { get; init; }
}

/// <param name="Stage">What is being done (English: "Downloading cuDNN 9.28").</param>
/// <param name="BytesDone">Bytes downloaded so far in this stage.</param>
/// <param name="BytesTotal">Bytes of this stage (0: unknown).</param>
public sealed record ExecutionProviderInstallProgress(string Stage, long BytesDone, long BytesTotal);

/// <param name="Devices">The GPUs the host found.</param>
public sealed record ChatBackendRequest(IReadOnlyList<ExecutionDevice> Devices, string OperatingSystem, string ProcessArchitecture)
{
    /// <summary>windows, linux, macos or other.</summary>
    public string Platform { get; init; } = "other";
    /// <summary>The pack's own folder in the data directory.</summary>
    public string? DataDirectory { get; init; }
    /// <summary>The LLamaSharp version of the host (a native llama.cpp build must match it).</summary>
    public string? LlamaSharpVersion { get; init; }
}

/// <summary>A native llama.cpp build for chat models.</summary>
/// <param name="Name">Shown in the status ("CUDA 12").</param>
/// <param name="LlamaLibraryPath">Full path of the llama library of the build (inside the plugin's or its data directory).</param>
/// <param name="UseCuda">The build is a CUDA build (the host tells LLamaSharp).</param>
public sealed record ChatNativeBackend(string Name, string? LlamaLibraryPath, bool UseCuda);
