// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Engine.Events;
using ContextIndex.Engine.Runs;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Engine;
using ContextIndex.Modules.Indexing.Pipeline;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using IndexProgress = ContextIndex.Core.Indexing.IndexProgress;
using IndexRun = ContextIndex.Core.Indexing.IndexRun;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// The run lifecycle of ContextIndex Engine (<c>ContextIndex:Indexing:EnginePipeline</c>) against the previous one: the same index, the same end of
/// a run that completes, fails or is cancelled, and the times of the stages. The rules of the stages are in <see cref="ParallelPipelineTests"/>.
/// </summary>
public sealed class EnginePipelineTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<TestEnvironment> EnvironmentAsync(bool engine, Action<IServiceCollection>? configureServices = null) =>
        TestEnvironment.CreateAsync(configureServices: configureServices,
            settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:Indexing:EnginePipeline"] = engine ? "true" : "false" });

    private static async Task<string> DocsAsync(TestEnvironment env, int files)
    {
        var folder = Path.Combine(env.Root, "sources", "p");
        Directory.CreateDirectory(folder);
        for (var i = 0; i < files; i++)
            await File.WriteAllTextAsync(Path.Combine(folder, $"doc-{i:00}.md"), FormattableString.Invariant($"# Document {i}\n\nInvoice {i} of a customer.\n"), Ct);
        await env.CreateProjectAsync("p", ("docs", folder, SourceKind.Documentation));
        return folder;
    }

    [Fact]
    public async Task The_engine_runs_the_pipeline_unless_the_setting_turns_it_off()
    {
        Assert.True(new ContextIndexOptions().Indexing.EnginePipeline);
        Assert.True(new IndexingOptions().EnginePipeline);
        await using var env = await EnvironmentAsync(engine: false);
        Assert.False(env.Services.GetRequiredService<IndexingOptions>().EnginePipeline);
    }

    [Fact]
    public async Task Both_lifecycles_give_the_same_index_counts_and_diagnostics()
    {
        var engine = await IndexTwiceAsync(engine: true);
        var previous = await IndexTwiceAsync(engine: false);
        Assert.Equal(previous, engine);
    }

    /// <summary>Everything two runs (a new index, then a changed, a renamed and a deleted file) leave in the project's database and in the run rows.</summary>
    private static async Task<string> IndexTwiceAsync(bool engine)
    {
        await using var env = await EnvironmentAsync(engine);
        var folder = env.CopyExamples("shop-system");
        await File.WriteAllTextAsync(Path.Combine(folder, "old-name.md"), "# Moved\n\nThe same text under a new name.\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "gone.md"), "# Gone\n\nDeleted later.\n", Ct);
        await File.WriteAllBytesAsync(Path.Combine(folder, "binary.md"), [0, 1, 2, 0, 0, 3], Ct);
        await env.CreateProjectAsync("p", ("shop", folder, SourceKind.Documentation));
        var first = await env.IndexAsync("p");
        var index = await ParallelPipelineTests.DumpAsync(env, "p");
        File.Move(Path.Combine(folder, "old-name.md"), Path.Combine(folder, "new-name.md"));
        File.Delete(Path.Combine(folder, "gone.md"));
        await File.WriteAllTextAsync(Path.Combine(folder, "added.md"), "# Added\n\nOne more file.\n", Ct);
        var second = await env.IndexAsync("p");
        Assert.Equal((1, 1, 1), (second.FilesAdded, second.FilesRenamed, second.FilesDeleted));
        Assert.All([first, second], run => Assert.True(run.ParseMs + run.StoreMs > 0, "The stages were not measured."));
        return string.Join('\n', index, await ParallelPipelineTests.DumpAsync(env, "p"), await DescribeAsync(env, first), await DescribeAsync(env, second));
    }

    private static async Task<string> DescribeAsync(TestEnvironment env, IndexRun run)
    {
        var diagnostics = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id).ToListAsync(Ct));
        return $"{run.Status} {run.Summary} {run.FilesDiscovered} {run.FilesProcessed} {run.ChunksWritten} {run.EntitiesExtracted} {run.RelationsExtracted} {run.BytesRead}\n"
            + string.Join('\n', diagnostics.Select(d => $"{d.Path} {d.Stage} {d.Severity} {d.Reason} {d.Message}").Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stage_that_throws_ends_the_run_as_failed_and_keeps_what_is_stored(bool engine)
    {
        var tracker = new FailingInLinking();
        await using var env = await EnvironmentAsync(engine, s => s.Replace(ServiceDescriptor.Singleton<IIndexProgressTracker>(tracker)));
        await DocsAsync(env, files: 5);
        var run = await env.IndexAsync("p");
        Assert.Equal(IndexRunStatus.Failed, run.Status);
        Assert.Equal(FailingInLinking.Error, run.Error);
        Assert.Equal(5, run.FilesAdded);
        var stages = tracker.Last!.Stages.ToDictionary(s => s.Stage, s => s.State);
        Assert.Equal(IndexStageStates.Done, stages[IndexStages.Parse]);
        Assert.Equal(IndexStageStates.Pending, stages[IndexStages.Link]);
        Assert.Equal(IndexPhases.Failed, tracker.Last.Phase);
        var errors = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking()
            .Where(d => d.RunId == run.Id && d.Severity == DiagnosticSeverity.Error).Select(d => d.Message).ToListAsync(Ct));
        Assert.Equal(FailingInLinking.Error, Assert.Single(errors));

        tracker.Fails = false;
        var next = await env.IndexAsync("p");
        Assert.Equal(IndexRunStatus.Succeeded, next.Status);
        Assert.Equal(5, next.FilesUnchanged);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_cancelled_run_throws_and_the_next_one_finishes_its_work(bool engine)
    {
        var slow = new SlowMarkdownAnalyzer(TimeSpan.Zero) { HoldAfterFiles = 2, HoldUntil = new TaskCompletionSource().Task };
        await using var env = await EnvironmentAsync(engine, s => s.AddSingleton<IContentAnalyzer>(slow));
        await DocsAsync(env, files: 6);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var run = new IndexRun { ProjectId = "p", Trigger = IndexTrigger.Manual, Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow };
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IIndexingDb>();
            db.IndexRuns.Add(run);
            await db.SaveChangesAsync(Ct);
            var working = sp.GetRequiredService<IndexingPipeline>().ExecuteAsync(run, cancel.Token);
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (slow.Files < 2 && !working.IsCompleted && waited.Elapsed < Generous) await Task.Delay(10, Ct);
            Assert.Equal(2, slow.Files);
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => working.WaitAsync(Generous, Ct));
            return true;
        });
        Assert.Equal(IndexRunStatus.Cancelled, run.Status);
        Assert.Equal("Cancelled.", run.Summary);
        Assert.Null(run.Error);

        slow.HoldAfterFiles = null;
        var next = await env.IndexAsync("p");
        Assert.Equal(IndexRunStatus.Succeeded, next.Status);
        Assert.Equal(6, next.FilesAdded + next.FilesUnchanged);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_run_that_is_cancelled_before_it_starts_does_no_work(bool engine)
    {
        await using var env = await EnvironmentAsync(engine);
        await DocsAsync(env, files: 1);
        var run = new IndexRun { ProjectId = "p", Trigger = IndexTrigger.Manual, Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow };
        await env.WithScopeAsync(async sp =>
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sp.GetRequiredService<IndexingPipeline>().ExecuteAsync(run, new CancellationToken(canceled: true)));
            return true;
        });
        Assert.Equal(IndexRunStatus.Cancelled, run.Status);
        Assert.Equal((0, 0), (run.FilesDiscovered, run.FilesAdded));
    }

    [Fact]
    public async Task The_times_of_a_run_are_what_the_engine_measured_in_addition_to_those_before_a_pause()
    {
        var run = new IndexRun { ProjectId = "p", StartedAt = DateTimeOffset.UtcNow, ReadMs = 7, ParseMs = 5, StoreMs = 3 };
        var state = new RunState(run, new IndexProgressTracker(), new EmptyIndexingEngineSource(), NullLogger.Instance);
        var time = new ManualTime();
        var outcome = await new IndexRunner(new InMemoryRunJournal(), new IndexRunnerOptions { TimeProvider = time }).RunAsync("p", null, (context, _) =>
        {
            state.MeasureWith(context);
            Measure(EngineStage.Parse, 100);
            // Two workers at the same time: both count.
            var first = state.Measure(EngineStage.Chunk);
            Measure(EngineStage.Chunk, 30);
            first.Stop();
            Measure(EngineStage.Write, 20);
            // Never stopped (its file failed): it does not count.
            state.Measure(EngineStage.Write);
            time.Advance(500);
            return ValueTask.CompletedTask;
        }, Ct);
        state.Measured(outcome.Run.Stages);
        state.CompleteMetrics();
        Assert.Equal((107, 65, 23), (run.ReadMs, run.ParseMs, run.StoreMs));

        void Measure(EngineStage stage, int milliseconds)
        {
            var piece = state.Measure(stage);
            time.Advance(milliseconds);
            piece.Stop();
        }
    }

    /// <summary>Opt-in (<c>CONTEXTINDEX_MEASURE_ENGINE_PIPELINE=1</c>): the time of a first run over 1,500 files with both lifecycles, taken in turns.</summary>
    [Fact]
    public async Task Measure_the_indexing_time_of_both_lifecycles()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_ENGINE_PIPELINE") == "1", "Set CONTEXTINDEX_MEASURE_ENGINE_PIPELINE=1 to measure.");
        for (var round = 0; round < 4; round++)
        {
            bool[] order = round % 2 == 0 ? [true, false] : [false, true];
            foreach (var engine in order)
            {
                await using var env = await EnvironmentAsync(engine);
                await DocsAsync(env, files: 1_500);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var run = await env.IndexAsync("p");
                Assert.Equal(IndexRunStatus.Succeeded, run.Status);
                // The first round only warms the process up.
                if (round > 0)
                    TestContext.Current.TestOutputHelper!.WriteLine(FormattableString.Invariant(
                        $"MEASURED {(engine ? "engine" : "previous")} {watch.ElapsedMilliseconds} ms (read {run.ReadMs}, parse {run.ParseMs}, store {run.StoreMs})"));
            }
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        private long now;
        public override long TimestampFrequency => 1_000;
        public override long GetTimestamp() => now;
        public void Advance(int milliseconds) => now += milliseconds;
    }

    /// <summary>A tracker that throws when the run reports its linking phase: an exception in the middle of the stages.</summary>
    private sealed class FailingInLinking : IIndexProgressTracker
    {
        public const string Error = "simulated: linking could not start";
        private readonly IndexProgressTracker inner = new();
        private int thrown;

        public bool Fails { get; set; } = true;
        public IndexProgress? Last { get; private set; }
        public event Action<IndexProgress>? Changed { add => inner.Changed += value; remove => inner.Changed -= value; }
        public event Action<string>? Completed { add => inner.Completed += value; remove => inner.Completed -= value; }
        public IReadOnlyCollection<IndexProgress> Current => inner.Current;
        public IndexProgress? Get(string projectId) => inner.Get(projectId);
        public void Complete(string projectId, string? outcome = null) => inner.Complete(projectId, outcome);

        public void Report(IndexProgress progress)
        {
            // Once: the end of the run is reported too.
            if (Fails && progress.Phase == IndexPhases.Linking && Interlocked.Exchange(ref thrown, 1) == 0) throw new InvalidOperationException(Error);
            Last = progress;
            inner.Report(progress);
        }
    }
}
