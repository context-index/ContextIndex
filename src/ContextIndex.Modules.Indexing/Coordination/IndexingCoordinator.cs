// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Threading.Channels;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing.FileSelection;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Coordination;

public sealed class IndexingOptions
{
    /// <summary>The default of <see cref="MaxConcurrentRuns"/> on every database (<c>Monitoring:Budgets:MaxConcurrentIndexingRuns</c> overrides it).</summary>
    public const int DefaultMaxConcurrentRuns = 2;

    /// <summary>
    /// Parallel indexing runs (different projects; a project never indexes twice at once). Projects have their own SQLite file or
    /// PostgreSQL database, so the default is <see cref="DefaultMaxConcurrentRuns"/> on every database.
    /// </summary>
    public int MaxConcurrentRuns { get; set; } = DefaultMaxConcurrentRuns;
    /// <summary>Disable the background scheduler/watchers (CLI and MCP processes).</summary>
    public bool EnableBackgroundScheduling { get; set; } = true;
    public TimeSpan SchedulerInterval { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>
    /// Folders whose file system does not deliver change notifications reliably (folders mounted from a Windows host into Docker): in watch
    /// mode their files are checked every <see cref="WatchPollInterval"/> and a change queues an indexing run. Null: none.
    /// </summary>
    public Func<string, bool>? PollForChanges { get; set; }
    public TimeSpan WatchPollInterval { get; set; } = TimeSpan.FromMinutes(1);
    /// <summary>
    /// The embedding stage gives its batches to the devices with the dispatcher of ContextIndex Engine; false: with the previous one, for one
    /// release (<c>ContextIndex:Embeddings:EngineDispatcher</c>).
    /// </summary>
    public bool EngineDispatcher { get; set; } = true;
    /// <summary>
    /// A run works under the run lifecycle of ContextIndex Engine, which decides how it ended and measures its stages; false: under the previous
    /// one, for one release (<c>ContextIndex:Indexing:EnginePipeline</c>).
    /// </summary>
    public bool EnginePipeline { get; set; } = true;
}

public interface IIndexingCoordinator
{
    Task<IndexRun> EnqueueAsync(string projectId, IndexTrigger trigger, bool fullRebuild, string? requestedBy, CancellationToken cancellationToken = default);
    Task<bool> CancelAsync(Guid runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pauses a running or queued run: the run stops handing out work, writes what is in flight and keeps its state (<see cref="IndexRunStatus.Paused"/>).
    /// False when the run is neither running nor queued. Audited (<c>indexing.run-paused</c>). The service behind the UI, the HTTP API and the
    /// CLI; a future index-control MCP plugin calls it too.
    /// </summary>
    Task<bool> PauseAsync(Guid runId, CancellationToken cancellationToken = default) => Task.FromResult(false);

    /// <summary>Queues a paused run again; it continues where it stopped (null when the run is not paused). Audited (<c>indexing.run-resumed</c>).</summary>
    Task<IndexRun?> ResumeAsync(Guid runId, CancellationToken cancellationToken = default) => Task.FromResult<IndexRun?>(null);

    bool IsRunning(string projectId);
    IReadOnlyCollection<Guid> RunningRuns { get; }

    /// <summary>Projects in watch mode whose folders are not watched for changes (empty where nothing watches folders).</summary>
    IReadOnlyCollection<WatchProblem> WatchProblems => [];
}

/// <summary>
/// A folder of a project in watch mode that is not watched for changes: watching could not be set up (for example the operating
/// system's limit of file watches is reached) or stopped with an error. <see cref="Message"/> is a service message.
/// </summary>
public sealed record WatchProblem(string ProjectId, string Folder, string Message, DateTimeOffset At);

/// <summary>
/// Durable indexing queue (runs are persisted), worker(s), interval scheduler and debounced file-system watchers.
/// </summary>
public sealed class IndexingCoordinator(
    IServiceScopeFactory scopeFactory,
    IIndexProgressTracker progress,
    IndexingOptions options,
    ILogger<IndexingCoordinator> logger,
    IDataPaths? paths = null)
    : BackgroundService, IIndexingCoordinator, IDomainEventHandler<ProjectChanged>, IDomainEventHandler<SettingsChanged>, IProjectDeletionParticipant
{
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource> completions = new();
    private readonly Channel<Guid> queue = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = false });
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> running = new();
    private readonly ConcurrentDictionary<string, Guid> runningProjects = new(StringComparer.Ordinal);
    /// <summary>Running runs whose cancellation is a pause (they end as <see cref="IndexRunStatus.Paused"/>).</summary>
    private readonly ConcurrentDictionary<Guid, byte> pausing = new();
    /// <summary>Queued runs whose start failed, with the number of failures (<see cref="StartFailedAsync"/>).</summary>
    private readonly ConcurrentDictionary<Guid, int> startFailures = new();
    private readonly ConcurrentDictionary<string, List<FileSystemWatcher>> watchers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Timer> debounce = new(StringComparer.Ordinal);
    // Folders in watch mode that are checked periodically (no change notifications), with the fingerprint of their files at the last check.
    private volatile IReadOnlyList<PolledFolder> polled = [];
    private readonly ConcurrentDictionary<string, long> fingerprints = new(StringComparer.Ordinal);
    // Per project: a folder that is not watched. Replaced by every setup of the watchers (after a project or settings change, and
    // after a watcher stopped with an error), so a folder that is watched again no longer has a problem.
    private readonly ConcurrentDictionary<string, WatchProblem> watchProblems = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim enqueueGate = new(1, 1);
    private readonly IndexingLaneSlots laneSlots = new();
    private volatile bool watchersDirty = true;
    /// <summary>Per project: files the last finished run left as they are (<see cref="IndexingPipeline.LeftOut"/>), so they do not count as changes.</summary>
    private readonly ConcurrentDictionary<string, IReadOnlySet<string>> leftOut = new(StringComparer.Ordinal);
    /// <summary>Checks for changes in progress, the projects whose check has not begun to look yet, and how many checks may look at once.</summary>
    private readonly ConcurrentDictionary<Task, byte> changeChecks = new();
    private readonly ConcurrentDictionary<string, byte> waitingChecks = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim changeCheckSlots = new(Math.Max(1, options.MaxConcurrentRuns));
    private CancellationToken stopping;

