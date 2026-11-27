using ContextIndex.Analyzers.CSharp;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Tests.Shared;

namespace ContextIndex.UnitTests.Indexing;

/// <summary>
/// Waiting for the indexing CPU budget never blocks a thread-pool thread (<see cref="IndexingBudgetStarvation"/>): with more concurrent
/// callers than pool threads and the only budget thread handed to an asynchronous holder, the calls still finish. Before the fix every corpus
/// analysis blocked a pool thread for its whole length (Thread.Join on its parallel loop), and these tests hung until the watchdog.
/// </summary>
[Collection(IndexingCpuBudgetCollection.Name)]
public sealed class IndexingCpuBudgetStarvationTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        IndexingCpuBudget.Configure(IndexingCpuBudget.DefaultPercent);
        IndexingCpuBudget.SetProcessorCountForTesting(null);
    }

    [Fact]
    public async Task Awaited_parallel_loops_of_more_runs_than_pool_threads_finish_while_the_budget_is_handed_to_an_asynchronous_holder()
    {
        var items = 0;
        await IndexingBudgetStarvation.AssertNoStarvationAsync(token => IndexingCpuBudget.ParallelForAsync(3, _ => Interlocked.Increment(ref items), token), Ct);
        Assert.Equal(3 * ScarceThreadPool.MaxThreads, items);
    }

    [Fact]
    public async Task Corpus_analyses_of_more_runs_than_pool_threads_finish_while_the_budget_is_handed_to_an_asynchronous_holder()
    {
        SourceFile[] files =
        [
            new("src/Orders/Order.cs", ".cs", "namespace Shop.Orders;\npublic sealed record Order(int Id, decimal Total);\n", SourceKind.Code),
            new("src/Orders/OrderService.cs", ".cs",
                "namespace Shop.Orders;\npublic sealed class OrderService\n{\n    public Order Create(int id) => new(id, 0m);\n}\n", SourceKind.Code),
        ];
        var context = new CorpusContext { ProjectId = "shop", SourceName = "src", SourceKind = SourceKind.Code, DocumentKeyFor = path => "document:src/" + path };
        await IndexingBudgetStarvation.AssertNoStarvationAsync(async token =>
        {
            var results = await new CSharpCorpusAnalyzer().AnalyzeAsync(context, files, token);
            Assert.Equal(files.Select(f => f.RelativePath).Order(), results.Keys.Order());
        }, Ct);
    }

    [Fact]
    public async Task Dedicated_work_runs_off_the_pool_at_background_priority_and_reports_failures_and_cancellation_as_itself()
    {
        var (pool, priority, name) = await IndexingCpuBudget.RunDedicatedAsync(
            () => (Thread.CurrentThread.IsThreadPoolThread, Thread.CurrentThread.Priority, Thread.CurrentThread.Name), "ContextIndex test work", Ct);
        Assert.False(pool);
        Assert.Equal("ContextIndex test work", name);
        if (OperatingSystem.IsWindows()) Assert.Equal(ThreadPriority.BelowNormal, priority);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            IndexingCpuBudget.RunDedicatedAsync<int>(() => throw new InvalidOperationException("analysis failed"), "ContextIndex test work", Ct));
        Assert.Equal("analysis failed", failure.Message);

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancel.CancelAsync();
        var started = false;
        var cancelled = IndexingCpuBudget.RunDedicatedAsync(() => started = true, "ContextIndex test work", cancel.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.True(cancelled.IsCanceled);
        Assert.False(started);
    }
}
