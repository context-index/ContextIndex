using System.Diagnostics;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Interactive calls on any embedding profile interrupt background sampling and reserve a quiet interval between queries.</summary>
internal sealed class EmbeddingCalibrationActivity : IDisposable
{
    private static readonly Lock Gate = new();
    private static CancellationTokenSource? quiet;
    private static int queries;
    private static long lastQueryEnd;

    internal static EmbeddingCalibrationActivity BeginQuery()
    {
        lock (Gate)
        {
            if (queries++ == 0) quiet?.Cancel();
            return new();
        }
    }

    public void Dispose()
    {
        lock (Gate)
        {
            if (--queries != 0) return;
            lastQueryEnd = Stopwatch.GetTimestamp();
            quiet?.Dispose();
            quiet = null;
        }
    }

    internal static CancellationTokenSource? TryStart(CancellationToken lifetime)
    {
        lock (Gate)
            return queries > 0 || lastQueryEnd != 0 && Stopwatch.GetElapsedTime(lastQueryEnd) < TimeSpan.FromSeconds(2)
                ? null : CancellationTokenSource.CreateLinkedTokenSource(lifetime, (quiet ??= new()).Token);
    }
}
