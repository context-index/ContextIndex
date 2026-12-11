// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;

namespace ContextIndex.Core.Indexing;

/// <summary>
/// State of an indexing run. <see cref="Paused"/>: stopped on request after its in-flight work was written; resuming continues the same run
/// (finished work is never redone: documents, facts and vectors are stored idempotently and the run's checkpoints say what is left).
/// </summary>
public enum IndexRunStatus { Queued = 0, Running = 1, Succeeded = 2, CompletedWithErrors = 3, Failed = 4, Cancelled = 5, Interrupted = 6, Paused = 7 }

public enum IndexTrigger { Manual = 0, Schedule = 1, Watch = 2, Startup = 3, Api = 4, Cli = 5, ConfigurationChange = 6, StorageMigration = 7, ClientSync = 8 }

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

    // Live progress persisted while the run works (every few seconds, IndexingProgressPersistSeconds), so pages, the API and the CLI see it
    // after a restart and the counters above are no longer 0 until the end.
    /// <summary>The run's current phase (<see cref="IndexPhases"/>); null for runs recorded before it was persisted.</summary>
    public string? Phase { get; set; }
    /// <summary>Files the file stage has finished (stored, unchanged, skipped or failed).</summary>
    public int FilesProcessed { get; set; }
    /// <summary>Texts the embedding stage has to embed in this run (grows while files are still being stored).</summary>
    public int EmbeddingsTotal { get; set; }
    /// <summary>When the progress columns were last written.</summary>
    public DateTimeOffset? ProgressUpdatedAt { get; set; }

    /// <summary>
    /// Every stage of the run with its state, counts, step and times (JSON, <see cref="IndexRunStages"/>): written with the progress columns
    /// while the run works and with the final states when it ends, so its stage bars survive a restart; null for runs recorded before.
    /// </summary>
    public string? StagesJson { get; set; }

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
    /// <summary>
    /// Why the file was skipped or not indexed completely (<see cref="FileLimitReasons"/>: size, binary, generated, encoding, analyzer,
    /// embedding); null for other diagnostics.
    /// </summary>
    public string? Reason { get; set; }
    /// <summary>The file's size in bytes (diagnostics with a <see cref="Reason"/>).</summary>
    public long? SizeBytes { get; set; }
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
    /// <summary>PostgreSQL: the approximate (HNSW) vector index is built after the first bulk load; searches are exact meanwhile.</summary>
    public const string BuildingVectorIndex = "building-vector-index";
    /// <summary>The run stops after its in-flight work was written (pause requested).</summary>
    public const string Pausing = "pausing";
    public const string Completed = "completed";
    public const string Failed = "failed";

    public static IReadOnlyList<string> All { get; } = [Starting, Scanning, Indexing, AnalyzingCorpus, Linking, Embedding, BuildingVectorIndex, Pausing, Completed, Failed];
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

    /// <summary>
    /// Per-stage progress (<see cref="IndexStages"/>): stages run concurrently (embedding overlaps the file stage, corpus analysis and
    /// linking), so the single <see cref="Phase"/> is only the most visible one. Empty for runs reported by older code.
    /// </summary>
    public IReadOnlyList<IndexStageProgress> Stages { get; init; } = [];

    /// <summary>
    /// The whole run in percent (0-100), weighted over its stages (<see cref="IndexStageWeights"/>); null when no stage reported yet (then
    /// <see cref="Percent"/>, the files and texts done, applies).
    /// </summary>
    public double? OverallPercent { get; init; }

    /// <summary>Estimated seconds until the whole run ends: the stages run concurrently, so the latest-ending stage decides (null: unknown).</summary>
    public double? EtaSeconds { get; init; }

    /// <summary>
    /// The run's final status (<see cref="IndexRunStatus"/> name: Succeeded, CompletedWithErrors, Failed, Cancelled, Paused, Interrupted) once it
    /// ended; null while it works. The last snapshot of a finished run keeps every stage with its final state (done, skipped, failed, stopped).
    /// </summary>
    public string? Outcome { get; init; }

    /// <summary>When the run ended (null while it works).</summary>
    public DateTimeOffset? FinishedAt { get; init; }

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

