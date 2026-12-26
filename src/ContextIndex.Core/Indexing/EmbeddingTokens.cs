// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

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
public sealed record EmbeddingCallResult(IReadOnlyList<float[]> Vectors, long Tokens, EmbeddingTokenSource TokenSource)
{
    /// <summary>
    /// The tokens of each input's chunk text alone, as the model's tokenizer counts them: without the passage prefix, the title and heading
    /// line, the special tokens and without the truncation to the model's input limit. Set for passages of the local tokenizer only; null (or a
    /// null entry) when the count is not known.
    /// </summary>
    public IReadOnlyList<int?>? TextTokens { get; init; }
}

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

public static class EmbeddingTokenCount
{
    /// <summary>
    /// Embeds <paramref name="inputs"/> with the tokens sent to the model: the provider's own count when it has one
    /// (<see cref="ITokenCountingEmbeddingProvider"/>), else <see cref="EmbeddingText.EstimateTokens"/> of the inputs (plugin providers).
    /// </summary>
    public static async Task<EmbeddingCallResult> EmbedAsync(IEmbeddingProvider provider, IReadOnlyList<string> inputs, EmbeddingPurpose purpose,
        CancellationToken cancellationToken)
    {
        if (provider is ITokenCountingEmbeddingProvider counting)
            return await counting.EmbedCountingTokensAsync(inputs, purpose, cancellationToken);
        var vectors = await provider.EmbedAsync(inputs, purpose, cancellationToken);
        return new EmbeddingCallResult(vectors, inputs.Sum(t => (long)EmbeddingText.EstimateTokens(t)), EmbeddingTokenSource.Estimate);
    }
}
