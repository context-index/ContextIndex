using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Application;

namespace ContextIndex.Infrastructure;

/// <summary>
/// Local-only Ollama /api/embed client. The provider never downloads a model.
/// Administrators must install the embedding model separately; all requests remain on loopback.
/// </summary>
public sealed class OllamaEmbeddingProvider : IEmbeddingProvider, IDisposable
{
    private readonly HttpClient client;
    public string ModelId { get; }
    // Ollama's models have differing dimensions; determined by the response instead of assuming one.
    public int Dimensions => 0;
    public OllamaEmbeddingProvider(string model = "bge-m3", string endpoint = "http://127.0.0.1:11434")
    {
        var uri = new Uri(endpoint, UriKind.Absolute);
        if (uri.Scheme is not ("http" or "https") ||
            uri.Host is not ("localhost" or "127.0.0.1" or "::1"))
            throw new ArgumentException("Embedding endpoint must be loopback. Remote inference is disabled.", nameof(endpoint));
        ModelId = model;
        client = new HttpClient { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(45) };
    }
    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync("/api/embed", new { model = ModelId, input = text }, ct);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var vectors = document.RootElement.GetProperty("embeddings");
        if (vectors.GetArrayLength() != 1) throw new InvalidDataException("Expected a single embedding vector.");
        var vector = vectors[0].EnumerateArray().Select(x => x.GetSingle()).ToArray();
        if (vector.Length is < 16 or > 8192 || vector.Any(x => !float.IsFinite(x)))
            throw new InvalidDataException("Embedding dimensions or values are invalid.");
        return vector;
    }
    public void Dispose() => client.Dispose();
}
