// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Engine.Events;
using ContextIndex.Engine.Runs;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Engine;
using Microsoft.Extensions.Logging;
using IndexRun = ContextIndex.Core.Indexing.IndexRun;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// Per-run bookkeeping shared by the concurrent stages: counters, stage meters, phase timings, buffered diagnostics and the live progress.
/// The run's file counters are written by the single committer; timings and diagnostics may come from any worker.
/// </summary>
internal sealed class RunState
{
    public IReadOnlySet<string> LinkedProjects { get; set; } = new HashSet<string>(StringComparer.Ordinal);
    /// <summary>Plugin API 1.8: the links of the indexed project and the key lookup in the projects it links to (handed to the analyzers).</summary>
    public ILinkedProjects Linked { get; set; } = NoLinkedProjects.Instance;
    private const int MaxDiagnosticsPerRun = 5000;
    private readonly IIndexProgressTracker tracker;
    private readonly IIndexingEngineSource engine;
    private readonly ILogger logger;
    private readonly Lock diagnosticsGate = new();
    private readonly List<IndexDiagnostic> pending = [];
    private readonly long started = System.Diagnostics.Stopwatch.GetTimestamp();
    private readonly TimeSpan cpuAtStart = Environment.CpuUsage.TotalTime;
    private readonly IndexRun baseline;
    private int totalDiagnostics;
    private int errorCount;
    private int filesTotal;
    private int filesProcessed;
    private long readTicks;
    private long parseTicks;
    private long storeTicks;
    private long bytesRead;
    private long peakWorkingSet = Environment.WorkingSet;
    private volatile string phase = IndexPhases.Starting;
    private volatile string? embeddingPhase;
    private volatile string? source;
    private volatile string? file;
    private long lastObserverNotification;

    public RunState(IndexRun run, IIndexProgressTracker tracker, IIndexingEngineSource engine, ILogger logger)
    {
        Run = run;
        this.tracker = tracker;
        this.engine = engine;
        this.logger = logger;
        StartedAt = run.StartedAt ?? DateTimeOffset.UtcNow;
        // A resumed run continues its counters and timings.
        baseline = new IndexRun
        {
            ScanMs = run.ScanMs, ReadMs = run.ReadMs, ParseMs = run.ParseMs, StoreMs = run.StoreMs, CorpusMs = run.CorpusMs, LinkMs = run.LinkMs,
            EmbedMs = run.EmbedMs, BytesRead = run.BytesRead, CpuTimeMs = run.CpuTimeMs, ChunksEmbedded = run.ChunksEmbedded, TokensEmbedded = run.TokensEmbedded,
        };
    }

    public IndexRun Run { get; }
    /// <summary>Vectors the run stored before it was resumed (0 for a new run).</summary>
    public int ChunksEmbeddedBefore => baseline.ChunksEmbedded;
    public DateTimeOffset StartedAt { get; }
    public TimeSpan PersistInterval { get; set; } = TimeSpan.FromSeconds(10);
    public int ErrorCount => Volatile.Read(ref errorCount);
    public TimeSpan Elapsed => System.Diagnostics.Stopwatch.GetElapsedTime(started);

    // Every stage exists from the start of the run (pending until it starts), so every surface shows all of them in the pipeline's order.
    public StageMeter Scan { get; } = new(IndexStages.Scan, IndexStages.UnitOf(IndexStages.Scan));
    public StageMeter Parse { get; } = new(IndexStages.Parse, IndexStages.UnitOf(IndexStages.Parse));
    public StageMeter Write { get; } = new(IndexStages.Write, IndexStages.UnitOf(IndexStages.Write));
    public StageMeter Corpus { get; } = new(IndexStages.Corpus, IndexStages.UnitOf(IndexStages.Corpus));
    public StageMeter Link { get; } = new(IndexStages.Link, IndexStages.UnitOf(IndexStages.Link));
    public StageMeter Embed { get; } = new(IndexStages.Embed, IndexStages.UnitOf(IndexStages.Embed)) { WorkersRunAhead = true };
    public StageMeter VectorIndex { get; } = new(IndexStages.VectorIndex, IndexStages.UnitOf(IndexStages.VectorIndex));

    /// <summary>The stages in the pipeline's order (<see cref="IndexStages.All"/>).</summary>
    public IEnumerable<StageMeter> Stages => [Scan, Parse, Write, Corpus, Link, Embed, VectorIndex];

