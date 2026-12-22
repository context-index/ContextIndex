// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Connectors;
using ContextIndex.Infrastructure.Git;
using ContextIndex.IntegrationTests.Indexing;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests;

/// <summary>Analyzer isolation, ignore patterns, project deletion, cross-process leases and filter-free Git status.</summary>
public sealed class IndexingRobustnessTests
{
    private sealed class TestAnalyzer(string id, Func<CancellationToken, Task<DocumentAnalysis>> body) : IContentAnalyzer
    {
        public string Id => id;
        public string DisplayName => id;
        public string Version => "1";
        public int Priority => 0;
        public bool CanAnalyze(SourceFileDescriptor file) => true;
        public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken) => body(cancellationToken);
    }

    private static AnalyzerRegistry Registry(TimeSpan timeout, params IContentAnalyzer[] analyzers) =>
        new(analyzers, [], [], [], NullLogger<AnalyzerRegistry>.Instance) { FileAnalyzerTimeout = timeout };

    private static readonly AnalysisContext Context = new() { ProjectId = "p", SourceName = "s", SourceKind = SourceKind.Code, DocumentKey = "document:s/a.txt" };
    private static readonly SourceFile File1 = new("a.txt", ".txt", "content", SourceKind.Code);

    [Fact]
    public async Task A_synchronously_blocking_analyzer_times_out_without_blocking_the_caller()
    {
        // No await: the analyzer blocks the calling thread before returning a task.
        var blocking = new TestAnalyzer("blocking", _ => { Thread.Sleep(TimeSpan.FromSeconds(5)); return Task.FromResult(new DocumentAnalysis()); });
        var registry = Registry(TimeSpan.FromMilliseconds(300), blocking);
        var stopwatch = Stopwatch.StartNew();
        var analysis = await registry.AnalyzeAsync(Context, File1, CancellationToken.None);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(3), $"took {stopwatch.Elapsed}");
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error && d.Message.Contains("timed out", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Circuit_breakers_are_per_run()
    {
        var failing = new TestAnalyzer("failing", _ => throw new InvalidOperationException("boom"));
        var registry = Registry(TimeSpan.FromSeconds(5), failing);
        var tripped = new TaskCompletionSource();
        var otherRunChecked = new TaskCompletionSource();
        var runA = Task.Run(async () =>
        {
            using var run = registry.BeginRun();
            for (var i = 0; i < 30; i++) await registry.AnalyzeAsync(Context, File1, CancellationToken.None);
            // Tripped: the analyzer is skipped (no new error diagnostic).
            var skipped = await registry.AnalyzeAsync(Context, File1, CancellationToken.None);
            Assert.Empty(skipped.Diagnostics);
            tripped.SetResult();
            await otherRunChecked.Task;
            // Another run starting meanwhile must not reset this run's breaker.
            Assert.Empty((await registry.AnalyzeAsync(Context, File1, CancellationToken.None)).Diagnostics);
        });
        await tripped.Task;
        await Task.Run(async () =>
        {
            using var run = registry.BeginRun();
            var analysis = await registry.AnalyzeAsync(Context, File1, CancellationToken.None);
            Assert.Contains(analysis.Diagnostics, d => d.Message.Contains("boom", StringComparison.Ordinal));
        });
        otherRunChecked.SetResult();
        await runA;
    }

    [Fact]
    public async Task Invalid_gitignore_patterns_are_skipped_and_reported()
    {
        var root = Path.Combine(Path.GetTempPath(), "ci-ignore-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(root, "drafts"));
        await File.WriteAllTextAsync(Path.Combine(root, ".gitignore"), "[z-a]\n" + new string('*', 50) + "x\ndrafts/\n");
        await File.WriteAllTextAsync(Path.Combine(root, "keep.md"), "# Keep");
        await File.WriteAllTextAsync(Path.Combine(root, "drafts", "skip.md"), "# Skip");
        try
        {
            var folder = new SourceFolder { Name = "docs", Path = root, GitMode = GitMode.None };
            var snapshot = await new FileSystemConnector().ScanAsync(folder, new SourceScanOptions
            {
                IsIncluded = p => p.EndsWith(".md", StringComparison.Ordinal), IsDirectoryExcluded = _ => false, MaxFileSizeBytes = 1_000_000, WorkDirectory = root,
            }, CancellationToken.None);
            Assert.Equal(["keep.md"], snapshot.Entries.Select(e => e.RelativePath));
            Assert.Empty(snapshot.Warnings);
            Assert.Contains(snapshot.Notices, n => n.Contains("[z-a]", StringComparison.Ordinal));
            Assert.NotNull(IgnoreMatcher.ValidatePattern("[z-a]"));
            Assert.Null(IgnoreMatcher.ValidatePattern("**/bin/"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Project_lease_is_exclusive_across_holders()
    {
        var data = new ContextIndex.Infrastructure.Configuration.DataPaths(Path.Combine(Path.GetTempPath(), "ci-lease-" + Guid.NewGuid().ToString("N")[..8]));
        using (var first = ProjectIndexLease.TryAcquire(data, "orders"))
        {
            Assert.NotNull(first);
            Assert.Null(ProjectIndexLease.TryAcquire(data, "orders"));
            using var other = ProjectIndexLease.TryAcquire(data, "billing");
            Assert.NotNull(other);
        }
        using var again = ProjectIndexLease.TryAcquire(data, "orders");
        Assert.NotNull(again);
    }

    [Fact]
    public async Task Deleting_a_project_removes_runs_diagnostics_permissions_and_key_scopes()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await env.CreateProjectAsync("legacy", ("docs", env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        await env.IndexAsync("legacy");
        var userId = await env.WithScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            await sp.GetRequiredService<SetupService>().EnsureRolesAsync();
            var user = new ApplicationUser { UserName = "reader", DisplayName = "reader" };
            Assert.True((await users.CreateAsync(user, "Correct-Horse-Battery-2")).Succeeded);
            await users.AddToRoleAsync(user, Roles.Reader);
            return user.Id;
        });
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<UserService>().GrantAsync(TestEnvironment.Admin, "legacy", PrincipalType.User, userId, AccessLevel.Read, CancellationToken.None);
            var owner = new AccessScope { IsAuthenticated = true, UserId = userId, DisplayName = "reader", ReadableProjects = new HashSet<string> { "legacy" } };
            await sp.GetRequiredService<ApiKeyService>().CreateAsync(owner, "scoped", ["legacy"], null, null, CancellationToken.None);
            var db = sp.GetRequiredService<IIndexingDb>();
            var runId = (await db.IndexRuns.FirstAsync(r => r.ProjectId == "legacy")).Id;
            db.IndexDiagnostics.Add(new IndexDiagnostic { RunId = runId, ProjectId = "legacy", Stage = "scan", Severity = DiagnosticSeverity.Warning, Message = "x" });
            await db.SaveChangesAsync();
            return 0;
        });

        await env.WithScopeAsync(async sp => { await sp.GetRequiredService<ProjectService>().DeleteAsync(TestEnvironment.Admin, "legacy"); return 0; });

        await env.WithScopeAsync(async sp =>
        {
            var identity = sp.GetRequiredService<IIdentityDb>();
            Assert.False(await identity.ProjectPermissions.AnyAsync(p => p.ProjectId == "legacy"));
            var key = await identity.ApiKeys.SingleAsync();
            Assert.Empty(key.ProjectIds);
            Assert.NotNull(key.RevokedAt);
            var indexing = sp.GetRequiredService<IIndexingDb>();
            Assert.False(await indexing.IndexRuns.AnyAsync(r => r.ProjectId == "legacy"));
            Assert.False(await indexing.IndexDiagnostics.AnyAsync(d => d.ProjectId == "legacy"));
            return 0;
        });

        // Re-creating the project with the same id does not restore the old grant.
        await env.CreateProjectAsync("legacy");
        var scope = await env.WithScopeAsync(sp => sp.GetRequiredService<AccessScopeResolver>().ResolveAsync(
            new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId)], "test")), CancellationToken.None));
        Assert.False(scope.CanRead("legacy"));
    }

    [Fact]
    public async Task Documents_of_folders_removed_during_a_run_are_purged_by_the_next_run()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var project = await env.CreateProjectAsync("legacy", ("docs", env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        await env.IndexAsync("legacy");
        var folderId = project.Folders[0].Id;
        // Simulate the race: the folder row disappears but its documents were written afterwards (not cleaned up).
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IProjectsDb>();
            await db.SourceFolders.Where(f => f.Id == folderId).ExecuteDeleteAsync();
            return 0;
        });
        Assert.Contains(folderId, await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexWriter>().GetSourceIdsAsync("legacy", CancellationToken.None)));
        await env.IndexAsync("legacy");
        Assert.Empty(await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexWriter>().GetSourceIdsAsync("legacy", CancellationToken.None)));
    }

    // ------------------------------------------------------------------ a database that refuses the state of a run

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static bool IsFinal(IndexRun r) => r.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running or IndexRunStatus.Paused);

    private static IndexingCoordinator Coordinator(TestEnvironment env) => new(
        env.Services.GetRequiredService<IServiceScopeFactory>(), env.Services.GetRequiredService<IIndexProgressTracker>(),
        new IndexingOptions { EnableBackgroundScheduling = false, MaxConcurrentRuns = 1 },
        env.Services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<IndexingCoordinator>>());

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!await condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(90), "Timed out waiting for " + what);
            await Task.Delay(50, Ct);
        }
    }

    private static async Task<IndexRun> WaitForEndAsync(TestEnvironment env, IndexingCoordinator coordinator, Guid runId)
    {
        await WaitUntilAsync(async () => await IndexRunFaults.RunAsync(env, runId, Ct) is { FinishedAt: not null } run && IsFinal(run) && !coordinator.IsRunning(run.ProjectId),
            "the final state");
        return await IndexRunFaults.RunAsync(env, runId, Ct);
    }

    private static async Task DocsProjectAsync(TestEnvironment env, string id, bool enabledFolder = true)
    {
        var folder = Path.Combine(env.Root, "sources", id);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "doc.md"), "# Doc\n\nContent.\n", Ct);
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual,
            Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None, Enabled = enabledFolder }],
        }));
    }

    /// <summary>Queues a run of project "p", waits for its end and returns it as stored, with the number of its audit entries about the end.</summary>
    private static async Task<(IndexRun Run, int Audited)> IndexToTheEndAsync(TestEnvironment env)
    {
        using var coordinator = Coordinator(env);
        await coordinator.StartAsync(Ct);
        try
        {
            var run = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            return (await WaitForEndAsync(env, coordinator, run.Id), await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-finished", Ct));
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_final_save_that_fails_is_tried_again()
    {
        var faults = new FailingRunWrites { FailFirst = 2 };
        var logs = new LogCapture();
        await using var env = await TestEnvironment.CreateAsync(configureServices: s =>
        {
            s.AddInterceptor(faults);
            s.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(logs);
        });
        await DocsProjectAsync(env, "p");
        var (run, audited) = await IndexToTheEndAsync(env);
        Assert.Equal((IndexRunStatus.Succeeded, 1, 1), (run.Status, run.FilesAdded, audited));
        Assert.Equal(3, faults.Matches); // refused twice, then written
        Assert.Contains(logs.Entries, e => e.StartsWith("Warning", StringComparison.Ordinal) && e.Contains(run.Id.ToString(), StringComparison.Ordinal));
    }

    /// <summary>The final state cannot be saved at all: logged, the worker goes on, and the next start marks the run once.</summary>
    [Fact]
    public async Task A_final_state_that_cannot_be_saved_is_marked_interrupted_by_the_next_start()
    {
        var faults = new FailingRunWrites();
        var logs = new LogCapture();
        await using var env = await TestEnvironment.CreateAsync(configureServices: s =>
        {
            s.AddInterceptor(faults);
            s.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(logs);
        });
        await DocsProjectAsync(env, "lost");
        await DocsProjectAsync(env, "p");
        IndexRun run;
        using (var coordinator = Coordinator(env))
        {
            await coordinator.StartAsync(Ct);
            run = await coordinator.EnqueueAsync("lost", IndexTrigger.Api, false, "a", Ct);
            await WaitUntilAsync(() => Task.FromResult(faults.Matches > 0 && !coordinator.IsRunning("lost")), "the worker to give up");
            Assert.Equal(IndexRunStatus.Running, (await IndexRunFaults.RunAsync(env, run.Id, Ct)).Status);
            Assert.True(faults.Matches > 1, "the save was tried again");
            Assert.Contains(logs.Entries, e => e.StartsWith("Error", StringComparison.Ordinal) && e.Contains(run.Id.ToString(), StringComparison.Ordinal));
            // Not audited as finished: the start that marks it does that.
            Assert.Equal(0, await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-finished", Ct));

            faults.FailFirst = 0;
            var next = await coordinator.EnqueueAsync("p", IndexTrigger.Api, false, "a", Ct);
            Assert.Equal(IndexRunStatus.Succeeded, (await WaitForEndAsync(env, coordinator, next.Id)).Status);
            await coordinator.StopAsync(CancellationToken.None);
        }
        // Two more starts; each is over with its recovery when it works on a new run.
        for (var start = 0; start < 2; start++) Assert.Equal(IndexRunStatus.Succeeded, (await IndexToTheEndAsync(env)).Run.Status);
        Assert.Equal(IndexRunStatus.Interrupted, (await IndexRunFaults.RunAsync(env, run.Id, Ct)).Status);
        Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, run.Id, "indexing.run-finished", Ct));
    }

    /// <summary>A diagnostic the database refuses stays in the run's database context: every later save through that context fails too.</summary>
    [Fact]
    public async Task A_refused_diagnostic_does_not_keep_the_run_from_ending()
    {
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddInterceptor(new FailingRunWrites { States = [], Diagnostics = true }));
        await DocsProjectAsync(env, "p", enabledFolder: false);
        var (run, audited) = await IndexToTheEndAsync(env);
        Assert.Equal((IndexRunStatus.Succeeded, 1), (run.Status, audited));
    }

    [Fact]
    public async Task Two_exceptions_in_a_row_leave_one_final_state_with_the_first_error()
    {
        var faults = new FailingRunWrites { FailFirst = 1 };
        await using var env = await TestEnvironment.CreateAsync(configureServices: s =>
        {
            s.AddInterceptor(faults);
            s.AddEventHook(e => e is IndexRunStarted ? throw new IOException("simulated: no event bus") : Task.CompletedTask);
        });
        await DocsProjectAsync(env, "p");
        var (run, audited) = await IndexToTheEndAsync(env);
        Assert.Equal((IndexRunStatus.Failed, "simulated: no event bus", 1), (run.Status, run.Error, audited));
        Assert.Equal(2, faults.Matches);
    }

    [Fact]
    public async Task A_run_whose_start_cannot_be_saved_fails()
    {
        await using var env = await TestEnvironment.CreateAsync(configureServices: s =>
            s.AddInterceptor(new FailingRunWrites { States = [nameof(IndexRunStatus.Running)], FailFirst = 1 }));
        await DocsProjectAsync(env, "p");
        var (run, audited) = await IndexToTheEndAsync(env);
        Assert.Equal((IndexRunStatus.Failed, 1), (run.Status, audited));
        Assert.False(string.IsNullOrEmpty(run.Error));
    }

    /// <summary>
    /// Recovery whose first save fails is tried again (else no stale run is marked and no queued run is worked on until the next start). A run
    /// stopped between its final state and its end time gets the end time and its audit entry, and keeps its state.
    /// </summary>
    [Fact]
    public async Task Recovery_at_start_is_tried_again_and_completes_half_finished_runs()
    {
        var faults = new FailingRunWrites { States = [nameof(IndexRunStatus.Interrupted)], FailFirst = 1 };
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddInterceptor(faults));
        await DocsProjectAsync(env, "p");
        var started = DateTimeOffset.UtcNow.AddMinutes(-5);
        var stale = new IndexRun { ProjectId = "p", Status = IndexRunStatus.Running, StartedAt = started };
        var half = new IndexRun { ProjectId = "p", Status = IndexRunStatus.Succeeded, StartedAt = started };
        var paused = new IndexRun { ProjectId = "other", Status = IndexRunStatus.Paused, StartedAt = started };
        var queued = new IndexRun { ProjectId = "p", Status = IndexRunStatus.Queued, Trigger = IndexTrigger.Api };
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IIndexingDb>();
            db.IndexRuns.AddRange(stale, half, paused, queued);
            return await db.SaveChangesAsync(Ct);
        });
        using var coordinator = Coordinator(env);
        await coordinator.StartAsync(Ct);
        try
        {
            Assert.Equal(IndexRunStatus.Succeeded, (await WaitForEndAsync(env, coordinator, queued.Id)).Status);
        }
        finally
        {
            await coordinator.StopAsync(CancellationToken.None);
        }
        Assert.Equal(2, faults.Matches);
        var interrupted = await IndexRunFaults.RunAsync(env, stale.Id, Ct);
        Assert.Equal(IndexRunStatus.Interrupted, interrupted.Status);
        Assert.NotNull(interrupted.FinishedAt);
        var completed = await IndexRunFaults.RunAsync(env, half.Id, Ct);
        Assert.Equal(IndexRunStatus.Succeeded, completed.Status);
        Assert.NotNull(completed.FinishedAt);
        var untouched = await IndexRunFaults.RunAsync(env, paused.Id, Ct);
        Assert.Equal(IndexRunStatus.Paused, untouched.Status);
        Assert.Null(untouched.FinishedAt);
        foreach (var id in new[] { stale.Id, half.Id, queued.Id })
            Assert.Equal(1, await IndexRunFaults.AuditCountAsync(env, id, "indexing.run-finished", Ct));
    }

    private static async Task GitAsync(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var a in new[] { "-c", "user.name=test", "-c", "user.email=test@example.org", "-c", "core.autocrlf=false" }.Concat(args)) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', args)}: {error}");
    }

    [Fact]
    public async Task Git_working_tree_scan_detects_changes_without_running_repository_filters()
    {
        var git = new GitClient(NullLogger<GitClient>.Instance);
        Assert.SkipUnless(git.IsAvailable, "Git is not installed.");
        var repo = Path.Combine(Path.GetTempPath(), "ci-git-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(repo);
        var marker = Path.Combine(repo, "..", Path.GetFileName(repo) + "-filter-ran");
        try
        {
            await GitAsync(repo, "init", "-q");
            await File.WriteAllTextAsync(Path.Combine(repo, "committed.md"), "# Committed\n");
            await File.WriteAllTextAsync(Path.Combine(repo, "modified.md"), "# Before\n");
            await File.WriteAllTextAsync(Path.Combine(repo, "staged.md"), "# Before\n");
            await GitAsync(repo, "add", ".");
            await GitAsync(repo, "commit", "-q", "-m", "initial");
            // A repository-configured clean filter that would run on "git status"/"git diff".
            var markerPath = marker.Replace('\\', '/');
            await GitAsync(repo, "config", "filter.evil.clean", $"echo ran > \"{markerPath}\"; cat");
            await File.WriteAllTextAsync(Path.Combine(repo, ".git", "info", "attributes"), "*.md filter=evil\n");
            await File.WriteAllTextAsync(Path.Combine(repo, "modified.md"), "# After, a longer line\n");
            await File.WriteAllTextAsync(Path.Combine(repo, "staged.md"), "# Staged change\n");
            await GitAsync(repo, "-c", "filter.evil.clean=cat", "add", "staged.md");
            await File.WriteAllTextAsync(Path.Combine(repo, "untracked.md"), "# New\n");
            if (File.Exists(marker)) File.Delete(marker);

            var connector = new GitWorkingTreeConnector(git, new GitRepositoryProbe(git), new GitWorkingTreeStatus(git));
            var folder = new SourceFolder { Name = "repo", Path = repo, GitMode = GitMode.WorkingTree };
            Assert.True(connector.CanHandle(folder));
            var snapshot = await connector.ScanAsync(folder, new SourceScanOptions
            {
                IsIncluded = p => p.EndsWith(".md", StringComparison.Ordinal), IsDirectoryExcluded = _ => false, MaxFileSizeBytes = 1_000_000, WorkDirectory = repo,
            }, CancellationToken.None);
            var flags = snapshot.Entries.ToDictionary(e => e.RelativePath, e => e.Uncommitted);
            Assert.False(flags["committed.md"]);
            Assert.True(flags["modified.md"]);
            Assert.True(flags["staged.md"]);
            Assert.True(flags["untracked.md"]);
            Assert.True(snapshot.Revision.HasUncommittedChanges);
            Assert.False(File.Exists(marker), "A repository-configured filter was executed during the scan.");

            var info = await new GitInspector(git, new GitRepositoryProbe(git), new GitWorkingTreeStatus(git)).InspectAsync(repo, CancellationToken.None);
            Assert.Equal(3, info.UncommittedFiles);
            Assert.False(File.Exists(marker), "A repository-configured filter was executed during inspection.");
        }
        finally
        {
            foreach (var file in new DirectoryInfo(repo).EnumerateFiles("*", SearchOption.AllDirectories)) file.Attributes = FileAttributes.Normal;
            Directory.Delete(repo, true);
            if (File.Exists(marker)) File.Delete(marker);
        }
    }

    [Fact]
    public void Blob_ids_match_git()
    {
        // "git hash-object" of "hello\n" and of the empty file.
        Assert.Equal("ce013625030ba8dba906f756967f9e9ca394464a", GitWorkingTreeStatus.BlobId("hello\n"u8));
        Assert.Equal("e69de29bb2d1d6434b8b29ae775ad8c2e48c5391", GitWorkingTreeStatus.BlobId([]));
    }
}
