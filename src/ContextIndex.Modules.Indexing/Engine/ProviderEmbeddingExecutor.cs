using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Modules.Indexing.Engine;

/// <summary>
/// The built-in executor: any <see cref="IEmbeddingProvider"/> as one executor that the indexer keeps up to
/// <see cref="EmbeddingExecutorCapacity.MaxConcurrentBatches"/> calls in flight on. Providers are thread-safe (the local ONNX provider shares its
/// sessions between concurrent calls), so a second call in flight tokenizes and prepares the next batch while the device computes the current
/// one, and the CPU path never idles at the end of a call (its workers still take one CPU budget permit per text).
/// </summary>
public sealed class ProviderEmbeddingExecutor(IEmbeddingProvider provider, int concurrentBatches, string id = "default") : IEmbeddingExecutor
{
    public string Id { get; } = id;

    public IEmbeddingProvider Provider => provider;

    public EmbeddingExecutorCapacity Capacity
    {
        get
        {
            var device = provider as IEmbeddingDeviceInfo;
            return new EmbeddingExecutorCapacity(Math.Max(1, concurrentBatches), provider.PreferredBatchSize, device?.DeviceKind ?? EmbeddingDeviceKinds.Unknown,
                device?.DeviceName, Sessions: Math.Max(1, concurrentBatches));
        }
    }

    public Task<EmbeddingCallResult> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
        EmbeddingTokenCount.EmbedAsync(provider, texts, EmbeddingPurpose.Passage, cancellationToken);
}

/// <summary>
/// The built-in executor factory (priority 0, accepts every provider): one executor with the configured or automatic number of batches in
/// flight. Automatic: 2 (double buffering) when the process may still use at least 4 GB, else 1, within the administrator's bounds. Providers
/// with real device sessions register a factory with a higher priority that sizes the pool by free video memory.
/// </summary>
public sealed class ProviderEmbeddingExecutorFactory : IEmbeddingExecutorFactory
{
    /// <summary>Below this much available memory the automatic pool keeps one batch in flight.</summary>
    internal const long DoubleBufferingMemoryBytes = 4L * 1024 * 1024 * 1024;

    public int Priority => 0;

    /// <summary>Memory the process may still use (tests replace it).</summary>
    internal Func<long> AvailableMemory { get; init; } = AvailableMemoryBytes;

    public IReadOnlyList<IEmbeddingExecutor>? TryCreate(IEmbeddingProvider provider, EmbeddingSessionPoolOptions options)
    {
        var automatic = AvailableMemory() >= DoubleBufferingMemoryBytes ? 2 : 1;
        return [new ProviderEmbeddingExecutor(provider, options.Resolve(automatic))];
    }

    /// <summary>What "automatic" resolves to for the built-in executor on this machine now (shown next to the settings).</summary>
    public static int AutomaticSessions(EmbeddingSessionPoolOptions? bounds = null) =>
        (bounds ?? new EmbeddingSessionPoolOptions()).Resolve(AvailableMemoryBytes() >= DoubleBufferingMemoryBytes ? 2 : 1);

    /// <summary>The GC's view of the memory still available to the process (physical memory or the container limit, minus what is in use).</summary>
    public static long AvailableMemoryBytes()
    {
        // Measured at the last garbage collection: the machine's (or container's) memory load against its limit.
        var info = GC.GetGCMemoryInfo();
        return Math.Max(0, info.TotalAvailableMemoryBytes - info.MemoryLoadBytes);
    }
}