    private volatile string? outcome;
    private DateTimeOffset? finishedAt;

    /// <summary>
    /// The run ended with <paramref name="status"/>: every stage gets its final state, so the last snapshot keeps all of them. Stages that
    /// still worked end as failed (the run failed) or stopped (cancelled, paused, interrupted); stages that never started are skipped when the
    /// run succeeded without them and stay "not started" otherwise.
    /// </summary>
    public void Settle(IndexRunStatus status)
    {
        var succeeded = status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors;
        var active = succeeded ? IndexStageStates.Done : status == IndexRunStatus.Failed ? IndexStageStates.Failed : IndexStageStates.Stopped;
        var pending = succeeded ? IndexStageStates.Skipped : IndexStageStates.Pending;
        foreach (var stage in Stages) stage.Settle(active, pending);
        outcome = status.ToString();
        finishedAt = DateTimeOffset.UtcNow;
        StoreStages();
    }

    /// <summary>Writes every stage (state, counts, step, times) to the run row (saved with it), so the stage bars survive a restart.</summary>
    public void StoreStages() => Run.StagesJson = IndexRunStages.Serialize(Stages.Select(s => s.Snapshot()));

    // Phase timings (wall clock of each phase; reads, parses and stores are summed over files and workers).
    /// <summary>Files the scan skipped because they are larger than the effective maximum file size.</summary>
    public int SkippedTooLarge { get; set; }
    /// <summary>The files this run left as they are (<see cref="IndexingPipeline.LeftOut"/>); written by the scan and the committer.</summary>
    public HashSet<string> LeftOut { get; } = new(StringComparer.Ordinal);
    /// <summary>Files indexed with a limit (analyzer structure caps, streamed source code, the per-file embedding limit).</summary>
    public int LimitedFiles { get; set; }
    /// <summary>Files read as a stream (larger than 16 MB).</summary>
    public int StreamedFiles { get; set; }

    /// <summary>Attachments indexed by this run per attachment type (pdf, word, powerpoint, excel, image); written by the committer.</summary>
    public Dictionary<string, int> AttachmentsIndexed { get; } = new(StringComparer.Ordinal);

    /// <summary>Attachments skipped by this run per reason (encrypted, unreadable, attachment-size); written by the committer.</summary>
    public Dictionary<string, int> AttachmentsSkipped { get; } = new(StringComparer.Ordinal);
    /// <summary>Chunks that stay keyword-only because of the per-file embedding limit.</summary>
    public long KeywordOnlyChunks { get; set; }
    public TimeSpan ScanTime { get; set; }
    public TimeSpan FileStage { get; set; }
    public TimeSpan CorpusAnalysis { get; set; }
    public TimeSpan Linking { get; set; }
    /// <summary>Time the embedding stage was active (it overlaps the other stages).</summary>
    public TimeSpan Embedding { get; set; }
    /// <summary>Time the run waited for the embedding stage after linking.</summary>
    public TimeSpan EmbeddingTail { get; set; }

    public long BaselineEmbedded => baseline.ChunksEmbedded;
    public long BaselineTokens => baseline.TokensEmbedded;

    public void AddBytesRead(long bytes) => Interlocked.Add(ref bytesRead, bytes);

    // ContextIndex Engine measures the run (null: the previous pipeline, which adds the times up here), and what it measured once the run has ended.
    private IndexRunContext? engineRun;
    private IReadOnlyList<RunStage>? engineStages;

    /// <summary>The run works under the engine's <see cref="IndexRunner"/>: <paramref name="context"/> measures its stages.</summary>
    public void MeasureWith(IndexRunContext context) => engineRun = context;

    /// <summary>The engine's run has ended: the busy time of every measured stage.</summary>
    public void Measured(IReadOnlyList<RunStage> stages) => engineStages = stages;

    /// <summary>
    /// Measures one piece of reading (<see cref="EngineStage.Parse"/>), analysis and chunking (<see cref="EngineStage.Chunk"/>) or storing
    /// (<see cref="EngineStage.Write"/>). It counts when it is stopped, so a piece that is cancelled or fails before that does not count.
    /// </summary>
    public StageTime Measure(EngineStage stage) => new(this, stage, engineRun?.Measure(stage), System.Diagnostics.Stopwatch.GetTimestamp());