/// <summary>Stages of an indexing run (<see cref="IndexStageProgress.Stage"/>).</summary>
public static class IndexStages
{
    /// <summary>Listing the files of the source folders and detecting changes.</summary>
    public const string Scan = "scan";
    /// <summary>Reading, analyzing and chunking changed files (parallel workers).</summary>
    public const string Parse = "parse";
    /// <summary>Storing documents, chunks and facts (one batched writer per project database).</summary>
    public const string Write = "write";
    /// <summary>Corpus analyzers (C# semantic model, call graphs, manifests).</summary>
    public const string Corpus = "corpus";
    /// <summary>Resolving relations and inferring mentions.</summary>
    public const string Link = "link";
    /// <summary>Computing vectors of the stored chunks (overlaps the stages above).</summary>
    public const string Embed = "embed";
    /// <summary>Building the approximate vector index after a bulk load (PostgreSQL).</summary>
    public const string VectorIndex = "vector-index";

    /// <summary>Every stage in the order of the pipeline (the order every surface shows them in).</summary>
    public static IReadOnlyList<string> All { get; } = [Scan, Parse, Write, Corpus, Link, Embed, VectorIndex];

    /// <summary>
    /// Every stage of <see cref="All"/> exactly once, in the pipeline's order: the reported stages, and a stage that was not reported (older
    /// code, a run that did not get that far) as <see cref="IndexStageStates.Pending"/>. Stages a plugin adds follow in their reported order.
    /// An empty list stays empty only when <paramref name="fill"/> is false.
    /// </summary>
    public static IReadOnlyList<IndexStageProgress> Complete(IReadOnlyList<IndexStageProgress> stages, bool fill = true)
    {
        if (!fill && stages.Count == 0) return stages;
        var byStage = new Dictionary<string, IndexStageProgress>(StringComparer.Ordinal);
        foreach (var stage in stages) byStage.TryAdd(stage.Stage, stage);
        var result = new List<IndexStageProgress>(Math.Max(All.Count, byStage.Count));
        foreach (var stage in All)
            result.Add(byStage.TryGetValue(stage, out var reported) ? reported : new IndexStageProgress(stage, IndexStageStates.Pending, 0, null, null, null, 0, UnitOf(stage)));
        result.AddRange(byStage.Values.Where(s => !All.Contains(s.Stage, StringComparer.Ordinal)));
        return result;
    }

    /// <summary>
    /// The stages of a run that ended with <paramref name="outcome"/> (an <see cref="IndexRunStatus"/> name): a stage that still worked when
    /// the run ended is done (the run succeeded), failed (the run failed) or stopped (cancelled, paused, interrupted); a stage paused by its
    /// device stays paused in a run that succeeded. Used for snapshots and stored stages written before the run settled them (a crash).
    /// </summary>
    public static IReadOnlyList<IndexStageProgress> Settle(IReadOnlyList<IndexStageProgress> stages, string? outcome)
    {
        var succeeded = outcome is null or nameof(IndexRunStatus.Succeeded) or nameof(IndexRunStatus.CompletedWithErrors);
        var failed = outcome == nameof(IndexRunStatus.Failed);
        return stages.Select(s => IndexStageStates.IsActive(s.State) && !(succeeded && s.State == IndexStageStates.Paused)
                ? s with
                {
                    State = succeeded ? IndexStageStates.Done : failed ? IndexStageStates.Failed : IndexStageStates.Stopped,
                    EtaSeconds = null, QueueDepth = 0, QueuedItems = 0, Step = null, EstimatedTotal = null, ComputedAhead = 0, Current = null,
                }
                : s)
            .ToList();
    }

    /// <summary>Every stage as "not recorded" (a run stored before the stages were stored with it).</summary>
    public static IReadOnlyList<IndexStageProgress> NotRecorded() =>
        All.Select(s => new IndexStageProgress(s, IndexStageStates.NotRecorded, 0, null, null, null, 0, UnitOf(s))).ToList();

    /// <summary>What a stage counts (<see cref="IndexStageProgress.Unit"/>).</summary>
    public static string UnitOf(string stage) => stage switch
    {
        Scan or Parse => "files",
        Write => "documents",
        Corpus => "analyzers",
        Link => "references",
        Embed => "texts",
        VectorIndex => "indexes",
        _ => "items",
    };
}

