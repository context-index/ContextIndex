// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ContextIndex.Core.Plugins;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>The native llama.cpp library of this process (chosen once: Vulkan or CPU) and the compute devices ggml registered.</summary>
public sealed record LlamaNativeInfo
{
    /// <summary>The Vulkan build was loaded (otherwise the CPU build).</summary>
    public bool Vulkan { get; init; }
    public bool HasGpuBackend => Vulkan || Devices.Any(d => d.Backend is GpuBackends.Metal or GpuBackends.Cuda);
    /// <summary>"llama.cpp Vulkan", "llama.cpp CPU (AVX512)".</summary>
    public required string Description { get; init; }
    public IReadOnlyList<LlamaDevice> Devices { get; init; } = [];
    /// <summary>The Vulkan devices visible to ggml, as Vulkan loader indices (<c>GGML_VK_VISIBLE_DEVICES</c>), in ggml's order.</summary>
    public IReadOnlyList<int> VisibleVulkanDevices { get; init; } = [];
    /// <summary>The name of the llama.cpp build an acceleration pack chose ("CUDA 12"), null when none did (Vulkan or the CPU build).</summary>
    public string? PackBackend { get; init; }
    /// <summary>
    /// Why the GPUs of an acceleration pack have no GPU backend in this process (the pack offered them, but offered no build when the native
    /// runtime loaded, or its build could not be loaded); null otherwise. Part of the chat model's fallback detail.
    /// </summary>
    public string? PackFailure { get; init; }
}

/// <summary>Which native llama.cpp build a process loads for chat models (<see cref="LlamaNativeSelection.Choose"/>).</summary>
/// <param name="Pack">The acceleration pack's build (CUDA), which wins over Vulkan; null: none.</param>
/// <param name="Vulkan">The built-in Vulkan build (only when Vulkan lists a usable GPU and no pack build was chosen).</param>
/// <param name="PackFailure">The pack offered GPUs for chat models but no build now: why the CPU build runs (null otherwise).</param>
public sealed record LlamaNativeChoice(ChatNativeBackend? Pack, bool Vulkan, string? PackFailure);

