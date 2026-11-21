using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// Deterministic bag-of-words hashing embeddings (tests only, not a semantic model): texts sharing words get similar
/// vectors, which is enough to exercise semantic and hybrid search end to end without model files.
/// </summary>
public sealed class HashEmbeddingProviderFactory : IEmbeddingProviderFactory
{
    public const string Id = "hash-test";
    public string ProviderId => Id;
    public string DisplayName => "Hash embeddings (tests)";
    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new Provider(profile, this);

    /// <summary>
    /// Blocks every query embedding synchronously for this long (like loading and running a local ONNX model, or a SQLite
    /// statement that cannot be interrupted): tests of a slow search. Zero by default.
    /// </summary>
    public TimeSpan QueryDelay { get; set; }

    private sealed class Provider(EmbeddingProfile profile, HashEmbeddingProviderFactory factory) : IEmbeddingProvider
    {
        public string ModelKey => profile.ModelKey;
        public int Dimensions => 64;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            if (purpose == EmbeddingPurpose.Query && factory.QueryDelay > TimeSpan.Zero) Thread.Sleep(factory.QueryDelay);
            var result = inputs.Select(text =>
            {
                var vector = new float[64];
                foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', '(', ')', ':', ';'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var hash = SHA256.HashData(Encoding.UTF8.GetBytes(word));
                    vector[hash[0] % 64] += 1;
                }
                var norm = MathF.Sqrt(vector.Sum(v => v * v));
                if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
                return vector;
            }).ToList();
            return Task.FromResult<IReadOnlyList<float[]>>(result);
        }
    }
}
