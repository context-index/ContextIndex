using System.Runtime.InteropServices;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>A pack's report for the administration page and the API.</summary>
public sealed record ExecutionProviderReport(string? Key, string? Name, IReadOnlyList<string> Providers, IReadOnlyDictionary<string, string> Usable,
    IReadOnlyList<string> Problems, IReadOnlyList<ExecutionDevice> Devices, string BuiltIn);

/// <summary>
/// The <c>execution-providers</c> extension point: lets the selected acceleration pack configure the ONNX Runtime sessions of GPU embedding
/// models (CUDA, TensorRT, ...) and choose the native llama.cpp build of chat models. The built-in choice (DirectML on Windows, CoreML on
/// macOS, the CPU; Vulkan or the CPU for chat) stays whenever there is no pack, it declines, fails or throws.
/// </summary>
public sealed class ExecutionProviderHost(IExtensionPointResolver resolver, IEmbeddingGpuDetector detector, ILogger<ExecutionProviderHost> logger,
    ExtensionUsageMeter? meter = null)
{
    /// <summary>The built-in execution of this platform.</summary>
    public static string BuiltIn => OperatingSystem.IsWindows() ? "directml" : OperatingSystem.IsMacOS() ? "coreml" : "cpu";

    /// <summary>The GPUs as packs see them.</summary>
    public IReadOnlyList<ExecutionDevice> Devices()
    {
        try
        {
            return detector.Adapters().Where(a => !a.Software)
                .Select(a => new ExecutionDevice("dxgi:" + a.Index, a.Name, Vendor(a.VendorId), a.Index, a.DedicatedVideoMemory, a.DedicatedVideoMemory < 512L << 20)).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Listing the GPUs for the execution provider pack failed");
            return [];
        }
    }

    /// <summary>What the selected pack can use here (administration page, API, CLI).</summary>
    public ExecutionProviderReport Describe()
    {
        var devices = Devices();
        var pack = resolver.Resolve<IExecutionProviderPack>(PluginExtensionPoints.ExecutionProviders);
        if (pack is null) return new ExecutionProviderReport(null, null, [], new Dictionary<string, string>(), [], devices, BuiltIn);
        try
        {
            var detection = pack.Extension.Detect(DetectionRequest(devices));
            return new ExecutionProviderReport(pack.Key, pack.Extension.DisplayName, pack.Extension.Providers ?? [], detection.Usable, detection.Problems, devices, BuiltIn);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "Detection failed: " + ex.GetType().Name);
            return new ExecutionProviderReport(pack.Key, null, [], new Dictionary<string, string>(), ["The pack's detection failed."], devices, BuiltIn);
        }
    }

    /// <summary>
    /// Lets the pack configure a GPU embedding session. Returns the provider the pack added, or null for the built-in execution provider
    /// (no pack, declined, failed).
    /// </summary>
    public string? ConfigureEmbeddingSession(SessionOptions options, EmbeddingGpu gpu, string model)
    {
        var pack = resolver.Resolve<IExecutionProviderPack>(PluginExtensionPoints.ExecutionProviders);
        if (pack is null || gpu.Backend == EmbeddingGpuBackend.CoreML) return null;
        try
        {
            var device = new ExecutionDevice(gpu.StableId, gpu.Name, Vendor(gpu.VendorId), gpu.AdapterIndex, gpu.DedicatedMemoryBytes, gpu.Kind == ContextIndex.Modules.Chat.Runtime.GpuDeviceKind.Integrated);
            var result = pack.Extension.ConfigureEmbeddingSession(new EmbeddingSessionRequest(options, device, model));
            if (result is { Configured: true, Provider: { Length: > 0 } provider })
            {
                meter?.Count("execution-provider.embedding." + ProviderKind(provider));
                return provider;
            }
            if (result?.Problem is { } problem) resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, Clip(problem));
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "Configuring a session failed: " + ex.GetType().Name);
            return null;
        }
    }

    /// <summary>The native llama.cpp build the pack chooses for chat models, or null for the built-in choice.</summary>
    public ChatNativeBackend? SelectChatBackend()
    {
        var pack = resolver.Resolve<IExecutionProviderPack>(PluginExtensionPoints.ExecutionProviders);
        if (pack is null) return null;
        try
        {
            var backend = pack.Extension.SelectChatBackend(new ChatBackendRequest(Devices(), RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString()));
            if (backend is null) return null;
            if (backend.LlamaLibraryPath is { } path && (!Path.IsPathFullyQualified(path) || !File.Exists(path)))
            {
                resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "The chat backend's library does not exist.");
                return null;
            }
            meter?.Count("execution-provider.chat." + (backend.UseCuda ? "cuda" : "other"));
            return backend;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver.ReportFallback(PluginExtensionPoints.ExecutionProviders, pack.Key, "Choosing the chat backend failed: " + ex.GetType().Name);
            return null;
        }
    }

    /// <summary>A known execution provider name for the usage statistics, else "other".</summary>
    public static string ProviderKind(string provider)
    {
        var name = provider.Trim().ToLowerInvariant();
        return ExtensionUsageMeter.KnownExecutionProviders.Contains(name) ? name : "other";
    }

    private static ExecutionProviderDetectionRequest DetectionRequest(IReadOnlyList<ExecutionDevice> devices) =>
        new(devices, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
            typeof(InferenceSession).Assembly.GetName().Version?.ToString() ?? "unknown");

    private static string? Vendor(uint id) => id switch { 0x10DE => "NVIDIA", 0x1002 or 0x1022 => "AMD", 0x8086 => "Intel", 0x106B => "Apple", 0x5143 => "Qualcomm", _ => null };

    private static string Clip(string text) => text.Length > 300 ? text[..300] : text;
}