/// <summary>
/// The whole run's progress from its stages. Each stage counts with the work it really takes: a stage that is done with the time it took, a
/// running stage with an estimate (<see cref="IndexStageProgress.EtaSeconds"/>) with its time so far plus its time left; stages without a
/// measured duration (pending, still estimating) with their typical share (<see cref="Of"/>) scaled to the measured ones. On a large repository
/// the embedding stage takes most of the time, so the whole run is only nearly done once the embedding is nearly done.
/// </summary>
public static class IndexStageWeights
{
    /// <summary>The typical share of a stage in a first full index of a large repository (used until its duration is measured).</summary>
    public static double Of(string stage) => stage switch
    {
        IndexStages.Scan => 0.02,
        IndexStages.Parse => 0.20,
        IndexStages.Write => 0.10,
        IndexStages.Corpus => 0.06,
        IndexStages.Link => 0.04,
        IndexStages.Embed => 0.55,
        IndexStages.VectorIndex => 0.03,
        _ => 0.01,
    };

    /// <summary>Weighted completion of the stages that take part (skipped ones are left out), 0-100.</summary>
    public static double? Overall(IReadOnlyList<IndexStageProgress> stages)
    {
        var taking = stages.Where(s => s.State != IndexStageStates.Skipped).ToList();
        if (taking.Count == 0) return null;
        // Seconds each stage takes, where measured; the typical shares are scaled to the measured stages (seconds per unit of share).
        var seconds = taking.Select(MeasuredSeconds).ToList();
        double measuredShare = 0, measuredSeconds = 0;
        for (var i = 0; i < taking.Count; i++)
        {
            if (seconds[i] is not { } s) continue;
            measuredShare += Of(taking[i].Stage);
            measuredSeconds += s;
        }
        var scale = measuredShare > 0 && measuredSeconds > 0 ? measuredSeconds / measuredShare : 1;
        double weight = 0, done = 0;
        for (var i = 0; i < taking.Count; i++)
        {
            var stage = taking[i];
            var w = measuredSeconds > 0 ? seconds[i] ?? Of(stage.Stage) * scale : Of(stage.Stage);
            weight += w;
            done += w * Completion(stage);
        }
        return weight <= 0 ? null : Math.Round(100 * done / weight, 1);
    }

    /// <summary>Share of a stage's items done, 0-1 (the fill of its bar).</summary>
    public static double Completion(IndexStageProgress stage) => stage.State == IndexStageStates.Done ? 1
        : stage.ExpectedTotal is > 0 and var total ? Math.Clamp((double)stage.Done / total, 0, 1)
        : 0;

    /// <summary>The seconds a stage takes in all: done (the time it took) or running with an estimate (time so far + time left); null otherwise.</summary>
    private static double? MeasuredSeconds(IndexStageProgress stage)
    {
        if (stage.ElapsedSeconds is not { } elapsed) return null;
        return stage.State switch
        {
            IndexStageStates.Done => Math.Max(elapsed, 0.001),
            IndexStageStates.Running or IndexStageStates.Waiting when stage.EtaSeconds is { } eta => Math.Max(elapsed + eta, 0.001),
            _ => null,
        };
    }

    /// <summary>The run's ETA: the latest end of a stage that is not done (null when a running stage has no estimate yet).</summary>
    public static double? Eta(IReadOnlyList<IndexStageProgress> stages)
    {
        double? eta = null;
        foreach (var stage in stages.Where(s => s.State is IndexStageStates.Running or IndexStageStates.Waiting))
        {
            if (stage.EtaSeconds is not { } e) return null;
            eta = Math.Max(eta ?? 0, e);
        }
        return eta;
    }
}