    /// <summary>A piece of a stage being measured (<see cref="Measure"/>).</summary>
    internal readonly struct StageTime(RunState state, EngineStage stage, StageMeasurement? engine, long started)
    {
        public void Stop()
        {
            if (engine is not null) engine.Dispose();
            else Interlocked.Add(ref state.TicksOf(stage), System.Diagnostics.Stopwatch.GetElapsedTime(started).Ticks);
        }
    }

    private ref long TicksOf(EngineStage stage)
    {
        switch (stage)
        {
            case EngineStage.Parse: return ref readTicks;
            case EngineStage.Chunk: return ref parseTicks;
            case EngineStage.Write: return ref storeTicks;
            default: throw new ArgumentOutOfRangeException(nameof(stage), stage, "The pipeline does not measure this stage.");
        }
    }

    /// <summary>Busy time of a stage, summed over files and workers.</summary>
    private TimeSpan BusyTime(EngineStage stage) => engineRun is null
        ? TimeSpan.FromTicks(Interlocked.Read(ref TicksOf(stage)))
        : engineStages?.FirstOrDefault(s => s.Stage == stage)?.Duration ?? TimeSpan.Zero;

    public void AddToTotal(int count)
    {
        Interlocked.Add(ref filesTotal, count);
        Parse.AddTotal(count);
    }

    public void FileDone()
    {
        ContextIndex.Core.Diagnostics.ProductMetrics.FileProcessed(Run.ProjectId);
        Parse.Add();
        // Sampling the working set costs microseconds; every 32 files is enough for the peak of a run.
        if (Interlocked.Increment(ref filesProcessed) % 32 == 0) SamplePeak();
    }

    private void SamplePeak()
    {
        var current = Environment.WorkingSet;
        long seen;
        do seen = Interlocked.Read(ref peakWorkingSet);
        while (current > seen && Interlocked.CompareExchange(ref peakWorkingSet, current, seen) != seen);
    }

    /// <summary>Copies phase timings and resource use to the run (persisted with it); a resumed run adds to what it measured before.</summary>
    public void CompleteMetrics()
    {
        Run.ScanMs = baseline.ScanMs + (long)ScanTime.TotalMilliseconds;
        Run.ReadMs = baseline.ReadMs + (long)BusyTime(EngineStage.Parse).TotalMilliseconds;
        Run.ParseMs = baseline.ParseMs + (long)BusyTime(EngineStage.Chunk).TotalMilliseconds;
        Run.StoreMs = baseline.StoreMs + (long)BusyTime(EngineStage.Write).TotalMilliseconds;
        Run.CorpusMs = baseline.CorpusMs + (long)CorpusAnalysis.TotalMilliseconds;
        Run.LinkMs = baseline.LinkMs + (long)Linking.TotalMilliseconds;
        var embedding = Embedding > TimeSpan.Zero ? Embedding : Embed.Elapsed + VectorIndex.Elapsed;
        Run.EmbedMs = baseline.EmbedMs + (long)embedding.TotalMilliseconds;
        Run.BytesRead = baseline.BytesRead + Interlocked.Read(ref bytesRead);
        Run.CpuTimeMs = baseline.CpuTimeMs + (long)Math.Max(0, (Environment.CpuUsage.TotalTime - cpuAtStart).TotalMilliseconds);
        SamplePeak();
        Run.PeakWorkingSetBytes = Math.Max(Run.PeakWorkingSetBytes, Interlocked.Read(ref peakWorkingSet));
        CopyProgressToRun();
    }

