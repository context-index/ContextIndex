using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Indexing;

public enum IndexRunStatus { Queued = 0, Running = 1, Succeeded = 2, CompletedWithErrors = 3, Failed = 4, Cancelled = 5, Interrupted = 6 }

public enum IndexTrigger { Manual = 0, Schedule = 1, Watch = 2, Startup = 3, Api = 4, Cli = 5, ConfigurationChange = 6, StorageMigration = 7 }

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
    /// <summary>
    /// Tokens sent to the embedding model for <see cref="ChunksEmbedded"/>: exact for local ONNX models (token ids after truncation) and
    /// for servers that return their usage, estimated otherwise (0 for runs recorded before it was counted).
    /// </summary>
    public long TokensEmbedded { get; set; }
    public int EmbeddingsPending { get; set; }
    public int EntitiesExtracted { get; set; }
    public int RelationsExtracted { get; set; }
    public string? Error { get; set; }
    public string? Summary { get; set; }

    // Phase timings and resource use of the run (milliseconds / bytes; 0 for runs recorded before they were measured).
    /// <summary>Folder scans (listing files, Git status).</summary>
    public long ScanMs { get; set; }
    /// <summary>Reading and decoding changed files (summed over files).</summary>
    public long ReadMs { get; set; }
    /// <summary>File analyzers and chunking (summed over files).</summary>
    public long ParseMs { get; set; }
    /// <summary>Writing documents, chunks and facts (summed over files).</summary>
    public long StoreMs { get; set; }
    public long CorpusMs { get; set; }
    public long LinkMs { get; set; }
    public long EmbedMs { get; set; }
    /// <summary>Bytes read from changed files.</summary>
    public long BytesRead { get; set; }
    /// <summary>Process CPU time consumed while the run was active (all threads of the process, so concurrent work is included).</summary>
    public long CpuTimeMs { get; set; }
    /// <summary>Highest process working set observed during the run.</summary>
    public long PeakWorkingSetBytes { get; set; }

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

/// <summary>The phases of <see cref="IndexProgress.Phase"/> (the UI shows them as <c>Phase_&lt;phase&gt;</c>).</summary>
public static class IndexPhases
{
    public const string Starting = "starting";
    public const string Scanning = "scanning";
    public const string Indexing = "indexing";
    public const string AnalyzingCorpus = "analyzing-corpus";
    public const string Linking = "linking";
    public const string Embedding = "embedding";
    public const string Completed = "completed";
    public const string Failed = "failed";

    public static IReadOnlyList<string> All { get; } = [Starting, Scanning, Indexing, AnalyzingCorpus, Linking, Embedding, Completed, Failed];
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
    /// <summary>The run's counters so far (files discovered, changed, chunks written, ...); stored with the run when it finishes.</summary>
    public IndexRunCounters? Counters { get; init; }

    public double Percent
    {
        get
        {
            var total = FilesTotal + EmbeddingsTotal;
            return total == 0 ? 0 : Math.Clamp(100.0 * (FilesProcessed + EmbeddingsDone) / total, 0, 100);
        }
    }
}

/// <summary>The counters of a running indexing run at the moment of a progress report (the same values the run stores when it finishes).</summary>
public sealed record IndexRunCounters(int FilesDiscovered, int FilesAdded, int FilesChanged, int FilesUnchanged, int FilesDeleted, int FilesRenamed,
    int FilesFailed, int FilesSkipped, int ChunksWritten, int ChunksEmbedded, int EntitiesExtracted, int RelationsExtracted)
{
    public static IndexRunCounters Of(IndexRun run) => new(run.FilesDiscovered, run.FilesAdded, run.FilesChanged, run.FilesUnchanged, run.FilesDeleted,
        run.FilesRenamed, run.FilesFailed, run.FilesSkipped, run.ChunksWritten, run.ChunksEmbedded, run.EntitiesExtracted, run.RelationsExtracted);
}
