// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat.Runtime;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>
/// The only type that touches LLamaSharp. It is created for the first generation (never at startup), holds the model weights once for the
/// process and creates a short-lived context per generation (so concurrent generations do not share state).
/// </summary>
internal sealed class LlamaSession : ILlamaModel
{
    private static readonly Lock NativeSetup = new();
    private static LlamaNativeInfo? native;
    private static string? ggmlBasePath;
    private readonly LLamaWeights weights;
    private readonly ILogger logger;
    private readonly SemaphoreSlim imageGate = new(1, 1);
    private MtmdWeights? projector;
    private bool projectorOnGpu;

    private LlamaSession(LLamaWeights weights, LlamaLoadOptions options, ILogger logger)
    {
        this.weights = weights;
        this.logger = logger;
        Path = options.Path;
        GpuLayers = options.GpuLayers;
        Device = options.Device;
    }

    public string Path { get; }
    public int GpuLayers { get; }
    public string? Device { get; }
    public int LayerCount => weights.NativeHandle.LayerCount;
    public static LlamaNativeInfo? Native => native;

    /// <summary>
    /// Loads the weights. With <paramref name="progress"/>, llama.cpp's <c>progress_callback</c> (called on the loading thread for every tensor
    /// batch, 0..1) is forwarded to it; LLamaSharp's callback returns false once <paramref name="cancellationToken"/> is cancelled, and llama.cpp
    /// then stops loading (the load fails with a cancellation).
    /// </summary>
    public static async Task<LlamaSession> LoadAsync(LlamaLoadOptions options, IModelLoadProgress? progress, ILogger logger, CancellationToken cancellationToken)
    {
        if (native is null) throw new InvalidOperationException("The native runtime is not initialized.");
        var parameters = new ModelParams(options.Path) { GpuLayerCount = options.GpuLayers == int.MaxValue ? -1 : options.GpuLayers };
        if (options.IsSplit && options.GpuLayers > 0)
        {
            // A layer split: the devices the load may see, in order, the main device by its position and each device's share of the layers.
            foreach (var name in options.SplitDevices!) parameters.Devices.Add(name);
            parameters.SplitMode = GPUSplitMode.Layer;
            parameters.MainGpu = Math.Clamp(options.MainGpu, 0, options.SplitDevices!.Count - 1);
            for (var i = 0; i < options.SplitDevices.Count && i < (options.TensorSplit?.Count ?? 0) && i < parameters.TensorSplits.Length; i++)
                parameters.TensorSplits[i] = options.TensorSplit![i];
        }
        // Always name the device: without a list llama.cpp spreads the layers over every GPU it sees (a discrete GPU and the integrated one).
        else if (options.Device is { } device && options.GpuLayers > 0) parameters.Devices.Add(device);
        var weights = await LLamaWeights.LoadFromFileAsync(parameters, cancellationToken, progress is null ? null : new NativeProgress(progress));
        return new LlamaSession(weights, options, logger);
    }

    /// <summary>llama.cpp's progress (through LLamaSharp, on the native loading thread) to the load's progress: a few atomic operations, never blocking.</summary>
    private sealed class NativeProgress(IModelLoadProgress progress) : IProgress<float>
    {
        public void Report(float value) => progress.Report(value);
    }