/// <summary>State of a stage (<see cref="IndexStageProgress.State"/>).</summary>
public static class IndexStageStates
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Waiting = "waiting";
    public const string Done = "done";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
    /// <summary>Paused by its device (the embedding provider waits for the device that matches the vector space); resumes by itself.</summary>
    public const string Paused = "paused";
    /// <summary>Did not finish because the run ended early (cancelled, paused by a user, interrupted by a restart); its work so far is kept.</summary>
    public const string Stopped = "stopped";
    /// <summary>A run recorded before the stages were stored with it: the stage existed, its result is not known.</summary>
    public const string NotRecorded = "not-recorded";

    public static IReadOnlyList<string> All { get; } = [Pending, Running, Waiting, Done, Skipped, Failed, Paused, Stopped, NotRecorded];

    /// <summary>The stage is working or about to continue (running, waiting for work of an earlier stage, paused by its device).</summary>
    public static bool IsActive(string state) => state is Running or Waiting or Paused;

    /// <summary>The stage has ended (done, skipped, failed, stopped).</summary>
    public static bool IsFinal(string state) => state is Done or Skipped or Failed or Stopped;

    /// <summary>The stage has a count, a percent or a duration to show (it started; not pending, skipped or not recorded).</summary>
    public static bool HasResult(string state) => state is not (Pending or Skipped or NotRecorded);
}

/// <summary>Live progress of one stage of a run: counters, throughput over the last seconds and the estimated time left.</summary>
/// <param name="Stage"><see cref="IndexStages"/>.</param>
/// <param name="State"><see cref="IndexStageStates"/>.</param>
/// <param name="Done">Items finished (files, documents, analyzers, texts).</param>
/// <param name="Total">
/// Items of the stage (null: unknown); may grow while earlier stages still produce work. For the embedding stage: the texts that need a vector in
/// this run (distinct texts without a vector of the model, counted in the database and recounted while the file stage stores chunks).
/// </param>
/// <param name="PerSecond">Items per second, smoothed over the last minutes once stable (before that the recent window's rate; null until measured).</param>
/// <param name="EtaSeconds">Estimated seconds left: the items left at the smoothed rate (null: unknown, or still estimating).</param>
/// <param name="QueueDepth">Batches prepared in front of the stage's workers (bounded channels), see <see cref="IndexStageProgress.QueuedItems"/>.</param>
/// <param name="Unit">What is counted: files, documents, analyzers, texts, vectors.</param>
public sealed record IndexStageProgress(string Stage, string State, long Done, long? Total, double? PerSecond, double? EtaSeconds, int QueueDepth = 0,
    string Unit = "items")
{
    /// <summary>
    /// The stage's workers, each with its own progress (parse workers of the file stage; the embedding executors' sessions, one per device,
    /// replica or session; workers a plugin's executors add appear here the same way). Empty for single-threaded stages.
    /// </summary>
    public IReadOnlyList<IndexWorkerProgress> Workers { get; init; } = [];

    /// <summary>
    /// The devices of the embedding stage's device pool (several devices at once: the CPU, GPUs, NPUs), each with its throughput and busy share;
    /// empty without a device pool. Like <see cref="Workers"/> not stored with the run.
    /// </summary>
    public IReadOnlyList<IndexDeviceProgress> Devices { get; init; } = [];

    /// <summary>Why the stage is in its state (for example what a paused embedding stage waits for); null for none.</summary>
    public string? Note { get; init; }

    /// <summary>Items in the <see cref="QueueDepth"/> prepared batches (texts of the embedding stage).</summary>
    public long QueuedItems { get; init; }

    /// <summary>The device kind the prepared batches wait for (<see cref="EmbeddingDeviceKinds"/>; null: mixed or not reported).</summary>
    public string? QueueDevice { get; init; }

    /// <summary>Seconds the stage has run so far (or took, once done); null when it has not started.</summary>
    public double? ElapsedSeconds { get; init; }

    /// <summary>
    /// What the stage does right now, when it has several steps (<see cref="IndexStageSteps"/>: the scan still discovering files, linking
    /// finding mentions before it resolves references); null otherwise.
    /// </summary>
    public string? Step { get; init; }

    /// <summary>What a stage that does one thing at a time works on now ("C# semantic model · src"); null otherwise.</summary>
    public string? Current { get; init; }

    /// <summary>When the stage started (null: not started).</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>When the stage ended (null: not ended).</summary>
    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>
    /// The total the stage will most likely reach, estimated while earlier stages still produce its work (the embedding stage while files are
    /// still parsed: the texts found per file processed so far, times the files still to process); null when <see cref="Total"/> is all
    /// there is to know (the earlier stages are done, or too little is known for an estimate). Always above <see cref="Total"/> when set.
    /// </summary>
    public long? EstimatedTotal { get; init; }

    /// <summary>
    /// Items the stage's workers have finished that the stage does not count as done yet (the embedding stage: vectors computed, waiting to be
    /// written to the database in the next write batch). Shown as the lighter part of the stage's bar, so the bar moves with every batch.
    /// </summary>
    public long ComputedAhead { get; init; }

    /// <summary>
    /// The workers the stage uses or used at most (parse workers, embedding sessions); 0 for a stage without parallel workers. Kept when the
    /// stages are stored with the run, unlike <see cref="Workers"/>.
    /// </summary>
    public int Parallelism { get; init; }

    /// <summary>The total the bar and the percent are measured against: the estimate while there is one, else <see cref="Total"/>.</summary>
    public long? ExpectedTotal => EstimatedTotal is { } estimate && estimate > (Total ?? 0) ? estimate : Total;

    /// <summary>The workers of the stage (the larger of the live list and <see cref="Parallelism"/>).</summary>
    public int WorkerCount => Math.Max(Workers.Count, Parallelism);

    /// <summary>Workers busy with an item right now (the others wait for work).</summary>
    public int BusyWorkers => Workers.Count(w => w.State == IndexStageStates.Running);

    /// <summary>Items done in percent of <see cref="ExpectedTotal"/> (100 when done; null while the total is unknown).</summary>
    public double? Percent => State == IndexStageStates.Done ? 100 : ExpectedTotal is > 0 ? Math.Round(100 * IndexStageWeights.Completion(this), 1) : null;

    /// <summary>A running stage whose time left is not known yet although its total is (the rate is still being measured).</summary>
    public bool Estimating => State is IndexStageStates.Running or IndexStageStates.Waiting && EtaSeconds is null && ExpectedTotal is > 0 && Done < ExpectedTotal;
}

