// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net.Http.Json;
using System.Numerics.Tensors;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Shared logic for HTTP embedding servers. Endpoints must be loopback unless the profile explicitly allows remote hosts.</summary>
/// <remarks>
/// Token counts (<see cref="EmbedCountingTokensAsync"/>): the usage the server returns for the request when it returns one (a positive
/// number), otherwise <see cref="EmbeddingText.EstimateTokens"/> of every input as sent (prefix included, after the 8,000-character cut).
/// </remarks>
public abstract class HttpEmbeddingProviderBase : ITokenCountingEmbeddingProvider
{
    protected HttpEmbeddingProviderBase(EmbeddingProfile profile, HttpClient client, string defaultEndpoint)
    {
        Profile = profile;
        var endpoint = new Uri(string.IsNullOrWhiteSpace(profile.Endpoint) ? defaultEndpoint : profile.Endpoint, UriKind.Absolute);
        if (endpoint.Scheme is not ("http" or "https")) throw new ArgumentException("Embedding endpoints must use http or https.");
        if (!profile.AllowRemoteEndpoint && !endpoint.IsLoopback)
            throw new ArgumentException("Remote embedding endpoints are disabled for this profile; only loopback endpoints are allowed so that source text does not leave this machine.");
        Endpoint = endpoint;
        Client = client;
        Dimensions = profile.Dimensions;
    }

    protected EmbeddingProfile Profile { get; }
    protected HttpClient Client { get; }
    protected Uri Endpoint { get; }
    public string ModelKey => Profile.ModelKey;
    public int Dimensions { get; private set; }

    public async Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            var (vectors, _) = await EmbedCoreAsync(["availability check"], cts.Token);
            return vectors.Count == 1 ? new EmbeddingAvailability(true, $"{Endpoint} reachable.") : new EmbeddingAvailability(false, "Unexpected response.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or JsonException)
        {
            return new EmbeddingAvailability(false, $"{Endpoint} is not reachable or the model '{Profile.Model}' is not available: {ex.Message}");
        }
    }

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
        (await EmbedCountingTokensAsync(inputs, purpose, cancellationToken)).Vectors;

    public async Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        var prefix = purpose == EmbeddingPurpose.Query ? Profile.QueryPrefix : Profile.PassagePrefix;
        var prepared = inputs.Select(i => (prefix ?? "") + (i.Length > 8000 ? i[..8000] : i)).ToList();
        var (vectors, usage) = await EmbedCoreAsync(prepared, cancellationToken);
        if (vectors.Count != inputs.Count) throw new InvalidDataException("The embedding server returned an unexpected number of vectors.");
        foreach (var vector in vectors)
        {
            if (vector.Length is < 8 or > 16384 || vector.Any(v => !float.IsFinite(v))) throw new InvalidDataException("Invalid embedding vector.");
            if (Dimensions == 0) Dimensions = vector.Length;
            else if (Dimensions != vector.Length) throw new InvalidDataException($"Expected {Dimensions} dimensions, received {vector.Length}.");
            var norm = TensorPrimitives.Norm(vector);
            if (norm > 0) TensorPrimitives.Divide(vector, norm, vector);
        }
        return usage is > 0
            ? new EmbeddingCallResult(vectors, usage.Value, EmbeddingTokenSource.Provider)
            : new EmbeddingCallResult(vectors, prepared.Sum(t => (long)EmbeddingText.EstimateTokens(t)), EmbeddingTokenSource.Estimate);
    }

    /// <summary>The vectors in input order and the input tokens the server reports for the request (null when it reports none).</summary>
    protected abstract Task<(IReadOnlyList<float[]> Vectors, long? Tokens)> EmbedCoreAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken);

    /// <summary>A positive integer at <paramref name="path"/> of the answer (for example <c>usage.prompt_tokens</c>), else null.</summary>
    protected static long? UsageTokens(JsonElement root, params string[] path)
    {
        var element = root;
        foreach (var name in path)
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) return null;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var value) && value > 0 ? value : null;
    }
}

/// <summary>Ollama <c>/api/embed</c> (e.g. bge-m3, nomic-embed-text, mxbai-embed-large); tokens from <c>prompt_eval_count</c>.</summary>
public sealed class OllamaEmbeddingProvider(EmbeddingProfile profile, HttpClient client)
    : HttpEmbeddingProviderBase(profile, client, "http://127.0.0.1:11434")
{
    protected override async Task<(IReadOnlyList<float[]> Vectors, long? Tokens)> EmbedCoreAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken)
    {
        using var response = await Client.PostAsJsonAsync(new Uri(Endpoint, "/api/embed"), new { model = Profile.Model, input = inputs, truncate = true }, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var vectors = document.RootElement.GetProperty("embeddings").EnumerateArray()
            .Select(v => v.EnumerateArray().Select(x => x.GetSingle()).ToArray()).ToList();
        return (vectors, UsageTokens(document.RootElement, "prompt_eval_count"));
    }
}

/// <summary>
/// OpenAI-compatible <c>/v1/embeddings</c> servers running locally (LM Studio, llama.cpp server, vLLM, LocalAI); tokens from
/// <c>usage.prompt_tokens</c>, else <c>usage.total_tokens</c> (a server that answers with zeros is estimated).
/// </summary>
public sealed class OpenAiCompatibleEmbeddingProvider(EmbeddingProfile profile, HttpClient client)
    : HttpEmbeddingProviderBase(profile, client, "http://127.0.0.1:1234")
{
    protected override async Task<(IReadOnlyList<float[]> Vectors, long? Tokens)> EmbedCoreAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken)
    {
        var path = Endpoint.AbsolutePath.TrimEnd('/').EndsWith("/v1", StringComparison.Ordinal) ? "embeddings" : "v1/embeddings";
        var baseUri = Endpoint.AbsoluteUri.EndsWith('/') ? Endpoint : new Uri(Endpoint.AbsoluteUri + "/");
        using var response = await Client.PostAsJsonAsync(new Uri(baseUri, path), new { model = Profile.Model, input = inputs }, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var vectors = document.RootElement.GetProperty("data").EnumerateArray()
            .OrderBy(d => d.TryGetProperty("index", out var i) ? i.GetInt32() : 0)
            .Select(d => d.GetProperty("embedding").EnumerateArray().Select(x => x.GetSingle()).ToArray()).ToList();
        return (vectors, UsageTokens(document.RootElement, "usage", "prompt_tokens") ?? UsageTokens(document.RootElement, "usage", "total_tokens"));
    }
}
