// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Diagnostics;
using ContextIndex.Modules.Projects;
using ContextIndex.Core.Knowledge;
using ContextIndex.Web.Components.Pages;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The Indexing page loads its sections independently. Regression: on a project with half a million chunks the page waited for the knowledge
/// counts (tens of seconds) before it showed the project status, the run history and the diagnostics one after another, its prerender held the
/// whole response (opening the page, a reload, a language switch) for as long, and live progress re-read everything with skeletons and the
/// Refresh spinner every five seconds (the flicker). Here the counts block until the test releases them: everything else must already be
/// there and the page must keep handling events.
/// </summary>
public sealed class IndexingPageLoadingTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-indexing-page-" + Guid.NewGuid().ToString("N"));
    private readonly BlockingStatistics statistics = new();
    private AccessScope caller = AccessScope.LocalAdministrator("ui");

    public IndexingPageLoadingTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        Directory.CreateDirectory(directory);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "management.db"), Pooling = false }.ToString();
        using (var db = CreateDb(connectionString))
        {
            db.Database.Migrate();
            db.Projects.Add(new Project { Id = "alpha", Name = "Alpha" });
            var run = new IndexRun
            {
                ProjectId = "alpha", Status = IndexRunStatus.CompletedWithErrors, Trigger = IndexTrigger.Manual,
                QueuedAt = DateTimeOffset.UtcNow.AddMinutes(-5), StartedAt = DateTimeOffset.UtcNow.AddMinutes(-5), FinishedAt = DateTimeOffset.UtcNow.AddMinutes(-4),
            };
            db.IndexRuns.Add(run);
            db.IndexDiagnostics.Add(new IndexDiagnostic { RunId = run.Id, ProjectId = "alpha", Stage = "read", Severity = DiagnosticSeverity.Warning, Message = "slow file", Path = "a.cs" });
            db.SaveChanges();
        }

        context.Services.AddScoped(_ => CreateDb(connectionString));
        context.Services.AddScoped<IProjectsDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        context.Services.AddScoped<IIndexingDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        context.Services.AddScoped<IMonitoringDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver(() => caller)));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton<IIndexProgressTracker, IndexProgressTracker>();
        context.Services.AddSingleton(Stub<IIndexingCoordinator>.Create(statistics));
        context.Services.AddSingleton(Stub<IMonitoringHostInfo>.Create(statistics));
        context.Services.AddSingleton(Stub<IKnowledgeIndexReader>.Create(statistics));
        context.Services.AddScoped<PathRedactor>();
        context.Services.AddScoped<IndexStatusService>();
        context.Services.AddScoped<IndexingLogService>();
    }

    public async ValueTask DisposeAsync()
    {
        statistics.Dispose();
        await context.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static ContextIndexDbContext CreateDb(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(options, connectionString);
        options.UseOpenIddict();
        options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }

    [Fact]
    public async Task Slow_knowledge_counts_hold_back_no_other_section_and_no_event()
    {
        var cut = context.Render<IndexingPage>();

        // The counts are still being read (blocked): the status table, the run history and the diagnostics are already shown.
        await statistics.Started.WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken);
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("alpha", One(cut, "[data-testid=project-status-table] tbody tr").TextContent, StringComparison.Ordinal);
            One(cut, "[data-testid=project-status-table] [data-testid=count-pending]");
            Assert.Contains("1 of 1", One(cut, "[data-testid=run-history-total]").TextContent, StringComparison.Ordinal);
            Assert.Contains("slow file", One(cut, "[data-testid=diagnostics-table]").TextContent, StringComparison.Ordinal);
        });
        Assert.False(statistics.Finished.IsCompleted);

        // An event of the circuit is handled meanwhile: the minimum severity "Error" reloads the diagnostics (no entry left).
        await cut.InvokeAsync(() => cut.FindComponents<Components.UI.Select<string>>()
            .Single(s => s.Instance.Label == "Minimum severity").Instance.ValueChanged.InvokeAsync("error"));
        cut.WaitForAssertion(() => Assert.Contains("0", One(cut, "[data-testid=diagnostics-section] .ci-section-foot").TextContent, StringComparison.Ordinal));
        Assert.False(statistics.Finished.IsCompleted);

        // The counts fill in when the project database has answered.
        statistics.Release();
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(All(cut, "[data-testid=count-pending]"));
            Assert.Contains("1,234", One(cut, "[data-testid=project-status-table] tbody tr").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// Leaving the page while the counts are read (the owner's 6 GB index: seconds to minutes) cancels the token the counts were requested
    /// with, so the knowledge store stops the computation (SqliteKnowledgeStore interrupts its statement when nobody waits for it anymore)
    /// instead of keeping the database busy for the next page; the page itself is gone at once.
    /// </summary>
    [Fact]
    public async Task Leaving_the_page_while_the_counts_load_cancels_their_request()
    {
        var cut = context.Render<IndexingPage>();
        await statistics.Started.WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken);
        cut.WaitForAssertion(() => One(cut, "[data-testid=project-status-table] [data-testid=count-pending]"));
        Assert.True(statistics.Token.CanBeCanceled);
        Assert.False(statistics.Token.IsCancellationRequested);

        var left = System.Diagnostics.Stopwatch.StartNew();
        await context.DisposeComponentsAsync().WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken);
        Assert.True(left.Elapsed < TimeSpan.FromSeconds(1), $"Leaving the page took {left.Elapsed}");
        Assert.True(statistics.Token.IsCancellationRequested);
        Assert.False(statistics.Finished.IsCompleted);
    }

    [Fact]
    public void Prerendering_sends_the_skeletons_and_reads_nothing()
    {
        context.Renderer.SetRendererInfo(new RendererInfo("Static", isInteractive: false));
        var cut = context.Render<IndexingPage>(p => p.SetAssignedRenderMode(RenderMode.InteractiveServer));

        One(cut, "[data-ui-id='indexing.project-status.loading'] [data-testid=loading]");
        One(cut, "[data-ui-id='indexing.runs.loading'] [data-testid=loading]");
        Assert.Empty(All(cut, "[data-testid=project-status-table]"));
        Assert.Empty(All(cut, "[data-testid=run-history-total]"));
        Assert.Equal(0, statistics.Calls);
    }

    [Fact]
    public async Task Live_progress_refreshes_without_skeletons_or_the_refresh_spinner()
    {
        statistics.Release();
        var cut = context.Render<IndexingPage>();
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(All(cut, "[data-testid=count-pending]"));
            One(cut, "[data-testid=run-history-total]");
            Assert.Empty(All(cut, "[data-testid=loading]"));
        });
        var tracker = context.Services.GetRequiredService<IIndexProgressTracker>();
        var calls = statistics.Calls;

        // A progress event right away re-renders the live card; the data is re-read at most every few seconds, the counts less often.
        tracker.Report(new IndexProgress { ProjectId = "alpha", RunId = Guid.NewGuid(), Phase = "read", FilesTotal = 10, FilesProcessed = 1, StartedAt = DateTimeOffset.UtcNow });
        cut.WaitForAssertion(() => One(cut, "[data-testid=indexing-now] [data-testid=index-progress]"));
        Assert.Empty(All(cut, "[data-testid=loading]"));
        Assert.Empty(All(cut, "button[aria-busy=true]"));
        Assert.Equal(calls, statistics.Calls);
        await Task.CompletedTask;
    }

    /// <summary>A running run of a project the caller may not read is not on the page: no card, not in the totals (it was, for every user).</summary>
    [Fact]
    public void Running_runs_of_projects_the_caller_may_not_read_are_not_shown()
    {
        caller = new AccessScope { IsAuthenticated = true, DisplayName = "reader", ReadableProjects = new HashSet<string> { "alpha" } };
        statistics.Release();
        var cut = context.Render<IndexingPage>();
        cut.WaitForAssertion(() => One(cut, "[data-testid=run-history-total]"));
        var tracker = context.Services.GetRequiredService<IIndexProgressTracker>();
        foreach (var project in new[] { "secret-project", "alpha" })
            tracker.Report(new IndexProgress { ProjectId = project, RunId = Guid.NewGuid(), Phase = "read", FilesTotal = 10, FilesProcessed = 1, StartedAt = DateTimeOffset.UtcNow });

        cut.WaitForAssertion(() => One(cut, "[data-testid=indexing-now] [data-testid=index-progress]"));
        Assert.DoesNotContain("secret-project", cut.Markup, StringComparison.Ordinal);
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver(Func<AccessScope> caller) : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(caller());
    }

    /// <summary>The project statistics, blocking synchronously (like a running SQLite statement) until the test releases them.</summary>
    public sealed class BlockingStatistics : IDisposable
    {
        private readonly ManualResetEventSlim release = new(false);
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int calls;

        public Task Started => started.Task;
        public Task Finished => finished.Task;
        public int Calls => Volatile.Read(ref calls);

        /// <summary>The token of the last request (cancelled when the page that asked was left).</summary>
        public CancellationToken Token { get; private set; }

        public IReadOnlyList<ProjectKnowledgeStatistics> Get(IReadOnlyCollection<string> projectIds, CancellationToken token)
        {
            Token = token;
            Interlocked.Increment(ref calls);
            started.TrySetResult();
            release.Wait(TimeSpan.FromMinutes(2));
            finished.TrySetResult();
            return projectIds.Select(p => new ProjectKnowledgeStatistics { ProjectId = p, Documents = 1234, Chunks = 5000, EmbeddedChunks = 4000 }).ToList();
        }

        public void Release() => release.Set();

        public void Dispose()
        {
            release.Set();
            release.Dispose();
        }
    }

    /// <summary>Interface stubs: the project statistics block (<see cref="BlockingStatistics"/>), everything else answers with defaults.</summary>
    public class Stub<T> : DispatchProxy where T : class
    {
        private BlockingStatistics statistics = default!;

        public static T Create(BlockingStatistics statistics)
        {
            var proxy = DispatchProxy.Create<T, Stub<T>>();
            ((Stub<T>)(object)proxy).statistics = statistics;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == nameof(IKnowledgeIndexReader.GetStatisticsAsync))
                return Task.FromResult(statistics.Get((IReadOnlyCollection<string>)args![0]!, (CancellationToken)args[1]!));
            if (targetMethod.Name == nameof(IKnowledgeIndexReader.GetStorageInfoAsync)) return Task.FromResult(new StorageInfo("SQLite", 1024, "test"));
            var type = targetMethod.ReturnType;
            if (type == typeof(void)) return null;
            if (type == typeof(Task)) return Task.CompletedTask;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var result = type.GetGenericArguments()[0];
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result).Invoke(null, [Default(result)]);
            }
            return Default(type);
        }

        private static object? Default(Type type)
        {
            if (type.IsValueType) return Activator.CreateInstance(type);
            if (type.IsGenericType && type.GetGenericTypeDefinition() is var definition
                && (definition == typeof(IReadOnlyCollection<>) || definition == typeof(IReadOnlyList<>) || definition == typeof(IEnumerable<>)))
                return Array.CreateInstance(type.GetGenericArguments()[0], 0);
            return null;
        }
    }
}