/// <summary>Estimates of a stage's final total while earlier stages still produce its work (<see cref="IndexStageProgress.EstimatedTotal"/>).</summary>
public static class IndexStageEstimates
{
    /// <summary>Files processed since the embedding stage started that an estimate needs at least (fewer say too little about the rest).</summary>
    public const int MinFiles = 20;

    /// <summary>
    /// The texts the embedding stage will most likely have to embed in all: the texts known now plus, for the files still to process, as many
    /// texts per file as the files processed since the stage started brought (unchanged files bring none, so an incremental run estimates few).
    /// Texts that waited from earlier runs when the stage started (<paramref name="textsAtStart"/>) are not scaled. Null while too few files
    /// were processed for an estimate, every file is processed, or the estimate would not be above <paramref name="texts"/>.
    /// </summary>
    /// <param name="texts">The embedding stage's total now (texts that need a vector, found so far).</param>
    /// <param name="textsAtStart">The embedding stage's total when it started.</param>
    /// <param name="filesAtStart">Files processed (read, parsed and written, or found unchanged) when the embedding stage started.</param>
    /// <param name="files">Files processed now.</param>
    /// <param name="filesTotal">Files of the run in all (final: the scan is done).</param>
    public static long? EmbedTotal(long texts, long textsAtStart, long filesAtStart, long files, long filesTotal)
    {
        var processed = files - filesAtStart;
        var left = filesTotal - files;
        if (processed < MinFiles || left <= 0) return null;
        var found = Math.Max(0, texts - textsAtStart);
        if (found == 0) return null;
        var estimate = texts + (long)Math.Round((double)found / processed * left);
        return estimate > texts ? estimate : null;
    }
}

/// <summary>Steps of a stage (<see cref="IndexStageProgress.Step"/>; the UI shows them as <c>StageStep_&lt;step&gt;</c>).</summary>
public static class IndexStageSteps
{
    /// <summary>The scan lists the folders: files found so far, the total is not known yet.</summary>
    public const string Discovering = "discovering";
    /// <summary>The scan waits while the files of the folders scanned so far are read (one folder after the other).</summary>
    public const string BetweenFolders = "between-folders";
    /// <summary>Linking reads the documents for names of known entities (no total yet).</summary>
    public const string Mentions = "mentions";
    /// <summary>Linking resolves the references (relations) to their targets: done / total references.</summary>
    public const string Resolving = "resolving";
    /// <summary>PostgreSQL builds the approximate vector index (one build without a count; searches stay exact meanwhile).</summary>
    public const string BuildingIndex = "building-index";

