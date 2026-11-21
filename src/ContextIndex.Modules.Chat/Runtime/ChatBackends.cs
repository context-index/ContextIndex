namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>A message of the prompt (system, user or assistant).</summary>
public sealed record ChatPromptMessage(string Role, string Content)
{
    public const string System = "system";
    public const string User = "user";
    public const string Assistant = "assistant";
}

/// <summary>One generation on the shared runtime.</summary>
public sealed record GenerationRequest
{
    public required ChatModelRef Model { get; init; }
    public required IReadOnlyList<ChatPromptMessage> Messages { get; init; }
    public double Temperature { get; init; } = 0.2;
    public int MaxOutputTokens { get; init; } = 1024;
    /// <summary>Model-specific sampling (catalog models); null keeps the backend's defaults.</summary>
    public double? TopP { get; init; }
    public int? TopK { get; init; }
    public double? MinP { get; init; }
    public double? RepeatPenalty { get; init; }
    /// <summary>The settings at request time (context length, threads, GPU layers, endpoints, timeouts).</summary>
    public required ChatSettings Settings { get; init; }
    /// <summary>For log correlation only (never sent to a provider).</summary>
    public string? CorrelationId { get; init; }
    /// <summary>
    /// The conversation wants the model's reasoning (true), wants it off for speed (false) or the model cannot reason (null). Local Qwen3-style
    /// models are switched by the prompt (<c>/think</c>, <c>/no_think</c>); backends may use it for their own switch.
    /// </summary>
    public bool? Thinking { get; init; }
}

/// <summary>What a model can do beyond plain chat.</summary>
/// <param name="Reasoning">It reasons ("thinks") before answering, in a <c>&lt;think&gt;</c> block.</param>
/// <param name="ReasoningSwitch">The reasoning can be switched on and off in the prompt (<c>/think</c>, <c>/no_think</c>: Qwen3 hybrid models).</param>
/// <param name="Tools">It was trained for function calling in the Hermes/Qwen format (<c>&lt;tool_call&gt;</c>).</param>
public sealed record ChatModelCapabilities(bool Reasoning, bool ReasoningSwitch, bool Tools)
{
    public static ChatModelCapabilities None { get; } = new(false, false, false);

    /// <summary>Capabilities from the model's name (Ollama tags, file names of downloaded models): conservative, known families only.</summary>
    public static ChatModelCapabilities FromName(string? name)
    {
        var value = (name ?? "").ToLowerInvariant();
        if (value.Length == 0) return None;
        var qwen3 = value.Contains("qwen3", StringComparison.Ordinal) && !value.Contains("coder", StringComparison.Ordinal)
                    && !value.Contains("embedding", StringComparison.Ordinal);
        // Qwen3 "Instruct-2507" models never think; "Thinking-2507" models always do.
        var instruct2507 = qwen3 && value.Contains("instruct-2507", StringComparison.Ordinal);
        var thinking2507 = qwen3 && value.Contains("thinking", StringComparison.Ordinal);
        var alwaysReasons = thinking2507 || value.Contains("deepseek-r1", StringComparison.Ordinal) || value.Contains("r1-distill", StringComparison.Ordinal)
                            || value.Contains("qwq", StringComparison.Ordinal);
        var reasoning = alwaysReasons || (qwen3 && !instruct2507);
        var tools = qwen3 || value.Contains("qwen2.5", StringComparison.Ordinal) || value.Contains("qwen2_5", StringComparison.Ordinal)
                    || value.Contains("hermes", StringComparison.Ordinal) || value.Contains("qwq", StringComparison.Ordinal);
        return new ChatModelCapabilities(reasoning, reasoning && qwen3 && !thinking2507, tools);
    }
}

/// <summary>Filled by the backend while generating.</summary>
public sealed class GenerationStats
{
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    /// <summary>Time to load the model for this request (0 when it was loaded already).</summary>
    public int LoadMs { get; set; }
}

public sealed record ModelAvailability(bool Available, string? Message = null)
{
    public static ModelAvailability Yes { get; } = new(true);
}

/// <summary>State of a backend for the health view.</summary>
public sealed record BackendStatus
{
    public required string Provider { get; init; }
    /// <summary>Model currently held in memory (local backend).</summary>
    public string? LoadedModel { get; init; }
    public DateTimeOffset? LoadedAt { get; init; }
    public DateTimeOffset? LastUsedAt { get; init; }
    public int? ContextLength { get; init; }
    public int? Threads { get; init; }
    public int? GpuLayers { get; init; }
    /// <summary>Native library in use (local backend), e.g. "llama.dll (avx2)".</summary>
    public string? NativeLibrary { get; init; }
    public bool NativeRuntimeLoaded { get; init; }
    public string? LastError { get; init; }
    public double? LastTokensPerSecond { get; init; }
    public int? LastLoadMs { get; init; }
}

/// <summary>
/// A model provider: the built-in local GGUF runtime (llama.cpp), an optional Ollama or OpenAI-compatible endpoint, or a test
/// provider. Backends are only called through <see cref="ChatModelRuntime"/>, which bounds concurrency and queueing for all of them.
/// </summary>
public interface IChatBackend
{
    /// <summary>The provider part of model references this backend handles (<c>local</c>, <c>ollama</c>, <c>openai</c>, ...).</summary>
    string Provider { get; }

    /// <summary>Selectable models (may contact a local endpoint; must not throw for unreachable endpoints).</summary>
    Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken);

    Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken);

    /// <summary>What the model can do (reasoning, function calling); by default inferred from the model's name.</summary>
    ChatModelCapabilities Capabilities(ChatModelRef model) => ChatModelCapabilities.FromName(model.Name);

    /// <summary>Token count of a text for budget decisions; backends without a tokenizer return an estimate.</summary>
    int CountTokens(ChatModelRef model, string text) => TokenEstimator.Estimate(text);

    /// <summary>Streams the answer. Cancellation stops the generation promptly.</summary>
    IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, CancellationToken cancellationToken);

    /// <summary>Loads the model ahead of the first question (local backend); a no-op for endpoints.</summary>
    Task LoadAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Releases model memory (local backend); a no-op for remote providers.</summary>
    Task UnloadAsync() => Task.CompletedTask;

    BackendStatus GetStatus() => new() { Provider = Provider };
}

/// <summary>The model reference is unknown, not installed or its provider is not enabled.</summary>
public sealed class ChatModelUnavailableException(string message) : InvalidOperationException(message);

/// <summary>The shared runtime's queue is full.</summary>
public sealed class ChatBusyException(string message) : InvalidOperationException(message);

/// <summary>The generation exceeded <see cref="ChatSettings.GenerationTimeoutSeconds"/>.</summary>
public sealed class ChatTimeoutException(string message) : TimeoutException(message);

/// <summary>Rough token estimate (about 3.5 characters per token for code and European languages; conservative).</summary>
public static class TokenEstimator
{
    public static int Estimate(string? text) => string.IsNullOrEmpty(text) ? 0 : (int)Math.Ceiling(text.Length / 3.5) + 1;
}
