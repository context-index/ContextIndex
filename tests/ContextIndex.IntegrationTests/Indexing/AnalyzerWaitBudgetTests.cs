// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.IntegrationTests.Embeddings;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// The CI stall on two-processor runners (no output for about a minute, an MCP request aborted): the indexing CPU budget is one thread
/// there, shared by every run of the process, and a file held its permit while it awaited its analyzers. An analyzer that waits (a plugin,
/// a database, or the hanging analyzer of <see cref="AnalyzerFaultIsolationTests"/> until its 60 s time limit) then stopped the indexing
/// of every other project of the process for as long as it waited.
/// </summary>
[Collection(EmbeddingBudgetStarvationCollection.Name)]
public sealed class AnalyzerWaitBudgetTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        IndexingCpuBudget.Configure(IndexingCpuBudget.DefaultPercent);
        IndexingCpuBudget.SetProcessorCountForTesting(null);
    }

    [Fact]
    public async Task A_waiting_analyzer_does_not_stop_the_indexing_of_other_projects_under_a_budget_of_one_thread()
    {
        var waiting = new WaitingAnalyzer();
        await using var env = await TestEnvironment.CreateAsync(configureServices: s => s.AddSingleton<IContentAnalyzer>(waiting));
        var slowFolder = Path.Combine(env.Root, "sources", "slow");
        var otherFolder = Path.Combine(env.Root, "sources", "other");
        Directory.CreateDirectory(slowFolder);
        Directory.CreateDirectory(otherFolder);
        await File.WriteAllTextAsync(Path.Combine(slowFolder, "wait-1.md"), "# Wait\n\nNumbat content.\n", Ct);
        for (var i = 1; i <= 3; i++)
            await File.WriteAllTextAsync(Path.Combine(otherFolder, $"other-{i}.md"), $"# Other {i}\n\nBilby entry {i}.\n", Ct);
        await env.CreateProjectAsync("slow", ("docs", slowFolder, SourceKind.Documentation));
        await env.CreateProjectAsync("other", ("docs", otherFolder, SourceKind.Documentation));

        // Two processors at 50 %: one indexing thread for the whole process.
        IndexingCpuBudget.SetProcessorCountForTesting(2);
        IndexingCpuBudget.Configure(50);
        Assert.Equal(1, IndexingCpuBudget.MaxThreads);
        Assert.Equal(0, IndexingCpuBudget.Active);

        var slow = Task.Run(() => env.IndexAsync("slow"), Ct);
        try
        {
            await waiting.Started.WaitAsync(Limit, Ct);
            // The analyzer of wait-1.md waits (it computes nothing): the other project is indexed meanwhile instead of waiting for its slot.
            var other = Task.Run(() => env.IndexAsync("other"), Ct);
            var finished = await Task.WhenAny(other, Task.Delay(Limit, Ct));
            Assert.True(finished == other, $"The other project was not indexed within {Limit.TotalSeconds:0} s while an analyzer of another run waited: " +
                "the waiting file kept the only slot of the indexing CPU budget");
            var otherRun = await other;
            Assert.Equal(IndexRunStatus.Succeeded, otherRun.Status);
            Assert.Equal(3, otherRun.FilesAdded);
            Assert.False(slow.IsCompleted);
        }
        finally
        {
            waiting.Release();
        }

        // The waiting file takes its slot again and finishes its run; no permit is left behind.
        var slowRun = await slow.WaitAsync(Limit, Ct);
        Assert.Equal(IndexRunStatus.Succeeded, slowRun.Status);
        Assert.Equal(1, slowRun.FilesAdded);
        Assert.Equal(0, IndexingCpuBudget.Active);
    }

    /// <summary>Waits (asynchronously, computing nothing) for <c>wait-*</c> files until the test releases it.</summary>
    private sealed class WaitingAnalyzer : IContentAnalyzer
    {
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Id => "test-wait";
        public string DisplayName => "Waiting test analyzer";
        public string Version => "1";
        public int Priority => -100;
        public Task Started => started.Task;

        public void Release() => released.TrySetResult();

        public bool CanAnalyze(SourceFileDescriptor file) => file.FileName.StartsWith("wait-", StringComparison.Ordinal);

        public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
        {
            started.TrySetResult();
            await released.Task.WaitAsync(cancellationToken);
            return new DocumentAnalysis();
        }
    }
}