    /// <summary>Copies the live progress to the run row (written by the progress loop every few seconds).</summary>
    public void CopyProgressToRun()
    {
        Run.Phase = CurrentPhase;
        Run.FilesProcessed = Volatile.Read(ref filesProcessed);
        Run.EmbeddingsTotal = (int)Math.Min(int.MaxValue, (Embed.Total ?? 0) + baseline.ChunksEmbedded);
        Run.ChunksEmbedded = (int)Math.Min(int.MaxValue, Math.Max(Run.ChunksEmbedded, baseline.ChunksEmbedded + Embed.Done));
        StoreStages();
        Run.ProgressUpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>The phase shown for the run: the main flow's, or the embedding stage's once the main flow waits for it.</summary>
    public string CurrentPhase => phase == IndexPhases.Embedding && embeddingPhase is { } embedding ? embedding : phase;

    public void Report(string newPhase, string? currentSource, string? currentFile)
    {
        phase = newPhase;
        source = currentSource;
        file = currentFile;
        Publish();
    }

    /// <summary>The embedding stage changed its own phase (embedding, building the vector index).</summary>
    public void SetEmbeddingPhase(string value)
    {
        embeddingPhase = value;
        Publish();
    }

    /// <summary>Sends the current snapshot to the live tracker (it throttles UI notifications itself).</summary>
    public void Publish() => tracker.Report(Snapshot(CurrentPhase));

    /// <summary>Notifies the plugins' progress observers (at most once per second).</summary>
    public void NotifyObservers()
    {
        var now = Environment.TickCount64;
        var last = Interlocked.Read(ref lastObserverNotification);
        if (now - last < 1000 || Interlocked.CompareExchange(ref lastObserverNotification, now, last) != last) return;
        var observers = EmbeddingSchedulerResolver.UsableObservers(engine);
        if (observers.Count == 0) return;
        var snapshot = Snapshot(CurrentPhase);
        PluginCall.Notify(observers, new IndexingProgressSnapshot(Run.Id, Run.ProjectId, snapshot.Phase, StartedAt,
            snapshot.Stages.Select(s => new IndexingStageSnapshot(s.Stage, s.State, s.Done, s.Total, s.PerSecond, s.EtaSeconds)
            {
                Workers = s.Workers.Select(w => new IndexingWorkerSnapshot(w.Id, w.Label, w.State, w.Done, w.PerSecond, w.Current, w.Device)).ToList(),
            }).ToList()), logger);
    }

    public IndexProgress Snapshot(string currentPhase) => new()
    {
        RunId = Run.Id, ProjectId = Run.ProjectId, Phase = currentPhase, CurrentSource = source, CurrentFile = file,
        FilesTotal = Volatile.Read(ref filesTotal), FilesProcessed = Volatile.Read(ref filesProcessed),
        EmbeddingsTotal = (int)Math.Min(int.MaxValue, Embed.Total ?? 0), EmbeddingsDone = (int)Math.Min(int.MaxValue, Embed.Done),
        Errors = ErrorCount, StartedAt = StartedAt, Counters = IndexRunCounters.Of(Run), Stages = StageSnapshots(out var overall, out var eta), OverallPercent = overall, EtaSeconds = eta,
        Outcome = outcome, FinishedAt = finishedAt,
    };

    private IReadOnlyList<IndexStageProgress> StageSnapshots(out double? overall, out double? eta)
    {
        EstimateEmbedTotal();
        var stages = Stages.Select(s => s.Snapshot()).ToList();
        overall = IndexStageWeights.Overall(stages);
        eta = IndexStageWeights.Eta(stages);
        return stages;
    }

    // Files processed when the embedding stage started (-1: not started yet when last looked): the texts per file since then scale the
    // embedding total to the files still to process.
    private long filesAtEmbedStart = -1;

    /// <summary>
    /// While the files are still parsed and written, the embedding stage's total only counts the texts found so far: it gets an estimate of
    /// its final total (<see cref="IndexStageEstimates.EmbedTotal"/>) once the scan knows every file, so its bar, percent and time left are
    /// measured against the whole run's texts from early on instead of a total that keeps growing.
    /// </summary>
    private void EstimateEmbedTotal()
    {
        var embedState = Embed.State;
        if (embedState is IndexStageStates.Pending)
        {
            Interlocked.Exchange(ref filesAtEmbedStart, -1);
            return;
        }
        var processed = Parse.Done;
        Interlocked.CompareExchange(ref filesAtEmbedStart, processed, -1);
        long? estimate = null;
        if (embedState is IndexStageStates.Running or IndexStageStates.Waiting && Scan.State is IndexStageStates.Done
            && Parse.State is not (IndexStageStates.Done or IndexStageStates.Skipped) && Embed.Total is { } texts && Parse.Total is { } files)
        {
            estimate = IndexStageEstimates.EmbedTotal(texts, Embed.TotalAtStart ?? 0, Interlocked.Read(ref filesAtEmbedStart), processed, files);
        }
        Embed.SetEstimatedTotal(estimate);
    }

    public void Diagnostic(Guid? sourceId, string? path, string stage, string? component, DiagnosticSeverity severity, string message,
        int? line = null, int attempts = 1, string? reason = null, long? sizeBytes = null)
    {
        if (severity == DiagnosticSeverity.Error)
        {
            Interlocked.Increment(ref errorCount);
            ContextIndex.Core.Diagnostics.ProductMetrics.IndexingError(stage);
        }
        lock (diagnosticsGate)
        {
            totalDiagnostics++;
            if (totalDiagnostics > MaxDiagnosticsPerRun) return;
            pending.Add(new IndexDiagnostic
            {
                RunId = Run.Id, ProjectId = Run.ProjectId, SourceId = sourceId, Path = path, Stage = stage, Component = component,
                Severity = severity, Message = message.Length > 2000 ? message[..2000] : message, Line = line, Attempts = attempts,
                Reason = reason, SizeBytes = sizeBytes,
            });
            if (totalDiagnostics == MaxDiagnosticsPerRun)
            {
                pending.Add(new IndexDiagnostic
                {
                    RunId = Run.Id, ProjectId = Run.ProjectId, Stage = "run", Severity = DiagnosticSeverity.Warning,
                    Message = $"More than {MaxDiagnosticsPerRun} diagnostics; further entries are suppressed.",
                });
            }
        }
    }

    public List<IndexDiagnostic> TakePendingDiagnostics()
    {
        lock (diagnosticsGate)
        {
            var copy = pending.ToList();
            pending.Clear();
            return copy;
        }
    }
}

/// <summary>
/// Checkpoints of a project's runs in its own database (<c>kn_meta</c>), so a paused, cancelled or crashed run is continued by the next run
/// without redoing finished work and without losing work that only an in-memory list knew about:
/// <list type="bullet">
/// <item><c>checkpoint:link-pending-since</c>: documents stored since this time are not linked yet (mention inference); set before a run
/// stores its first document, cleared after linking.</item>
/// <item><c>checkpoint:corpus-dirty:&lt;folder&gt;</c>: corpus analyzers whose files changed but whose analysis did not finish; they analyze
/// the folder fully in the next run.</item>
/// </list>
/// Documents, facts and vectors themselves are stored idempotently (content hashes, upserts by path, vectors by text hash), so everything else
/// resumes by construction: unchanged files are skipped and pending vectors are found by the embedding stage.
/// </summary>
internal sealed class RunCheckpoints(Core.Storage.IKnowledgeIndexWriter writer, string projectId)
{
    internal const string LinkPendingKey = "checkpoint:link-pending-since";
    private readonly Dictionary<Guid, string> written = [];

