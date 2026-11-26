using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// The process-wide hook through which the GPU sessions of local embedding models reach the execution provider pack of the
/// <c>execution-providers</c> extension point (set by the host; null: the built-in DirectML or CoreML only).
/// </summary>
public static class OnnxExecutionProviderHook
{
    /// <summary>Adds the pack's execution provider to the options; returns its name, or null for the built-in one.</summary>
    public static Func<SessionOptions, EmbeddingGpu, string, string?>? Configure { get; set; }

    internal static string? TryConfigure(SessionOptions options, EmbeddingGpu gpu, string model)
    {
        try { return Configure?.Invoke(options, gpu, model); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
}
