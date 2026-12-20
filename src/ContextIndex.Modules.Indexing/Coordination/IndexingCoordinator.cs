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
                if (!IndexRunAudit.IsSystemTrigger(trigger)) await AuditAsync(scope, IndexRunAudit.Queued(queued, merged: true), cancellationToken);
                return queued;
            }
            // A paused run is continued by a user's request; the system's own triggers leave it paused (it absorbs them).
            var paused = await db.IndexRuns.Where(r => r.ProjectId == projectId && r.Status == IndexRunStatus.Paused)
                .OrderByDescending(r => r.QueuedAt).FirstOrDefaultAsync(cancellationToken);
            if (paused is not null)
            {
                if (IndexRunAudit.IsSystemTrigger(trigger) || trigger == IndexTrigger.ConfigurationChange) return paused;
                paused.FullRebuild |= fullRebuild;
                paused.Status = IndexRunStatus.Queued;
                paused.Summary = null;
                await db.SaveChangesAsync(cancellationToken);
                await queue.Writer.WriteAsync(paused.Id, cancellationToken);
                await AuditAsync(scope, IndexRunAudit.Resumed(paused, byRequest: false), cancellationToken);
                Engine.IndexingUsage.Resumed(scope.ServiceProvider);
                logger.LogInformation("Resumed paused indexing run {RunId} for {Project} ({Trigger})", paused.Id, LogText.OneLine(projectId), trigger);
                return paused;
            }
            var run = new IndexRun { ProjectId = projectId, Trigger = trigger, FullRebuild = fullRebuild, RequestedBy = requestedBy };
            db.IndexRuns.Add(run);
            await db.SaveChangesAsync(cancellationToken);
            await queue.Writer.WriteAsync(run.Id, cancellationToken);
            await PublishAsync(scope, new IndexRunQueued(run), cancellationToken);
            await AuditAsync(scope, IndexRunAudit.Queued(run, merged: false), cancellationToken);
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
        if (running.TryGetValue(runId, out var cts))
        {
            await cts.CancelAsync();
            if (running.ContainsKey(runId) && runningProjects.FirstOrDefault(p => p.Value == runId).Key is { } runningProject)
            {
                using var auditScope = scopeFactory.CreateScope();
                await AuditAsync(auditScope, IndexRunAudit.Cancelled(runId, runningProject, running: true), cancellationToken);
                Engine.IndexingUsage.Cancelled(auditScope.ServiceProvider);
            }
            return true;
        }
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var run = await db.IndexRuns.FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
        if (run is null || run.Status is not (IndexRunStatus.Queued or IndexRunStatus.Paused)) return false;
        run.Status = IndexRunStatus.Cancelled;
        run.FinishedAt = DateTimeOffset.UtcNow;
        run.Summary = "Cancelled before start.";
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, IndexRunAudit.Cancelled(runId, run.ProjectId, running: false), cancellationToken);
        return true;
    }

    public async Task<bool> PauseAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        if (running.TryGetValue(runId, out var cts) && runningProjects.FirstOrDefault(p => p.Value == runId).Key is { } runningProject)
        {
            pausing[runId] = 0;
            var current = progress.Get(runningProject);
            if (current is not null && current.RunId == runId) progress.Report(current with { Phase = IndexPhases.Pausing, UpdatedAt = DateTimeOffset.UtcNow });
            await cts.CancelAsync();
            await AuditAsync(scope, IndexRunAudit.Paused(runId, runningProject, current?.Phase), cancellationToken);
            Engine.IndexingUsage.Paused(scope.ServiceProvider);
            return true;
        }
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var run = await db.IndexRuns.FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
        if (run is null || run.Status != IndexRunStatus.Queued) return false;
        run.Status = IndexRunStatus.Paused;
        run.Summary = "Paused before start.";
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, IndexRunAudit.Paused(runId, run.ProjectId, run.Phase), cancellationToken);
        return true;
    }

    public async Task<IndexRun?> ResumeAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        await enqueueGate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            var run = await db.IndexRuns.FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
            if (run is null || run.Status != IndexRunStatus.Paused) return null;
            run.Status = IndexRunStatus.Queued;
            run.Summary = null;
            await db.SaveChangesAsync(cancellationToken);
            await queue.Writer.WriteAsync(run.Id, cancellationToken);
            await AuditAsync(scope, IndexRunAudit.Resumed(run, byRequest: true), cancellationToken);
            Engine.IndexingUsage.Resumed(scope.ServiceProvider);
            logger.LogInformation("Resumed indexing run {RunId} for {Project}", run.Id, run.ProjectId);
            return run;
        }
        finally
        {
            enqueueGate.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
        }
    }

    private async Task RecoverAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
            var stale = await db.IndexRuns.Where(r => r.Status == IndexRunStatus.Running).ToListAsync(stoppingToken);
            foreach (var run in stale)
            {
                run.Status = IndexRunStatus.Interrupted;
                run.FinishedAt = DateTimeOffset.UtcNow;
                run.Summary = "Interrupted by an application restart.";
            }
            var queued = await db.IndexRuns.Where(r => r.Status == IndexRunStatus.Queued).OrderBy(r => r.QueuedAt).ToListAsync(stoppingToken);
            await db.SaveChangesAsync(stoppingToken);
            foreach (var run in stale) await AuditAsync(scope, IndexRunAudit.Finished(run), stoppingToken);
            foreach (var run in queued) await queue.Writer.WriteAsync(run.Id, stoppingToken);

            if (!options.EnableBackgroundScheduling) return;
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
                logger.LogError(ex, "Indexing worker failed for run {RunId}", runId);
            }
        }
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
            _ = Task.Delay(LaneRetryDelay, stoppingToken).ContinueWith(_ => queue.Writer.TryWrite(runId), TaskScheduler.Default);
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
            _ = Task.Delay(retry, stoppingToken).ContinueWith(_ => queue.Writer.TryWrite(runId), TaskScheduler.Default);
            return;
        }
        if (!runningProjects.TryAdd(run.ProjectId, run.Id))
        {
            // Another worker is indexing this project; retry shortly.
            _ = Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ContinueWith(
                _ => queue.Writer.TryWrite(runId), TaskScheduler.Default);
            return;
        }
        // Cross-process lease: the CLI (or another host on the same data directory) may be indexing this project.
        var lease = paths is null ? null : ProjectIndexLease.TryAcquire(paths, run.ProjectId);
        if (paths is not null && lease is null)
        {
            runningProjects.TryRemove(run.ProjectId, out _);
            logger.LogInformation("Project {Project} is being indexed by another process; run {RunId} waits", run.ProjectId, run.Id);
            _ = Task.Delay(TimeSpan.FromSeconds(15), stoppingToken).ContinueWith(
                _ => queue.Writer.TryWrite(runId), TaskScheduler.Default);
            return;
        }
        using var leaseScope = lease;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        completions[run.Id] = done;
        running[run.Id] = cts;
        try
        {
            run.Status = IndexRunStatus.Running;
            run.StartedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(stoppingToken);
            await PublishAsync(scope, new IndexRunStarted(run), stoppingToken);
            var pipeline = scope.ServiceProvider.GetRequiredService<IndexingPipeline>();
            try
            {
                await pipeline.ExecuteAsync(run, cts.Token);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                run.Status = stoppingToken.IsCancellationRequested ? IndexRunStatus.Interrupted
                    : pausing.ContainsKey(run.Id) ? IndexRunStatus.Paused
                    : IndexRunStatus.Cancelled;
            }
            if (run.Status == IndexRunStatus.Paused)
            {
                // Not finished: resuming continues the same run (its checkpoints and the idempotent writes say what is left).
                run.Summary = $"Paused ({run.Phase ?? "-"}): {run.FilesProcessed} files processed, {run.ChunksEmbedded} vectors stored. Resume to continue.";
                run.FinishedAt = null;
                await db.SaveChangesAsync(CancellationToken.None);
                logger.LogInformation("Indexing run {RunId} for {Project} paused. {Summary}", run.Id, run.ProjectId, run.Summary);
                return;
            }
            run.FinishedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            await PublishAsync(scope, new IndexRunCompleted(run), CancellationToken.None);
            await AuditAsync(scope, IndexRunAudit.Finished(run), CancellationToken.None);
            logger.LogInformation("Indexing run {RunId} for {Project} finished: {Status}. {Summary}", run.Id, run.ProjectId, run.Status, run.Summary);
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
            foreach (var folder in project.Folders.Where(f => f.Enabled && f.GitMode is GitMode.Auto or GitMode.WorkingTree or GitMode.None && Directory.Exists(f.Path)))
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
                    void OnChange(string fullPath)
                    {
                        var relative = Path.GetRelativePath(root, fullPath).Replace('\\', '/');
                        if (relative.StartsWith(".git/", StringComparison.Ordinal) || relative == ".git") return;
                        if (!filter.IsIncluded(relative) && Path.HasExtension(relative)) return;
                        ScheduleDebounced(projectId, TimeSpan.FromSeconds(Math.Max(1, settings.WatchDebounceSeconds)));
                    }
                    watcher.Changed += (_, e) => OnChange(e.FullPath);
                    watcher.Created += (_, e) => OnChange(e.FullPath);
                    watcher.Deleted += (_, e) => OnChange(e.FullPath);
                    watcher.Renamed += (_, e) => { OnChange(e.OldFullPath); OnChange(e.FullPath); };
                    watcher.Error += (_, e) =>
                    {
                        var error = e.GetException();
                        logger.LogWarning(error, "File watcher error for {Project}; scheduling a full scan", projectId);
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
        ContextIndex.Core.Diagnostics.ProductMetrics.WatchEvent(projectId);
        _ = Task.Run(async () =>
        {
            try { await EnqueueAsync(projectId, IndexTrigger.Watch, false, "watcher"); }
            catch (Exception ex) { logger.LogWarning(ex, "Could not queue watch-triggered indexing for {Project}", projectId); }
        });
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
            var queued = await db.IndexRuns.Where(r => r.ProjectId == projectId && (r.Status == IndexRunStatus.Queued || r.Status == IndexRunStatus.Paused))
                .ToListAsync(cancellationToken);
            foreach (var run in queued)
            {
                run.Status = IndexRunStatus.Cancelled;
                run.FinishedAt = DateTimeOffset.UtcNow;
                run.Summary = "Cancelled: the project is being deleted.";
            }
            await db.SaveChangesAsync(cancellationToken);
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
        return Task.CompletedTask;
    }

    private static Task PublishAsync<T>(IServiceScope scope, T domainEvent, CancellationToken cancellationToken) where T : IDomainEvent =>
        scope.ServiceProvider.GetService<IDomainEventPublisher>()?.PublishAsync(domainEvent, cancellationToken) ?? Task.CompletedTask;

    /// <summary>Writes an indexing audit entry; a failing audit log is logged and never fails or blocks the run.</summary>
    private async Task AuditAsync(IServiceScope scope, Core.Auditing.AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        try { await IndexRunAudit.WriteAsync(scope.ServiceProvider, auditEvent, cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Audit entry {Action} could not be written", auditEvent.Action); }
    }

    public override void Dispose()
    {
        DisposeWatchers();
        foreach (var timer in debounce.Values) timer.Dispose();
        foreach (var cts in running.Values) cts.Dispose();
        enqueueGate.Dispose();
        base.Dispose();
    }
}