    internal static string CorpusDirtyKey(Guid folderId) => $"checkpoint:corpus-dirty:{folderId:N}";

    /// <summary>Starts a run: returns the documents an earlier unfinished run stored but did not link, and records this run's start otherwise.</summary>
    public async Task<IReadOnlyList<long>> BeginAsync(DateTimeOffset runStartedAt, CancellationToken cancellationToken)
    {
        var value = await writer.GetMetaAsync(projectId, LinkPendingKey, cancellationToken);
        if (long.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var since) && since > 0)
            return await writer.GetDocumentIdsIndexedSinceAsync(projectId, DateTimeOffset.FromUnixTimeMilliseconds(since), cancellationToken);
        // A little before the start: timestamps of the stores and of this process may differ by milliseconds.
        var start = runStartedAt.AddSeconds(-5).ToUnixTimeMilliseconds();
        await writer.SetMetaAsync(projectId, LinkPendingKey, start.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellationToken);
        return [];
    }

    /// <summary>Linking finished: no stored document waits for it.</summary>
    public Task LinkedAsync(CancellationToken cancellationToken) => writer.SetMetaAsync(projectId, LinkPendingKey, "", cancellationToken);

    public async Task<IReadOnlySet<string>> CorpusDirtyAsync(Guid folderId, CancellationToken cancellationToken)
    {
        var value = await writer.GetMetaAsync(projectId, CorpusDirtyKey(folderId), cancellationToken) ?? "";
        written[folderId] = value;
        return value.Split(';', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Records the dirty analyzers of a folder (written only when the set changed).</summary>
    public async Task MarkCorpusDirtyAsync(Guid folderId, IEnumerable<string> analyzerIds, CancellationToken cancellationToken)
    {
        var value = string.Join(';', analyzerIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        if (written.TryGetValue(folderId, out var last) && last == value) return;
        await writer.SetMetaAsync(projectId, CorpusDirtyKey(folderId), value, cancellationToken);
        written[folderId] = value;
    }
}
