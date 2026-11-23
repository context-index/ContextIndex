using ContextIndex.Core.Plugins;

namespace ContextIndex.Core.Indexing;

/// <summary>Where the token count of an embedding call comes from.</summary>
public enum EmbeddingTokenSource
{
    /// <summary>The ids the model's tokenizer produced (after truncation, special tokens included): exact.</summary>
    Tokenizer,
    /// <summary>The usage the embedding server returned (Ollama <c>prompt_eval_count</c>, OpenAI <c>usage.prompt_tokens</c>).</summary>
    Provider,
    /// <summary>
    /// <see cref="Text.EmbeddingText.EstimateTokens"/> of the inputs sent (server without a usage field, plugin providers): roughly
    /// four characters per token.
    /// </summary>
    Estimate,
}

/// <summary>The vectors of one embedding call and the number of tokens sent to the model for them.</summary>
public sealed record EmbeddingCallResult(IReadOnlyList<float[]> Vectors, long Tokens, EmbeddingTokenSource TokenSource);

/// <summary>
/// An embedding provider that reports how many tokens it sent to the model (the built-in providers). The count reuses what the call
/// computes anyway (the token ids of the local tokenizer, the usage field of a server's answer); nothing is tokenized twice. Providers
/// without it (plugins) are estimated by the indexer.
/// </summary>
public interface ITokenCountingEmbeddingProvider : IEmbeddingProvider
{
    /// <summary><see cref="IEmbeddingProvider.EmbedAsync"/> with the number of tokens sent to the model.</summary>
    Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken);
}