    public IReadOnlyCollection<Guid> RunningRuns => running.Keys.ToList();

    public bool IsRunning(string projectId) => runningProjects.ContainsKey(projectId);

    public IReadOnlyCollection<WatchProblem> WatchProblems => watchProblems.Values.ToList();

    /// <summary>Creates the watcher of a folder (tests replace it to simulate failures).</summary>
    internal Func<string, FileSystemWatcher> CreateWatcher { get; set; } = path => new FileSystemWatcher(path);

    public async Task<IndexRun> EnqueueAsync(string projectId, IndexTrigger trigger, bool fullRebuild, string? requestedBy, CancellationToken cancellationToken = default)
    {
        await enqueueGate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            var projects = scope.ServiceProvider.GetRequiredService<IProjectsDb>();
            if (!await projects.Projects.AnyAsync(p => p.Id == projectId, cancellationToken))
                throw new NotFoundException($"Project '{projectId}' was not found.");
            // A project that is being deleted is never indexed again (its databases are about to be removed).
            if (await projects.ProjectDeletions.AnyAsync(d => d.ProjectId == projectId && d.State != ProjectDeletionStates.Completed, cancellationToken))
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ProjectBeingDeleted, projectId));
            // Coalesce: an already queued run for the project absorbs the request.
            var queued = await db.IndexRuns.Where(r => r.ProjectId == projectId && r.Status == IndexRunStatus.Queued)
                .OrderBy(r => r.QueuedAt).FirstOrDefaultAsync(cancellationToken);
            if (queued is not null)
            {
                if (fullRebuild && !queued.FullRebuild)
                {
                    queued.FullRebuild = true;
                    await db.SaveChangesAsync(cancellationToken);
                }
                // A user's request that a queued run absorbs is still that user's action; the system's own triggers are not repeated.
                if (!IndexRunAudit.IsSystemTrigger(trigger)) await AuditAsync(scope, IndexRunAudit.Queued(queued, merged: true));
                return queued;
            }
            // A paused run is continued by a user's request; the system's own triggers leave it paused (it absorbs them).
            var paused = await db.IndexRuns.AsNoTracking().Where(r => r.ProjectId == projectId && r.Status == IndexRunStatus.Paused)
                .OrderByDescending(r => r.QueuedAt).FirstOrDefaultAsync(cancellationToken);
            if (paused is not null && (IndexRunAudit.IsSystemTrigger(trigger) || trigger == IndexTrigger.ConfigurationChange)) return paused;
            if (paused is not null && await RequeuePausedAsync(db, paused, fullRebuild, cancellationToken))
            {
                await AuditAsync(scope, IndexRunAudit.Resumed(paused, byRequest: false));
                Engine.IndexingUsage.Resumed(scope.ServiceProvider);
                logger.LogInformation("Resumed paused indexing run {RunId} for {Project} ({Trigger})", paused.Id, LogText.OneLine(projectId), trigger);
                return paused;
            }
            var run = new IndexRun { ProjectId = projectId, Trigger = trigger, FullRebuild = fullRebuild, RequestedBy = requestedBy };
            db.IndexRuns.Add(run);
            await db.SaveChangesAsync(cancellationToken);
            // The run is stored: from here on a caller that goes away (a cancelled request) must not keep it from the workers or the audit log.
            queue.Writer.TryWrite(run.Id);
            await AuditAsync(scope, IndexRunAudit.Queued(run, merged: false));
            await PublishAsync(scope, new IndexRunQueued(run), CancellationToken.None);
            logger.LogInformation("Queued indexing run {RunId} for {Project} ({Trigger}, full={Full})", run.Id, LogText.OneLine(projectId), trigger, fullRebuild);
            return run;
        }
        finally
        {
            enqueueGate.Release();
        }
    }

    public async Task<bool> CancelAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        if (await CancelRunningAsync(runId)) return true;
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var projectId = await db.IndexRuns.Where(r => r.Id == runId).Select(r => r.ProjectId).FirstOrDefaultAsync(cancellationToken);
        if (projectId is null) return false;
        var cancelled = await db.IndexRuns.Where(r => r.Id == runId && (r.Status == IndexRunStatus.Queued || r.Status == IndexRunStatus.Paused))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, IndexRunStatus.Cancelled).SetProperty(r => r.FinishedAt, (DateTimeOffset?)DateTimeOffset.UtcNow)
                .SetProperty(r => r.Summary, "Cancelled before start."), cancellationToken);
        // Nothing to cancel: the run ended, or a worker started it in the meantime.
        if (cancelled == 0) return await CancelRunningAsync(runId);
        await AuditAsync(scope, IndexRunAudit.Cancelled(runId, projectId, running: false));
        return true;
    }

    private async Task<bool> CancelRunningAsync(Guid runId)
    {
        if (!running.TryGetValue(runId, out var cts)) return false;
        // Cancelling a run that is being paused ends it.
        pausing.TryRemove(runId, out _);
        try { await cts.CancelAsync(); }
        catch (ObjectDisposedException) { return false; /* the run ended meanwhile */ }
        if (running.ContainsKey(runId) && runningProjects.FirstOrDefault(p => p.Value == runId).Key is { } runningProject)
        {
            using var scope = scopeFactory.CreateScope();
            await AuditAsync(scope, IndexRunAudit.Cancelled(runId, runningProject, running: true));
            Engine.IndexingUsage.Cancelled(scope.ServiceProvider);
        }
        return true;
    }

    public async Task<bool> PauseAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        if (await PauseRunningAsync(runId)) return true;
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var run = await db.IndexRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
        if (run is null) return false;
        var paused = await db.IndexRuns.Where(r => r.Id == runId && r.Status == IndexRunStatus.Queued)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, IndexRunStatus.Paused).SetProperty(r => r.Summary, "Paused before start."), cancellationToken);
        // Not queued: the run ended, or a worker started it in the meantime.
        if (paused == 0) return await PauseRunningAsync(runId);
        await AuditAsync(scope, IndexRunAudit.Paused(runId, run.ProjectId, run.Phase));
        return true;
    }

    private async Task<bool> PauseRunningAsync(Guid runId)
    {
        if (!running.TryGetValue(runId, out var cts) || runningProjects.FirstOrDefault(p => p.Value == runId).Key is not { } runningProject) return false;
        pausing[runId] = 0;
        var current = progress.Get(runningProject);
        if (current is not null && current.RunId == runId) progress.Report(current with { Phase = IndexPhases.Pausing, UpdatedAt = DateTimeOffset.UtcNow });
        try { await cts.CancelAsync(); }
        catch (ObjectDisposedException)
        {
            // The run ended meanwhile.
            pausing.TryRemove(runId, out _);
            return false;
        }
        using var scope = scopeFactory.CreateScope();
        await AuditAsync(scope, IndexRunAudit.Paused(runId, runningProject, current?.Phase));
        Engine.IndexingUsage.Paused(scope.ServiceProvider);
        return true;
    }

    public async Task<IndexRun?> ResumeAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        await enqueueGate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            var run = await db.IndexRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
            if (run is null || !await RequeuePausedAsync(db, run, fullRebuild: false, cancellationToken)) return null;
            await AuditAsync(scope, IndexRunAudit.Resumed(run, byRequest: true));
            Engine.IndexingUsage.Resumed(scope.ServiceProvider);
            logger.LogInformation("Resumed indexing run {RunId} for {Project}", run.Id, run.ProjectId);
            return run;
        }
        finally
        {
            enqueueGate.Release();
        }
    }

    /// <summary>Queues a stored paused run again and hands it to the workers; false when it is not paused any more.</summary>
    private async Task<bool> RequeuePausedAsync(IIndexingDb db, IndexRun run, bool fullRebuild, CancellationToken cancellationToken)
    {
        var full = run.FullRebuild || fullRebuild;
        var queued = await db.IndexRuns.Where(r => r.Id == run.Id && r.Status == IndexRunStatus.Paused)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, IndexRunStatus.Queued).SetProperty(r => r.Summary, (string?)null)
                .SetProperty(r => r.FullRebuild, full), cancellationToken);
        if (queued == 0) return false;
        run.Status = IndexRunStatus.Queued;
        run.Summary = null;
        run.FullRebuild = full;
        queue.Writer.TryWrite(run.Id);
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stopping = stoppingToken;
        await RecoverAsync(stoppingToken);
        var workers = Enumerable.Range(0, Math.Max(1, options.MaxConcurrentRuns)).Select(_ => WorkerAsync(stoppingToken)).ToList();
        if (options.EnableBackgroundScheduling) workers.Add(SchedulerAsync(stoppingToken));
        if (options.EnableBackgroundScheduling && options.PollForChanges is not null) workers.Add(PollAsync(stoppingToken));
        try
        {
            await Task.WhenAll(workers);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            DisposeWatchers();
            await Task.WhenAll(changeChecks.Keys);
        }
    }

    private async Task RecoverAsync(CancellationToken stoppingToken)
    {
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await RecoverRunsAsync(stoppingToken);
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException && attempt < IndexRunFinalState.RetryDelays.Count)
                {
                    logger.LogWarning(ex, "Indexing recovery at startup failed (attempt {Attempt}); trying again", attempt + 1);
                }
                await Task.Delay(IndexRunFinalState.RetryDelays[attempt], stoppingToken);
            }

            if (!options.EnableBackgroundScheduling) return;
            using var scope = scopeFactory.CreateScope();
            var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(stoppingToken);
            if (!settings.IndexOnStartup) return;
            var projectsDb = scope.ServiceProvider.GetRequiredService<IProjectsDb>();
            var projects = await projectsDb.NotBeingDeleted().AsNoTracking()
                .Where(p => p.Enabled).ToListAsync(stoppingToken);
            foreach (var project in projects.Where(p => EffectiveMode(p, settings) != IndexingMode.Manual))
                await EnqueueAsync(project.Id, IndexTrigger.Startup, false, "system", stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Indexing recovery at startup failed");
        }
    }

    /// <summary>
    /// Ends the runs an earlier process left without an end and hands the queued runs to the workers: a run that was still running is
    /// interrupted; a run stopped between its final state and its end time keeps its state.
    /// </summary>
    private async Task RecoverRunsAsync(CancellationToken stoppingToken)
    {
        List<IndexRun> stale;
        List<Guid> queued;
        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            stale = await db.IndexRuns.Where(r => r.Status == IndexRunStatus.Running
                || (r.FinishedAt == null && r.Status != IndexRunStatus.Queued && r.Status != IndexRunStatus.Paused)).ToListAsync(stoppingToken);
            foreach (var run in stale)
            {
                run.FinishedAt = DateTimeOffset.UtcNow;
                if (run.Status != IndexRunStatus.Running) continue;
                run.Status = IndexRunStatus.Interrupted;
                run.Summary = "Interrupted by an application restart.";
            }
            queued = await db.IndexRuns.Where(r => r.Status == IndexRunStatus.Queued).OrderBy(r => r.QueuedAt).Select(r => r.Id).ToListAsync(stoppingToken);
            await db.SaveChangesAsync(stoppingToken);
        }
        foreach (var runId in queued) queue.Writer.TryWrite(runId);
        foreach (var run in stale) await AuditFinishedAsync(run);
    }

    private async Task WorkerAsync(CancellationToken stoppingToken)
    {
        await foreach (var runId in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ProcessAsync(runId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                await StartFailedAsync(runId, ex, stoppingToken);
            }
        }
    }

    /// <summary>The waits before a queued run whose start failed is tried again; after the last one it fails.</summary>
    private static readonly TimeSpan[] StartRetryDelays = [TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

    /// <summary>Hands a queued run to the workers again after <paramref name="delay"/>.</summary>
    private void OfferLater(Guid runId, TimeSpan delay, CancellationToken stoppingToken) =>
        _ = Task.Delay(delay, stoppingToken).ContinueWith(_ => queue.Writer.TryWrite(runId), TaskScheduler.Default);

    /// <summary>
    /// An exception before a queued run started (reading it, its lane, the schedule policy, the lease). Without this the run stayed queued with
    /// nobody working on it, and absorbed every later request for its project until the next start: it is tried again a few times, then it fails.
    /// </summary>
    private async Task StartFailedAsync(Guid runId, Exception error, CancellationToken stoppingToken)
    {
        var failures = startFailures.AddOrUpdate(runId, 1, (_, count) => count + 1);
        if (failures <= StartRetryDelays.Length)
        {
            logger.LogWarning(error, "Indexing run {RunId} could not be started (attempt {Attempt}); trying again", runId, failures);
            OfferLater(runId, StartRetryDelays[failures - 1], stoppingToken);
            return;
        }
        logger.LogError(error, "Indexing run {RunId} could not be started after {Attempts} attempts", runId, failures);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            var run = await db.IndexRuns.FirstOrDefaultAsync(r => r.Id == runId, CancellationToken.None);
            if (run is not null && await ClaimAsync(db, run))
            {
                run.Status = IndexRunStatus.Failed;
                run.Error = error.Message;
                await FinishAsync(db, run);
            }
            startFailures.TryRemove(runId, out _);
        }
        catch (Exception ex)
        {
            // The database does not answer: the run is still queued there.
            logger.LogError(ex, "Indexing run {RunId} could not be marked as failed; trying again", runId);
            OfferLater(runId, StartRetryDelays[^1], stoppingToken);
        }
    }

    /// <summary>
    /// Takes a queued run: one conditional update, so a run that was cancelled, paused or taken by another worker since it was read is not
    /// started. False when it is no longer queued.
    /// </summary>
    private static async Task<bool> ClaimAsync(IIndexingDb db, IndexRun run)
    {
        run.StartedAt = DateTimeOffset.UtcNow;
        var started = run.StartedAt;
        var claimed = await db.IndexRuns.Where(r => r.Id == run.Id && r.Status == IndexRunStatus.Queued)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, IndexRunStatus.Running).SetProperty(r => r.StartedAt, started), CancellationToken.None);
        if (claimed == 0) return false;
        run.Status = IndexRunStatus.Running;
        return true;
    }

    /// <summary>
    /// Ends a run in its final state: saved (with retries), then announced and audited once. False when the state could not be saved; the
    /// next start then marks the run as interrupted and writes its audit entry.
    /// </summary>
    private async Task<bool> FinishAsync(IIndexingDb db, IndexRun run)
    {
        run.FinishedAt = DateTimeOffset.UtcNow;
        if (!await IndexRunFinalState.SaveAsync(scopeFactory, db, run, logger)) return false;
        try
        {
            using var scope = scopeFactory.CreateScope();
            await PublishAsync(scope, new IndexRunCompleted(run), CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The end of indexing run {RunId} could not be announced", run.Id);
        }
        await AuditFinishedAsync(run);
        logger.LogInformation("Indexing run {RunId} for {Project} finished: {Status}. {Summary}", run.Id, run.ProjectId, run.Status, run.Summary);
        return true;
    }

    /// <summary>The audit entry of a run's end, through a database context of its own (a failed save stays in the run's context).</summary>
    private async Task AuditFinishedAsync(IndexRun run)
    {
        using var scope = scopeFactory.CreateScope();
        await AuditAsync(scope, IndexRunAudit.Finished(run));
    }

    private async Task ProcessAsync(Guid runId, CancellationToken stoppingToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var run = await db.IndexRuns.FirstOrDefaultAsync(r => r.Id == runId, stoppingToken);
        if (run is null || run.Status != IndexRunStatus.Queued) return;
        // Built-in admission before the schedule plugins: a project with a lane of its own (personal projects of the client agent) waits while
        // its lane is full, so those runs never take more than their share of the workers.
        var lane = await IndexingLaneSlots.LaneOfAsync(scope.ServiceProvider, run.ProjectId, stoppingToken);
        if (lane is not null && !laneSlots.TryEnter(lane, run.Id))
        {
            logger.LogDebug("Run {RunId} of {Project} waits for a slot of the {Lane} lane", run.Id, run.ProjectId, lane.Name);
            OfferLater(runId, LaneRetryDelay, stoppingToken);
            return;
        }
        try
        {
            await ProcessAdmittedAsync(scope, db, run, stoppingToken);
        }
        finally
        {
            if (lane is not null) laneSlots.Exit(lane.Name, run.Id);
        }
    }

    /// <summary>How long a run whose lane is full waits before it is looked at again.</summary>
    internal static TimeSpan LaneRetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The runs holding a slot of a lane (tests and status).</summary>
    internal IndexingLaneSlots Lanes => laneSlots;

    private async Task ProcessAdmittedAsync(IServiceScope scope, IIndexingDb db, IndexRun run, CancellationToken stoppingToken)
    {
        var runId = run.Id;
        // The indexing schedule plugin (indexing-schedule extension point) may defer the run; without one it starts now.
        if (await IndexingAdmissionGate.DeferAsync(scope.ServiceProvider, run, db, running.Keys.ToList(), logger, stoppingToken) is { } retry)
        {
            OfferLater(runId, retry, stoppingToken);
            return;
        }
        if (!runningProjects.TryAdd(run.ProjectId, run.Id))
        {
            // Another worker is indexing this project; retry shortly.
            OfferLater(runId, TimeSpan.FromSeconds(5), stoppingToken);
            return;
        }
        // Cross-process lease: the CLI (or another host on the same data directory) may be indexing this project.
        ProjectIndexLease? lease;
        try
        {
            lease = paths is null ? null : ProjectIndexLease.TryAcquire(paths, run.ProjectId);
        }
        catch
        {
            runningProjects.TryRemove(run.ProjectId, out _);
            throw;
        }
        if (paths is not null && lease is null)
        {
            runningProjects.TryRemove(run.ProjectId, out _);
            logger.LogInformation("Project {Project} is being indexed by another process; run {RunId} waits", run.ProjectId, run.Id);
            OfferLater(runId, TimeSpan.FromSeconds(15), stoppingToken);
            return;
        }
        using var leaseScope = lease;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        completions[run.Id] = done;
        running[run.Id] = cts;
        try
        {
            var claimed = false;
            try
            {
                claimed = await ClaimAsync(db, run);
                if (!claimed) return;
                startFailures.TryRemove(runId, out _);
                await PublishAsync(scope, new IndexRunStarted(run), stoppingToken);
                var pipeline = scope.ServiceProvider.GetRequiredService<IndexingPipeline>();
                await pipeline.ExecuteAsync(run, cts.Token);
                leftOut[run.ProjectId] = pipeline.LeftOut;
                if (run.Status is IndexRunStatus.Running or IndexRunStatus.Queued) throw new InvalidOperationException("The indexing pipeline ended without a final state.");
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                run.Status = StoppedStatus(runId, stoppingToken);
            }
            catch (Exception ex)
            {
                // The pipeline handles its own failures: this one came before it, or out of its clean-up.
                logger.LogError(ex, "Indexing run {RunId} for {Project} failed outside the pipeline", run.Id, run.ProjectId);
                // The clean-up of a cancelled run failed: it ends as it was asked to.
                if (run.Status == IndexRunStatus.Cancelled && cts.IsCancellationRequested) run.Status = StoppedStatus(runId, stoppingToken);
                else
                {
                    run.Status = IndexRunStatus.Failed;
                    run.Error ??= ex.Message;
                }
            }
            if (run.Status == IndexRunStatus.Paused)
            {
                // Not finished: resuming continues the same run (its checkpoints and the idempotent writes say what is left).
                run.Summary = $"Paused ({run.Phase ?? "-"}): {run.FilesProcessed} files processed, {run.ChunksEmbedded} vectors stored. Resume to continue.";
                run.FinishedAt = null;
                if (await IndexRunFinalState.SaveAsync(scopeFactory, db, run, logger))
                    logger.LogInformation("Indexing run {RunId} for {Project} paused. {Summary}", run.Id, run.ProjectId, run.Summary);
                return;
            }
            // A run whose start could not be saved, and its failure neither, is still queued in the database: it is tried again.
            if (!await FinishAsync(db, run) && !claimed) OfferLater(runId, StartRetryDelays[^1], stoppingToken);
        }
        finally
        {
            pausing.TryRemove(run.Id, out _);
            running.TryRemove(run.Id, out _);
            runningProjects.TryRemove(run.ProjectId, out _);
            progress.Complete(run.ProjectId, run.Status is IndexRunStatus.Running or IndexRunStatus.Queued ? null : run.Status.ToString());
            completions.TryRemove(run.Id, out _);
            done.TrySetResult();
        }
    }

    /// <summary>The state of a run whose work was stopped: by the end of the application, by a pause, or by a cancellation.</summary>
    private IndexRunStatus StoppedStatus(Guid runId, CancellationToken stoppingToken) =>
        stoppingToken.IsCancellationRequested ? IndexRunStatus.Interrupted
        : pausing.ContainsKey(runId) ? IndexRunStatus.Paused
        : IndexRunStatus.Cancelled;

    private async Task SchedulerAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.SchedulerInterval);
        do
        {
            try
            {
                await ScheduleDueProjectsAsync(stoppingToken);
                if (watchersDirty) await RefreshWatchersAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Indexing scheduler cycle failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ScheduleDueProjectsAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        var projects = await scope.ServiceProvider.GetRequiredService<IProjectsDb>().NotBeingDeleted().AsNoTracking()
            .Where(p => p.Enabled).ToListAsync(cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        foreach (var project in projects)
        {
            if (EffectiveMode(project, settings) != IndexingMode.Interval || IsRunning(project.Id)) continue;
            var interval = TimeSpan.FromMinutes(project.IntervalMinutes ?? settings.DefaultIntervalMinutes);
            var last = await db.IndexRuns.AsNoTracking().Where(r => r.ProjectId == project.Id)
                .OrderByDescending(r => r.QueuedAt).Select(r => new { r.QueuedAt, r.Status }).FirstOrDefaultAsync(cancellationToken);
            if (last is not null && (last.Status is IndexRunStatus.Queued or IndexRunStatus.Paused || DateTimeOffset.UtcNow - last.QueuedAt < interval)) continue;
            await EnqueueAsync(project.Id, IndexTrigger.Schedule, false, "scheduler", cancellationToken);
        }
    }

    private async Task RefreshWatchersAsync(CancellationToken cancellationToken)
    {
        watchersDirty = false;
        using var scope = scopeFactory.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        var projects = await scope.ServiceProvider.GetRequiredService<IProjectsDb>().NotBeingDeleted().AsNoTracking()
            .Include(p => p.Folders).Where(p => p.Enabled).ToListAsync(cancellationToken);
        DisposeWatchers();
        var problems = new Dictionary<string, WatchProblem>(StringComparer.Ordinal);
        var toPoll = new List<PolledFolder>();
        foreach (var project in projects.Where(p => EffectiveMode(p, settings) == IndexingMode.Watch))
        {
            var list = new List<FileSystemWatcher>();
            foreach (var folder in project.Folders.Where(f => WatchedPaths.Watches(f) && Directory.Exists(f.Path)))
            {
                var filter = FileFilter.Create(folder, settings);
                if (options.PollForChanges?.Invoke(folder.Path) == true)
                    toPoll.Add(new PolledFolder(project.Id, folder.Path, filter, TimeSpan.FromSeconds(Math.Max(1, settings.WatchDebounceSeconds))));
                try
                {
                    var watcher = CreateWatcher(folder.Path);
                    watcher.IncludeSubdirectories = true;
                    watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
                    watcher.InternalBufferSize = 64 * 1024;
                    var projectId = project.Id;
                    var folderName = folder.Name;
                    var root = folder.Path;
                    void OnChange(string fullPath, WatcherChangeTypes change)
                    {
                        if (!WatchedPaths.MayChangeIndex(root, fullPath, change, filter)) return;
                        ScheduleDebounced(projectId, TimeSpan.FromSeconds(Math.Max(1, settings.WatchDebounceSeconds)));
                    }
                    watcher.Changed += (_, e) => OnChange(e.FullPath, WatcherChangeTypes.Changed);
                    watcher.Created += (_, e) => OnChange(e.FullPath, WatcherChangeTypes.Created);
                    watcher.Deleted += (_, e) => OnChange(e.FullPath, WatcherChangeTypes.Deleted);
                    watcher.Renamed += (_, e) => { OnChange(e.OldFullPath, WatcherChangeTypes.Deleted); OnChange(e.FullPath, WatcherChangeTypes.Created); };
                    watcher.Error += (_, e) =>
                    {
                        var error = e.GetException();
                        logger.LogWarning(error, "File watcher error for {Project}; checking the whole folder", projectId);
                        ScheduleDebounced(projectId, TimeSpan.FromSeconds(5));
                        // A buffer overflow only loses events (the scan catches up); any other error stops the watcher: report it and set
                        // the watchers up again at the next scheduler cycle.
                        if (error is InternalBufferOverflowException) return;
                        ContextIndex.Core.Diagnostics.ProductMetrics.WatchFailure(projectId);
                        watchProblems[projectId] = new WatchProblem(projectId, folderName,
                            ServiceMessages.Format(ServiceMessages.WatchStopped, folderName, error?.Message ?? "unknown error"), DateTimeOffset.UtcNow);
                        watchersDirty = true;
                    };
                    watcher.EnableRaisingEvents = true;
                    list.Add(watcher);
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or PlatformNotSupportedException or UnauthorizedAccessException)
                {
                    logger.LogWarning(ex, "Cannot watch folder {Folder} of {Project}", folder.Path, project.Id);
                    ContextIndex.Core.Diagnostics.ProductMetrics.WatchFailure(project.Id);
                    problems[project.Id] = new WatchProblem(project.Id, folder.Name, WatchSetupMessage(folder.Name, ex), DateTimeOffset.UtcNow);
                }
            }
            if (list.Count > 0) watchers[project.Id] = list;
        }
        polled = toPoll;
        // The problems of this setup replace the earlier ones (a folder that is watched again no longer has a problem).
        foreach (var stale in watchProblems.Keys.Where(k => !problems.ContainsKey(k))) watchProblems.TryRemove(stale, out _);
        foreach (var (projectId, problem) in problems) watchProblems[projectId] = problem;
    }

    /// <summary>A folder in watch mode whose changes are found by checking its files (<see cref="IndexingOptions.PollForChanges"/>).</summary>
    private sealed record PolledFolder(string ProjectId, string Root, FileFilter Filter, TimeSpan Debounce);

    /// <summary>
    /// Checks the polled folders every <see cref="IndexingOptions.WatchPollInterval"/>: a changed fingerprint of their files (path, size, time of
    /// the last change of every included file) queues an indexing run like a change notification. The first check only records the fingerprint.
    /// </summary>
    private async Task PollAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.WatchPollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var current = polled;
            foreach (var key in fingerprints.Keys.Where(k => current.All(f => Key(f) != k))) fingerprints.TryRemove(key, out _);
            foreach (var folder in current)
            {
                try
                {
                    var fingerprint = await Task.Run(() => Fingerprint(folder.Root, folder.Filter, stoppingToken), stoppingToken);
                    if (fingerprints.TryGetValue(Key(folder), out var previous) && previous != fingerprint && !IsRunning(folder.ProjectId))
                        ScheduleDebounced(folder.ProjectId, folder.Debounce);
                    // Changes made while a run is in progress are found at the next check (the stored fingerprint stays the old one).
                    if (!IsRunning(folder.ProjectId) || !fingerprints.ContainsKey(Key(folder))) fingerprints[Key(folder)] = fingerprint;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(ex, "Cannot check folder {Folder} of {Project} for changes", folder.Root, folder.ProjectId);
                }
            }
        }

        static string Key(PolledFolder folder) => folder.ProjectId + "\n" + folder.Root;
    }

    /// <summary>Fingerprint of the included files of a folder (not following links, skipping .git and excluded folders).</summary>
    internal static long Fingerprint(string root, FileFilter filter, CancellationToken cancellationToken)
    {
        var hash = new HashCode();
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            foreach (var entry in directory.EnumerateFileSystemInfos("*", options).OrderBy(e => e.Name, StringComparer.Ordinal))
            {
                var relative = Path.GetRelativePath(root, entry.FullName).Replace('\\', '/');
                if (entry is DirectoryInfo sub)
                {
                    if (sub.Name != ".git" && !filter.IsDirectoryExcluded(relative)) pending.Push(sub);
                }
                else if (entry is FileInfo file && filter.IsIncluded(relative))
                {
                    hash.Add(relative, StringComparer.Ordinal);
                    hash.Add(file.Length);
                    hash.Add(file.LastWriteTimeUtc.Ticks);
                }
            }
        }
        return hash.ToHashCode();
    }

    /// <summary>Why a folder cannot be watched: the operating system's limit of file watches (Linux inotify), or the error.</summary>
    internal static string WatchSetupMessage(string folder, Exception ex) =>
        ex.Message.Contains("inotify", StringComparison.OrdinalIgnoreCase)
            ? ServiceMessages.Format(ServiceMessages.WatchLimitReached, folder)
            : ServiceMessages.Format(ServiceMessages.WatchSetupFailed, folder, ex.Message);

    private void ScheduleDebounced(string projectId, TimeSpan delay)
    {
        var timer = debounce.AddOrUpdate(projectId,
            _ => new Timer(_ => FireDebounced(projectId), null, delay, Timeout.InfiniteTimeSpan),
            (_, existing) => { existing.Change(delay, Timeout.InfiniteTimeSpan); return existing; });
        GC.KeepAlive(timer);
    }

    private void FireDebounced(string projectId)
    {
        if (debounce.TryRemove(projectId, out var timer)) timer.Dispose();
        // A check that has not begun to look finds this change too.
        if (!waitingChecks.TryAdd(projectId, 0)) return;
        var check = Task.Run(() => QueueIfChangedAsync(projectId, stopping));
        changeChecks[check] = 0;
        _ = check.ContinueWith(done => changeChecks.TryRemove(done, out _), TaskScheduler.Default);
    }

    /// <summary>
    /// Queues a run when the project's watched folders differ from its index. Notifications say that something happened, not that a run would
    /// change anything (a file written with the same content, a file <c>.gitignore</c> excludes, a buffer overflow); a run without a change
    /// would still show as indexing and leave a run record, audit entries and a usage count. Never throws.
    /// </summary>
    private async Task QueueIfChangedAsync(string projectId, CancellationToken cancellationToken)
    {
        try
        {
            do
            {
                // What changed during a run is compared with what the run stored.
                await RunEndedAsync(projectId, cancellationToken);
                await changeCheckSlots.WaitAsync(cancellationToken);
                try
                {
                    waitingChecks.TryRemove(projectId, out _);
                    if (!await HasChangesAsync(projectId, cancellationToken))
                    {
                        logger.LogDebug("Nothing to index in {Project}: the watched files are the indexed ones", projectId);
                        return;
                    }
                }
                finally
                {
                    changeCheckSlots.Release();
                }
            }
            while (IsRunning(projectId)); // It started while the files were compared: compare again when it has ended.
            ContextIndex.Core.Diagnostics.ProductMetrics.WatchEvent(projectId);
            await EnqueueAsync(projectId, IndexTrigger.Watch, false, "watcher", cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not queue watch-triggered indexing for {Project}", projectId);
        }
    }

    private async Task RunEndedAsync(string projectId, CancellationToken cancellationToken)
    {
        while (runningProjects.TryGetValue(projectId, out var runId))
        {
            if (completions.TryGetValue(runId, out var done)) await done.Task.WaitAsync(cancellationToken);
            else await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    /// <summary>
    /// Whether a run has something to do: the last one did not finish its work (or there is none), or the files differ from the index. A check
    /// that fails counts as a change: the run then reports the problem.
    /// </summary>
    private async Task<bool> HasChangesAsync(string projectId, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var last = await scope.ServiceProvider.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().Where(r => r.ProjectId == projectId)
                .OrderByDescending(r => r.QueuedAt).Select(r => (IndexRunStatus?)r.Status).FirstOrDefaultAsync(cancellationToken);
            if (last is not (IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors)) return true;
            return await scope.ServiceProvider.GetRequiredService<IndexingPipeline>()
                .HasChangesAsync(projectId, leftOut.GetValueOrDefault(projectId) ?? new HashSet<string>(), cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The watched folders of {Project} could not be compared with its index; indexing it", projectId);
            return true;
        }
    }

    private void DisposeWatchers()
    {
        foreach (var list in watchers.Values)
            foreach (var watcher in list) watcher.Dispose();
        watchers.Clear();
    }

    public static IndexingMode EffectiveMode(Project project, SystemSettings settings) =>
        project.IndexingMode == IndexingMode.Inherit ? settings.DefaultIndexingMode : project.IndexingMode;

    public async Task HandleAsync(ProjectChanged domainEvent, CancellationToken cancellationToken)
    {
        watchersDirty = true;
        leftOut.TryRemove(domainEvent.ProjectId, out _);
        if (domainEvent.Change == "deleted")
        {
            if (runningProjects.TryGetValue(domainEvent.ProjectId, out var runId)) await CancelAsync(runId, cancellationToken);
            return;
        }
        if (!options.EnableBackgroundScheduling) return;
        using var scope = scopeFactory.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        var project = await scope.ServiceProvider.GetRequiredService<IProjectsDb>().Projects.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == domainEvent.ProjectId, cancellationToken);
        if (project is { Enabled: true } && EffectiveMode(project, settings) != IndexingMode.Manual)
            await EnqueueAsync(project.Id, IndexTrigger.ConfigurationChange, false, "configuration", cancellationToken);
    }

    /// <summary>Before a project is deleted: cancel its queued runs and cancel and await its running run.</summary>
    public async Task OnProjectDeletingAsync(string projectId, CancellationToken cancellationToken)
    {
        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            await db.IndexRuns.Where(r => r.ProjectId == projectId && (r.Status == IndexRunStatus.Queued || r.Status == IndexRunStatus.Paused))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, IndexRunStatus.Cancelled).SetProperty(r => r.FinishedAt, (DateTimeOffset?)DateTimeOffset.UtcNow)
                    .SetProperty(r => r.Summary, "Cancelled: the project is being deleted."), cancellationToken);
        }
        if (!runningProjects.TryGetValue(projectId, out var runId)) return;
        if (running.TryGetValue(runId, out var cts)) await cts.CancelAsync();
        if (completions.TryGetValue(runId, out var done))
        {
            try { await done.Task.WaitAsync(TimeSpan.FromMinutes(2), cancellationToken); }
            catch (TimeoutException) { logger.LogWarning("Indexing run {RunId} did not stop within 2 minutes; deleting project {Project} anyway", runId, LogText.OneLine(projectId)); }
        }
    }

    public Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task HandleAsync(SettingsChanged domainEvent, CancellationToken cancellationToken)
    {
        watchersDirty = true;
        // Other limits or exclusions: files that were left out may be indexed now.
        leftOut.Clear();
        return Task.CompletedTask;
    }

    private static Task PublishAsync<T>(IServiceScope scope, T domainEvent, CancellationToken cancellationToken) where T : IDomainEvent =>
        scope.ServiceProvider.GetService<IDomainEventPublisher>()?.PublishAsync(domainEvent, cancellationToken) ?? Task.CompletedTask;

    /// <summary>
    /// Writes an indexing audit entry; a failing audit log is logged and never fails or blocks the run. Not cancellable: what it records has
    /// already happened.
    /// </summary>
    private async Task AuditAsync(IServiceScope scope, Core.Auditing.AuditEvent auditEvent)
    {
        try { await IndexRunAudit.WriteAsync(scope.ServiceProvider, auditEvent, CancellationToken.None); }
        catch (Exception ex) { logger.LogWarning(ex, "Audit entry {Action} could not be written", auditEvent.Action); }
    }

    public override void Dispose()
    {
        DisposeWatchers();
        foreach (var timer in debounce.Values) timer.Dispose();
        foreach (var cts in running.Values) cts.Dispose();
        enqueueGate.Dispose();
        changeCheckSlots.Dispose();
        base.Dispose();
    }
}
