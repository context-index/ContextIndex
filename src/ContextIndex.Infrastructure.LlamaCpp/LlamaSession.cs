using System.Runtime.CompilerServices;
using System.Text;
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
internal sealed class LlamaSession : IDisposable
{
    private static readonly Lock NativeSetup = new();
    private static bool nativeConfigured;
    private static string? nativeDescription;
    private readonly LLamaWeights weights;
    private readonly ILogger logger;

    private LlamaSession(LLamaWeights weights, string path, int gpuLayers, ILogger logger)
    {
        this.weights = weights;
        this.logger = logger;
        Path = path;
        GpuLayers = gpuLayers;
    }

    public string Path { get; }
    public int GpuLayers { get; }
    public static string? NativeDescription => nativeDescription;
    public long ParameterCount => (long)weights.ParameterCount;
    public int TrainedContextLength => weights.ContextSize;

    public static async Task<LlamaSession> LoadAsync(string path, int gpuLayers, ILogger logger, CancellationToken cancellationToken)
    {
        ConfigureNative(logger);
        var parameters = new ModelParams(path) { GpuLayerCount = gpuLayers };
        var weights = await LLamaWeights.LoadFromFileAsync(parameters, cancellationToken);
        return new LlamaSession(weights, path, gpuLayers, logger);
    }

    /// <summary>Native library selection (CPU feature detection: AVX-512, AVX2, AVX or none) and llama.cpp log forwarding, once per process.</summary>
    private static void ConfigureNative(ILogger logger)
    {
        lock (NativeSetup)
        {
            if (nativeConfigured) return;
            nativeConfigured = true;
            if (NativeLibraryConfig.LLama.LibraryHasLoaded) return;
            NativeLibraryConfig.All.WithLogCallback((level, message) =>
            {
                // "Continue" lines (progress dots) and info/debug output are dropped.
                if (string.IsNullOrWhiteSpace(message) || message.Trim() == ".") return;
                if (level == LLamaLogLevel.Error) logger.LogWarning("llama.cpp: {Message}", message.TrimEnd());
                else if (level == LLamaLogLevel.Warning) logger.LogDebug("llama.cpp: {Message}", message.TrimEnd());
            });
            NativeLibraryConfig.All.WithAutoFallback(true);
            if (NativeLibraryConfig.LLama.DryRun(out var library) && library?.Metadata is { } metadata)
                nativeDescription = Describe(metadata.ToString() ?? "");
        }
    }

    /// <summary>"llama.cpp CPU (AVX512)" from the library description "(NativeLibraryName: LLama, UseCuda: False, UseVulkan: False, AvxLevel: Avx512)".</summary>
    internal static string Describe(string metadata)
    {
        string? Value(string name) => System.Text.RegularExpressions.Regex.Match(metadata, name + @":\s*(\w+)") is { Success: true } m ? m.Groups[1].Value : null;
        var backend = Value("UseCuda") == "True" ? "CUDA" : Value("UseVulkan") == "True" ? "Vulkan" : "CPU";
        var avx = Value("AvxLevel");
        return string.IsNullOrEmpty(avx) || avx == "None" ? $"llama.cpp {backend}" : $"llama.cpp {backend} ({avx.ToUpperInvariant()})";
    }

    public int CountTokens(string text) => weights.Tokenize(text, true, true, Encoding.UTF8).Length;

    /// <summary>The model's own chat template (from the GGUF metadata) applied to the messages, ending with the assistant turn.</summary>
    public string ApplyTemplate(IReadOnlyList<ChatPromptMessage> messages)
    {
        var template = new LLamaTemplate(weights, strict: false) { AddAssistant = true };
        foreach (var message in messages) template.Add(message.Role, message.Content);
        return Encoding.UTF8.GetString(template.Apply());
    }

    public async IAsyncEnumerable<string> GenerateAsync(string prompt, int contextLength, int threads, GenerationRequest request, GenerationStats stats,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var parameters = new ModelParams(Path)
        {
            ContextSize = (uint)contextLength, Threads = threads, BatchThreads = threads, BatchSize = 512, UBatchSize = 512, GpuLayerCount = GpuLayers,
        };
        var executor = new StatelessExecutor(weights, parameters, logger) { ApplyTemplate = false };
        var inference = new InferenceParams
        {
            MaxTokens = request.MaxOutputTokens,
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = (float)request.Temperature, TopP = (float)(request.TopP ?? 0.9), TopK = request.TopK ?? 40, MinP = (float)(request.MinP ?? 0.05),
                RepeatPenalty = (float)(request.RepeatPenalty ?? 1.1), Seed = (uint)Random.Shared.Next(),
            },
        };
        stats.PromptTokens = CountTokens(prompt);
        await foreach (var piece in executor.InferAsync(prompt, inference, cancellationToken))
        {
            stats.CompletionTokens++;
            if (piece.Length > 0) yield return piece;
        }
    }

    public void Dispose() => weights.Dispose();
}
