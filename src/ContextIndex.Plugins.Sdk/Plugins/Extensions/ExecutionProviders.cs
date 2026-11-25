namespace ContextIndex.Core.Plugins;

/// <summary>
/// Hardware acceleration beyond the built-in DirectML, CoreML and Vulkan (extension point <c>execution-providers</c>): ONNX Runtime execution
/// providers such as CUDA or TensorRT for local embedding models, and the native llama.cpp build for chat models. The core asks the pack
/// what it can use on this machine (<see cref="Detect"/>), lets it configure the ONNX Runtime session of a GPU embedding model and falls back
/// to its own execution provider when the pack declines or fails.
/// </summary>
public interface IExecutionProviderPack : IPluginExtension
{
    /// <summary>The execution providers the pack offers (for example <c>cuda</c>, <c>tensorrt</c>).</summary>
    IReadOnlyList<string> Providers { get; }

    /// <summary>What the pack can use on this machine (called when the administration page opens and before a model loads; keep it fast).</summary>
    ExecutionProviderDetection Detect(ExecutionProviderDetectionRequest request);

    /// <summary>
    /// Configures the ONNX Runtime session of an embedding model for a GPU. <see cref="EmbeddingSessionRequest.SessionOptions"/> is the
    /// <c>Microsoft.ML.OnnxRuntime.SessionOptions</c> of the host's ONNX Runtime. Returns <see cref="ExecutionProviderResult.Declined"/> to leave
    /// the device to the built-in execution provider, or a failure with the reason (the host then uses the built-in one).
    /// </summary>
    ExecutionProviderResult ConfigureEmbeddingSession(EmbeddingSessionRequest request);

    /// <summary>
    /// The native llama.cpp build for chat models, or null for the built-in choice (Vulkan or the CPU). Asked once, before the first chat model
    /// loads in the process.
    /// </summary>
    ChatNativeBackend? SelectChatBackend(ChatBackendRequest request) => null;
}

/// <summary>A GPU as the host sees it.</summary>
/// <param name="Id">The host's stable device id.</param>
/// <param name="AdapterIndex">The DXGI adapter index (Windows) or -1.</param>
/// <param name="Vendor">Vendor name when known (<c>NVIDIA</c>, <c>AMD</c>, <c>Intel</c>, <c>Apple</c>).</param>
public sealed record ExecutionDevice(string Id, string Name, string? Vendor, int AdapterIndex, long MemoryBytes, bool Integrated);

/// <param name="Devices">The GPUs the host found.</param>
public sealed record ExecutionProviderDetectionRequest(IReadOnlyList<ExecutionDevice> Devices, string OperatingSystem, string ProcessArchitecture,
    string OnnxRuntimeVersion);

/// <summary>The outcome of <see cref="IExecutionProviderPack.Detect"/>.</summary>
/// <param name="Usable">Device id → the execution provider the pack would use for it.</param>
/// <param name="Problems">Why the pack cannot help (missing driver, unsupported GPU); plain text, no secrets.</param>
public sealed record ExecutionProviderDetection(IReadOnlyDictionary<string, string> Usable, IReadOnlyList<string> Problems)
{
    public static ExecutionProviderDetection None(string reason) => new(new Dictionary<string, string>(), [reason]);
}

/// <param name="SessionOptions">The <c>Microsoft.ML.OnnxRuntime.SessionOptions</c> to add the execution provider to.</param>
/// <param name="Device">The GPU the host chose for the model.</param>
/// <param name="Model">The model name of the embedding profile.</param>
public sealed record EmbeddingSessionRequest(object SessionOptions, ExecutionDevice Device, string Model);

/// <summary>What <see cref="IExecutionProviderPack.ConfigureEmbeddingSession"/> did.</summary>
/// <param name="Provider">The execution provider that was added (null unless configured).</param>
public sealed record ExecutionProviderResult(bool Configured, string? Provider, string? Problem)
{
    public static ExecutionProviderResult Declined { get; } = new(false, null, null);
    public static ExecutionProviderResult Done(string provider) => new(true, provider, null);
    public static ExecutionProviderResult Failed(string problem) => new(false, null, problem);
}

/// <param name="Devices">The GPUs the host found.</param>
public sealed record ChatBackendRequest(IReadOnlyList<ExecutionDevice> Devices, string OperatingSystem, string ProcessArchitecture);

/// <summary>A native llama.cpp build for chat models.</summary>
/// <param name="Name">Shown in the status ("CUDA 12").</param>
/// <param name="LlamaLibraryPath">Full path of the llama library of the build (inside the plugin's directory).</param>
/// <param name="UseCuda">The build is a CUDA build (the host tells LLamaSharp).</param>
public sealed record ChatNativeBackend(string Name, string? LlamaLibraryPath, bool UseCuda);
