using ContextIndex.Core.Resources;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.Infrastructure.Resources;

/// <summary>
/// Whether local embedding models (ONNX Runtime) can run on an NPU in this process. NPUs need an NPU execution provider: Qualcomm (QNN),
/// Intel (OpenVINO) or AMD XDNA (VitisAI, Ryzen AI). ContextIndex's ONNX Runtime has the CPU and DirectML (Windows) or CoreML (macOS) providers:
/// DirectML is used with DXGI adapters, which are GPUs only, and CoreML decides on the Neural Engine by itself. So no NPU is supported today,
/// and the reason says which providers exist. If a build or a plugin brings an NPU provider, it is named, but embedding models are not
/// placed on it until the host can configure such a session (the extension point: an NPU evaluator registered with <see cref="NpuSupport"/>).
/// </summary>
public static class EmbeddingNpuSupport
{
    /// <summary>The ONNX Runtime execution providers that run models on NPUs.</summary>
    public static readonly IReadOnlyList<string> NpuProviders = ["QNNExecutionProvider", "OpenVINOExecutionProvider", "VitisAIExecutionProvider"];

    public static void Register() => NpuSupport.Register(ModelKinds.Embedding, () => Evaluate(EmbeddingGpuSupport.AvailableProviders));

    /// <summary>The status for the execution providers of this process (pure; unit-tested).</summary>
    public static NpuSupportStatus Evaluate(IReadOnlyList<string> providers)
    {
        var available = string.Join(", ", providers.Select(p => p.Replace("ExecutionProvider", "", StringComparison.Ordinal)));
        var npu = providers.Where(p => NpuProviders.Contains(p, StringComparer.Ordinal)).ToList();
        return npu.Count == 0
            ? new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.NoOnnxNpuProvider,
                $"ONNX Runtime execution providers of this build: {(available.Length == 0 ? "none" : available)}.")
            : new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.OnnxNpuProviderNotUsed,
                $"ONNX Runtime has {string.Join(", ", npu)}, but ContextIndex does not place embedding models on it yet.");
    }
}
