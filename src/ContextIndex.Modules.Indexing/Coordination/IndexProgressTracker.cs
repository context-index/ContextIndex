using System.Collections.Concurrent;
using ContextIndex.Core.Indexing;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>Live, in-memory progress of running indexing jobs. UI components subscribe to <see cref="Changed"/>.</summary>
public interface IIndexProgressTracker
{
    event Action<IndexProgress>? Changed;
    event Action<string>? Completed;
    IReadOnlyCollection<IndexProgress> Current { get; }
    IndexProgress? Get(string projectId);
    void Report(IndexProgress progress);
    void Complete(string projectId);
}

public sealed class IndexProgressTracker : IIndexProgressTracker
{
    private readonly ConcurrentDictionary<string, IndexProgress> current = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> lastNotified = new(StringComparer.Ordinal);

    public event Action<IndexProgress>? Changed;
    public event Action<string>? Completed;

    public IReadOnlyCollection<IndexProgress> Current => current.Values.ToList();

    public IndexProgress? Get(string projectId) => current.TryGetValue(projectId, out var p) ? p : null;

    public void Report(IndexProgress progress)
    {
        current[progress.ProjectId] = progress;
        // Throttle UI notifications to ~4 per second per project.
        var now = Environment.TickCount64;
        var last = lastNotified.GetOrAdd(progress.ProjectId, 0);
        if (now - last < 250 && progress.Phase is not (IndexPhases.Completed or IndexPhases.Failed)) return;
        lastNotified[progress.ProjectId] = now;
        try { Changed?.Invoke(progress); } catch (Exception) { /* subscriber failures must not break indexing */ }
    }

    public void Complete(string projectId)
    {
        current.TryRemove(projectId, out _);
        lastNotified.TryRemove(projectId, out _);
        try { Completed?.Invoke(projectId); } catch (Exception) { /* ignore subscriber failures */ }
    }
}
