// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>Persisted configuration of an embedding model.</summary>
public sealed class EmbeddingProfile
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    /// <summary>Provider id: "onnx", "ollama", "openai-compatible" or a plugin provider id.</summary>
    public string Provider { get; set; } = "onnx";
    /// <summary>Provider-specific model name (e.g. "multilingual-e5-small", "bge-m3").</summary>
    public string Model { get; set; } = "";
    /// <summary>Expected vector dimensions. 0 = discover on first use.</summary>
    public int Dimensions { get; set; }
    public string? Endpoint { get; set; }
    /// <summary>Allow non-loopback endpoints. Off by default so that source text never leaves the machine unintentionally.</summary>
    public bool AllowRemoteEndpoint { get; set; }
    public int MaxInputTokens { get; set; } = 512;
    public int BatchSize { get; set; } = 16;
    public string? QueryPrefix { get; set; }
    public string? PassagePrefix { get; set; }
    public bool Enabled { get; set; } = true;
    public bool IsDefault { get; set; }
    /// <summary>Model revision/version marker; part of the vector-space identity.</summary>
    public string? Revision { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Identity of the vector space. Vectors with different keys are never compared with each other.
    /// </summary>
    public string ModelKey => $"{Provider}:{Model}@{(string.IsNullOrWhiteSpace(Revision) ? "default" : Revision)}".ToLowerInvariant();
}

public enum EmbeddingPurpose { Query, Passage }

/// <summary>Embedding provider. Must return L2-normalized vectors of constant dimension.</summary>
public interface IEmbeddingProvider
{
    string ModelKey { get; }
    /// <summary>Vector dimension (known after the first successful call for providers that discover it).</summary>
    int Dimensions { get; }
    Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken);

    /// <summary>
    /// Number of passages the indexer sends per <see cref="EmbedAsync"/> call. Remote servers keep the conservative default
    /// (one request per call); local providers that parallelize internally ask for more work per call.
    /// </summary>
    int PreferredBatchSize => 16;
}

public sealed record EmbeddingAvailability(bool Available, string Message);

/// <summary>Plugin factory for embedding providers.</summary>
public interface IEmbeddingProviderFactory
{
    string ProviderId { get; }
    string DisplayName { get; }
    IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context);
}

public sealed class EmbeddingProviderContext
{
    /// <summary>Directory where local model files live (data/models).</summary>
    public required string ModelsDirectory { get; init; }
    public IServiceProvider? Services { get; init; }
}
