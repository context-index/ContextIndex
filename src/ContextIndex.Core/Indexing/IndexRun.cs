using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Indexing;

public enum IndexRunStatus { Queued = 0, Running = 1, Succeeded = 2, CompletedWithErrors = 3, Failed = 4, Cancelled = 5, Interrupted = 6 }

public enum IndexTrigger { Manual = 0, Schedule = 1, Watch = 2, Startup = 3, Api = 4, Cli = 5, ConfigurationChange = 6 }

/// <summary>Persisted history of one indexing run for one project.</summary>
public sealed class IndexRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ProjectId { get; set; } = "";
    public IndexTrigger Trigger { get; set; }
    public IndexRunStatus Status { get; set; } = IndexRunStatus.Queued;
    public bool FullRebuild { get; set; }
    public string? RequestedBy { get; set; }
    public DateTimeOffset QueuedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int FilesDiscovered { get; set; }
    public int FilesAdded { get; set; }
    public int FilesChanged { get; set; }
    public int FilesUnchanged { get; set; }
    public int FilesDeleted { get; set; }
    public int FilesRenamed { get; set; }
    public int FilesFailed { get; set; }
    public int FilesSkipped { get; set; }
    public int ChunksWritten { get; set; }
    public int ChunksEmbedded { get; set; }
    public int EmbeddingsPending { get; set; }
    public int EntitiesExtracted { get; set; }
    public int RelationsExtracted { get; set; }
    public string? Error { get; set; }
    public string? Summary { get; set; }

    public TimeSpan? Duration => StartedAt is { } s && FinishedAt is { } f ? f - s : null;
}

/// <summary>A per-file or per-stage problem recorded during indexing.</summary>
public sealed class IndexDiagnostic
{
    public long Id { get; set; }
    public Guid RunId { get; set; }
    public string ProjectId { get; set; } = "";
    public Guid? SourceId { get; set; }
    public string? Path { get; set; }
    /// <summary>scan | read | analyze | store | embed | link | plugin</summary>
    public string Stage { get; set; } = "";
    public string? Component { get; set; }
    public DiagnosticSeverity Severity { get; set; }
    public string Message { get; set; } = "";
    public int? Line { get; set; }
    public int Attempts { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Live progress of a running indexing job (not persisted).</summary>
public sealed record IndexProgress
{
    public required Guid RunId { get; init; }
    public required string ProjectId { get; init; }
    public required string Phase { get; init; }
    public string? CurrentSource { get; init; }
    public string? CurrentFile { get; init; }
    public int FilesTotal { get; init; }
    public int FilesProcessed { get; init; }
    public int EmbeddingsTotal { get; init; }
    public int EmbeddingsDone { get; init; }
    public int Errors { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;

    public double Percent
    {
        get
        {
            var total = FilesTotal + EmbeddingsTotal;
            return total == 0 ? 0 : Math.Clamp(100.0 * (FilesProcessed + EmbeddingsDone) / total, 0, 100);
        }
    }
}
