// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Engine.Events;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Indexing.Engine;
using ContextIndex.Modules.Indexing.FileSelection;
using ContextIndex.Modules.Indexing.Linking;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using DecodedText = ContextIndex.Engine.Text.DecodedText;
using DecodeOutcome = ContextIndex.Engine.Text.DecodeOutcome;
using TextDecoder = ContextIndex.Engine.Text.TextDecoder;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// Executes one indexing run for one project as a staged pipeline: scan → incremental change detection (hash, size/mtime, Git blob ids) →
/// parallel parse workers (read, decode, analyze, chunk) → one batched writer per project database (in file order, so the result is identical to
/// a sequential run, rename detection included) → corpus analysis → linking. Embedding runs as its own stage alongside: as soon as chunks are
/// stored (GPU or server, or when configured) or after the file stage, overlapping corpus analysis and linking; the run ends when every stage
/// has finished. Source files are only read. Per-file failures are recorded and never abort the run. Checkpoints in the project database let a
/// paused, cancelled or crashed run continue without redoing finished work (<see cref="RunCheckpoints"/>).
/// </summary>
public sealed partial class IndexingPipeline(
    IProjectsDb projectsDb,
    IIndexingDb indexingDb,
    ISettingsStore settingsStore,
    IKnowledgeIndexWriter writer,
    IEnumerable<ISourceConnector> connectors,
    AnalyzerRegistry analyzers,
    KnowledgeLinker linker,
    EmbeddingIndexer embeddings,
    IIndexProgressTracker progress,
    IDataPaths paths,
    IServiceProvider services,
    ILogger<IndexingPipeline> logger,
    SourcePathPolicy? pathPolicy = null)
{
    private readonly SourcePathPolicy policy = pathPolicy ?? SourcePathPolicy.Unrestricted;
    // Optional resource budget for background indexing (registered by the monitoring module); null = no throttling.
    private readonly IIndexingThrottle? throttle = services.GetService(typeof(IIndexingThrottle)) as IIndexingThrottle;
    private readonly IIndexingEngineSource engine = services.GetService(typeof(IIndexingEngineSource)) as IIndexingEngineSource ?? new EmptyIndexingEngineSource();
    private const int MaxDiagnosticsPerRun = 5000;
    private readonly List<ISourceConnector> connectorList = connectors.ToList();
    /// <summary>The database context of the scope is shared by the run row, the diagnostics and the project; one user at a time.</summary>
    private readonly SemaphoreSlim dbGate = new(1, 1);

    private IKnowledgeIndexWriter Writer => writer;
    private AnalyzerRegistry Analyzers => analyzers;
    private ILogger Logger => logger;

    public async Task ExecuteAsync(IndexRun run, CancellationToken cancellationToken)
    {
        using var operation = (writer as IKnowledgeStoreOperations)?.BeginOperation();
        var resumed = run.FilesProcessed > 0 || run.ChunksWritten > 0 || run.ChunksEmbedded > 0;
        if (resumed)
        {
            // A resumed run scans again: the scan counters start over, the work counters (files stored, vectors) keep counting.
            run.FilesDiscovered = 0;
            run.FilesUnchanged = 0;
            run.FilesProcessed = 0;
        }
        // Files a paused run stored before the pause look unchanged when it resumes: they are not counted twice.
        var storedBeforeResume = resumed ? run.FilesAdded + run.FilesChanged + run.FilesRenamed : 0;
        var state = new RunState(run, progress, engine, logger);
        ContextIndex.Core.Diagnostics.ProductMetrics.RunStarted(run.ProjectId, run.Trigger.ToString().ToLowerInvariant());
        using var tasks = new RunTasks(cancellationToken);
        if (UsesEngineRunner)
        {
            await ExecuteWithEngineAsync(run, state, tasks, storedBeforeResume, cancellationToken);
            return;
        }
        try
        {
            await RunStagesAsync(run, state, tasks, storedBeforeResume, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Cancelled(run);
            throw;
        }
        catch (Exception ex)
        {
            Failed(run, state, ex);
        }
        finally
        {
            await EndRunAsync(run, state, tasks);
        }
    }

    /// <summary>The tasks that work beside the stages of a run (embedding, saving the progress) and what stops them.</summary>
    private sealed class RunTasks(CancellationToken cancellationToken) : IDisposable
    {
        public CancellationTokenSource Stages { get; } = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        public EmbeddingWorkSignal Signal { get; } = new();
        public Task<EmbeddingRunResult>? Embed { get; set; }
        public Task? Persist { get; set; }
        public void Dispose() => Stages.Dispose();
    }

    private static void Cancelled(IndexRun run)
    {
        run.Status = IndexRunStatus.Cancelled;
        run.Summary = "Cancelled.";
    }

    private void Failed(IndexRun run, RunState state, Exception error)
    {
        logger.LogError(error, "Indexing run {RunId} for {Project} failed", run.Id, run.ProjectId);
        run.Status = IndexRunStatus.Failed;
        run.Error = error.Message;
        state.Diagnostic(null, null, "run", null, DiagnosticSeverity.Error, error.Message);
    }

    /// <summary>
    /// The work of a run, stage by stage. It ends with the run's final state and summary, or throws: <see cref="ExecuteAsync"/> then sets the state.
    /// </summary>
    private async Task RunStagesAsync(IndexRun run, RunState state, RunTasks tasks, int storedBeforeResume, CancellationToken cancellationToken)
    {
        var stages = tasks.Stages;
        var signal = tasks.Signal;
        Project project;
        await dbGate.WaitAsync(cancellationToken);
        try
        {
            project = await projectsDb.Projects.Include(p => p.Folders)
                .FirstOrDefaultAsync(p => p.Id == run.ProjectId, cancellationToken)
                ?? throw new NotFoundException($"Project '{run.ProjectId}' no longer exists.");
            // Plugin API 1.8: the links of the project (both directions) and the keys of the projects it links to, for the analyzers.
            var linkRows = await projectsDb.ProjectLinks.AsNoTracking()
                .Where(l => l.ProjectId == project.Id || l.LinkedProjectId == project.Id).ToListAsync(cancellationToken);
            var linked = new LinkedProjectsAccess(project.Id, LinkedProjectsAccess.ToPluginLinks(project.Id, linkRows),
                services.GetService(typeof(IKnowledgeIndexReader)) as IKnowledgeIndexReader ?? writer as IKnowledgeIndexReader);
            state.Linked = linked;
            state.LinkedProjects = linked.LinkedProjectIds;
        }
        finally
        {
            dbGate.Release();
        }
        // The project's overrides of the parallelism (null: the global setting).
        var settings = PipelineConfig.WithProjectOverrides(await settingsStore.GetAsync(cancellationToken), project);
        // The project's resource limits reach the parse workers, the embedding provider and its GPU budget through the ambient scope (it flows
        // into the embedding task started below). A project CPU limit lowers its parse workers; the indexing CPU budget shared by all runs applies.
        using var limits = ResourceLimitScope.Enter(project.Id, project.GpuLimitPercent, project.CpuLimitPercent);
        var config = PipelineConfig.From(settings);
        if (project.CpuLimitPercent is { } projectCpu)
            config = config with { ParseWorkers = Math.Min(config.ParseWorkers, ResourceLimits.ThreadsFor(projectCpu, Environment.ProcessorCount)) };
        state.PersistInterval = TimeSpan.FromSeconds(Math.Clamp(settings.IndexingProgressPersistSeconds, 2, 300));
        tasks.Persist = Task.Run(() => PersistProgressLoopAsync(state, stages.Token), CancellationToken.None);
        using var breaker = analyzers.BeginRun();
        await PurgeRemovedSourcesAsync(project, cancellationToken);
        var checkpoints = new RunCheckpoints(writer, project.Id);
        var changedDocuments = new List<long>();
        // Documents an interrupted run stored but did not link (they look unchanged now): link them in this run.
        changedDocuments.AddRange(await checkpoints.BeginAsync(state.StartedAt, cancellationToken));
        if (changedDocuments.Count > 0) IndexingUsage.RecoveredFromCheckpoint(services);
        if (changedDocuments.Count > 0)
            logger.LogInformation("Resuming {Project}: {Count} documents stored by an earlier run that did not finish are linked in this run", project.Id, changedDocuments.Count);

        var folders = project.Folders.Where(f => f.Enabled).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        if (folders.Count == 0) state.Diagnostic(null, null, "scan", null, DiagnosticSeverity.Warning, "The project has no enabled source folders.");

        // Worktree mixing blocked by the server policy (a project configured before the policy applied): skip the run.
        if (services.GetService(typeof(WorktreeMixingGuard)) is WorktreeMixingGuard mixingGuard
            && await mixingGuard.FindBlockingAsync(folders, cancellationToken) is { Count: > 0 } blocked)
        {
            foreach (var mixing in blocked)
                state.Diagnostic(null, null, "scan", "git", DiagnosticSeverity.Error, "Indexing skipped: " + WorktreeMixingGuard.BlockedMessage(mixing));
            run.Status = IndexRunStatus.Failed;
            run.Error = run.Summary = "Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.";
            return;
        }

        // The embedding stage: from the start when it overlaps the file stage, else after it (still overlapping corpus analysis and linking).
        var projectChunks = settings.EmbeddingSkipTestAndGeneratedFolders ? await writer.CountChunksAsync([project.Id], cancellationToken) : 0;
        var embedOptions = EmbeddingStageOptions.From(settings, projectChunks);
        var embedContext = new EmbeddingStageContext
        {
            Embed = state.Embed,
            VectorIndex = state.VectorIndex,
            OnPhase = phase => state.SetEmbeddingPhase(phase),
        };
        var overlapFiles = settings.EmbeddingOverlap switch
        {
            EmbeddingOverlapMode.Overlap => true,
            EmbeddingOverlapMode.AfterFiles => false,
            _ => await embeddings.DeviceKindAsync(project.Id, cancellationToken) is EmbeddingDeviceKinds.Gpu or EmbeddingDeviceKinds.Remote,
        };
        void StartEmbedding() => tasks.Embed ??= Task.Run(() => embeddings.EmbedProjectAsync(project.Id, embedOptions, signal, embedContext, stages.Token),
            CancellationToken.None);
        if (overlapFiles) StartEmbedding();
        IndexingUsage.RunConfiguration(services, config.ParseWorkers, settings.IndexingParseWorkers <= 0, overlapFiles, embedOptions.ExcludedFolders is not null);

        // File stage of every folder (parse workers + the ordered batched writer).
        var folderWork = new List<FolderWork>();
        var revisions = new List<(string Folder, SourceRevision Revision)>();
        state.Scan.Start();
        state.Scan.SetStep(IndexStageSteps.Discovering);
        for (var f = 0; f < folders.Count; f++)
        {
            var folder = folders[f];
            cancellationToken.ThrowIfCancellationRequested();
            var work = await IndexFolderFilesAsync(project, folder, settings, config, state, changedDocuments, checkpoints, signal,
                last: f == folders.Count - 1, cancellationToken);
            // The last folder was listed (or could not be): the embedding stage's planned work is complete.
            if (f == folders.Count - 1) signal.PlanComplete();
            if (work is not null)
            {
                folderWork.Add(work);
                if (folder.GitMode is GitMode.Auto or GitMode.WorkingTree) revisions.Add((folder.Name, work.Revision));
            }
            await FlushDiagnosticsAsync(state, cancellationToken);
        }
        // Normally finished after the last folder's scan (before its files were read); a folder that could not be scanned ends it here.
        if (!IndexStageStates.IsFinal(state.Scan.State))
        {
            state.Scan.SetTotal(state.Scan.Done);
            state.Scan.Finish();
        }
        state.Parse.Finish();
        state.Write.Finish();
        signal.Complete();
        StartEmbedding();

        // GIT-09: different worktrees/branches of one repository in one project are allowed but flagged.
        foreach (var warning in WorktreeMixing.Detect(revisions))
            state.Diagnostic(null, null, "scan", "git", DiagnosticSeverity.Warning, warning.Message);

        // Corpus analysis per folder (overlapping the embedding stage).
        state.Corpus.SetTotal(folderWork.Sum(w => analyzers.CorpusAnalyzers.Count));
        state.Corpus.Start();
        foreach (var work in folderWork)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var corpusStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            await RunCorpusAnalyzersAsync(project, work, state, checkpoints, cancellationToken);
            state.CorpusAnalysis += System.Diagnostics.Stopwatch.GetElapsedTime(corpusStarted);
            work.Folder.LastIndexedAt = DateTimeOffset.UtcNow;
            work.Folder.LastIndexedCommit = work.Revision.Commit;
            work.Folder.LastIndexedBranch = work.Revision.Branch;
            await FlushDiagnosticsAsync(state, cancellationToken);
        }
        state.Corpus.Finish();
        await dbGate.WaitAsync(cancellationToken);
        try { await projectsDb.SaveChangesAsync(cancellationToken); }
        finally { dbGate.Release(); }
        // A folder may have been removed while this run was writing its documents.
        await PurgeRemovedSourcesAsync(project, cancellationToken);

        state.Report(IndexPhases.Linking, null, null);
        // Linking counts references (relations) resolved of all references; before that it reads the documents for mentions (no total
        // yet: the bar shows a calm state without rate and time left).
        state.Link.SetStep(IndexStageSteps.Mentions);
        state.Link.Start();
        var linkStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        LinkResult link;
        // The linker reads the projects through its own database context: this scope's context is shared by the run row, which the
        // progress loop saves while linking works.
        using (var linkScope = (services.GetService(typeof(Microsoft.Extensions.DependencyInjection.IServiceScopeFactory)) as Microsoft.Extensions.DependencyInjection.IServiceScopeFactory)?.CreateScope())
        // Linking alternates CPU work with database reads and writes: its permit is handed on while it waits for the database and taken again
        // when it computes (judged by its CPU time), so it neither stops the other runs of the process nor exceeds the budget.
        using (var cpu = await IndexingCpuBudget.AcquireAsync(cancellationToken))
        {
            var scopedLinker = linkScope?.ServiceProvider.GetService(typeof(KnowledgeLinker)) as KnowledgeLinker ?? linker;
            link = await cpu.AwaitAsync(() => scopedLinker.LinkProjectAsync(project.Id, changedDocuments.Distinct().ToList(), run.FullRebuild, cancellationToken,
                new LinkProgress(state.Link)), cancellationToken);
        }
        state.Linking = System.Diagnostics.Stopwatch.GetElapsedTime(linkStarted);
        if (state.Link.Total is null) state.Link.SetTotal(state.Link.Done);
        state.Link.Finish();
        await checkpoints.LinkedAsync(cancellationToken);
        logger.LogInformation("Linked {Project}: {Resolved} resolved, {Unresolved} unresolved, {Ambiguous} ambiguous, {Mentions} inferred mentions",
            project.Id, link.RelationsResolved, link.Unresolved, link.Ambiguous, link.MentionsCreated);
        // Relations whose analyzer named a linked project as the target and whose key is not there are not created: each analyzer (plugin) is named.
        foreach (var (origin, dropped) in link.DroppedByOrigin ?? new Dictionary<string, int>())
        {
            var plugin = KnowledgeLinker.PluginOf(origin);
            state.Diagnostic(null, null, "link", plugin, DiagnosticSeverity.Warning, plugin is null
                ? ServiceMessages.Format(ServiceMessages.RelationsDroppedTargetMissing, dropped)
                : ServiceMessages.Format(ServiceMessages.RelationsDroppedTargetMissingBy, dropped, plugin));
        }

        // The run ends when the embedding stage ends too.
        var embedStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        if (state.Embed.State is IndexStageStates.Running or IndexStageStates.Waiting) state.Report(IndexPhases.Embedding, null, null);
        var embedding = await tasks.Embed!;
        state.Embedding = state.Embed.Elapsed + state.VectorIndex.Elapsed;
        state.EmbeddingTail = System.Diagnostics.Stopwatch.GetElapsedTime(embedStarted);
        // The live progress already copied the vectors stored so far to the run: the total is the earlier part (a resumed run) plus this stage's.
        run.ChunksEmbedded = state.ChunksEmbeddedBefore + embedding.Embedded;
        run.TokensEmbedded += embedding.Tokens;
        run.EmbeddingsPending = (int)Math.Min(int.MaxValue, embedding.Pending);
        if (embedding.Message is not null)
            state.Diagnostic(null, null, "embed", "embeddings", embedding.Degraded ? DiagnosticSeverity.Warning : DiagnosticSeverity.Info,
                embedding.Paused ? embedding.Message + " The pending chunks are embedded when the device is back (a run is queued then)." : embedding.Message);
        if (embedding.SchedulerFallback is not null)
        {
            state.Diagnostic(null, null, "embed", "scheduler", DiagnosticSeverity.Warning, embedding.SchedulerFallback);
            await dbGate.WaitAsync(CancellationToken.None);
            try { await IndexRunAudit.WriteAsync(services, IndexRunAudit.SchedulerFellBack(run, settings.EmbeddingScheduler, embedding.SchedulerFallback), CancellationToken.None); }
            finally { dbGate.Release(); }
        }
        if (embedding.PoolDevices is { Count: > 0 } poolDevices)
        {
            // The device pool: refused and failed devices are diagnostics of the run; the pool and every failure are audited.
            foreach (var device in poolDevices.Where(d => d.State != Engine.EmbeddingPoolDeviceStates.Active))
                state.Diagnostic(null, null, "embed", "device-pool",
                    device.State == Engine.EmbeddingPoolDeviceStates.Refused ? DiagnosticSeverity.Info : DiagnosticSeverity.Warning, DevicePoolMessage(device));
            await dbGate.WaitAsync(CancellationToken.None);
            try
            {
                await IndexRunAudit.WriteAsync(services, IndexRunAudit.DevicePoolUsed(run, poolDevices, embedding.PoolNote), CancellationToken.None);
                foreach (var device in poolDevices.Where(d => d.State is Engine.EmbeddingPoolDeviceStates.Failed or Engine.EmbeddingPoolDeviceStates.Paused))
                    await IndexRunAudit.WriteAsync(services, IndexRunAudit.DeviceFailed(run, device), CancellationToken.None);
            }
            finally { dbGate.Release(); }
        }

        CountUsage(run, state, embedding, settings);
        run.FilesUnchanged = Math.Max(0, run.FilesUnchanged - storedBeforeResume);
        run.Summary = $"{run.FilesAdded} added, {run.FilesChanged} changed, {run.FilesRenamed} renamed, {run.FilesDeleted} deleted, " +
                      $"{run.FilesUnchanged} unchanged, {run.FilesFailed} failed" +
                      (run.FilesSkipped > 0 ? $", {run.FilesSkipped} skipped" + (state.SkippedTooLarge > 0 ? $" ({state.SkippedTooLarge} over the size limit)" : "") : "") +
                      (state.StreamedFiles > 0 ? $", {state.StreamedFiles} large file(s) streamed" : "") +
                      (state.AttachmentsIndexed.Count > 0 ? $", {state.AttachmentsIndexed.Values.Sum()} attachment(s) indexed" : "") +
                      (state.LimitedFiles > 0 ? $", {state.LimitedFiles} indexed with a limit" : "") +
                      $"; {link.Unresolved} unresolved relations" +
                      (link.Dropped > 0 ? $", {link.Dropped} relations dropped: target missing in linked project" : "") + "; " +
                      $"{run.ChunksEmbedded} chunks embedded" + (run.EmbeddingsPending > 0 ? $", {run.EmbeddingsPending} pending" : "") +
                      (embedding.KeywordOnly > 0 ? $", {embedding.KeywordOnly} keyword-only by the embedding scope" : "") +
                      (state.KeywordOnlyChunks > 0 ? $", {state.KeywordOnlyChunks} keyword-only by the per-file embedding limit" : "");
        LeftOut = state.LeftOut;
        run.Status = state.ErrorCount > 0 || run.FilesFailed > 0 ? IndexRunStatus.CompletedWithErrors : IndexRunStatus.Succeeded;
        logger.LogInformation("Indexed {Project} in {Total:0.0} s: scan and files {Files:0.0} s ({Workers} parse workers), corpus analysis {Corpus:0.0} s, " +
                              "linking {Linking:0.0} s, embeddings {Embedding:0.0} s of which {Tail:0.0} s after linking ({Device}) ({Summary})",
            project.Id, state.Elapsed.TotalSeconds, state.FileStage.TotalSeconds, config.ParseWorkers, state.CorpusAnalysis.TotalSeconds,
            state.Linking.TotalSeconds, state.Embedding.TotalSeconds, state.EmbeddingTail.TotalSeconds, embedding.Device ?? "-", run.Summary);
    }

    /// <summary>The end of every run, whatever its state: its tasks stop, and its counts, times, diagnostics and stages get their last values.</summary>
    private async Task EndRunAsync(IndexRun run, RunState state, RunTasks tasks)
    {
        // Every stage stops with the run: a failed file stage ends the embedding stage too (its stored vectors are kept).
        tasks.Signal.Complete();
        if (tasks.Embed is { IsCompleted: false } || run.Status is IndexRunStatus.Failed) await tasks.Stages.CancelAsync();
        if (tasks.Embed is not null)
        {
            try
            {
                var late = await tasks.Embed;
                // A failed run still counts the vectors its embedding stage stored.
                if (run.Status is IndexRunStatus.Failed) run.ChunksEmbedded = Math.Max(run.ChunksEmbedded, state.ChunksEmbeddedBefore + late.Embedded);
            }
            catch (Exception) { /* cancelled with the run */ }
        }
        await tasks.Stages.CancelAsync();
        if (tasks.Persist is not null)
        {
            try { await tasks.Persist; }
            catch (Exception) { /* stopped */ }
        }
        // A run that stops early (paused, cancelled, failed) keeps the count of every vector its embedding stage stored. The live progress
        // copies it to the run only every few seconds, so the batches stored after the last copy were missing: a paused run counted too few,
        // and the resumed run, which starts from that count, ended with fewer vectors than it stored.
        if (run.Status is not (IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors))
            run.ChunksEmbedded = (int)Math.Min(int.MaxValue, Math.Max(run.ChunksEmbedded, state.ChunksEmbeddedBefore + state.Embed.Done));
        state.CompleteMetrics();
        ContextIndex.Core.Diagnostics.ProductMetrics.RunFinished(run.ProjectId, run.Trigger.ToString().ToLowerInvariant(), run.Status.ToString().ToLowerInvariant(),
            state.Elapsed.TotalSeconds,
            new Dictionary<string, int>
            {
                ["added"] = run.FilesAdded, ["changed"] = run.FilesChanged, ["renamed"] = run.FilesRenamed, ["unchanged"] = run.FilesUnchanged,
                ["deleted"] = run.FilesDeleted, ["failed"] = run.FilesFailed, ["skipped"] = run.FilesSkipped,
            },
            new Dictionary<string, double>
            {
                ["scan"] = run.ScanMs / 1000.0, ["read"] = run.ReadMs / 1000.0, ["parse"] = run.ParseMs / 1000.0, ["store"] = run.StoreMs / 1000.0,
                ["corpus"] = run.CorpusMs / 1000.0, ["link"] = run.LinkMs / 1000.0, ["embed"] = run.EmbedMs / 1000.0,
            },
            run.ChunksEmbedded);
        try { await FlushDiagnosticsAsync(state, CancellationToken.None); }
        catch (Exception ex) { logger.LogWarning(ex, "Could not persist indexing diagnostics"); }
        // The last snapshot keeps every stage with its final state (done, skipped, failed or stopped); the tracker keeps it after the run.
        state.Settle(run.Status);
        progress.Report(state.Snapshot(run.Status == IndexRunStatus.Failed ? IndexPhases.Failed : IndexPhases.Completed));
    }

    /// <summary>Anonymous usage counts of a finished run (bucketed throughput per stage and device class, sessions, vector index, scheduler).</summary>
    private void CountUsage(IndexRun run, RunState state, EmbeddingRunResult embedding, SystemSettings settings)
    {
        var stored = run.FilesAdded + run.FilesChanged + run.FilesRenamed;
        if (stored >= 100 && state.FileStage.TotalSeconds > 0) IndexingUsage.Throughput(services, IndexStages.Parse, null, stored / state.FileStage.TotalSeconds);
        if (embedding.Embedded >= 100 && embedding.Seconds > 0) IndexingUsage.Throughput(services, IndexStages.Embed, embedding.DeviceKind, embedding.Embedded / embedding.Seconds);
        if (embedding.Sessions > 0) IndexingUsage.EmbeddingSessions(services, embedding.Sessions, embedding.SessionsAutomatic);
        if (embedding.VectorIndex is { } index)
        {
            if (index.State == VectorIndexStates.Ready && index.Detail?.StartsWith("Built", StringComparison.Ordinal) == true) IndexingUsage.VectorIndex(services, "built");
            else if (index.State == VectorIndexStates.Deferred) IndexingUsage.VectorIndex(services, "failed");
        }
        IndexingUsage.Scheduler(services, settings.EmbeddingScheduler != SystemSettings.DefaultEmbeddingScheduler, embedding.SchedulerFallback is not null);
        if (embedding.PoolDevices is { Count: > 0 } pool) IndexingUsage.DevicePool(services, pool);
        IndexingUsage.LargeFiles(services, state.StreamedFiles > 0, state.SkippedTooLarge > 0, state.KeywordOnlyChunks > 0);
        IndexingUsage.Attachments(services, state.AttachmentsIndexed.Keys, state.AttachmentsSkipped.Keys);
    }

    /// <summary>The run's diagnostic for a device of the device pool that did not work to the end.</summary>
    private static string DevicePoolMessage(Engine.EmbeddingPoolDeviceOutcome device)
    {
        var what = device.State switch
        {
            Engine.EmbeddingPoolDeviceStates.Refused => "not used",
            Engine.EmbeddingPoolDeviceStates.Paused => "paused and was taken out of the run",
            _ => "failed and was taken out of the run",
        };
        var reason = device.Reason is { } why ? $" ({why})" : "";
        return device.State == Engine.EmbeddingPoolDeviceStates.Refused
            ? $"{device.Name}: {what}{reason}."
            : $"{device.Name}: {what}{reason}; the other devices took its work.";
    }

    /// <summary>Writes the run's counters and phase every few seconds while it works (pages, API and CLI read them; they survive a restart).</summary>
    private async Task PersistProgressLoopAsync(RunState state, CancellationToken cancellationToken)
    {
        // Every second: the live snapshot (stage and worker bars on the pages; plugins' observers). Every PersistInterval: the run row.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var lastPersisted = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                state.Publish();
                state.NotifyObservers();
                if (System.Diagnostics.Stopwatch.GetElapsedTime(lastPersisted) < state.PersistInterval) continue;
                lastPersisted = System.Diagnostics.Stopwatch.GetTimestamp();
                state.CopyProgressToRun();
                await dbGate.WaitAsync(cancellationToken);
                try
                {
                    await indexingDb.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException ex)
                {
                    logger.LogDebug(ex, "Could not persist the progress of run {RunId}", state.Run.Id);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Any other error ended the loop silently: the run went on without its progress being saved again. It tries again next time.
                    logger.LogWarning(ex, "Could not persist the progress of run {RunId}", state.Run.Id);
                }
                finally
                {
                    dbGate.Release();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>What the file stage of a folder leaves for its corpus analysis.</summary>
    private sealed record FolderWork(SourceFolder Folder, SourceRevision Revision, IReadOnlyList<SourceEntry> Entries,
        IReadOnlyDictionary<string, StoredDocumentState> Stored, Dictionary<string, (long Id, string Content)> Processed, HashSet<long> Deleted,
        HashSet<string> Dirty, CorpusChanges Changes, IReadOnlySet<string> RecoveredDirty);

    /// <summary>The file stage of one folder; returns what its corpus analysis needs (null when the folder could not be scanned).</summary>
    private async Task<FolderWork?> IndexFolderFilesAsync(Project project, SourceFolder folder, SystemSettings settings, PipelineConfig config, RunState state,
        List<long> changedDocuments, RunCheckpoints checkpoints, EmbeddingWorkSignal signal, bool last, CancellationToken cancellationToken)
    {
        var run = state.Run;
        // Re-check the server's source policy (allowed roots, denied data directory, remote hosts) on every run.
        // The diagnostic omits server paths and roots (project readers see diagnostics); administrators see the details and
        // the configuration to add under Administration -> Diagnostics (SourcePolicyService).
        if (policy.CheckFolder(folder) is { } violation)
        {
            state.Diagnostic(folder.Id, null, "scan", Coordination.SourcePolicyService.DiagnosticComponent, DiagnosticSeverity.Error,
                $"Folder '{folder.Name}' is not indexed: {violation.Summary}");
            return null;
        }
        var connector = ConnectorFor(folder);
        if (connector is null)
        {
            state.Diagnostic(folder.Id, null, "scan", null, DiagnosticSeverity.Error, $"No source connector can read folder '{folder.Name}'.");
            return null;
        }
        var filter = FileFilter.Create(folder, settings);
        var nestedExclusion = FileFilter.NestedOtherKindExclusion(folder, project.Folders);
        state.Report(IndexPhases.Scanning, folder.Name, null);
        // The scan stage counts the files found so far (every included file the connector lists; corrected to the distinct entries below).
        state.Scan.Resume();
        state.Scan.SetStep(IndexStageSteps.Discovering);
        var foundBefore = state.Scan.Done;
        // The folder's maximum file size, else the project's, else the server default (FileSizeLimits).
        var limitKb = FileSizeLimits.ResolveKb(folder.MaxFileSizeKb, project.MaxFileSizeKb, settings.MaxFileSizeKb);
        var scanStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        var (snapshot, scanError, attempts) = await RetryPolicy.ExecuteAsync(ct => connector.ScanAsync(folder, new SourceScanOptions
        {
            IsIncluded = path =>
            {
                if (!filter.IsIncluded(path)) return false;
                state.Scan.Add();
                return true;
            },
            IsDirectoryExcluded = path => filter.IsDirectoryExcluded(path) || nestedExclusion(path),
            MaxFileSizeBytes = limitKb * 1024L,
            WorkDirectory = paths.GitMirrorsDirectory,
        }, ct), settings.MaxRetryAttempts, cancellationToken);
        state.ScanTime += System.Diagnostics.Stopwatch.GetElapsedTime(scanStarted);
        if (snapshot is null)
        {
            state.Scan.SetDone(foundBefore);
            // Keep the existing index for this folder; never delete on a failed scan.
            state.Diagnostic(folder.Id, null, "scan", connector.Id, DiagnosticSeverity.Error,
                $"Scanning '{folder.Name}' failed after {attempts} attempt(s): {scanError?.Message}", attempts: attempts);
            return null;
        }
        foreach (var warning in snapshot.Warnings.Take(100))
            state.Diagnostic(folder.Id, null, "scan", connector.Id, DiagnosticSeverity.Warning, warning);
        foreach (var notice in snapshot.Notices.Take(100))
            state.Diagnostic(folder.Id, null, "scan", connector.Id, DiagnosticSeverity.Warning, notice);
        foreach (var error in filter.PatternErrors.Take(20))
            state.Diagnostic(folder.Id, null, "scan", null, DiagnosticSeverity.Warning, error);
        // Files larger than the limit are not indexed, and never silently: each is a diagnostic with its size (the run page offers to raise the
        // folder's limit). A file that was indexed before is removed from the index like any file that is no longer listed.
        var limitSource = FileSizeLimits.SourceOf(folder.MaxFileSizeKb, project.MaxFileSizeKb);
        foreach (var skipped in snapshot.Skipped.DistinctBy(s => s.RelativePath, StringComparer.Ordinal))
        {
            state.SkippedTooLarge++;
            run.FilesSkipped++;
            state.LeftOut.Add(LeftOutKey(folder, skipped));
            var raise = FileSizeLimits.BeyondCeiling(skipped.SizeBytes)
                ? $"It is larger than the ceiling of {FileSizeLimits.Format(FileSizeLimits.CeilingKb)} and cannot be indexed."
                : $"Raise the folder's limit to {FileSizeLimits.Format(FileSizeLimits.SuggestKbFor(skipped.SizeBytes))} to index it.";
            state.Diagnostic(folder.Id, skipped.RelativePath, "scan", connector.Id, DiagnosticSeverity.Warning,
                $"Skipped: {FileSizeLimits.FormatBytes(skipped.SizeBytes)} is larger than the maximum file size of {FileSizeLimits.Format(limitKb)} " +
                $"(the {limitSource} limit). {raise}", reason: FileLimitReasons.Size, sizeBytes: skipped.SizeBytes);
        }

        var entries = snapshot.Entries.DistinctBy(e => e.RelativePath, StringComparer.Ordinal).ToList();
        run.FilesDiscovered += entries.Count;
        state.AddToTotal(entries.Count);
        state.Scan.SetDone(foundBefore + entries.Count);
        if (last)
        {
            // Every folder is listed: the scan's total is known and it is done (the files of the last folder are read next).
            state.Scan.SetTotal(state.Scan.Done);
            state.Scan.Finish();
        }
        else
        {
            state.Scan.Wait();
            state.Scan.SetStep(IndexStageSteps.BetweenFolders);
        }
        var stored = (await writer.GetDocumentStatesAsync(project.Id, folder.Id, cancellationToken))
            .ToDictionary(s => s.Path, StringComparer.Ordinal);
        // The embedding stage plans its device pool by the texts the run will store: the estimated chunks of the files whose content is new or
        // changed (an unchanged file, even when it is analyzed again, gives texts that already have their vectors).
        signal.AddPlanned(entries.Where(e => !stored.TryGetValue(e.RelativePath, out var known) || !IsUnchanged(e, known))
            .Sum(e => EmbeddingWorkSignal.EstimateChunks(e.SizeBytes, settings.ChunkTargetCharacters)));
        if (last) signal.PlanComplete();
        var entryPaths = new HashSet<string>(entries.Select(e => e.RelativePath), StringComparer.Ordinal);
        var missing = stored.Values.Where(s => !entryPaths.Contains(s.Path)).ToList();
        var missingByHash = missing.GroupBy(s => s.ContentHash, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => new Queue<StoredDocumentState>(g), StringComparer.Ordinal);
        var toDelete = new HashSet<long>(missing.Select(m => m.Id));
        var processed = new Dictionary<string, (long Id, string Content)>(StringComparer.Ordinal);
        var changes = new CorpusChanges();
        var corpusDirty = new HashSet<string>(StringComparer.Ordinal);
        foreach (var gone in missing)
            foreach (var corpus in analyzers.CorpusAnalyzersFor(Descriptor(gone.Path, 0, folder.Kind))) corpusDirty.Add(corpus.Id);
        // Corpus analyzers a crashed or paused run left dirty (its stored files look unchanged now): analyze them fully in this run.
        var recoveredDirty = await checkpoints.CorpusDirtyAsync(folder.Id, cancellationToken);
        corpusDirty.UnionWith(recoveredDirty);
        await checkpoints.MarkCorpusDirtyAsync(folder.Id, corpusDirty, cancellationToken);

        var context = new FileStageContext(project, folder, settings, connector, filter, snapshot.Revision, stored, state);
        var committer = new FileCommitter(this, context, missingByHash, toDelete, processed, changes, corpusDirty, changedDocuments, checkpoints, signal,
            config.WriteBatchSize);
        state.Report(IndexPhases.Indexing, folder.Name, null);
        state.Parse.Start();
        state.Write.Start();
        var fileStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            await ParallelFileStage.RunAsync(entries, config.ParseWorkers, config.Window,
                (entry, ct) => ClassifyAsync(context, entry, ct),
                (entry, worker, ct) => ParseAsync(context, entry, worker, ct),
                committer.CommitAsync,
                committer.IdleAsync,
                cancellationToken);
            await committer.FlushAsync(cancellationToken);
        }
        finally
        {
            state.FileStage += System.Diagnostics.Stopwatch.GetElapsedTime(fileStarted);
        }

        // Documents leaving the corpus (deleted, or now binary/generated): keep their last content for incremental corpus analyzers.
        if (toDelete.Count > 0 && analyzers.CorpusAnalyzers.Any(a => a is IIncrementalCorpusAnalyzer))
        {
            var leaving = stored.Values.Where(s => toDelete.Contains(s.Id) && !IsStreamed(s.SizeBytes)
                && analyzers.CorpusAnalyzersFor(Descriptor(s.Path, s.SizeBytes, folder.Kind)).Any(a => a is IIncrementalCorpusAnalyzer));
            foreach (var document in leaving)
            {
                var content = await writer.GetDocumentContentAsync(document.Id, cancellationToken);
                if (content is null) changes.PreviousVersionsComplete = false;
                else changes.PreviousVersions.Add(SourceFileOf(document.Path, content, folder.Kind));
            }
        }

        if (snapshot.Warnings.Count == 0)
        {
            if (toDelete.Count > 0)
            {
                await writer.DeleteDocumentsAsync(toDelete, cancellationToken);
                run.FilesDeleted += toDelete.Count;
            }
        }
        else if (toDelete.Count > 0)
        {
            state.Diagnostic(folder.Id, null, "scan", connector.Id, DiagnosticSeverity.Warning,
                $"The scan was incomplete; {toDelete.Count} missing file(s) were kept in the index for safety.");
        }
        await checkpoints.MarkCorpusDirtyAsync(folder.Id, corpusDirty, cancellationToken);
        return new FolderWork(folder, snapshot.Revision, entries, stored, processed, toDelete, corpusDirty, changes, recoveredDirty);
    }

    /// <summary>Per-folder state shared by the parse workers (read-only) and the committer.</summary>
    internal sealed record FileStageContext(Project Project, SourceFolder Folder, SystemSettings Settings, ISourceConnector Connector, FileFilter Filter,
        SourceRevision Revision, IReadOnlyDictionary<string, StoredDocumentState> Stored, RunState State);

    /// <summary>
    /// Cheap classification on the scanning thread, in file order: unchanged files (size/mtime, change token, analyzer fingerprint) need no worker;
    /// everything else is parsed.
    /// </summary>
    private ValueTask<FileOutcome?> ClassifyAsync(FileStageContext context, SourceEntry entry, CancellationToken cancellationToken)
    {
        var descriptor = Descriptor(entry.RelativePath, entry.SizeBytes, context.Folder.Kind);
        var fingerprint = FingerprintFor(descriptor);
        context.Stored.TryGetValue(entry.RelativePath, out var existing);
        if (existing is not null && !context.State.Run.FullRebuild && existing.AnalyzerFingerprint == fingerprint && IsUnchanged(entry, existing))
            return ValueTask.FromResult<FileOutcome?>(FileOutcome.Unchanged(entry, existing, revisionUpdate: NeedsRevisionUpdate(existing, entry, context.Revision)));
        return ValueTask.FromResult<FileOutcome?>(null);
    }

    /// <summary>A parse worker: reads, decodes, hashes, analyzes and chunks one changed file (under one permit of the indexing CPU budget).</summary>
    private async Task<FileOutcome> ParseAsync(FileStageContext context, SourceEntry entry, int worker, CancellationToken cancellationToken)
    {
        var meter = context.State.Parse.Worker($"parse-{worker + 1}", $"Worker {worker + 1}");
        meter.Begin(context.Folder.Name + "/" + entry.RelativePath);
        try
        {
            return await ParseFileAsync(context, entry, cancellationToken);
        }
        finally
        {
            meter.End();
        }
    }

    private async Task<FileOutcome> ParseFileAsync(FileStageContext context, SourceEntry entry, CancellationToken cancellationToken)
    {
        var state = context.State;
        var run = state.Run;
        var folder = context.Folder;
        var descriptor = Descriptor(entry.RelativePath, entry.SizeBytes, folder.Kind);
        var fingerprint = FingerprintFor(descriptor);
        context.Stored.TryGetValue(entry.RelativePath, out var existing);
        try
        {
            if (throttle is not null) await throttle.WaitAsync(cancellationToken);
            // Attachments (PDF, Office, images) are analyzed from their bytes, whatever their size (they are never decoded as text).
            if (analyzers.BinaryAnalyzerFor(descriptor) is { } binary)
                return await ParseAttachmentAsync(context, entry, descriptor, fingerprint, existing, binary, cancellationToken);
            if (IsStreamed(entry.SizeBytes)) return await ParseLargeFileAsync(context, entry, descriptor, fingerprint, existing, cancellationToken);
            var read = state.Measure(EngineStage.Parse);
            var (bytes, readError, readAttempts) = await RetryPolicy.ExecuteAsync(ct => context.Connector.ReadAsync(folder, entry, ct),
                context.Settings.MaxRetryAttempts, cancellationToken);
            read.Stop();
            state.AddBytesRead(bytes?.Length ?? 0);
            // Decoding, analysis and chunking are CPU work: one slot of the process-wide indexing CPU budget (shared with the other runs and the
            // embedding workers) per file.
            using var cpu = await IndexingCpuBudget.AcquireAsync(cancellationToken);
            if (bytes is null)
                return FileOutcome.Failed(entry, "read", context.Connector.Id, $"Could not read file: {readError?.Message}", readAttempts);

            DecodedText decoded;
            string contentHash;
            // Synchronous CPU work at background priority (restored on the same thread before the next await).
            using (BackgroundPriority.Enter())
            {
                decoded = TextDecoder.Decode(bytes);
                contentHash = decoded.Outcome == DecodeOutcome.Text ? EmbeddingText.Sha256Hex(decoded.Content) : "";
            }
            if (decoded.Outcome != DecodeOutcome.Text)
                return SkippedByContent(entry, existing, decoded.Outcome);

            if (existing is not null && !run.FullRebuild && existing.ContentHash == contentHash && existing.AnalyzerFingerprint == fingerprint)
                return FileOutcome.Unchanged(entry, existing, revisionUpdate: true);

            SourceFile? previousVersion = null;
            var previousComplete = true;
            if (existing is not null && analyzers.CorpusAnalyzersFor(descriptor).Any(a => a is IIncrementalCorpusAnalyzer))
            {
                // Incremental corpus analyzers compare the previous version with the new one.
                var previousContent = existing.ContentHash == contentHash
                    ? decoded.Content
                    : await cpu.AwaitAsync(() => writer.GetDocumentContentAsync(existing.Id, cancellationToken), cancellationToken);
                if (previousContent is null) previousComplete = false;
                else previousVersion = SourceFileOf(entry.RelativePath, previousContent, folder.Kind);
            }

            var analysisContext = new AnalysisContext
            {
                ProjectId = context.Project.Id,
                SourceName = folder.Name,
                SourceKind = folder.Kind,
                DocumentKey = EntityKey.Document(folder.Name, entry.RelativePath),
                FactCertainty = context.Filter.FactCertaintyFor(entry.RelativePath),
                Services = services,
                ChunkTargetCharacters = context.Settings.ChunkTargetCharacters,
                ChunkMaxCharacters = context.Settings.ChunkMaxCharacters,
                LinkedProjects = state.Linked,
            };
            var file = new SourceFile(entry.RelativePath, System.IO.Path.GetExtension(entry.RelativePath).ToLowerInvariant(), decoded.Content, folder.Kind);
            var parse = state.Measure(EngineStage.Chunk);
            // The analyzers run on the thread pool under this file's permit: one that computes keeps the slot however long it takes, one that
            // waits (a plugin, a hang until its time limit) hands it on (judged by the analyzers' CPU time). Their synchronous work (most of them
            // complete synchronously) runs at background priority.
            var analysis = await cpu.AwaitAsync(() =>
            {
                using (BackgroundPriority.Enter()) return analyzers.AnalyzeAsync(analysisContext, file, cancellationToken);
            }, cancellationToken);
            ValidateRelationTargets(analysis, state.LinkedProjects);
            // Warnings and errors, and every limit an analyzer reports (whatever its severity: never silent).
            var diagnostics = analysis.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning || d.Reason is not null).Take(20).ToList();
            if (analyzers.WasRefused(analysis))
            {
                // A plugin refused the work (license): never replace what is indexed with a partial result. Existing documents stay as they are;
                // new ones are stored with a fingerprint that makes the next run analyze them again.
                if (existing is not null) return FileOutcome.Refused(entry, diagnostics);
                fingerprint = AnalyzerRegistry.RefusedFingerprint(fingerprint);
            }

            DocumentWrite write;
            using (BackgroundPriority.Enter())
                write = DocumentBuilder.Build(context.Project.Id, folder, entry, context.Revision, decoded.Content, contentHash, analysis,
                    fingerprint, existing?.Id, context.Settings.ChunkTargetCharacters, context.Settings.ChunkMaxCharacters, context.Settings.EmbeddingMaxChunksPerFile);
            parse.Stop();
            IReadOnlyList<LargeFiles.FileLimitNote> notes = EmbeddingLimitNote(write.Chunks.Count, context.Settings.EmbeddingMaxChunksPerFile);
            if (decoded.EncodingName == TextDecoder.Fallback.WebName)
                notes = [new LargeFiles.FileLimitNote(FileLimitReasons.Encoding, DiagnosticSeverity.Info,
                    $"The file is not valid UTF-8 and was read as {TextDecoder.Fallback.WebName}."), .. notes];
            return FileOutcome.Analyzed(entry, existing, write, descriptor, previousVersion, previousComplete, diagnostics) with { Notes = notes };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Indexing {Path} in {Project}/{Folder} failed", entry.RelativePath, context.Project.Id, folder.Name);
            return FileOutcome.Failed(entry, "store", null, $"{ex.GetType().Name}: {ex.Message}", 1);
        }
    }

    /// <summary>Files above 16 MB are read as a stream and chunked in pieces (<see cref="LargeFiles.LargeFileIndexer"/>).</summary>
    private static bool IsStreamed(long sizeBytes) => sizeBytes > FileSizeLimits.StreamingThresholdBytes;

    /// <summary>The fingerprint a file is indexed with: the analyzers' for files read whole, the streaming chunker's for large files.</summary>
    private string FingerprintFor(SourceFileDescriptor descriptor) =>
        IsStreamed(descriptor.SizeBytes) && !analyzers.IsBinary(descriptor) ? LargeFiles.LargeFileIndexer.Fingerprint(descriptor.RelativePath) : analyzers.FingerprintFor(descriptor);

    /// <summary>The limits an attachment of <paramref name="format"/> is analyzed with (the settings' maximum size and time limit).</summary>
    internal static BinaryAnalysisLimits AttachmentLimits(SystemSettings settings, AttachmentFormat? format) => new()
    {
        MaxBytes = format is null ? FileSizeLimits.CeilingKb * 1024L : AttachmentFormats.MaxBytes(settings, format.Type),
        Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.AttachmentTimeoutSeconds, AttachmentFormats.MinTimeoutSeconds, AttachmentFormats.MaxTimeoutSeconds)),
    };

    /// <summary>
    /// A parse worker on an attachment (PDF, Office, image; docs: "Attachments"): the type's maximum size, then the file's SHA-256 (unchanged
    /// content is not analyzed again), then its binary analyzer under the time limit. Password-protected, malformed and oversized files are
    /// skipped with their reason (never silently); the bytes are read from a stream (a temporary copy when the source cannot seek).
    /// </summary>
    private async Task<FileOutcome> ParseAttachmentAsync(FileStageContext context, SourceEntry entry, SourceFileDescriptor descriptor, string fingerprint,
        StoredDocumentState? existing, IBinaryContentAnalyzer analyzer, CancellationToken cancellationToken)
    {
        var state = context.State;
        var folder = context.Folder;
        var settings = context.Settings;
        var format = AttachmentFormats.ForPath(entry.RelativePath);
        var limits = AttachmentLimits(settings, format);
        if (format is not null && entry.SizeBytes > limits.MaxBytes)
            return FileOutcome.Skipped(entry, existing,
                $"Skipped: {FileSizeLimits.FormatBytes(entry.SizeBytes)} is larger than the maximum size of {format.Type} attachments " +
                $"({AttachmentFormats.MaxMb(settings, format.Type).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} MB; Settings, Attachments).",
                FileLimitReasons.AttachmentSize) with { AttachmentFormat = format.Id };
        var read = state.Measure(EngineStage.Parse);
        Attachments.AttachmentSource source;
        try
        {
            source = await Attachments.AttachmentSource.OpenAsync(async ct =>
            {
                var (stream, error, attempts) = await RetryPolicy.ExecuteAsync(c => context.Connector.OpenReadAsync(folder, entry, c), settings.MaxRetryAttempts, ct);
                return stream ?? throw new IOException($"Could not read file after {attempts} attempt(s): {error?.Message}", error);
            }, SpoolDirectory, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return FileOutcome.Failed(entry, "read", context.Connector.Id, $"Could not read file: {ex.Message}", 1);
        }
        await using (source)
        {
            read.Stop();
            state.AddBytesRead(source.Length);
            if (existing is not null && !state.Run.FullRebuild && existing.ContentHash == source.Sha256 && existing.AnalyzerFingerprint == fingerprint)
                return FileOutcome.Unchanged(entry, existing, revisionUpdate: true);
            using var cpu = await IndexingCpuBudget.AcquireAsync(cancellationToken);
            var analysisContext = new AnalysisContext
            {
                ProjectId = context.Project.Id,
                SourceName = folder.Name,
                SourceKind = folder.Kind,
                DocumentKey = EntityKey.Document(folder.Name, entry.RelativePath),
                FactCertainty = context.Filter.FactCertaintyFor(entry.RelativePath),
                Services = services,
                ChunkTargetCharacters = settings.ChunkTargetCharacters,
                ChunkMaxCharacters = settings.ChunkMaxCharacters,
                LinkedProjects = state.Linked,
            };
            var file = new BinarySourceFile
            {
                RelativePath = entry.RelativePath, Extension = descriptor.Extension, SizeBytes = source.Length, SourceKind = folder.Kind,
                OpenAsync = source.OpenViewAsync,
            };
            var parse = state.Measure(EngineStage.Chunk);
            var (result, error, refused) = await cpu.AwaitAsync(() => analyzers.AnalyzeBinaryAsync(analyzer, analysisContext, file, limits, cancellationToken), cancellationToken);
            parse.Stop();
            if (result is null)
            {
                // A plugin that refuses (license) keeps what is indexed; any other failure (timeout, crash) skips the file with its reason.
                if (refused && existing is not null)
                    return FileOutcome.Refused(entry, [new AnalysisDiagnostic(DiagnosticSeverity.Warning, error ?? "The analyzer refused the work.", null, analyzer.Id)]);
                return FileOutcome.Skipped(entry, existing, $"Skipped: the attachment could not be read ({error ?? "analyzer failed"}).", FileLimitReasons.Unreadable)
                    with { AttachmentFormat = format?.Id };
            }
            if (result.Skipped)
                return FileOutcome.Skipped(entry, existing, "Skipped: " + result.SkipMessage, result.SkipReason) with { AttachmentFormat = format?.Id };
            // Text recognition and other contributors (plugins, IAttachmentTextContributor) add text after the attachment's own analysis.
            if (analyzers.TextContributorsFor(descriptor) is { Count: > 0 } contributors)
            {
                var contributions = new List<AttachmentTextContribution>();
                foreach (var contributor in contributors)
                {
                    var (contribution, failure) = await cpu.AwaitAsync(() => analyzers.ContributeTextAsync(contributor, analysisContext, file, result, limits, cancellationToken),
                        cancellationToken);
                    if (contribution is not null) contributions.Add(contribution);
                    else result.Analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, failure ?? "The text contributor failed.", null, contributor.Id));
                }
                using (BackgroundPriority.Enter())
                    result = Attachments.AttachmentTextMerge.Append(result, contributions, EntityKey.Attachment(folder.Name, entry.RelativePath), limits.MaxTextCharacters,
                        settings.ChunkTargetCharacters, settings.ChunkMaxCharacters);
            }
            var analysis = result.Analysis;
            ValidateRelationTargets(analysis, state.LinkedProjects);
            var diagnostics = analysis.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning || d.Reason is not null).Take(20).ToList();
            DocumentWrite write;
            using (BackgroundPriority.Enter())
                write = DocumentBuilder.Build(context.Project.Id, folder, entry, context.Revision, result.Text, source.Sha256, analysis, fingerprint, existing?.Id,
                    settings.ChunkTargetCharacters, settings.ChunkMaxCharacters, settings.EmbeddingMaxChunksPerFile);
            return FileOutcome.Analyzed(entry, existing, write, descriptor, null, true, diagnostics) with
            {
                Notes = EmbeddingLimitNote(write.Chunks.Count, settings.EmbeddingMaxChunksPerFile), AttachmentFormat = format?.Id,
            };
        }
    }

    private static void ValidateRelationTargets(DocumentAnalysis analysis, IReadOnlySet<string> linkedProjects)
    {
        analysis.Relations.RemoveAll(relation =>
        {
            if (relation.TargetProjectId is not { } project || linkedProjects.Contains(project)) return false;
            // Project IDs are at most 63 characters. Keep malformed plugin input printable and bounded in persisted diagnostics.
            var displayId = project.Length == 0 ? "—" : string.Concat(project.Take(63).Select(c => char.IsControl(c) || char.IsSurrogate(c) ? '�' : c));
            if (project.Length > 63) displayId += "…";
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                ServiceMessages.Format(ServiceMessages.RelationTargetProjectRejected, displayId), relation.Line));
            return true;
        });
    }

    private static FileOutcome SkippedByContent(SourceEntry entry, StoredDocumentState? existing, DecodeOutcome outcome) => outcome == DecodeOutcome.Binary
        ? FileOutcome.Skipped(entry, existing, "Skipped binary file.", FileLimitReasons.Binary)
        : FileOutcome.Skipped(entry, existing, "Skipped generated file.", FileLimitReasons.Generated);

    /// <summary>The per-file embedding limit applied to a file with <paramref name="chunks"/> chunks (none when it did not).</summary>
    private static IReadOnlyList<LargeFiles.FileLimitNote> EmbeddingLimitNote(int chunks, int limit) => limit > 0 && chunks > limit
        ? [new LargeFiles.FileLimitNote(FileLimitReasons.Embedding, DiagnosticSeverity.Info,
            $"{(chunks - limit).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} of {chunks.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} chunks " +
            $"are keyword-only (the per-file embedding limit is {limit.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}): keyword and hybrid search find text " +
            "anywhere in the file, semantic search covers its first part.")]
        : [];

    private string SpoolDirectory => System.IO.Path.Combine(paths.DataDirectory, "tmp", "large-files");

    /// <summary>
    /// A parse worker on a file larger than 16 MB: streamed through <see cref="LargeFiles.LargeFileIndexer"/> (bounded memory), its chunks spooled to
    /// a temporary file that the writer stores in batches. Binary and generated files are recognized by their first bytes.
    /// </summary>
    private async Task<FileOutcome> ParseLargeFileAsync(FileStageContext context, SourceEntry entry, SourceFileDescriptor descriptor, string fingerprint,
        StoredDocumentState? existing, CancellationToken cancellationToken)
    {
        var state = context.State;
        var folder = context.Folder;
        var request = new LargeFiles.LargeFileRequest(OpenAsync, entry.RelativePath, EntityKey.Document(folder.Name, entry.RelativePath),
            context.Settings.ChunkTargetCharacters, context.Settings.ChunkMaxCharacters, SpoolDirectory);
        var parsing = state.Measure(EngineStage.Chunk);
        LargeFiles.LargeFileParse parse;
        using (await IndexingCpuBudget.AcquireAsync(cancellationToken))
            parse = await LargeFiles.LargeFileIndexer.ParseAsync(request, cancellationToken);
        state.AddBytesRead(entry.SizeBytes);
        parsing.Stop();
        if (parse.Outcome != DecodeOutcome.Text)
        {
            parse.Dispose();
            return SkippedByContent(entry, existing, parse.Outcome);
        }
        if (existing is not null && !state.Run.FullRebuild && existing.ContentHash == parse.ContentHash && existing.AnalyzerFingerprint == fingerprint)
        {
            parse.Dispose();
            return FileOutcome.Unchanged(entry, existing, revisionUpdate: true);
        }
        var kind = FileFilter.DocumentKindFor(entry.RelativePath, parse.Head);
        var header = DocumentBuilder.BuildStreamedHeader(context.Project.Id, folder, entry, context.Revision, parse.ContentHash, parse.Title, kind,
            parse.LineCount, parse.Sections, parse.Entities, fingerprint, existing?.Id, partial: parse.Notes.Any(n => n.Severity >= DiagnosticSeverity.Warning));
        return new FileOutcome
        {
            Kind = FileOutcomeKind.Analyzed, Entry = entry, Existing = existing, Write = header, Descriptor = descriptor, Large = parse,
            Notes =
            [
                new LargeFiles.FileLimitNote(FileLimitReasons.Streamed, DiagnosticSeverity.Info,
                    $"Indexed as a large file ({FileSizeLimits.FormatBytes(entry.SizeBytes)}): read as a stream and chunked by its {parse.Strategy} structure into " +
                    $"{parse.Spool!.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} chunks ({parse.LineCount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} lines)."),
                .. parse.Notes, .. EmbeddingLimitNote(parse.Spool.Count, context.Settings.EmbeddingMaxChunksPerFile),
            ],
        };

        async Task<Stream> OpenAsync(CancellationToken ct)
        {
            var (stream, error, attempts) = await RetryPolicy.ExecuteAsync(c => context.Connector.OpenReadAsync(folder, entry, c), context.Settings.MaxRetryAttempts, ct);
            return stream ?? throw new IOException($"Could not read file after {attempts} attempt(s): {error?.Message}", error);
        }
    }

    /// <summary>The chunks of a streamed file from its spool, in batches, with ordinals, the per-file embedding limit and the keyword overlap.</summary>
    private static async IAsyncEnumerable<IReadOnlyList<ChunkWrite>> SpooledChunksAsync(LargeFiles.LargeFileParse large, string title, string path, int embeddingLimit,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var ordinal = 0;
        string? previous = null;
        foreach (var batch in large.Spool!.Read(1000))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var writes = new List<ChunkWrite>(batch.Count);
            foreach (var chunk in batch)
            {
                writes.Add(DocumentBuilder.CreateChunk(ordinal, chunk, title, path, DocumentBuilder.KeywordOnly(ordinal, embeddingLimit),
                    previous is null ? null : DocumentBuilder.OverlapOf(previous)));
                previous = chunk.Text;
                ordinal++;
            }
            yield return writes;
            await Task.Yield();
        }
    }

    /// <summary>
    /// The single writer of a folder's file stage: takes the workers' results in file order (so rename detection and document ids are exactly
    /// those of a sequential run), decides renames, collects documents and revision updates into batches and writes each batch in one
    /// transaction. A batch that fails is retried document by document, so one bad file fails alone.
    /// </summary>
    private sealed class FileCommitter(IndexingPipeline owner, FileStageContext context, Dictionary<string, Queue<StoredDocumentState>> missingByHash,
        HashSet<long> toDelete, Dictionary<string, (long Id, string Content)> processed, CorpusChanges changes, HashSet<string> corpusDirty,
        List<long> changedDocuments, RunCheckpoints checkpoints, EmbeddingWorkSignal signal, int batchSize)
    {
        private readonly List<PendingDocument> documents = [];
        private readonly List<DocumentRevisionUpdate> revisions = [];
        private long documentBytes;
        private const long MaxBatchBytes = 32L * 1024 * 1024;

        private RunState State => context.State;
        private IndexRun Run => context.State.Run;

        private sealed record PendingDocument(DocumentWrite Write, FileOutcome Outcome, bool Renamed, SourceFile? PreviousVersion);

        public async Task CommitAsync(FileOutcome outcome, CancellationToken cancellationToken)
        {
            var entry = outcome.Entry;
            var folder = context.Folder;
            State.Report(IndexPhases.Indexing, folder.Name, entry.RelativePath);
            try
            {
                switch (outcome.Kind)
                {
                    case FileOutcomeKind.Unchanged:
                        if (outcome.RevisionUpdate && outcome.Existing is { } unchanged && NeedsRevisionUpdate(unchanged, entry, context.Revision, force: true))
                            revisions.Add(new DocumentRevisionUpdate(unchanged.Id, entry.ModifiedAt, entry.ChangeToken, context.Revision.Branch,
                                context.Revision.Commit, entry.Uncommitted));
                        Run.FilesUnchanged++;
                        State.FileDone();
                        break;
                    case FileOutcomeKind.Refused:
                        foreach (var d in outcome.Diagnostics)
                            State.Diagnostic(folder.Id, entry.RelativePath, "analyze", d.AnalyzerId, d.Severity, d.Message, d.Line);
                        State.LeftOut.Add(owner.LeftOutKey(folder, entry, context.Stored.GetValueOrDefault(entry.RelativePath)));
                        Run.FilesUnchanged++;
                        State.FileDone();
                        break;
                    case FileOutcomeKind.Skipped:
                        Run.FilesSkipped++;
                        if (outcome.AttachmentFormat is not null && outcome.Reason is { } why)
                            State.AttachmentsSkipped[why] = State.AttachmentsSkipped.GetValueOrDefault(why) + 1;
                        if (outcome.Existing is not null) toDelete.Add(outcome.Existing.Id);
                        State.LeftOut.Add(owner.LeftOutKey(folder, entry, existing: null));
                        State.Diagnostic(folder.Id, entry.RelativePath, "read", null, DiagnosticSeverity.Info, outcome.Message!, reason: outcome.Reason,
                            sizeBytes: entry.SizeBytes);
                        State.FileDone();
                        break;
                    case FileOutcomeKind.Failed:
                        Run.FilesFailed++;
                        State.Diagnostic(folder.Id, entry.RelativePath, outcome.Stage!, outcome.Component, DiagnosticSeverity.Error, outcome.Message!,
                            attempts: outcome.Attempts);
                        State.FileDone();
                        break;
                    case FileOutcomeKind.Analyzed:
                        foreach (var d in outcome.Diagnostics)
                            State.Diagnostic(folder.Id, entry.RelativePath, "analyze", d.AnalyzerId, d.Severity, d.Message, d.Line, reason: d.Reason,
                                sizeBytes: d.Reason is null ? null : entry.SizeBytes);
                        foreach (var note in outcome.Notes)
                            State.Diagnostic(folder.Id, entry.RelativePath, note.Reason == FileLimitReasons.Embedding ? "embed" : "analyze",
                                outcome.Large is null ? null : "large-file", note.Severity, note.Message, note.Line, reason: note.Reason, sizeBytes: entry.SizeBytes);
                        if (outcome.Notes.Any(n => n.Reason is not (FileLimitReasons.Streamed or FileLimitReasons.Encoding)) || outcome.Diagnostics.Any(d => d.Reason is not null)) State.LimitedFiles++;
                        if (outcome.Large is not null)
                        {
                            await WriteStreamedAsync(outcome, cancellationToken);
                            break;
                        }
                        var write = outcome.Write!;
                        if (AttachmentFormats.ForId(outcome.AttachmentFormat) is { } attachment)
                            State.AttachmentsIndexed[attachment.Type] = State.AttachmentsIndexed.GetValueOrDefault(attachment.Type) + 1;
                        var renamed = false;
                        var previousVersion = outcome.PreviousVersion;
                        if (!outcome.PreviousComplete) changes.PreviousVersionsComplete = false;
                        if (outcome.Existing is null && missingByHash.TryGetValue(write.ContentHash, out var candidates) && candidates.Count > 0)
                        {
                            // Rename: the new path continues the missing document with the same content (decided in file order).
                            var previous = candidates.Dequeue();
                            toDelete.Remove(previous.Id);
                            write = write.WithExistingId(previous.Id);
                            renamed = true;
                            previousVersion = SourceFileOf(previous.Path, write.Content, folder.Kind);
                        }
                        documents.Add(new PendingDocument(write, outcome, renamed, previousVersion));
                        // The write stage counts documents written of the documents parsed so far.
                        State.Write.AddTotal(1);
                        documentBytes += write.Content.Length * 2L + write.Chunks.Sum(c => (long)c.Text.Length * 2);
                        break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            if (documents.Count >= batchSize || documentBytes >= MaxBatchBytes || revisions.Count >= 500) await FlushAsync(cancellationToken);
        }

        /// <summary>
        /// A streamed large file: everything before it is written first (file order), then its document row and its spooled chunks in batches
        /// (<see cref="IKnowledgeIndexWriter.UpsertStreamedDocumentAsync"/>); renames are detected by content hash as for other files.
        /// </summary>
        private async Task WriteStreamedAsync(FileOutcome outcome, CancellationToken cancellationToken)
        {
            var large = outcome.Large!;
            try
            {
                await FlushAsync(cancellationToken);
                var folder = context.Folder;
                var write = outcome.Write!;
                var renamed = false;
                if (outcome.Existing is null && missingByHash.TryGetValue(write.ContentHash, out var candidates) && candidates.Count > 0)
                {
                    var previous = candidates.Dequeue();
                    toDelete.Remove(previous.Id);
                    write = write.WithExistingId(previous.Id);
                    renamed = true;
                }
                State.Write.AddTotal(1);
                State.StreamedFiles++;
                var dirtyBefore = corpusDirty.Count;
                foreach (var corpus in owner.Analyzers.CorpusAnalyzersFor(outcome.Descriptor!)) corpusDirty.Add(corpus.Id);
                if (corpusDirty.Count != dirtyBefore) await checkpoints.MarkCorpusDirtyAsync(folder.Id, corpusDirty, cancellationToken);
                var limit = context.Settings.EmbeddingMaxChunksPerFile;
                var store = State.Measure(EngineStage.Write);
                long id;
                try
                {
                    id = await owner.Writer.UpsertStreamedDocumentAsync(write, SpooledChunksAsync(large, write.Title, write.Path, limit, cancellationToken), cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    owner.Logger.LogWarning(ex, "Indexing {Path} in {Project}/{Folder} failed", write.Path, context.Project.Id, folder.Name);
                    State.Diagnostic(folder.Id, write.Path, "store", null, DiagnosticSeverity.Error, $"{ex.GetType().Name}: {ex.Message}");
                    Run.FilesFailed++;
                    State.FileDone();
                    return;
                }
                finally
                {
                    store.Stop();
                }
                var chunks = large.Spool!.Count;
                changedDocuments.Add(id);
                if (renamed) Run.FilesRenamed++;
                else if (outcome.Existing is null) Run.FilesAdded++;
                else Run.FilesChanged++;
                Run.ChunksWritten += chunks;
                ContextIndex.Core.Diagnostics.ProductMetrics.ChunksWritten(context.Project.Id, chunks);
                Run.EntitiesExtracted += write.Entities.Count;
                Run.RelationsExtracted += write.Relations.Count;
                if (limit > 0 && chunks > limit) State.KeywordOnlyChunks += chunks - limit;
                State.Write.Add();
                State.FileDone();
                if (chunks > 0) signal.Pulse(chunks);
            }
            finally
            {
                large.Dispose();
            }
        }

        /// <summary>The next result is not ready yet: write what is collected, so the database works while the workers parse.</summary>
        public Task IdleAsync(CancellationToken cancellationToken) => documents.Count + revisions.Count > 0 ? FlushAsync(cancellationToken) : Task.CompletedTask;

        public async Task FlushAsync(CancellationToken cancellationToken)
        {
            if (revisions.Count > 0)
            {
                var updates = revisions.ToList();
                revisions.Clear();
                await owner.Writer.UpdateDocumentRevisionsAsync(updates, cancellationToken);
            }
            if (documents.Count == 0) return;
            var batch = documents.ToList();
            documents.Clear();
            documentBytes = 0;
            // The corpus analyzers of the batch's files become dirty before their facts change: a crash then re-analyzes them.
            var dirtyBefore = corpusDirty.Count;
            foreach (var pending in batch)
                foreach (var corpus in owner.Analyzers.CorpusAnalyzersFor(pending.Outcome.Descriptor!)) corpusDirty.Add(corpus.Id);
            if (corpusDirty.Count != dirtyBefore) await checkpoints.MarkCorpusDirtyAsync(context.Folder.Id, corpusDirty, cancellationToken);

            var store = State.Measure(EngineStage.Write);
            IReadOnlyList<long?> ids;
            try
            {
                ids = (await owner.Writer.UpsertDocumentsAsync(batch.Select(b => b.Write).ToList(), cancellationToken)).Select(i => (long?)i).ToList();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (batch.Count > 1)
            {
                // Isolate the failing document: write the batch one by one.
                owner.Logger.LogDebug(ex, "A write batch of {Count} documents failed; writing them one by one", batch.Count);
                var single = new List<long?>(batch.Count);
                foreach (var pending in batch)
                {
                    try { single.Add(await owner.Writer.UpsertDocumentAsync(pending.Write, cancellationToken)); }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                    catch (Exception one)
                    {
                        owner.Logger.LogWarning(one, "Indexing {Path} in {Project}/{Folder} failed", pending.Write.Path, context.Project.Id, context.Folder.Name);
                        State.Diagnostic(context.Folder.Id, pending.Write.Path, "store", null, DiagnosticSeverity.Error, $"{one.GetType().Name}: {one.Message}");
                        single.Add(null);
                    }
                }
                ids = single;
            }
            catch (Exception ex)
            {
                owner.Logger.LogWarning(ex, "Indexing {Path} in {Project}/{Folder} failed", batch[0].Write.Path, context.Project.Id, context.Folder.Name);
                State.Diagnostic(context.Folder.Id, batch[0].Write.Path, "store", null, DiagnosticSeverity.Error, $"{ex.GetType().Name}: {ex.Message}");
                ids = [null];
            }
            store.Stop();

            var chunks = 0;
            for (var i = 0; i < batch.Count; i++)
            {
                var pending = batch[i];
                if (ids[i] is not { } id)
                {
                    Run.FilesFailed++;
                    State.FileDone();
                    continue;
                }
                var write = pending.Write;
                changedDocuments.Add(id);
                if (pending.Renamed) Run.FilesRenamed++;
                else if (pending.Outcome.Existing is null) Run.FilesAdded++;
                else Run.FilesChanged++;
                Run.ChunksWritten += write.Chunks.Count;
                chunks += write.Chunks.Count;
                ContextIndex.Core.Diagnostics.ProductMetrics.ChunksWritten(context.Project.Id, write.Chunks.Count);
                var embeddingLimit = context.Settings.EmbeddingMaxChunksPerFile;
                if (embeddingLimit > 0 && write.Chunks.Count > embeddingLimit) State.KeywordOnlyChunks += write.Chunks.Count - embeddingLimit;
                Run.EntitiesExtracted += write.Entities.Count;
                Run.RelationsExtracted += write.Relations.Count;
                if (owner.Analyzers.CorpusAnalyzersFor(pending.Outcome.Descriptor!).Count > 0) processed[pending.Outcome.Entry.RelativePath] = (id, write.Content);
                if (pending.PreviousVersion is not null) changes.PreviousVersions.Add(pending.PreviousVersion);
                State.Write.Add();
                State.FileDone();
            }
            if (chunks > 0) signal.Pulse(chunks);
        }
    }

    private async Task RunCorpusAnalyzersAsync(Project project, FolderWork work, RunState state, RunCheckpoints checkpoints, CancellationToken cancellationToken)
    {
        var folder = work.Folder;
        var processed = work.Processed;
        var changes = work.Changes;
        var dirty = work.Dirty;
        var failed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var analyzer in analyzers.CorpusAnalyzers)
        {
            var incremental = analyzer as IIncrementalCorpusAnalyzer;
            var stateKey = CorpusStateKey(analyzer, folder);
            string? previousState = null;
            // An analyzer an interrupted run left dirty analyzes everything once (its changed files are not known any more).
            var recovered = work.RecoveredDirty.Contains(analyzer.Id);
            if (incremental is not null && !state.Run.FullRebuild && !recovered)
            {
                previousState = await writer.GetMetaAsync(project.Id, stateKey, cancellationToken);
                // No state: the last analysis did not complete (or predates incremental analysis); analyze everything once.
                if (string.IsNullOrEmpty(previousState)) dirty.Add(analyzer.Id);
            }
            if (!dirty.Contains(analyzer.Id) && !state.Run.FullRebuild)
            {
                state.Corpus.Add();
                continue;
            }
            state.Report(IndexPhases.AnalyzingCorpus, folder.Name, analyzer.DisplayName);
            // What the code analysis works on now: its bar counts analyzer runs (each analyzer once per source folder).
            state.Corpus.SetCurrent($"{analyzer.DisplayName} · {folder.Name}");
            var files = new List<SourceFile>();
            var ids = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var entry in work.Entries)
            {
                var descriptor = Descriptor(entry.RelativePath, entry.SizeBytes, folder.Kind);
                // Streamed large files are not part of corpus analysis (their text is in their chunks; analyzers work on whole files).
                if (IsStreamed(entry.SizeBytes) || !analyzer.CanAnalyze(descriptor)) continue;
                long id;
                string? content;
                if (processed.TryGetValue(entry.RelativePath, out var fresh)) { id = fresh.Id; content = fresh.Content; }
                else if (work.Stored.TryGetValue(entry.RelativePath, out var old) && !work.Deleted.Contains(old.Id))
                {
                    id = old.Id;
                    content = await writer.GetDocumentContentAsync(old.Id, cancellationToken);
                }
                else continue;
                if (content is null) continue;
                ids[entry.RelativePath] = id;
                files.Add(new SourceFile(entry.RelativePath, System.IO.Path.GetExtension(entry.RelativePath).ToLowerInvariant(), content, folder.Kind));
            }
            if (files.Count == 0)
            {
                // Nothing left to analyze: a later corpus starts from a full analysis.
                if (incremental is not null && !string.IsNullOrEmpty(previousState)) await writer.SetMetaAsync(project.Id, stateKey, "", cancellationToken);
                state.Corpus.Add();
                continue;
            }
            var filter = FileFilter.Create(folder, await settingsStore.GetAsync(cancellationToken));
            var context = new CorpusContext
            {
                ProjectId = project.Id,
                SourceName = folder.Name,
                SourceKind = folder.Kind,
                DocumentKeyFor = path => EntityKey.Document(folder.Name, path),
                FactCertainty = filter.FactCertaintyFor(files[0].RelativePath),
                Services = services,
                LinkedProjects = state.Linked,
            };
            IReadOnlyDictionary<string, DocumentAnalysis>? results;
            string? error;
            IncrementalCorpusResult? incrementalResult = null;
            if (incremental is not null)
            {
                var request = new IncrementalCorpusRequest
                {
                    Files = files,
                    ChangedPaths = state.Run.FullRebuild || !changes.PreviousVersionsComplete || string.IsNullOrEmpty(previousState)
                        ? null
                        : processed.Keys.Where(p => analyzer.CanAnalyze(Descriptor(p, 0, folder.Kind))).ToList(),
                    PreviousVersions = changes.PreviousVersions.Where(f => analyzer.CanAnalyze(Descriptor(f.RelativePath, 0, folder.Kind))).ToList(),
                    PreviousState = previousState,
                };
                (incrementalResult, error) = await analyzers.AnalyzeCorpusIncrementalAsync(incremental, context, request, cancellationToken);
                results = incrementalResult?.Results;
            }
            else
            {
                (results, error) = await analyzers.AnalyzeCorpusAsync(analyzer, context, files, cancellationToken);
            }
            if (results is null)
            {
                state.Diagnostic(folder.Id, null, "analyze", analyzer.Id, DiagnosticSeverity.Error, error ?? "Corpus analysis failed.");
                // The stored facts of the changed files are now outdated: the next run must analyze everything.
                if (incremental is not null) await writer.SetMetaAsync(project.Id, stateKey, "", cancellationToken);
                failed.Add(analyzer.Id);
                state.Corpus.Add();
                continue;
            }
            if (incrementalResult is not null)
            {
                logger.LogInformation("Corpus analyzer {Analyzer} on {Project}/{Folder}: {Mode}, {Explanation}", analyzer.Id, project.Id, folder.Name,
                    incrementalResult.IsFullAnalysis ? "full analysis" : "incremental analysis", incrementalResult.Explanation);
                // Replacing facts in several transactions: until all are written, the state must not claim a complete analysis.
                await writer.SetMetaAsync(project.Id, stateKey, "", cancellationToken);
            }
            // A full analysis replaces the facts of every file (files without results get none); an incremental one only those it returned.
            var targets = incrementalResult is { IsFullAnalysis: false } ? files.Where(f => results.ContainsKey(f.RelativePath)).ToList() : files;
            var replacements = new List<AnalysisReplacement>(targets.Count);
            foreach (var file in targets)
            {
                var documentKey = EntityKey.Document(folder.Name, file.RelativePath);
                results.TryGetValue(file.RelativePath, out var analysis);
                analysis ??= new DocumentAnalysis();
                ValidateRelationTargets(analysis, state.LinkedProjects);
                foreach (var diagnostic in analysis.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning).Take(10))
                    state.Diagnostic(folder.Id, file.RelativePath, "analyze", diagnostic.AnalyzerId ?? analyzer.Id, diagnostic.Severity, diagnostic.Message, diagnostic.Line);
                var relations = new List<ExtractedRelation>(analysis.Relations);
                var entities = analysis.Entities.Where(e => e.Key != documentKey).ToList();
                DocumentBuilder.AddStructuralRelations(documentKey, entities, relations);
                var cleaned = new DocumentAnalysis();
                cleaned.Entities.AddRange(entities);
                cleaned.Relations.AddRange(relations);
                cleaned.Deduplicate();
                replacements.Add(new AnalysisReplacement(ids[file.RelativePath], "corpus:" + analyzer.Id, cleaned.Entities, cleaned.Relations));
                state.Run.EntitiesExtracted += cleaned.Entities.Count;
                state.Run.RelationsExtracted += cleaned.Relations.Count;
            }
            foreach (var batch in replacements.Chunk(200))
                await writer.ReplaceAnalysisAsync(batch, cancellationToken);
            // "complete" marks an analysis that the analyzer cannot continue incrementally: the next change analyzes everything.
            if (incrementalResult is not null) await writer.SetMetaAsync(project.Id, stateKey, incrementalResult.State ?? "complete", cancellationToken);
            state.Corpus.Add();
        }
        // Analyzed: the folder's corpus is clean again (failed analyzers stay dirty, so the next run analyzes them fully).
        await checkpoints.MarkCorpusDirtyAsync(folder.Id, failed, cancellationToken);
    }

    /// <summary>Per source folder state of an incremental corpus analyzer (see <see cref="IIncrementalCorpusAnalyzer"/>).</summary>
    internal static string CorpusStateKey(ICorpusAnalyzer analyzer, SourceFolder folder) => $"corpus-state:{analyzer.Id}:{folder.Id:N}";

    private static SourceFile SourceFileOf(string path, string content, SourceKind kind) =>
        new(path, System.IO.Path.GetExtension(path).ToLowerInvariant(), content, kind);

    /// <summary>Change set of a folder for incremental corpus analyzers.</summary>
    private sealed class CorpusChanges
    {
        /// <summary>Previous content of changed, renamed and removed files.</summary>
        public List<SourceFile> PreviousVersions { get; } = [];
        /// <summary>False when a previous version could not be read: the change set is unknown and the analysis must be full.</summary>
        public bool PreviousVersionsComplete { get; set; } = true;
    }

    /// <summary>Deletes indexed documents of source folders that are no longer part of the project.</summary>
    private async Task PurgeRemovedSourcesAsync(Project project, CancellationToken cancellationToken)
    {
        HashSet<Guid> current;
        await dbGate.WaitAsync(cancellationToken);
        try
        {
            current = (await projectsDb.SourceFolders.AsNoTracking().Where(f => f.ProjectId == project.Id).Select(f => f.Id).ToListAsync(cancellationToken)).ToHashSet();
        }
        finally
        {
            dbGate.Release();
        }
        foreach (var sourceId in await writer.GetSourceIdsAsync(project.Id, cancellationToken))
        {
            if (current.Contains(sourceId)) continue;
            logger.LogInformation("Removing index data of deleted folder {Source} from {Project}", sourceId, project.Id);
            await writer.DeleteSourceAsync(project.Id, sourceId, cancellationToken);
        }
    }

    private static bool NeedsRevisionUpdate(StoredDocumentState existing, SourceEntry entry, SourceRevision revision, bool force = false) =>
        force || !string.Equals(existing.GitCommit, revision.Commit, StringComparison.Ordinal) || existing.Uncommitted != entry.Uncommitted;

    private static bool IsUnchanged(SourceEntry entry, StoredDocumentState existing)
    {
        if (entry.ChangeToken is not null && existing.ChangeToken is not null)
            return string.Equals(entry.ChangeToken, existing.ChangeToken, StringComparison.Ordinal);
        if (entry.SizeBytes != existing.SizeBytes || entry.ModifiedAt is null || existing.ModifiedAt is null) return false;
        return Math.Abs((entry.ModifiedAt.Value - existing.ModifiedAt.Value).TotalSeconds) < 1;
    }

    private static SourceFileDescriptor Descriptor(string path, long size, SourceKind kind) =>
        new(path, System.IO.Path.GetExtension(path).ToLowerInvariant(), size, kind);

    private ISourceConnector? ConnectorFor(SourceFolder folder) =>
        connectorList.Where(c => SafeCanHandle(c, folder)).OrderByDescending(c => c.Priority).FirstOrDefault();

    private static bool SafeCanHandle(ISourceConnector connector, SourceFolder folder)
    {
        try { return connector.CanHandle(folder); }
        catch (Exception) { return false; }
    }

    private async Task FlushDiagnosticsAsync(RunState state, CancellationToken cancellationToken)
    {
        var pending = state.TakePendingDiagnostics();
        if (pending.Count == 0) return;
        await dbGate.WaitAsync(cancellationToken);
        try
        {
            indexingDb.IndexDiagnostics.AddRange(pending);
            await indexingDb.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            dbGate.Release();
        }
    }
}