    /// <summary>
    /// Native library selection, once per process: the Vulkan build when preferred (with only the given Vulkan devices visible to ggml), else
    /// the CPU build with CPU feature detection (AVX-512, AVX2, AVX or none); LLamaSharp falls back to the CPU build when the Vulkan build cannot
    /// be loaded (no Vulkan loader, missing dependency). llama.cpp's log is forwarded (errors as warnings).
    /// </summary>
    public static LlamaNativeInfo ConfigureNative(bool preferVulkan, IReadOnlyList<int> visibleVulkanDevices, ILogger logger, string? cudaCacheDirectory = null)
    {
        lock (NativeSetup)
        {
            if (native is not null) return native;
            var vulkan = false;
            var description = "llama.cpp";
            ChatNativeBackend? pack = null;
            string? packFailure = null;
            if (!NativeLibraryConfig.LLama.LibraryHasLoaded)
            {
                NativeLibraryConfig.All.WithLogCallback((level, message) =>
                {
                    // "Continue" lines (progress dots) and info/debug output are dropped.
                    if (string.IsNullOrWhiteSpace(message) || message.Trim() == ".") return;
                    if (level == LLamaLogLevel.Error) logger.LogWarning("llama.cpp: {Message}", message.TrimEnd());
                    else if (level == LLamaLogLevel.Warning) logger.LogDebug("llama.cpp: {Message}", message.TrimEnd());
                });
                // An operator's own GGML_VK_VISIBLE_DEVICES wins.
                if (preferVulkan && !OperatingSystem.IsMacOS() && visibleVulkanDevices.Count > 0 && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GGML_VK_VISIBLE_DEVICES")))
                    NativeEnvironment.Set("GGML_VK_VISIBLE_DEVICES", string.Join(',', visibleVulkanDevices));
                // An execution provider pack may choose another llama.cpp build (execution-providers extension point, e.g. CUDA); it wins over
                // Vulkan, and Vulkan never stands in for the pack's GPUs (LlamaNativeSelection).
                var choice = LlamaNativeSelection.Choose(preferVulkan, ChatNativeBackendHook.Devices().Count > 0, ChatNativeBackendHook.Select);
                pack = choice.Pack;
                packFailure = choice.PackFailure;
                // CUDA numbers its devices fastest first by default: PCI bus order is the order of nvidia-smi and of the host's own device list (an
                // operator's own CUDA_DEVICE_ORDER wins), so identical cards (two T4s) are told apart by their position.
                if (pack?.UseCuda == true && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CUDA_DEVICE_ORDER")))
                    NativeEnvironment.Set("CUDA_DEVICE_ORDER", "PCI_BUS_ID");
                if (pack?.UseCuda == true) ConfigureCudaCache(cudaCacheDirectory, logger);
                if (pack?.LlamaLibraryPath is { } packLibrary) NativeLibraryConfig.LLama.WithLibrary(packLibrary);
                NativeLibraryConfig.All.WithCuda(pack?.UseCuda == true).WithVulkan(choice.Vulkan && !OperatingSystem.IsMacOS()).WithAutoFallback(true);
                if (NativeLibraryConfig.LLama.DryRun(out var library))
                {
                    if (library?.Metadata is { } metadata)
                    {
                        vulkan = metadata.UseVulkan;
                        description = Describe(metadata.ToString() ?? "");
                        ggmlBasePath = GgmlBasePath(metadata);
                    }
                    // LLamaSharp can return no metadata for an explicitly named native library.
                    if (!vulkan && pack?.LlamaLibraryPath is { } path)
                        ggmlBasePath = PackGgmlBase(path) ?? ggmlBasePath;
                }
            }
            // The first native call initializes llama.cpp and ggml's backend registry (the Vulkan backend enumerates its devices here).
            _ = NativeApi.llama_max_devices();
            if (OperatingSystem.IsMacOS())
                ggmlBasePath ??= System.IO.Path.Combine(AppContext.BaseDirectory, "runtimes", LlamaNativeRuntime.NativeRid, "native", "libggml-base.dylib");
            var devices = ListDevices();
            if (devices.Any(d => d.Backend == GpuBackends.Metal)) description = "llama.cpp Metal";
            else if (devices.Any(d => d.Backend == GpuBackends.Cuda)) description = pack is { UseCuda: true } ? $"llama.cpp {pack.Name} (acceleration pack)" : "llama.cpp CUDA";
            var visible = vulkan && Environment.GetEnvironmentVariable("GGML_VK_VISIBLE_DEVICES") is { Length: > 0 } list
                ? list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(v => int.TryParse(v, out var i) ? i : -1).Where(i => i >= 0).ToList()
                : [];
            // The pack's build was chosen but no GPU backend came up (a missing vendor library, a driver that is too old), or the pack offered its
            // GPUs but no build now: the CPU build runs the chat models, and the pack is told (a visible fallback with the reason).
            if (pack is not null && !devices.Any(d => d.Backend is GpuBackends.Cuda or GpuBackends.Vulkan or GpuBackends.Metal) && !vulkan)
                packFailure = $"the {pack.Name} build of the acceleration pack lists no GPU (native runtime: {description})";
            native = new LlamaNativeInfo
            {
                Vulkan = vulkan, Description = description, Devices = devices, VisibleVulkanDevices = visible, PackBackend = pack?.Name, PackFailure = packFailure,
            };
            if (packFailure is not null) ChatNativeBackendHook.ReportFailure(pack?.Name ?? "acceleration pack", packFailure);
            logger.LogInformation("Native runtime: {Native}; devices: {Devices}", description,
                string.Join("; ", devices.Select(d => $"{d.Name} = {d.Description} ({d.Type}, {d.FreeBytes / 1048576} of {d.TotalBytes / 1048576} MB free)")));
            return native;
        }
    }

    /// <summary>Largest CUDA JIT cache the driver accepts (4 GiB); its default (256 MB) can be too small for all of llama.cpp's kernels.</summary>
    internal const long CudaCacheMaxBytes = 4L * 1024 * 1024 * 1024;

    /// <summary>
    /// A CUDA build without native code for the GPU (an older or newer architecture than it was compiled for) has the driver compile its PTX
    /// kernels on first use, which takes tens of seconds; the compiled kernels are kept in a cache. It is set to a folder in the data folder
    /// (writable for the service, kept across restarts and containers with a persistent volume) with room for all kernels, so the compilation
    /// happens once per machine and driver. An operator's own <c>CUDA_CACHE_PATH</c> / <c>CUDA_CACHE_MAXSIZE</c> win. Only effective before
    /// CUDA is initialized in the process.
    /// </summary>
    internal static void ConfigureCudaCache(string? directory, ILogger logger)
    {
        if (string.IsNullOrEmpty(directory) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CUDA_CACHE_PATH"))) return;
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "The CUDA kernel cache folder {Folder} could not be created; the driver's default cache is used", directory);
            return;
        }
        NativeEnvironment.Set("CUDA_CACHE_PATH", directory);
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CUDA_CACHE_MAXSIZE")))
            NativeEnvironment.Set("CUDA_CACHE_MAXSIZE", CudaCacheMaxBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The ggml devices (CPU and, with the Vulkan build, the visible GPUs) with their free memory now.</summary>
    public static IReadOnlyList<LlamaDevice> ListDevices()
    {
        var devices = new List<LlamaDevice>();
        var count = (int)NativeApi.ggml_backend_dev_count();
        for (var i = 0; i < count; i++)
        {
            var device = NativeApi.ggml_backend_dev_get((nuint)i);
            if (device == IntPtr.Zero) continue;
            var name = Marshal.PtrToStringUTF8(NativeApi.ggml_backend_dev_name(device)) ?? $"device{i}";
            var (description, type, free, total) = GgmlDevice.Describe(ggmlBasePath, device);
            devices.Add(new LlamaDevice(name, description ?? name, type, free, total));
        }
        return devices;
    }

    /// <summary>ggml-base of the loaded build (its device functions: description, type, memory).</summary>
    private static string? GgmlBasePath(NativeLibraryMetadata metadata)
    {
        var (prefix, extension) = OperatingSystem.IsWindows() ? ("", ".dll") : OperatingSystem.IsMacOS() ? ("lib", ".dylib") : ("lib", ".so");
        var folder = metadata.UseVulkan ? "vulkan" : metadata.AvxLevel switch
        {
            AvxLevel.Avx512 => "avx512",
            AvxLevel.Avx2 => "avx2",
            AvxLevel.Avx => "avx",
            _ => "noavx",
        };
        var root = System.IO.Path.Combine(AppContext.BaseDirectory, "runtimes", LlamaNativeRuntime.NativeRid, "native");
        foreach (var candidate in new[] { System.IO.Path.Combine(root, folder, prefix + "ggml-base" + extension), System.IO.Path.Combine(root, prefix + "ggml-base" + extension) })
            if (File.Exists(candidate)) return candidate;
        return null;
    }

    /// <summary>ggml-base next to an acceleration pack's llama library (its device functions), or null.</summary>
    internal static string? PackGgmlBase(string? llamaLibrary)
    {
        if (llamaLibrary is null || System.IO.Path.GetDirectoryName(llamaLibrary) is not { } folder) return null;
        var (prefix, extension) = OperatingSystem.IsWindows() ? ("", ".dll") : OperatingSystem.IsMacOS() ? ("lib", ".dylib") : ("lib", ".so");
        var candidate = System.IO.Path.Combine(folder, prefix + "ggml-base" + extension);
        return File.Exists(candidate) ? candidate : null;
    }

    /// <summary>"llama.cpp CPU (AVX512)" from the library description "(NativeLibraryName: LLama, UseCuda: False, UseVulkan: False, AvxLevel: Avx512)".</summary>
    internal static string Describe(string metadata)
    {
        string? Value(string name) => System.Text.RegularExpressions.Regex.Match(metadata, name + @":\s*(\w+)") is { Success: true } m ? m.Groups[1].Value : null;
        var backend = Value("UseCuda") == "True" ? "CUDA" : Value("UseVulkan") == "True" ? "Vulkan" : "CPU";
        var avx = Value("AvxLevel");
        // The Vulkan build loads the CPU part of the best AVX level too.
        return string.IsNullOrEmpty(avx) || avx == "None" ? $"llama.cpp {backend}" : $"llama.cpp {backend} ({(backend == "CPU" ? "" : "CPU ")}{avx.ToUpperInvariant()})";
    }

    public int CountTokens(string text) => weights.Tokenize(text, true, true, Encoding.UTF8).Length;

    /// <summary>The model's own chat template (from the GGUF metadata) applied to the messages, ending with the assistant turn.</summary>
    public string ApplyTemplate(IReadOnlyList<ChatPromptMessage> messages)
    {
        var template = new LLamaTemplate(weights, strict: false) { AddAssistant = true };
        foreach (var message in messages) template.Add(message.Role, message.Content);
        return Encoding.UTF8.GetString(template.Apply());
    }

    public async IAsyncEnumerable<string> GenerateAsync(string prompt, LlamaGenerateOptions options, GenerationRequest request, GenerationStats stats,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var parameters = new ModelParams(Path)
        {
            ContextSize = (uint)options.ContextLength, Threads = options.Threads, BatchThreads = options.Threads, BatchSize = 512, UBatchSize = 512,
            GpuLayerCount = GpuLayers == int.MaxValue ? -1 : GpuLayers,
            // CPU mode on the Vulkan build: neither the cache nor large host operations go to the GPU.
            NoKqvOffload = !options.Gpu, OpOffload = options.Gpu,
        };
        var executor = new StatelessExecutor(weights, parameters, logger) { ApplyTemplate = false };
        var inference = new InferenceParams
        {
            MaxTokens = request.MaxOutputTokens,
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = (float)request.Temperature, TopP = (float)(request.TopP ?? 0.9), TopK = request.TopK ?? 40, MinP = (float)(request.MinP ?? 0.05),
                RepeatPenalty = (float)(request.RepeatPenalty ?? 1.1), Seed = request.Seed ?? (uint)Random.Shared.Next(),
            },
        };
        var images = request.Messages.SelectMany(m => m.Images ?? []).ToList();
        stats.PromptTokens = CountTokens(prompt) + images.Count * IChatBackend.ImageTokens;
        if (images.Count == 0)
        {
            await foreach (var piece in executor.InferAsync(prompt, inference, cancellationToken))
            {
                stats.CompletionTokens++;
                if (piece.Length > 0) yield return piece;
            }
            yield break;
        }
        if (options.ProjectorPath is null) throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatAttachmentImagesUnsupported, request.Model.Name));
        // ponytail: one answer with images at a time per model (the mtmd context is not thread safe); a pool of projectors if that ever matters.
        await imageGate.WaitAsync(cancellationToken);
        MtmdWeights? reader = null;
        try
        {
            reader = await ProjectorAsync(options, cancellationToken);
            using var context = weights.CreateContext(parameters, logger);
            // Not LLamaSharp's InteractiveExecutor: it turns the end token into a new line and goes on generating.
            var position = Evaluate(reader, context, prompt, images, parameters.BatchSize);
            var decoder = new StreamingTokenDecoder(context);
            var batch = new LLamaBatch();
            while (stats.CompletionTokens < request.MaxOutputTokens && position < context.ContextSize)
            {
                var token = inference.SamplingPipeline.Sample(context.NativeHandle, -1);
                if (token.IsEndOfGeneration(context.Vocab)) break;
                stats.CompletionTokens++;
                decoder.Add(token);
                var piece = decoder.Read();
                if (piece.Length > 0) yield return piece;
                batch.Clear();
                batch.Add(token, position++, LLamaSeqId.Zero, true);
                var result = await context.DecodeAsync(batch, cancellationToken);
                if (result != DecodeResult.Ok) throw new LLama.Exceptions.LLamaDecodeError(result);
            }
        }
        finally
        {
            reader?.ClearMedia();
            imageGate.Release();
        }
    }

