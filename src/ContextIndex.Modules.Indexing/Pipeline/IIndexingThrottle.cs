namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// Optional resource budget for indexing: the pipeline awaits it before reading each changed file, so an implementation
/// can delay indexing while the process exceeds its CPU or memory budget. Not registered by default (no throttling).
/// </summary>
public interface IIndexingThrottle
{
    ValueTask WaitAsync(CancellationToken cancellationToken);
}
