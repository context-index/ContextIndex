using ContextIndex.Core.Indexing;

namespace ContextIndex.Infrastructure.LiveUsage;

/// <summary>
/// The indexing runs of a moment taken together (all of them, or those of one embedding model): how many, which projects, the combined percent
/// and the estimated time until all are done. The percent is the one the indexing page shows per run (files and embeddings done of all known
/// files and embeddings), summed over the runs; the estimate is each run's pace so far (work done ÷ time since it started) applied to its work
/// left, and the slowest run decides (runs proceed side by side). Unknown while a run has no measurable pace yet (still scanning, just started).
/// </summary>
public sealed record LiveIndexing
{
    /// <summary>A run needs this long and some work done before its pace is used for an estimate.</summary>
    public static readonly TimeSpan MinElapsed = TimeSpan.FromSeconds(3);

    public static LiveIndexing None { get; } = new();

    public int Runs { get; init; }
    public IReadOnlyList<string> ProjectIds { get; init; } = [];
    /// <summary>Files and embeddings done, of all known (the units of <see cref="IndexProgress.Percent"/>).</summary>
    public long Done { get; init; }
    public long Total { get; init; }
    public double Percent => Total == 0 ? 0 : Math.Clamp(100.0 * Done / Total, 0, 100);
    /// <summary>Estimated time until the slowest run is done; null while unknown.</summary>
    public TimeSpan? Remaining { get; init; }

    public bool Running => Runs > 0;

    public static LiveIndexing Of(IEnumerable<IndexProgress> runs, DateTimeOffset now)
    {
        var list = runs.Where(r => r.Phase is not (IndexPhases.Completed or IndexPhases.Failed)).ToList();
        if (list.Count == 0) return None;
        long done = 0, total = 0;
        TimeSpan? remaining = TimeSpan.Zero;
        foreach (var run in list)
        {
            var runDone = (long)run.FilesProcessed + run.EmbeddingsDone;
            var runTotal = (long)run.FilesTotal + run.EmbeddingsTotal;
            done += Math.Min(runDone, runTotal);
            total += runTotal;
            remaining = Max(remaining, RemainingOf(runDone, runTotal, now - run.StartedAt));
        }
        return new LiveIndexing
        {
            Runs = list.Count, ProjectIds = list.Select(r => r.ProjectId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            Done = done, Total = total, Remaining = remaining,
        };
    }

    /// <summary>One run's time left at its pace so far; null when it cannot be told yet.</summary>
    public static TimeSpan? RemainingOf(long done, long total, TimeSpan elapsed)
    {
        if (total <= 0 || done <= 0 || elapsed < MinElapsed) return null;
        if (done >= total) return TimeSpan.Zero;
        var seconds = (total - done) * elapsed.TotalSeconds / done;
        return seconds > TimeSpan.FromDays(30).TotalSeconds ? null : TimeSpan.FromSeconds(Math.Ceiling(seconds));
    }

    private static TimeSpan? Max(TimeSpan? a, TimeSpan? b) => a is null || b is null ? null : a > b ? a : b;
}
