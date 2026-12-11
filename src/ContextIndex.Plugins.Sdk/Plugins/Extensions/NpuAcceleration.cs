// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// NPU execution providers for local embedding models (extension point <c>npu-acceleration</c>). The pack knows the vendors' providers: where
/// they come from on this computer (the Windows ML execution-provider catalog, a configured library, CoreML's Neural Engine), how to install a
/// missing one (on an administrator's request only) and the session options of each (compiled-model caches, precision, device type). The host
/// registers the provider libraries with its own ONNX Runtime, lists their NPUs, compiles and checks models in a worker process, places
/// prepared models on the NPU and falls back to the GPU or the CPU whenever the pack declines, fails or is not licensed.
/// </summary>
/// <remarks>
/// Every method may throw <see cref="PluginWorkRefusedException"/> (no usable licence): the host then reports the NPU as needing the plugin's
/// licence and keeps every setting. Methods run on the host's thread pool; <see cref="DetectAsync"/> must be fast unless
/// <see cref="NpuPackRequest.Prepare"/> is set.
/// </remarks>
public interface INpuAccelerationPack : IPluginExtension
{
    /// <summary>
    /// The NPU execution providers for this computer. With <see cref="NpuPackRequest.Prepare"/> the installed ones are made loadable
    /// (local only, never a download) and their <see cref="NpuPackProvider.LibraryPath"/> is set.
    /// </summary>
    Task<NpuPackDetection> DetectAsync(NpuPackRequest request, CancellationToken cancellationToken);

    /// <summary>Installs a provider that <see cref="DetectAsync"/> listed as <see cref="NpuPackProviderStates.NotInstalled"/> (an administrator's explicit action; may download).</summary>
    Task<NpuPackDetection> InstallAsync(NpuPackRequest request, string provider, CancellationToken cancellationToken);

    /// <summary>The provider options and session configuration of one compiled shape of a model on a provider (pure; called in the host process).</summary>
    Task<NpuSessionDescription> DescribeSessionAsync(NpuSessionRequest request, CancellationToken cancellationToken);
}

/// <summary>What the host tells the pack about this process.</summary>
/// <param name="OperatingSystem">windows, linux or macos.</param>
/// <param name="ProcessArchitecture">x64, arm64, ...</param>
/// <param name="OsBuild">The Windows build number (26100 = Windows 11 24H2), 0 elsewhere.</param>
/// <param name="DataDirectory">The pack's own folder in the data directory (links, caches it keeps).</param>
/// <param name="PackDirectory">The folder the pack was installed into (its native files), when the host knows it.</param>
/// <param name="ConfiguredLibraries">Provider libraries the administrators named (<c>ContextIndex:Embeddings:Npu:ProviderLibraries</c>), by provider name.</param>
/// <param name="Prepare">Make installed providers loadable and report their library paths (local).</param>
public sealed record NpuPackRequest(string OperatingSystem, string ProcessArchitecture, int OsBuild, string OnnxRuntimeVersion, string DataDirectory,
    string? PackDirectory, IReadOnlyDictionary<string, string> ConfiguredLibraries, bool Prepare);

/// <summary>The state of a provider the pack reports.</summary>
public static class NpuPackProviderStates
{
    /// <summary>Loadable now (<see cref="NpuPackProvider.LibraryPath"/> set, or built into ONNX Runtime).</summary>
    public const string Ready = "ready";
    /// <summary>Installed; made loadable by a detection with <see cref="NpuPackRequest.Prepare"/>.</summary>
    public const string Installed = "installed";
    /// <summary>Available for this computer but not installed: <see cref="INpuAccelerationPack.InstallAsync"/>.</summary>
    public const string NotInstalled = "not-installed";
    /// <summary>Preparing or locating it failed (<see cref="NpuPackProvider.Detail"/>).</summary>
    public const string Failed = "failed";
}

/// <summary>An NPU execution provider.</summary>
/// <param name="Name">The ONNX Runtime provider name (<c>VitisAIExecutionProvider</c>, <c>OpenVINOExecutionProvider</c>, <c>QNNExecutionProvider</c>, <c>CoreMLExecutionProvider</c>).</param>
/// <param name="Source">windows-ml, configured or built-in.</param>
/// <param name="State"><see cref="NpuPackProviderStates"/>.</param>
/// <param name="LibraryPath">The plugin library to register with ONNX Runtime (null: built into ONNX Runtime, or not ready).</param>
/// <param name="CanInstall">An administrator can install it here.</param>
/// <param name="Detail">Why it failed or what to do (English, no secrets).</param>
public sealed record NpuPackProvider(string Name, string Vendor, string DisplayName, string Source, string State, string? Version, bool Certified, string? LibraryPath,
    bool CanInstall, string? Detail);

/// <summary>The outcome of a detection.</summary>
/// <param name="Unavailable">Why no provider can be used here (an NPU support reason such as <c>npu-unsupported-os</c>), null when one can.</param>
public sealed record NpuPackDetection(IReadOnlyList<NpuPackProvider> Providers, string? Unavailable, string? Detail);

/// <summary>One compiled shape of a model on a provider.</summary>
/// <param name="CacheDirectory">The host's cache folder of the provider (compiled models persist there).</param>
/// <param name="CacheKey">A key unique per model file, provider version and shape.</param>
public sealed record NpuSessionRequest(string Provider, string? ProviderVersion, string Model, int Batch, int Sequence, string CacheDirectory, string CacheKey);

/// <summary>How the host configures the session of a shape.</summary>
/// <param name="ProviderOptions">The provider's options (appended with the NPU's device).</param>
/// <param name="SessionConfig">Session configuration entries (e.g. an EPContext model to write).</param>
/// <param name="CompiledModelPath">A compiled model the provider writes itself, loaded instead of the model once it exists (null: the provider caches internally).</param>
/// <param name="AppendByName">Append the provider by name instead of by device (providers built into ONNX Runtime, such as CoreML).</param>
public sealed record NpuSessionDescription(IReadOnlyDictionary<string, string> ProviderOptions, IReadOnlyDictionary<string, string> SessionConfig,
    string? CompiledModelPath, bool AppendByName = false);
