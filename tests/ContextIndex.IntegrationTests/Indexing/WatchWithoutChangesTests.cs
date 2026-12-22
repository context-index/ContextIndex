// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;
using ContextIndex.IntegrationTests.Git;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// Projects in watch mode whose indexed files did not change are not indexed: activity in excluded folders, Git's own files, notifications of
/// folders, files that are not indexed and files rewritten with the same content queue no run (so no run record, audit entry or usage count).
/// A real change still queues exactly one.
/// </summary>
public sealed class WatchWithoutChangesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    /// <summary>Longer than the debounce (1 s) and the check that follows it: what was going to be queued is queued.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(2.5);

    private static IndexingCoordinator Coordinator(TestEnvironment env, int runs = 2) => new(
        env.Services.GetRequiredService<IServiceScopeFactory>(), env.Services.GetRequiredService<IIndexProgressTracker>(),
        new IndexingOptions { EnableBackgroundScheduling = true, SchedulerInterval = TimeSpan.FromMilliseconds(100), MaxConcurrentRuns = runs },
        NullLogger<IndexingCoordinator>.Instance);

    private static async Task<TestEnvironment> EnvironmentAsync(Action<IServiceCollection>? configure = null)
    {
        var env = await TestEnvironment.CreateAsync(configureServices: configure);
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(Ct);
        settings.IndexOnStartup = false;
        settings.WatchDebounceSeconds = 1;
        await store.SaveAsync(settings, "test", Ct);
        return env;
    }

    private static string Write(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static string Source(TestEnvironment env, string id)
    {
        var root = Path.Combine(env.Root, "sources", id);
        Write(root, "docs/a.md", "# A\n\nFirst document.\n");
        Write(root, "docs/b.md", "# B\n\nSecond document.\n");
        Write(root, "LICENSE", "A file without an extension that is not indexed.");
        Write(root, "bin/Debug/app.txt", "build output");
        Write(root, "obj/project.txt", "build output");
        Write(root, "node_modules/pkg/index.txt", "a package");
        Write(root, "nested/repo/.git/HEAD", "ref: refs/heads/main");
        Write(root, "nested/repo/.git/index", "index");
        return root;
    }

    /// <summary>Creates a project in watch mode.</summary>
    private static async Task CreateAsync(TestEnvironment env, string id, string folder, GitMode git = GitMode.None)
    {
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Watch,
            Folders = [new SourceFolder { Name = "source", Path = folder, Kind = SourceKind.Mixed, GitMode = git }],
        }));
    }

    private static async Task IndexAsync(TestEnvironment env, IndexingCoordinator coordinator, params string[] projects)
    {
        foreach (var id in projects) await coordinator.EnqueueAsync(id, IndexTrigger.Manual, false, "test", Ct);
        await WaitForAsync(async () => (await RunsAsync(env)).Count(r => r.Trigger == IndexTrigger.Manual && Finished(r)) == projects.Length, "the first index of every project");
        Assert.All((await RunsAsync(env)).Where(r => r.Trigger == IndexTrigger.Manual), r => Assert.Equal(IndexRunStatus.Succeeded, r.Status));
    }

    private static Task<List<IndexRun>> RunsAsync(TestEnvironment env) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().ToListAsync());

    /// <summary>The watch runs as text, so a failure names the projects and what the runs found.</summary>
    private static async Task<List<string>> WatchRunsAsync(TestEnvironment env) =>
        [.. (await RunsAsync(env)).Where(r => r.Trigger == IndexTrigger.Watch)
            .Select(r => $"{r.ProjectId}: +{r.FilesAdded} ~{r.FilesChanged} -{r.FilesDeleted} ={r.FilesUnchanged}").Order(StringComparer.Ordinal)];

    private static async Task AssertNoWatchRunAsync(TestEnvironment env)
    {
        var runs = await WatchRunsAsync(env);
        Assert.True(runs.Count == 0, $"{runs.Count} watch runs without a change:\n{string.Join('\n', runs)}");
    }

    private static bool Finished(IndexRun r) => r.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running or IndexRunStatus.Paused);

    private static async Task WaitForAsync(Func<Task<bool>> probe, string what)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        while (!await probe())
        {
            try { await Task.Delay(50, timeout.Token); }
            catch (OperationCanceledException) when (!Ct.IsCancellationRequested) { Assert.Fail("Timed out waiting for " + what); }
        }
    }

    private static Task WaitForWatchersAsync(IndexingCoordinator coordinator, int count) => WaitForAsync(() => Task.FromResult(
        ((ICollection)typeof(IndexingCoordinator).GetField("watchers", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(coordinator)!).Count == count), "the watchers");

    /// <summary>A watcher that reports only what the test raises (never a notification of the operating system).</summary>
    private sealed class ScriptedWatcher(string silent, string root) : FileSystemWatcher(silent)
    {
        public void Raise(WatcherChangeTypes change, string relative)
        {
            var args = new FileSystemEventArgs(change, root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
            if (change == WatcherChangeTypes.Changed) OnChanged(args);
            else if (change == WatcherChangeTypes.Created) OnCreated(args);
            else OnDeleted(args);
        }

        public void RaiseRenamed(string from, string to) => OnRenamed(new RenamedEventArgs(WatcherChangeTypes.Renamed, root,
            to.Replace('/', System.IO.Path.DirectorySeparatorChar), from.Replace('/', System.IO.Path.DirectorySeparatorChar)));

        public void Overflow() => OnError(new ErrorEventArgs(new InternalBufferOverflowException("Too many changes at once in directory.")));
    }

    /// <summary>One project per kind of notification, so a failure names the notifications that index a project without a change.</summary>
    [Fact]
    public async Task Notifications_without_a_change_of_an_indexed_file_queue_no_run()
    {
        await using var env = await EnvironmentAsync();
        var cases = new Dictionary<string, Action<ScriptedWatcher>>
        {
            ["excluded-folder-changed"] = w => w.Raise(WatcherChangeTypes.Changed, "obj"),
            ["excluded-subfolder-changed"] = w => w.Raise(WatcherChangeTypes.Changed, "bin/Debug"),
            ["package-folder-changed"] = w => w.Raise(WatcherChangeTypes.Changed, "node_modules/pkg"),
            ["excluded-folder-deleted"] = w => w.Raise(WatcherChangeTypes.Deleted, "obj/Release"),
            ["included-folder-changed"] = w => w.Raise(WatcherChangeTypes.Changed, "docs"),
            ["nested-git-index-replaced"] = w => w.RaiseRenamed("nested/repo/.git/index.lock", "nested/repo/.git/index"),
            ["nested-git-head-changed"] = w => w.Raise(WatcherChangeTypes.Changed, "nested/repo/.git/HEAD"),
            ["file-without-extension-changed"] = w => w.Raise(WatcherChangeTypes.Changed, "LICENSE"),
            ["root-folder-changed"] = w => w.Raise(WatcherChangeTypes.Changed, "."),
            ["indexed-file-reported-unchanged"] = w => w.Raise(WatcherChangeTypes.Changed, "docs/a.md"),
            ["buffer-overflow-without-change"] = w => w.Overflow(),
        };
        foreach (var id in cases.Keys) await CreateAsync(env, id, Source(env, id));
        var silent = Directory.CreateDirectory(Path.Combine(env.Root, "silent")).FullName;
        var created = new ConcurrentDictionary<string, ScriptedWatcher>(StringComparer.Ordinal);
        using var coordinator = Coordinator(env);
        coordinator.CreateWatcher = path => created[Path.GetFileName(path)] = new ScriptedWatcher(silent, path);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForWatchersAsync(coordinator, cases.Count);
            await IndexAsync(env, coordinator, [.. cases.Keys]);
            foreach (var (id, raise) in cases) raise(created[id]);
            // The overflow waits 5 s before it looks for what it missed.
            await Task.Delay(TimeSpan.FromSeconds(5) + Settle, Ct);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        await AssertNoWatchRunAsync(env);
    }

    /// <summary>
    /// The reported case: 20 watched projects in which programs build, run Git, list folders and rewrite files with the same content. No indexed
    /// file changes, so nothing is indexed; then one project changes and only that one is indexed, once.
    /// </summary>
    [Fact]
    public async Task Twenty_watched_projects_without_new_content_are_not_indexed()
    {
        const int projects = 20, rounds = 3;
        await using var env = await EnvironmentAsync();
        var ids = Enumerable.Range(1, projects).Select(i => $"p{i:00}").ToArray();
        foreach (var id in ids) await CreateAsync(env, id, Source(env, id));
        var counters = env.Services.GetRequiredService<FeatureUsageCounters>();
        using var coordinator = Coordinator(env);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForWatchersAsync(coordinator, projects);
            await IndexAsync(env, coordinator, ids);
            // Queued and finished, once per project; the end of a run is audited just after its state is stored.
            const int audited = 2 * projects;
            await WaitForAsync(async () => await AuditedRunsAsync(env) >= audited, "the audit entries of the first index");
            for (var round = 1; round <= rounds; round++)
            {
                foreach (var id in ids)
                {
                    var root = Path.Combine(env.Root, "sources", id);
                    Write(root, $"obj/round{round}.txt", "build output " + round);
                    Write(root, "bin/Debug/app.txt", "build output " + round);
                    Write(root, "nested/repo/.git/index.lock", "index " + round);
                    File.Move(Path.Combine(root, "nested", "repo", ".git", "index.lock"), Path.Combine(root, "nested", "repo", ".git", "index"), overwrite: true);
                    Write(root, "docs/~a.tmp", "an editor's temporary file");
                    File.Delete(Path.Combine(root, "docs", "~a.tmp"));
                    Write(root, "docs/b.md", "# B\n\nSecond document.\n");
                    foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) _ = await File.ReadAllBytesAsync(file, Ct);
                }
                await Task.Delay(Settle, Ct);
            }
            await AssertNoWatchRunAsync(env);
            Assert.Equal(audited, await AuditedRunsAsync(env));
            Assert.DoesNotContain(FeatureUsageKeys.IndexRun(IndexTrigger.Watch), counters.Snapshot().Keys);

            Write(Path.Combine(env.Root, "sources", "p07"), "docs/b.md", "# B\n\nSecond document, edited.\n");
            await WaitForAsync(async () => (await RunsAsync(env)).Any(r => r.Trigger == IndexTrigger.Watch && Finished(r)), "the run of the changed project");
            await Task.Delay(Settle, Ct);
            Assert.Equal(["p07: +0 ~1 -0 =1"], await WatchRunsAsync(env));
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    private static Task<int> AuditedRunsAsync(TestEnvironment env) => env.WithScopeAsync(sp =>
        sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().CountAsync(a => a.Action.StartsWith("indexing.")));

    /// <summary>A Git working tree: a checkout that writes the same content again and files that <c>.gitignore</c> excludes are no change.</summary>
    [Fact]
    public async Task A_git_working_tree_is_indexed_for_changes_only()
    {
        Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");
        await using var env = await EnvironmentAsync();
        var root = Path.Combine(env.Root, "sources", "tree");
        GitFixture.Write(root, ".gitignore", "generated/\n");
        GitFixture.Write(root, "docs/a.md", "# A\n\nTracked.\n");
        GitFixture.Run(root, "init", "-q");
        GitFixture.Run(root, "add", "-A");
        GitFixture.Run(root, "commit", "-q", "-m", "initial");
        await CreateAsync(env, "tree", root, GitMode.Auto);
        using var coordinator = Coordinator(env);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForWatchersAsync(coordinator, 1);
            await IndexAsync(env, coordinator, "tree");
            GitFixture.Write(root, "generated/report.md", "# Report\n\nIgnored by Git.\n");
            GitFixture.Write(root, "docs/a.md", "# A\n\nTracked.\n");
            await Task.Delay(Settle, Ct);
            await AssertNoWatchRunAsync(env);

            GitFixture.Write(root, "docs/new.md", "# New\n\nUntracked.\n");
            await WaitForAsync(async () => (await RunsAsync(env)).Any(r => r.Trigger == IndexTrigger.Watch && Finished(r)), "the run of the new file");
            await Task.Delay(Settle, Ct);
            Assert.Equal(["tree: +1 ~0 -0 =1"], await WatchRunsAsync(env));
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>Files a run cannot index (binary content, over the size limit) stay different from the index: they are not a change either.</summary>
    [Fact]
    public async Task Files_a_run_left_out_are_not_a_change()
    {
        await using var env = await EnvironmentAsync();
        var root = Source(env, "left-out");
        await File.WriteAllBytesAsync(Path.Combine(root, "docs", "binary.md"), [0, 1, 2, 0, 3, 0, 255, 0], Ct);
        await CreateAsync(env, "left-out", root);
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().SetFileSizeLimitAsync(TestEnvironment.Admin, "left-out", null, 1, Ct));
        Write(root, "docs/large.md", new string('x', 5000));
        using var coordinator = Coordinator(env);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForWatchersAsync(coordinator, 1);
            await IndexAsync(env, coordinator, "left-out");
            Write(root, "docs/b.md", "# B\n\nSecond document.\n");
            await Task.Delay(Settle, Ct);
            await AssertNoWatchRunAsync(env);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>Changes that arrive as a notification of a folder only: a folder with documents moved into, inside and out of the watched folder.</summary>
    [Fact]
    public async Task Moved_and_deleted_folders_and_files_are_changes()
    {
        await using var env = await EnvironmentAsync();
        var root = Source(env, "moves");
        var outside = Path.Combine(env.Root, "outside");
        Write(outside, "c.md", "# C\n\nThird document.\n");
        await CreateAsync(env, "moves", root);
        using var coordinator = Coordinator(env);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForWatchersAsync(coordinator, 1);
            await IndexAsync(env, coordinator, "moves");
            var expected = 0;
            async Task RunFollowsAsync(string what)
            {
                expected++;
                await WaitForAsync(async () => (await RunsAsync(env)).Count(r => r.Trigger == IndexTrigger.Watch && Finished(r)) >= expected, what);
            }
            Directory.Move(outside, Path.Combine(root, "added"));
            await RunFollowsAsync("the run after a folder was moved in");
            Directory.Move(Path.Combine(root, "added"), Path.Combine(root, "renamed"));
            await RunFollowsAsync("the run after a folder was renamed");
            Directory.Move(Path.Combine(root, "renamed"), outside);
            await RunFollowsAsync("the run after a folder was moved out");
            File.Delete(Path.Combine(root, "docs", "a.md"));
            await RunFollowsAsync("the run after a file was deleted");
            await Task.Delay(Settle, Ct);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        var runs = (await RunsAsync(env)).Where(r => r.Trigger == IndexTrigger.Watch).OrderBy(r => r.QueuedAt)
            .Select(r => (r.FilesAdded, r.FilesRenamed, r.FilesDeleted, r.FilesChanged)).ToList();
        Assert.Equal([(1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 1, 0), (0, 0, 1, 0)], runs);
    }

    /// <summary>Holds a run at the files named <c>slow-*</c> until the test releases it.</summary>
    private sealed class GateAnalyzer : IContentAnalyzer
    {
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Id => "test-gate";
        public string DisplayName => "Gate test analyzer";
        public string Version => "1";
        public int Priority => -100;
        public Task Started => started.Task;
        public void Release() => released.TrySetResult();
        public bool CanAnalyze(SourceFileDescriptor file) => file.FileName.StartsWith("slow-", StringComparison.Ordinal);

        public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
        {
            started.TrySetResult();
            await released.Task.WaitAsync(cancellationToken);
            return new DocumentAnalysis();
        }
    }

    /// <summary>A change made while a run works is not lost: it is compared with what the run stored when it has ended.</summary>
    [Fact]
    public async Task A_change_during_a_run_is_indexed_after_it()
    {
        var gate = new GateAnalyzer();
        await using var env = await EnvironmentAsync(s => s.AddSingleton<IContentAnalyzer>(gate));
        var root = Source(env, "busy");
        await CreateAsync(env, "busy", root);
        using var coordinator = Coordinator(env);
        await coordinator.StartAsync(Ct);
        try
        {
            await WaitForWatchersAsync(coordinator, 1);
            await IndexAsync(env, coordinator, "busy");
            Write(root, "docs/slow-1.md", "# Slow\n\nHeld by the test.\n");
            await gate.Started.WaitAsync(TimeSpan.FromSeconds(90), Ct);
            Write(root, "docs/late.md", "# Late\n\nWritten while the run works.\n");
            await Task.Delay(Settle, Ct);
            gate.Release();
            await WaitForAsync(async () => (await RunsAsync(env)).Count(r => r.Trigger == IndexTrigger.Watch && Finished(r)) >= 2, "the run after the running one");
            await Task.Delay(Settle, Ct);
            Assert.Equal(["busy: +1 ~0 -0 =2", "busy: +1 ~0 -0 =3"], await WatchRunsAsync(env));
        }
        finally
        {
            gate.Release();
            await coordinator.StopAsync(CancellationToken.None);
        }
    }
}