/// <summary>
/// The choice of the native llama.cpp build, once per process before the first chat model loads: the build of an active acceleration pack when
/// it offers one (llama.cpp's CUDA build: the pack's GPUs are CUDA devices), else the built-in Vulkan build when Vulkan lists a usable GPU,
/// else the CPU build. Vulkan never stands in for a pack's GPUs: on a CUDA-only machine (no Vulkan ICD) the Vulkan build lists no GPU.
/// </summary>
public static class LlamaNativeSelection
{
    /// <param name="vulkanGpu">The Vulkan probe lists a usable GPU (macOS: Metal, which the CPU/Metal build serves).</param>
    /// <param name="packGpus">The chat runtime's GPUs are an acceleration pack's (<see cref="ChatNativeBackendHook.Devices"/>).</param>
    /// <param name="select">Asks the packs for their build (<see cref="ChatNativeBackendHook.Select"/>).</param>
    public static LlamaNativeChoice Choose(bool vulkanGpu, bool packGpus, Func<ChatNativeBackend?> select)
    {
        ChatNativeBackend? pack;
        string? failure = null;
        try { pack = select(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            pack = null;
            failure = "choosing the acceleration pack's llama.cpp build failed: " + ex.Message;
        }
        if (pack is null && packGpus)
            failure ??= "the acceleration pack offered its GPUs for chat models but no llama.cpp build when the native runtime was loaded";
        return new LlamaNativeChoice(pack, vulkanGpu && pack?.UseCuda != true, pack is null ? failure : null);
    }
}

/// <summary>A ggml compute device: name ("Vulkan0", "CPU"), description (the GPU's name), type and memory.</summary>
public sealed record LlamaDevice(string Name, string Description, string Type, long FreeBytes, long TotalBytes)
{
    public string Backend => IsVulkan ? GpuBackends.Vulkan
        : (Name.StartsWith("Metal", StringComparison.OrdinalIgnoreCase) || Name.StartsWith("MTL", StringComparison.OrdinalIgnoreCase)) ? GpuBackends.Metal
        : Name.StartsWith("CUDA", StringComparison.OrdinalIgnoreCase) ? GpuBackends.Cuda : GpuBackends.Cpu;
    public bool IsVulkan => Name.StartsWith("Vulkan", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// How a model is loaded: layers on the GPU (0: CPU only; <see cref="int.MaxValue"/>: all) and the ggml device (null: none). A layer split
/// across GPUs (placement plugins) names every ggml device the load may see in <paramref name="SplitDevices"/>, the main one by its position
/// (<paramref name="MainGpu"/>) and each device's share (<paramref name="TensorSplit"/>, same order); llama.cpp's Vulkan backend supports the
/// layer split only (no row split).
/// </summary>
/// <param name="ContextLength">The longest context its generations will ask for; 0: not known.</param>
/// <param name="ReadsImages">The model has an image projector, so its generations may contain images.</param>
public sealed record LlamaLoadOptions(string Path, int GpuLayers, string? Device, IReadOnlyList<string>? SplitDevices = null, int MainGpu = 0,
    IReadOnlyList<float>? TensorSplit = null, int ContextLength = 0, bool ReadsImages = false)
{
    /// <summary>The model is split across several GPUs (llama.cpp split mode "layer").</summary>
    public bool IsSplit => SplitDevices is { Count: > 1 };
}

/// <summary>Per generation: context length, CPU threads, and whether the GPU computes (offloads the cache and host operations).</summary>
/// <param name="ProjectorPath">The model's image projector (mmproj), for requests with images.</param>
public sealed record LlamaGenerateOptions(int ContextLength, int Threads, bool Gpu, string? ProjectorPath = null);

/// <summary>A loaded model (weights held once per process).</summary>
public interface ILlamaModel : IDisposable
{
    string Path { get; }
    int GpuLayers { get; }
    string? Device { get; }
    /// <summary>It can answer requests with images (given a projector); a model loaded without that is loaded again once it has one.</summary>
    bool ReadsImages => true;
    /// <summary>Repeating layers of the model.</summary>
    int LayerCount { get; }
    int CountTokens(string text);
    /// <summary>The prompt for <see cref="GenerateAsync"/>; empty when the runtime renders the messages of the request itself.</summary>
    string ApplyTemplate(IReadOnlyList<ChatPromptMessage> messages);
    IAsyncEnumerable<string> GenerateAsync(string prompt, LlamaGenerateOptions options, GenerationRequest request, GenerationStats stats, CancellationToken cancellationToken);
}

/// <summary>The native llama.cpp layer, abstracted so that the backend's GPU selection and fallbacks are tested without native code.</summary>
public interface ILlamaRuntime
{
    /// <summary>This build ships the Vulkan backend for the current platform (win-x64, linux-x64).</summary>
    bool VulkanBuildAvailable { get; }
    bool GpuBuildAvailable => VulkanBuildAvailable;

    /// <summary>Null until <see cref="Initialize"/> loaded the native library.</summary>
    LlamaNativeInfo? Native { get; }

    /// <summary>
    /// Loads the native library once per process: the Vulkan build when <paramref name="preferVulkan"/> (only the given loader indices are
    /// visible to ggml), else the CPU build; falls back to the CPU build when the Vulkan build cannot be loaded. Later calls return the first result.
    /// </summary>
    LlamaNativeInfo Initialize(bool preferVulkan, IReadOnlyList<int> visibleVulkanDevices, ILogger logger);

    /// <summary>The ggml devices with their current free memory (empty before <see cref="Initialize"/>).</summary>
    IReadOnlyList<LlamaDevice> Devices();

    Task<ILlamaModel> LoadAsync(LlamaLoadOptions options, ILogger logger, CancellationToken cancellationToken);

    /// <summary>
    /// Loads with llama.cpp's <c>progress_callback</c> forwarded to <paramref name="progress"/> (0..1 while the tensors are read and copied to
    /// their devices). The callback returns false once the load is cancelled, which makes llama.cpp stop loading. The default ignores the progress.
    /// </summary>
    Task<ILlamaModel> LoadAsync(LlamaLoadOptions options, IModelLoadProgress? progress, ILogger logger, CancellationToken cancellationToken) =>
        LoadAsync(options, logger, cancellationToken);
}

/// <summary>The real native layer (LLamaSharp). Its methods touch LLamaSharp only through <see cref="LlamaSession"/>, and only when called.</summary>
public sealed class LlamaNativeRuntime : ILlamaRuntime
{
    public bool GpuBuildAvailable => VulkanBuildAvailable || (OperatingSystem.IsMacOS() && NativeRid == "osx-arm64" &&
        File.Exists(Path.Combine(AppContext.BaseDirectory, "runtimes", NativeRid, "native", "libggml-metal.dylib"))) || ChatNativeBackendHook.Devices().Count > 0;

    public bool VulkanBuildAvailable => File.Exists(VulkanLibraryPath);

    /// <summary><c>runtimes/&lt;rid&gt;/native/vulkan/(lib)llama.(dll|so)</c> next to the application, where LLamaSharp looks for it.</summary>
    public static string VulkanLibraryPath =>
        Path.Combine(AppContext.BaseDirectory, "runtimes", NativeRid, "native", "vulkan", OperatingSystem.IsWindows() ? "llama.dll" : "libllama.so");

    /// <summary>The runtime folder LLamaSharp uses on this machine.</summary>
    public static string NativeRid
    {
        get
        {
            var arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
            if (OperatingSystem.IsWindows()) return arm ? "win-arm64" : "win-x64";
            if (OperatingSystem.IsLinux()) return arm ? "linux-arm64" : RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.OrdinalIgnoreCase) ? "linux-musl-x64" : "linux-x64";
            return arm ? "osx-arm64" : "osx-x64";
        }
    }

    // Kept here (not read from LlamaSession) so that status calls never load LLamaSharp.
    private LlamaNativeInfo? native;

    public LlamaNativeInfo? Native => native;

    /// <summary>The folder of CUDA's compiled kernels below the chat models folder (a dot folder: never listed as a model).</summary>
    public const string CudaCacheFolder = ".cuda-cache";

    private readonly string? cudaCacheDirectory;
    private readonly bool useEngine;

    public LlamaNativeRuntime() : this(null)
    {
    }

    /// <param name="cudaCacheDirectory">
    /// Where CUDA keeps the kernels it compiled from PTX (<c>CUDA_CACHE_PATH</c>) when an acceleration pack's CUDA build is loaded; null: the
    /// driver's default.
    /// </param>
    /// <param name="useEngine">
    /// ContextIndex Engine runs the models it can run like the product (<see cref="EngineLlamaModel"/>); false: always the previous runtime
    /// (<c>ContextIndex:Chat:EngineLlamaCppRuntime</c>).
    /// </param>
    public LlamaNativeRuntime(string? cudaCacheDirectory, bool useEngine = true)
    {
        this.cudaCacheDirectory = cudaCacheDirectory;
        this.useEngine = useEngine;
    }

    public LlamaNativeInfo Initialize(bool preferVulkan, IReadOnlyList<int> visibleVulkanDevices, ILogger logger) =>
        native ??= InitializeCore(preferVulkan, visibleVulkanDevices, logger, cudaCacheDirectory);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static LlamaNativeInfo InitializeCore(bool preferVulkan, IReadOnlyList<int> visibleVulkanDevices, ILogger logger, string? cudaCacheDirectory) =>
        LlamaSession.ConfigureNative(preferVulkan, visibleVulkanDevices, logger, cudaCacheDirectory);

    public IReadOnlyList<LlamaDevice> Devices() => native is null ? [] : ListDevices();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IReadOnlyList<LlamaDevice> ListDevices() => LlamaSession.ListDevices();

    public Task<ILlamaModel> LoadAsync(LlamaLoadOptions options, ILogger logger, CancellationToken cancellationToken) =>
        LoadAsync(options, null, logger, cancellationToken);

    public async Task<ILlamaModel> LoadAsync(LlamaLoadOptions options, IModelLoadProgress? progress, ILogger logger, CancellationToken cancellationToken) =>
        (useEngine ? await LoadWithEngineAsync(options, progress, logger, cancellationToken) : null) ?? await LoadSessionAsync(options, progress, logger, cancellationToken);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<ILlamaModel> LoadSessionAsync(LlamaLoadOptions options, IModelLoadProgress? progress, ILogger logger, CancellationToken cancellationToken) =>
        await LlamaSession.LoadAsync(options, progress, logger, cancellationToken);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<ILlamaModel?> LoadWithEngineAsync(LlamaLoadOptions options, IModelLoadProgress? progress, ILogger logger, CancellationToken cancellationToken) =>
        await EngineLlamaModel.TryLoadAsync(options, LlamaSession.ListDevices(), progress, logger, cancellationToken);
}