    /// <summary>Reads the images into the context with the prompt (one marker per image) and returns the next position.</summary>
    private static int Evaluate(MtmdWeights reader, LLamaContext context, string prompt, List<ChatAttachmentImage> images, uint batchSize)
    {
        SafeMtmdInputChunks? chunks;
        try
        {
            // PNG, JPEG, GIF and BMP (llama.cpp's image reader); other formats fail here. The reader keeps each image until it is tokenized.
            foreach (var image in images) reader.LoadMedia(image.Data);
        }
        catch (LLama.Exceptions.RuntimeError)
        {
            throw new ChatModelUnavailableException(ServiceMessages.ChatAttachmentImageUnreadable);
        }
        var status = reader.Tokenize(prompt, true, true, out chunks);
        using var owned = chunks;
        var position = 0;
        if (status == 0 && chunks is not null)
            status = reader.EvaluateChunks(chunks, context.NativeHandle, ref position, 0, (int)batchSize, true);
        return status == 0 ? position : throw new LLama.Exceptions.RuntimeError($"The images could not be evaluated (status {status}).");
    }

    /// <summary>The projector, loaded with the first image (only answers with images pay its memory), again when the device changes.</summary>
    private async Task<MtmdWeights> ProjectorAsync(LlamaGenerateOptions options, CancellationToken cancellationToken)
    {
        if (projector is not null && projectorOnGpu == options.Gpu) return projector;
        projector?.Dispose();
        projector = null;
        var parameters = MtmdContextParams.Default();
        parameters.UseGpu = options.Gpu;
        parameters.NThreads = options.Threads;
        parameters.ImageMaxTokens = IChatBackend.ImageTokens;
        projectorOnGpu = options.Gpu;
        return projector = await MtmdWeights.LoadFromFileAsync(options.ProjectorPath!, weights, parameters, cancellationToken);
    }

