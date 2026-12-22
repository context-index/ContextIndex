// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections;
using System.Reflection;
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// The durable indexing queue: coalescing, cancellation (queued and running), startup recovery, interval scheduling and
/// debounced watchers. The coordinator is constructed directly on a CLI-style backend with a short scheduler interval;
/// waits poll the database with generous timeouts instead of sleeping for fixed periods.
/// </summary>
public sealed class IndexingCoordinatorTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(90);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IndexingCoordinator Coordinator(TestEnvironment env, bool scheduling) => new(
        env.Services.GetRequiredService<IServiceScopeFactory>(), env.Services.GetRequiredService<IIndexProgressTracker>(),
        new IndexingOptions { EnableBackgroundScheduling = scheduling, SchedulerInterval = TimeSpan.FromMilliseconds(100), MaxConcurrentRuns = 1 },
        NullLogger<IndexingCoordinator>.Instance);

    private static async Task<string> DocsAsync(TestEnvironment env, string name, int files = 2)
    {
        var folder = Path.Combine(env.Root, "sources", name);
        Directory.CreateDirectory(folder);
        for (var i = 1; i <= files; i++) await File.WriteAllTextAsync(Path.Combine(folder, $"doc-{i}.md"), $"# Doc {i}\n\nContent {i}.\n", Ct);
        return folder;
    }

    private static Task CreateAsync(TestEnvironment env, string id, string folder, IndexingMode mode, int? interval = null) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = id, Name = id, IndexingMode = mode, IntervalMinutes = interval,
            Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
        }));

    private static Task<List<IndexRun>> RunsAsync(TestEnvironment env, string projectId) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().Where(r => r.ProjectId == projectId).ToListAsync());

    private static async Task<T> WaitForAsync<T>(Func<Task<T?>> probe, string what) where T : class
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(Generous);
        while (true)
        {
            if (await probe() is { } value) return value;
            try { await Task.Delay(50, timeout.Token); }
            catch (OperationCanceledException) when (!Ct.IsCancellationRequested) { Assert.Fail("Timed out waiting for " + what); }
        }
    }

    private static Task<IndexRun> WaitForRunAsync(TestEnvironment env, string projectId, Func<IndexRun, bool> predicate, string what) =>
        WaitForAsync(async () => (await RunsAsync(env, projectId)).FirstOrDefault(predicate), what);

    private static async Task SettingsAsync(TestEnvironment env, Action<SystemSettings> change)
    {
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(Ct);
        change(settings);
        await store.SaveAsync(settings, "test", Ct);
    }

    private static bool Finished(IndexRun r) => r.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors or IndexRunStatus.Failed
        or IndexRunStatus.Cancelled or IndexRunStatus.Interrupted;

    [Fact]
    public async Task Queued_requests_for_a_project_coalesce_and_upgrade_to_full_rebuilds()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false); // not started: runs stay queued

        var first = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
        var second = await coordinator.EnqueueAsync("p", IndexTrigger.Watch, false, "b", Ct);
        var third = await coordinator.EnqueueAsync("p", IndexTrigger.Api, true, "c", Ct);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.Id, third.Id);
        var run = Assert.Single(await RunsAsync(env, "p"));
        Assert.Equal(IndexRunStatus.Queued, run.Status);
        Assert.True(run.FullRebuild);
        Assert.Equal(IndexTrigger.Api, run.Trigger);
        await Assert.ThrowsAsync<ContextIndex.Core.Security.NotFoundException>(() => coordinator.EnqueueAsync("missing", IndexTrigger.Api, false, null, Ct));
    }

    [Fact]
    public async Task Queued_runs_can_be_cancelled_before_they_start()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
        Assert.True(await coordinator.CancelAsync(run.Id, Ct));
        Assert.False(await coordinator.CancelAsync(run.Id, Ct)); // no longer queued
        Assert.False(await coordinator.CancelAsync(Guid.NewGuid(), Ct));

        await coordinator.StartAsync(Ct);
        try
        {
            // A new request is not absorbed by the cancelled run and is processed.
            var next = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            Assert.NotEqual(run.Id, next.Id);
            await WaitForRunAsync(env, "p", r => r.Id == next.Id && Finished(r), "the next run");
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        var runs = await RunsAsync(env, "p");
        var cancelled = runs.Single(r => r.Id == run.Id);
        Assert.Equal(IndexRunStatus.Cancelled, cancelled.Status);
        Assert.Equal("Cancelled before start.", cancelled.Summary);
        Assert.Null(cancelled.StartedAt);
        Assert.Equal(IndexRunStatus.Succeeded, runs.Single(r => r.Id != run.Id).Status);
    }

    [Fact]
    public async Task Running_runs_can_be_cancelled()
    {
        var hanging = new HangingAnalyzer();
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddSingleton<IContentAnalyzer>(hanging));
        var folder = await DocsAsync(env, "p");
        await File.WriteAllTextAsync(Path.Combine(folder, "hang-1.md"), "# Hang\n\nSlow.\n", Ct);
        await CreateAsync(env, "p", folder, IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            await hanging.Started.WaitAsync(Generous, Ct);
            Assert.True(coordinator.IsRunning("p"));
            Assert.Contains(run.Id, coordinator.RunningRuns);
            Assert.True(await coordinator.CancelAsync(run.Id, Ct));
            var finished = await WaitForRunAsync(env, "p", r => r.Id == run.Id && Finished(r), "the cancelled run");
            Assert.Equal(IndexRunStatus.Cancelled, finished.Status);
            Assert.NotNull(finished.FinishedAt);
            await WaitForAsync(() => Task.FromResult(coordinator.IsRunning("p") ? null : "idle"), "the project to become idle");
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Startup_marks_interrupted_runs_and_resumes_queued_runs()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        var stale = new IndexRun { ProjectId = "p", Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow.AddMinutes(-5), QueuedAt = DateTimeOffset.UtcNow.AddMinutes(-6) };
        var pending = new IndexRun { ProjectId = "p", Status = IndexRunStatus.Queued, Trigger = IndexTrigger.Api };
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IIndexingDb>();
            db.IndexRuns.AddRange(stale, pending);
            return await db.SaveChangesAsync(Ct);
        });

        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        try
        {
            var resumed = await WaitForRunAsync(env, "p", r => r.Id == pending.Id && Finished(r), "the queued run");
            Assert.Equal(IndexRunStatus.Succeeded, resumed.Status);
            Assert.Equal(2, resumed.FilesAdded);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        var interrupted = (await RunsAsync(env, "p")).Single(r => r.Id == stale.Id);
        Assert.Equal(IndexRunStatus.Interrupted, interrupted.Status);
        Assert.Equal("Interrupted by an application restart.", interrupted.Summary);
        Assert.NotNull(interrupted.FinishedAt);
    }

    // ------------------------------------------------------------------ every started run reaches one final state

    private static async Task<IndexRun> WaitForEndAsync(TestEnvironment env, IndexingCoordinator coordinator, IndexRun run)
    {
        await WaitForRunAsync(env, run.ProjectId, r => r.Id == run.Id && Finished(r) && r.FinishedAt is not null, "the final state");
        await WaitForAsync(() => Task.FromResult(coordinator.IsRunning(run.ProjectId) ? null : "idle"), "the project to become idle");
        // Read again after the worker left the run: nothing changes a final state.
        return await IndexRunFaults.RunAsync(env, run.Id, Ct);
    }

    private static async Task AssertNextRunSucceedsAsync(TestEnvironment env, IndexingCoordinator coordinator, IndexRun previous)
    {
        var next = await coordinator.EnqueueAsync(previous.ProjectId, IndexTrigger.Api, false, "a", Ct);
        Assert.NotEqual(previous.Id, next.Id);
        Assert.Equal(IndexRunStatus.Succeeded, (await WaitForEndAsync(env, coordinator, next)).Status);
    }

    [Fact]
    public async Task An_exception_before_the_pipeline_fails_the_run()
    {
        var throws = 1;
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddEventHook(e =>
            e is IndexRunStarted && Interlocked.Exchange(ref throws, 0) == 1 ? throw new IOException("simulated: no event bus") : Task.CompletedTask));
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            var ended = await WaitForEndAsync(env, coordinator, run);
            Assert.Equal(IndexRunStatus.Failed, ended.Status);
            Assert.Equal("simulated: no event bus", ended.Error);
            Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-finished", Ct));
            await AssertNextRunSucceedsAsync(env, coordinator, run);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task An_exception_that_leaves_the_pipeline_fails_the_run()
    {
        await using var env = await TestEnvironment.CreateAsync(configureServices: s =>
            s.Replace(ServiceDescriptor.Singleton<IIndexProgressTracker>(new ThrowingProgressTracker())));
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            var ended = await WaitForEndAsync(env, coordinator, run);
            Assert.Equal(IndexRunStatus.Failed, ended.Status);
            Assert.Equal("simulated: the progress tracker failed", ended.Error);
            Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-finished", Ct));
            await AssertNextRunSucceedsAsync(env, coordinator, run);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task An_exception_after_the_pipeline_keeps_the_final_state_and_its_audit_entry()
    {
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddEventHook(e =>
            e is IndexRunCompleted ? throw new IOException("simulated: no event bus") : Task.CompletedTask));
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            var ended = await WaitForEndAsync(env, coordinator, run);
            Assert.Equal(IndexRunStatus.Succeeded, ended.Status);
            Assert.Null(ended.Error);
            Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-finished", Ct));
            await AssertNextRunSucceedsAsync(env, coordinator, run);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>A queued run whose start fails stayed queued with nobody working on it, and absorbed every later request for the project.</summary>
    [Theory]
    [InlineData(2, IndexRunStatus.Succeeded)] // twice: the recovery at start may offer the run a second time
    [InlineData(int.MaxValue, IndexRunStatus.Failed)]
    public async Task A_queued_run_that_cannot_start_is_tried_again_and_then_fails(int failures, IndexRunStatus expected)
    {
        var lanes = new HookedLanes(call => call <= failures ? throw new IOException("simulated: no lane") : Task.CompletedTask);
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddSingleton<IIndexingLanes>(lanes));
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            await WaitForEndAsync(env, coordinator, run);
        }
        finally
        {
            // Waits for the worker, which writes the audit entry after the final state.
            await coordinator.StopAsync(CancellationToken.None);
        }
        var ended = Assert.Single(await RunsAsync(env, "p"));
        Assert.Equal(expected, ended.Status);
        Assert.Equal(expected == IndexRunStatus.Failed ? "simulated: no lane" : null, ended.Error);
        Assert.True(lanes.Calls > 1, "the start was tried again");
        Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, ended.Id, "indexing.run-finished", Ct));
    }

    /// <summary>A cancellation while a worker holds the run, at each step around the pipeline (during it: <see cref="Running_runs_can_be_cancelled"/>).</summary>
    [Theory]
    [InlineData("admission", false, IndexRunStatus.Cancelled)]
    [InlineData("started", false, IndexRunStatus.Cancelled)]
    [InlineData("started", true, IndexRunStatus.Cancelled)]
    [InlineData("completed", false, IndexRunStatus.Succeeded)]
    public async Task A_cancellation_at_any_step_leaves_one_final_state(string step, bool pauseFirst, IndexRunStatus expected)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task AtAsync(string current)
        {
            if (current != step) return Task.CompletedTask;
            reached.TrySetResult();
            return release.Task;
        }
        await using var env = await TestEnvironment.CreateAsync(configureServices: s =>
        {
            s.AddSingleton<IIndexingLanes>(new HookedLanes(_ => AtAsync("admission")));
            s.AddEventHook(e => e switch
            {
                IndexRunStarted => AtAsync("started"),
                IndexRunCompleted => AtAsync("completed"),
                _ => Task.CompletedTask,
            });
        });
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            await reached.Task.WaitAsync(Generous, Ct);
            if (pauseFirst) Assert.True(await coordinator.PauseAsync(run.Id, Ct));
            Assert.True(await coordinator.CancelAsync(run.Id, Ct));
            release.TrySetResult();
            // The only worker takes the next run after it is done with the cancelled one.
            await AssertNextRunSucceedsAsync(env, coordinator, run);
            var ended = await IndexRunFaults.RunAsync(env, run.Id, Ct);
            Assert.Equal(expected, ended.Status);
            Assert.NotNull(ended.FinishedAt);
            Assert.Equal(step == "admission", ended.StartedAt is null);
            Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-cancelled", Ct));
            Assert.Equal(step == "admission" ? 0 : 1, await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-finished", Ct));
        }
        finally
        {
            release.TrySetResult();
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_run_that_is_starting_when_the_application_stops_is_interrupted()
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddEventHook(e =>
        {
            if (e is not IndexRunStarted) return Task.CompletedTask;
            reached.TrySetResult();
            return release.Task;
        }));
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
        await reached.Task.WaitAsync(Generous, Ct);
        var stop = coordinator.StopAsync(CancellationToken.None);
        release.TrySetResult();
        await stop;
        var ended = await IndexRunFaults.RunAsync(env, run.Id, Ct);
        Assert.Equal(IndexRunStatus.Interrupted, ended.Status);
        Assert.NotNull(ended.FinishedAt);
        Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-finished", Ct));
    }

    /// <summary>The client goes away right after its run was stored: the stored run is still worked on, and its audit entry is written.</summary>
    [Fact]
    public async Task A_stored_run_is_processed_when_its_request_is_cancelled()
    {
        using var request = new CancellationTokenSource();
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddInterceptor(new AfterSave(db =>
        {
            if (db.ChangeTracker.Entries<IndexRun>().Any(e => e.Entity.Status == IndexRunStatus.Queued)) request.Cancel();
        })));
        await CreateAsync(env, "p", await DocsAsync(env, "p"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: false);
        await coordinator.StartAsync(Ct);
        try
        {
            try { await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", request.Token); }
            catch (OperationCanceledException) { /* the caller is gone */ }
            Assert.True(request.IsCancellationRequested);
            var ended = await WaitForRunAsync(env, "p", Finished, "the stored run");
            Assert.Equal(IndexRunStatus.Succeeded, ended.Status);
            Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, ended.Id, "indexing.run-queued", Ct));
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Startup_indexing_queues_scheduled_projects_but_not_manual_ones()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAsync(env, "scheduled", await DocsAsync(env, "scheduled"), IndexingMode.Interval, interval: 60);
        await CreateAsync(env, "manual", await DocsAsync(env, "manual"), IndexingMode.Manual);
        using var coordinator = Coordinator(env, scheduling: true);
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await WaitForRunAsync(env, "scheduled", Finished, "the startup run");
            Assert.Equal(IndexTrigger.Startup, run.Trigger);
            Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        // The scheduler (100 ms cycles) does not add a second run within the 60-minute interval; manual projects never run.
        Assert.Single(await RunsAsync(env, "scheduled"));
        Assert.Empty(await RunsAsync(env, "manual"));
    }

    [Fact]
    public async Task Interval_projects_are_scheduled_when_due()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SettingsAsync(env, s => s.IndexOnStartup = false);
        await CreateAsync(env, "due", await DocsAsync(env, "due"), IndexingMode.Interval, interval: 1);
        // A recent run (inside the interval) prevents scheduling; an old one makes the project due.
        await CreateAsync(env, "recent", await DocsAsync(env, "recent"), IndexingMode.Interval, interval: 60);
        var recentRun = new IndexRun { ProjectId = "recent", Status = IndexRunStatus.Succeeded, Trigger = IndexTrigger.Manual, QueuedAt = DateTimeOffset.UtcNow.AddMinutes(-5) };
        var oldRun = new IndexRun { ProjectId = "due", Status = IndexRunStatus.Succeeded, Trigger = IndexTrigger.Manual, QueuedAt = DateTimeOffset.UtcNow.AddMinutes(-2) };
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IIndexingDb>();
            db.IndexRuns.AddRange(recentRun, oldRun);
            return await db.SaveChangesAsync(Ct);
        });
        using var coordinator = Coordinator(env, scheduling: true);
        await coordinator.StartAsync(Ct);
        try
        {
            var scheduled = await WaitForRunAsync(env, "due", r => r.Trigger == IndexTrigger.Schedule && Finished(r), "the scheduled run");
            Assert.Equal(IndexRunStatus.Succeeded, scheduled.Status);
            Assert.Equal("scheduler", scheduled.RequestedBy);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        Assert.Equal(1, (await RunsAsync(env, "due")).Count(r => r.Trigger == IndexTrigger.Schedule));
        Assert.DoesNotContain(await RunsAsync(env, "recent"), r => r.Trigger == IndexTrigger.Schedule);
    }

    [Fact]
    public async Task Watched_folders_trigger_one_debounced_run_for_a_burst_of_changes()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SettingsAsync(env, s => { s.IndexOnStartup = false; s.WatchDebounceSeconds = 1; });
        var folder = await DocsAsync(env, "w");
        await CreateAsync(env, "w", folder, IndexingMode.Watch);
        using var coordinator = Coordinator(env, scheduling: true);
        await coordinator.StartAsync(Ct);
        try
        {
            // Watchers are created by the first scheduler cycle.
            await WaitForAsync(() => Task.FromResult(WatcherCount(coordinator) > 0 ? "ready" : null), "the file watcher");

            for (var i = 0; i < 5; i++) await File.WriteAllTextAsync(Path.Combine(folder, "doc-1.md"), $"# Doc 1\n\nEdit {i}.\n", Ct);
            await File.WriteAllTextAsync(Path.Combine(folder, "new.md"), "# New\n\nAdded.\n", Ct);
            var run = await WaitForRunAsync(env, "w", r => r.Trigger == IndexTrigger.Watch && Finished(r), "the watch-triggered run");
            Assert.Equal(IndexRunStatus.Succeeded, run.Status);
            Assert.Equal("watcher", run.RequestedBy);
            Assert.Equal(3, run.FilesAdded); // first index of the folder: doc-1, doc-2 and the new file

            // Changes to files that are not indexed (other extensions) do not trigger runs. This negative check
            // necessarily waits for longer than the debounce period (1 s).
            await File.WriteAllBytesAsync(Path.Combine(folder, "image.ico"), [1, 2, 3], Ct);
            await Task.Delay(TimeSpan.FromSeconds(2.5), Ct);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        Assert.Single(await RunsAsync(env, "w"), r => r.Trigger == IndexTrigger.Watch);
    }

    /// <summary>
    /// A folder mounted from a Windows host into Docker delivers no change notifications: in watch mode its files are checked periodically and a
    /// change queues the run the notification would have queued. Here the watcher watches another folder, so it never reports the change.
    /// </summary>
    [Fact]
    public async Task Folders_without_change_notifications_are_checked_periodically_in_watch_mode()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SettingsAsync(env, s => { s.IndexOnStartup = false; s.WatchDebounceSeconds = 1; });
        var folder = await DocsAsync(env, "polled");
        await CreateAsync(env, "polled", folder, IndexingMode.Watch);
        var silent = Directory.CreateDirectory(Path.Combine(env.Root, "silent")).FullName;
        using var coordinator = new IndexingCoordinator(env.Services.GetRequiredService<IServiceScopeFactory>(), env.Services.GetRequiredService<IIndexProgressTracker>(),
            new IndexingOptions
            {
                EnableBackgroundScheduling = true, SchedulerInterval = TimeSpan.FromMilliseconds(100), MaxConcurrentRuns = 1,
                PollForChanges = _ => true, WatchPollInterval = TimeSpan.FromMilliseconds(200),
            },
            NullLogger<IndexingCoordinator>.Instance) { CreateWatcher = _ => new FileSystemWatcher(silent) };
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForAsync(() => Task.FromResult(WatcherCount(coordinator) > 0 ? "ready" : null), "the watchers");
            // Several checks record the unchanged folder: no run without a change.
            await Task.Delay(TimeSpan.FromSeconds(1.5), Ct);
            Assert.Empty(await RunsAsync(env, "polled"));

            await File.WriteAllTextAsync(Path.Combine(folder, "doc-1.md"), "# Doc 1\n\nChanged on the host.\n", Ct);
            var run = await WaitForRunAsync(env, "polled", r => r.Trigger == IndexTrigger.Watch && Finished(r), "the run queued by the periodic check");
            Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void The_fingerprint_of_a_folder_changes_with_its_included_files_only()
    {
        var root = Directory.CreateTempSubdirectory("ci-fingerprint-").FullName;
        File.WriteAllText(Path.Combine(root, "a.md"), "# A");
        Directory.CreateDirectory(Path.Combine(root, ".git"));
        var filter = ContextIndex.Modules.Indexing.FileSelection.FileFilter.Create(
            new SourceFolder { Name = "docs", Path = root, Kind = SourceKind.Documentation, GitMode = GitMode.None }, new SystemSettings());
        var first = IndexingCoordinator.Fingerprint(root, filter, Ct);
        File.WriteAllText(Path.Combine(root, ".git", "index"), "git internals");
        Assert.Equal(first, IndexingCoordinator.Fingerprint(root, filter, Ct));
        File.WriteAllText(Path.Combine(root, "b.md"), "# B");
        Assert.NotEqual(first, IndexingCoordinator.Fingerprint(root, filter, Ct));
    }

    private const string InotifyLimit ="The configured user limit (128) on the number of inotify instances has been reached, or the per-process limit on " +
        "the number of open file descriptors has been reached.";

    /// <summary>A watcher whose errors the test raises (a stopped watcher: a removed network share, a lost handle).</summary>
    private sealed class FailingWatcher(string path) : FileSystemWatcher(path)
    {
        public void Fail(Exception error) => OnError(new ErrorEventArgs(error));
    }

    /// <summary>
    /// A folder that cannot be watched (here: the Linux inotify limit) was only logged; it is reported (project page, notification) and the
    /// report is cleared once the folder is watched again, after the next setup of the watchers.
    /// </summary>
    [Fact]
    public async Task A_folder_that_cannot_be_watched_is_reported_until_it_is_watched()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SettingsAsync(env, s => s.IndexOnStartup = false);
        var folder = await DocsAsync(env, "nowatch");
        await CreateAsync(env, "nowatch", folder, IndexingMode.Watch);
        using var coordinator = Coordinator(env, scheduling: true);
        coordinator.CreateWatcher = _ => throw new IOException(InotifyLimit);
        await coordinator.StartAsync(Ct);
        try
        {
            var problem = await WaitForAsync(() => Task.FromResult(coordinator.WatchProblems.SingleOrDefault()), "the watch problem");
            Assert.Equal(("nowatch", "docs"), (problem.ProjectId, problem.Folder));
            Assert.Equal(ServiceMessages.Format(ServiceMessages.WatchLimitReached, "docs"), problem.Message);
            Assert.Equal(problem, Assert.Single(((IIndexingCoordinator)coordinator).WatchProblems));
            Assert.Equal(0, WatcherCount(coordinator));

            // The limit was raised: the next setup of the watchers (after a settings or project change) watches the folder.
            coordinator.CreateWatcher = path => new FileSystemWatcher(path);
            await coordinator.HandleAsync(new SettingsChanged("indexing"), Ct);
            await WaitForAsync(() => Task.FromResult(coordinator.WatchProblems.Count == 0 && WatcherCount(coordinator) > 0 ? "watched" : null), "the folder to be watched");
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        Assert.Equal(ServiceMessages.Format(ServiceMessages.WatchSetupFailed, "docs", "Access denied."),
            IndexingCoordinator.WatchSetupMessage("docs", new UnauthorizedAccessException("Access denied.")));
    }

    [Fact]
    public async Task A_watcher_that_stops_with_an_error_is_reported_and_set_up_again()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SettingsAsync(env, s => s.IndexOnStartup = false);
        var folder = await DocsAsync(env, "stops");
        await CreateAsync(env, "stops", folder, IndexingMode.Watch);
        var created = new System.Collections.Concurrent.ConcurrentQueue<FailingWatcher>();
        // Holds the second setup until the problem was checked (the scheduler runs every 100 ms).
        using var checkedProblem = new ManualResetEventSlim(false);
        using var coordinator = Coordinator(env, scheduling: true);
        coordinator.CreateWatcher = path =>
        {
            if (!created.IsEmpty) checkedProblem.Wait(Generous);
            var watcher = new FailingWatcher(path);
            created.Enqueue(watcher);
            return watcher;
        };
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForAsync(() => Task.FromResult(WatcherCount(coordinator) > 0 ? "ready" : null), "the file watcher");
            var first = Assert.Single(created);

            // A buffer overflow only loses events (a scan catches up): no problem.
            first.Fail(new InternalBufferOverflowException("Too many changes at once in directory."));
            Assert.Empty(coordinator.WatchProblems);

            first.Fail(new IOException("The specified network name is no longer available."));
            var problem = Assert.Single(coordinator.WatchProblems);
            Assert.Equal(ServiceMessages.Format(ServiceMessages.WatchStopped, "docs", "The specified network name is no longer available."), problem.Message);
            checkedProblem.Set();
            // Set up again at the next scheduler cycle, which clears the problem.
            await WaitForAsync(() => Task.FromResult(created.Count >= 2 && coordinator.WatchProblems.Count == 0 ? "again" : null), "the watcher to be set up again");
        }
        finally
        {
            checkedProblem.Set();
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>Number of projects with active file-system watchers (private state; test-only reflection).</summary>
    private static int WatcherCount(IndexingCoordinator coordinator) =>
        ((ICollection)typeof(IndexingCoordinator).GetField("watchers", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(coordinator)!).Count;
}

/// <summary>
/// Automatic indexing on configuration changes: creating a project or changing its folders publishes
/// <c>ProjectChanged</c>, and the coordinator registered in the container queues a run for enabled, non-manual projects.
/// </summary>
public sealed class ProjectChangeIndexingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<List<IndexRun>> RunsAsync(TestEnvironment env, string projectId) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().Where(r => r.ProjectId == projectId).ToListAsync());

    private static async Task<IndexRun> WaitForFinishedRunAsync(TestEnvironment env, string projectId, int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        while (true)
        {
            var finished = (await RunsAsync(env, projectId)).Where(r => r.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running)).OrderBy(r => r.QueuedAt).ToList();
            if (finished.Count >= count) return finished[count - 1];
            try { await Task.Delay(50, timeout.Token); }
            catch (OperationCanceledException) when (!Ct.IsCancellationRequested) { Assert.Fail($"Timed out waiting for run {count} of {projectId}"); }
        }
    }

    private static async Task<string> DocsAsync(TestEnvironment env, string name, string file)
    {
        var folder = Path.Combine(env.Root, "sources", name);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, file), $"# {file}\n\nContent of {file}.\n", Ct);
        return folder;
    }

    /// <summary>Two parallel runs on every database (docs/CONFIGURATION.md, the budget page), unless the budget configures another number.</summary>
    [Fact]
    public async Task The_default_of_parallel_indexing_runs_is_two_on_every_database()
    {
        Assert.Equal(2, IndexingOptions.DefaultMaxConcurrentRuns);
        Assert.Equal(IndexingOptions.DefaultMaxConcurrentRuns, new IndexingOptions().MaxConcurrentRuns);
        await using var env = await TestEnvironment.CreateAsync();
        Assert.Equal(IndexingOptions.DefaultMaxConcurrentRuns, env.Services.GetRequiredService<IndexingOptions>().MaxConcurrentRuns);
        var budgets = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndex.Modules.Monitoring.BudgetService>().GetAsync(Ct));
        var runs = Assert.Single(budgets.Items, i => i.Name == "Concurrent indexing runs");
        Assert.Equal("2", runs.Value);
        Assert.Equal("default (2)", runs.ConfiguredBy);
    }

    [Fact]
    public async Task Creating_a_project_or_changing_its_folders_queues_a_configuration_run()
    {
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.Replace(ServiceDescriptor.Singleton(new IndexingOptions
        {
            EnableBackgroundScheduling = true, SchedulerInterval = TimeSpan.FromHours(1), MaxConcurrentRuns = 1,
        })));
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(Ct);
        settings.IndexOnStartup = false;
        await store.SaveAsync(settings, "test", Ct);
        var coordinator = env.Services.GetRequiredService<IndexingCoordinator>();
        await coordinator.StartAsync(Ct);
        try
        {
            var first = await DocsAsync(env, "auto-a", "first.md");
            await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
            {
                Id = "auto", Name = "auto", IndexingMode = IndexingMode.Watch,
                Folders = [new SourceFolder { Name = "a", Path = first, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            }));
            var created = await WaitForFinishedRunAsync(env, "auto", 1);
            Assert.Equal(IndexTrigger.ConfigurationChange, created.Trigger);
            Assert.Equal("configuration", created.RequestedBy);
            Assert.Equal(IndexRunStatus.Succeeded, created.Status);
            Assert.Equal(1, created.FilesAdded);

            // Adding a folder re-indexes the project.
            var second = await DocsAsync(env, "auto-b", "second.md");
            var project = (await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(TestEnvironment.Admin, "auto")))!;
            project.Folders.Add(new SourceFolder { Name = "b", Path = second, Kind = SourceKind.Documentation, GitMode = GitMode.None });
            await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(TestEnvironment.Admin, project));
            var changed = await WaitForFinishedRunAsync(env, "auto", 2);
            Assert.Equal(IndexTrigger.ConfigurationChange, changed.Trigger);
            Assert.Equal(IndexRunStatus.Succeeded, changed.Status);
            Assert.Equal(1, changed.FilesAdded);
            Assert.Equal(1, changed.FilesUnchanged);

            // Manual and disabled projects are not indexed automatically.
            await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
            {
                Id = "manual", Name = "manual", IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "a", Path = first, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            }));
            await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
            {
                Id = "disabled", Name = "disabled", IndexingMode = IndexingMode.Watch, Enabled = false,
                Folders = [new SourceFolder { Name = "a", Path = first, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            }));
            // Events are handled synchronously while saving: a run would already be queued.
            Assert.Empty(await RunsAsync(env, "manual"));
            Assert.Empty(await RunsAsync(env, "disabled"));
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }
}
