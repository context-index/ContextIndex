using System.Runtime.CompilerServices;
using ContextIndex.Core.Text;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>Load of the shared runtime.</summary>
public sealed record RuntimeLoad(int Active, int Waiting, int MaxConcurrent, int MaxQueue);

/// <summary>
/// The one shared model runtime of the process. All conversations of all users go through it: at most
/// <see cref="ChatSettings.MaxConcurrentGenerations"/> generations run at the same time, at most <see cref="ChatSettings.MaxQueueLength"/>
/// further questions wait (in arrival order), everything beyond is rejected as busy. Every generation has a timeout and stops promptly
/// when its caller cancels. Backends hold model memory once (no model instance per conversation).
/// </summary>
public sealed class ChatModelRuntime(IEnumerable<IChatBackend> backends, ILogger<ChatModelRuntime> logger)
{
    private readonly IReadOnlyList<IChatBackend> backends = backends.ToList();
    private readonly Lock sync = new();
    private Gate gate = new(1);
    private int waiting;

    public IReadOnlyList<IChatBackend> Backends => backends;

    public IChatBackend? FindBackend(string provider) =>
        backends.FirstOrDefault(b => string.Equals(b.Provider, provider, StringComparison.Ordinal));

    public RuntimeLoad Load
    {
        get
        {
            lock (sync) return new RuntimeLoad(gate.Active, waiting, gate.Capacity, lastQueueLimit);
        }
    }

    private int lastQueueLimit = 8;

    /// <summary>
    /// Waits for a free slot (reporting the queue position through <paramref name="onQueued"/>), then streams the backend's tokens.
    /// </summary>
    /// <exception cref="ChatBusyException">The queue is full.</exception>
    /// <exception cref="ChatTimeoutException">The generation took longer than the configured timeout.</exception>
    /// <exception cref="ChatModelUnavailableException">No backend handles the model.</exception>
    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, Func<int, Task>? onQueued,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var backend = FindBackend(request.Model.Provider)
                      ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderUnknown, request.Model));
        Gate current;
        int position;
        lock (sync)
        {
            var settings = request.Settings;
            lastQueueLimit = settings.MaxQueueLength;
            if (gate.Capacity != settings.MaxConcurrentGenerations) gate = new Gate(settings.MaxConcurrentGenerations);
            current = gate;
            position = Math.Max(0, current.Active + waiting - current.Capacity + 1);
            if (position > 0 && waiting >= settings.MaxQueueLength)
                throw new ChatBusyException(ServiceMessages.Format(ServiceMessages.ChatBusy, waiting));
            waiting++;
        }
        var entered = false;
        try
        {
            if (!current.Semaphore.Wait(0))
            {
                if (onQueued is not null) await onQueued(Math.Max(1, position));
                await current.Semaphore.WaitAsync(cancellationToken);
            }
            entered = true;
        }
        finally
        {
            lock (sync)
            {
                waiting--;
                if (entered) current.Active++;
            }
        }
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(request.Settings.GenerationTimeoutSeconds));
            await using var tokens = backend.GenerateAsync(request, stats, timeout.Token).GetAsyncEnumerator(timeout.Token);
            while (true)
            {
                bool next;
                try
                {
                    next = await tokens.MoveNextAsync();
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
                {
                    logger.LogWarning("Generation {Correlation} with {Model} timed out after {Seconds} s", request.CorrelationId, request.Model,
                        request.Settings.GenerationTimeoutSeconds);
                    throw new ChatTimeoutException(ServiceMessages.Format(ServiceMessages.ChatTimeout, request.Settings.GenerationTimeoutSeconds));
                }
                if (!next) break;
                yield return tokens.Current;
            }
            // Some backends end their stream quietly when cancelled: report a stop or a timeout as such, never as a complete answer.
            if (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                throw new ChatTimeoutException(ServiceMessages.Format(ServiceMessages.ChatTimeout, request.Settings.GenerationTimeoutSeconds));
            cancellationToken.ThrowIfCancellationRequested();
        }
        finally
        {
            lock (sync) current.Active--;
            current.Semaphore.Release();
        }
    }

    /// <summary>Unloads the models of all backends (administrator action, settings changes, model deletion).</summary>
    public async Task UnloadAllAsync()
    {
        foreach (var backend in backends)
        {
            try { await backend.UnloadAsync(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "Unloading {Provider} failed", backend.Provider); }
        }
    }

    /// <summary>Slots of one capacity; replaced (not resized) when the setting changes, running generations release their old gate.</summary>
    private sealed class Gate(int capacity)
    {
        public int Capacity { get; } = capacity;
        public SemaphoreSlim Semaphore { get; } = new(capacity, capacity);
        public int Active { get; set; }
    }
}