    public void Dispose()
    {
        projector?.Dispose();
        weights.Dispose();
    }
}

/// <summary>ggml's device functions that LLamaSharp does not bind (description, type, memory), resolved from the loaded ggml-base.</summary>
internal static class GgmlDevice
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr DescriptionFn(IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int TypeFn(IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void MemoryFn(IntPtr device, out nuint free, out nuint total);

    private static readonly Lock Gate = new();
    private static bool resolved;
    private static DescriptionFn? description;
    private static TypeFn? type;
    private static MemoryFn? memory;

    public static (string? Description, string Type, long Free, long Total) Describe(string? ggmlBase, IntPtr device)
    {
        Resolve(ggmlBase);
        try
        {
            var text = description is null ? null : Marshal.PtrToStringUTF8(description(device));
            // enum ggml_backend_dev_type { CPU, GPU, IGPU, ACCEL }
            var kind = type is null ? "unknown" : type(device) switch { 0 => "cpu", 1 => "gpu", 2 => "igpu", 3 => "accel", _ => "unknown" };
            nuint free = 0, total = 0;
            memory?.Invoke(device, out free, out total);
            return (text, kind, (long)free, (long)total);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or MarshalDirectiveException or SEHException)
        {
            return (null, "unknown", 0, 0);
        }
    }

    private static void Resolve(string? ggmlBase)
    {
        lock (Gate)
        {
            if (resolved) return;
            resolved = true;
            if (ggmlBase is null || !NativeLibrary.TryLoad(ggmlBase, out var library)) return;
            T? Get<T>(string name) where T : Delegate =>
                NativeLibrary.TryGetExport(library, name, out var address) ? Marshal.GetDelegateForFunctionPointer<T>(address) : null;
            description = Get<DescriptionFn>("ggml_backend_dev_description");
            type = Get<TypeFn>("ggml_backend_dev_type");
            memory = Get<MemoryFn>("ggml_backend_dev_memory");
        }
    }
}
