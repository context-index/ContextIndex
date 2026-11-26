namespace ContextIndex.Core.Resources;

/// <summary>Why a kind of model can or cannot run on the NPU (the UI localizes the codes; <see cref="NpuSupportStatus.Detail"/> adds facts).</summary>
public static class NpuSupportReasons
{
    /// <summary>The model's runtime can run it on the NPU of this computer.</summary>
    public const string Supported = "supported";
    /// <summary>This computer has no NPU (none was detected).</summary>
    public const string NoNpu = "no-npu";
    /// <summary>The ONNX Runtime of this build has no NPU execution provider (QNN, OpenVINO, VitisAI); DirectML reaches GPUs only.</summary>
    public const string NoOnnxNpuProvider = "no-onnx-npu-provider";
    /// <summary>An NPU execution provider is present, but ContextIndex does not run embedding models on it yet.</summary>
    public const string OnnxNpuProviderNotUsed = "onnx-npu-provider-not-used";
    /// <summary>llama.cpp (the chat runtime: CPU, Vulkan, CUDA builds) has no backend for this NPU.</summary>
    public const string NoLlamaNpuBackend = "no-llama-npu-backend";
    /// <summary>The model's provider runs elsewhere (a server such as Ollama): not this computer's NPU.</summary>
    public const string Remote = "remote";

    public static readonly IReadOnlyList<string> All = [Supported, NoNpu, NoOnnxNpuProvider, OnnxNpuProviderNotUsed, NoLlamaNpuBackend, Remote];
}

/// <summary>Whether a kind of model can run on the NPU, and why not.</summary>
/// <param name="Kind"><see cref="ModelKinds"/>.</param>
/// <param name="Supported">True only when the runtime really runs such models on the NPU (never guessed).</param>
/// <param name="Reason"><see cref="NpuSupportReasons"/>.</param>
/// <param name="Detail">Facts behind the reason (e.g. the execution providers of this build), English, no secrets.</param>
public sealed record NpuSupportStatus(string Kind, bool Supported, string Reason, string? Detail);

/// <summary>
/// The NPU support of the model runtimes of this process. Each runtime registers how it decides (the embedding runtime: the execution providers
/// of its ONNX Runtime; the chat runtime: its llama.cpp backends); a plugin that adds NPU support registers a new evaluator (extension point).
/// Without an NPU on the computer nothing is supported.
/// </summary>
public static class NpuSupport
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Func<NpuSupportStatus>> Evaluators = new(StringComparer.Ordinal);

    /// <summary>Registers (or replaces) how the runtime of <paramref name="kind"/> decides.</summary>
    public static void Register(string kind, Func<NpuSupportStatus> evaluate) => Evaluators[kind] = evaluate;

    /// <summary>The support of <paramref name="kind"/> on a computer with (<paramref name="npuDetected"/>) or without an NPU.</summary>
    public static NpuSupportStatus For(string kind, bool npuDetected)
    {
        if (!npuDetected) return new NpuSupportStatus(kind, false, NpuSupportReasons.NoNpu, null);
        if (!Evaluators.TryGetValue(kind, out var evaluate))
            return new NpuSupportStatus(kind, false, kind == ModelKinds.Chat ? NpuSupportReasons.NoLlamaNpuBackend : NpuSupportReasons.NoOnnxNpuProvider, null);
        try
        {
            return evaluate() with { Kind = kind };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new NpuSupportStatus(kind, false, kind == ModelKinds.Chat ? NpuSupportReasons.NoLlamaNpuBackend : NpuSupportReasons.NoOnnxNpuProvider, ex.Message);
        }
    }
}