    public static IReadOnlyList<string> All { get; } = [Discovering, BetweenFolders, Mentions, Resolving, BuildingIndex];
}

/// <summary>One worker of a stage: what it finished, how fast, and what it works on now.</summary>
/// <param name="Id">Stable within the run ("parse-3", "default#1", "gpu:0#2").</param>
/// <param name="Label">Shown next to the bar ("Worker 3", "GPU 0 · session 2").</param>
/// <param name="State"><see cref="IndexStageStates"/> (running, waiting, done).</param>
/// <param name="Done">Items this worker finished.</param>
/// <param name="PerSecond">This worker's items per second over the recent window.</param>
/// <param name="Current">What it works on now (a file path, "192 texts"); null when idle.</param>
/// <param name="Device">For embedding workers: the device kind and name.</param>
/// <summary>One device of the embedding stage's device pool (<see cref="IndexStageProgress.Devices"/>).</summary>
/// <param name="Kind">cpu, gpu or npu.</param>
/// <param name="State">active, failed, refused or paused (<c>EmbeddingPoolDeviceStates</c>).</param>
/// <param name="PerSecond">Texts per second over the last half minute (null: not measured yet).</param>
/// <param name="Utilization">Share of the last half minute the device had a batch to compute (0-1; null: not measured yet).</param>
/// <param name="Note">Why the device was refused or failed.</param>
public sealed record IndexDeviceProgress(string Id, string Label, string Kind, string State, long Done, double? PerSecond, double? Utilization, int Sessions,
    string? Note = null)
{
    /// <summary>The device's share of the texts the pool computed so far (0-1).</summary>
    public double Share { get; init; }
}

public sealed record IndexWorkerProgress(string Id, string Label, string State, long Done, double? PerSecond, string? Current = null, string? Device = null);

/// <summary>
/// The stages of a run as stored with it (<see cref="IndexRun.StagesJson"/>): state, done / total with the unit, step, duration and the
/// start and end of every stage. A stable, compact JSON form (camelCase names); unknown names are ignored when read.
/// </summary>
public static class IndexRunStages
{
    private static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed record Stored(string Stage, string State, long Done, long? Total, string? Unit, string? Step, double? ElapsedSeconds,
        DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, int? Workers = null);

    public static string Serialize(IEnumerable<IndexStageProgress> stages) => System.Text.Json.JsonSerializer.Serialize(
        stages.Select(s => new Stored(s.Stage, s.State, s.Done, s.Total, s.Unit, s.Step, s.ElapsedSeconds, s.StartedAt, s.FinishedAt,
            s.WorkerCount > 0 ? s.WorkerCount : null)).ToList(), Options);

    /// <summary>The stored stages (null when nothing was stored or the text cannot be read).</summary>
    public static IReadOnlyList<IndexStageProgress>? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var stored = System.Text.Json.JsonSerializer.Deserialize<List<Stored>>(json, Options);
            if (stored is null || stored.Count == 0) return null;
            return stored.Where(s => !string.IsNullOrEmpty(s.Stage) && !string.IsNullOrEmpty(s.State))
                .Select(s => new IndexStageProgress(s.Stage, s.State, s.Done, s.Total, null, null, 0, s.Unit ?? IndexStages.UnitOf(s.Stage))
                {
                    Step = s.Step, ElapsedSeconds = s.ElapsedSeconds, StartedAt = s.StartedAt, FinishedAt = s.FinishedAt, Parallelism = s.Workers ?? 0,
                })
                .ToList();
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The stages to show for a run from its stored data: every stage of the pipeline in its order; a run that ended has them settled to
    /// final states; a run recorded before the stages were stored shows every stage as not recorded. Null for a run that never started.
    /// </summary>
    public static IReadOnlyList<IndexStageProgress>? Of(IndexRun run)
    {
        if (run.StartedAt is null && run.StagesJson is null) return null;
        var stored = Parse(run.StagesJson);
        if (stored is null) return IndexStages.NotRecorded();
        var all = IndexStages.Complete(stored);
        return run.Status is IndexRunStatus.Running or IndexRunStatus.Queued ? all : IndexStages.Settle(all, run.Status.ToString());
    }
}

