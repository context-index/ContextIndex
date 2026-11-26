using ContextIndex.Core.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Pipeline;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// Every surface of a run's progress (web views, API, MCP, CLI) shows every stage of the pipeline, in its order, with its state: before the
/// stage starts (pending), while it works, after it ended (done, skipped, failed, stopped), and after the whole run. Regression: the views
/// showed only the stages working at the moment, so bars appeared, vanished and others appeared while a run went from stage to stage.
/// </summary>
public sealed class StageListTests
{
    private static IndexStageProgress Stage(string stage, string state, long done = 0, long? total = null) =>
        new(stage, state, done, total, null, null, 0, IndexStages.UnitOf(stage));

    [Fact]
    public void Complete_lists_every_stage_once_in_the_pipeline_order()
    {
        var reported = new[]
        {
            Stage(IndexStages.Embed, IndexStageStates.Running, 5, 10),
            Stage("plugin-stage", IndexStageStates.Running),
            Stage(IndexStages.Parse, IndexStageStates.Done, 3, 3),
            Stage(IndexStages.Parse, IndexStageStates.Running),
        };
        var all = IndexStages.Complete(reported);
        Assert.Equal([.. IndexStages.All, "plugin-stage"], all.Select(s => s.Stage));
        Assert.Equal(IndexStageStates.Done, all.Single(s => s.Stage == IndexStages.Parse).State);
        Assert.All(all.Where(s => s.Stage is IndexStages.Scan or IndexStages.Write or IndexStages.Corpus or IndexStages.Link or IndexStages.VectorIndex),
            s => Assert.Equal(IndexStageStates.Pending, s.State));
        Assert.Equal("references", all.Single(s => s.Stage == IndexStages.Link).Unit);
        Assert.Equal(IndexStages.All, IndexStages.Complete([]).Select(s => s.Stage));
        Assert.Empty(IndexStages.Complete([], fill: false));
    }

    [Fact]
    public void Settle_gives_every_stage_a_final_state_when_the_run_ends()
    {
        var clock = new SteppedClock();
        StageMeter Meter(string stage) => new(stage, IndexStages.UnitOf(stage), clock);
        var done = Meter(IndexStages.Scan);
        done.Start();
        done.Finish();
        var running = Meter(IndexStages.Embed);
        running.Start();
        running.SetStep(IndexStageSteps.Resolving);
        var waiting = Meter(IndexStages.Write);
        waiting.Start();
        waiting.Wait();
        var pending = Meter(IndexStages.VectorIndex);

        foreach (var meter in new[] { done, running, waiting, pending }) meter.Settle(IndexStageStates.Stopped, IndexStageStates.Pending);
        Assert.Equal(IndexStageStates.Done, done.State);
        Assert.Equal(IndexStageStates.Stopped, running.State);
        Assert.Null(running.Snapshot().Step);
        Assert.Equal(IndexStageStates.Stopped, waiting.State);
        Assert.Equal(IndexStageStates.Pending, pending.State);

        var unused = Meter(IndexStages.VectorIndex);
        unused.Settle(IndexStageStates.Done, IndexStageStates.Skipped);
        Assert.Equal(IndexStageStates.Skipped, unused.State);
    }

    [Fact]
    public void Linking_counts_references_resolved_of_all_references_after_the_mention_scan()
    {
        var meter = new StageMeter(IndexStages.Link, IndexStages.UnitOf(IndexStages.Link), new SteppedClock());
        var progress = new LinkProgress(meter);
        meter.Start();
        progress.FindingMentions();
        var mentions = meter.Snapshot();
        Assert.Equal((IndexStageSteps.Mentions, 0L, (long?)null), (mentions.Step, mentions.Done, mentions.Total));
        Assert.False(mentions.Estimating);
        Assert.Null(mentions.EtaSeconds);

        progress.Resolving(480_000);
        progress.Resolved(1024);
        progress.Resolved(0);
        progress.Resolved(118_976);
        var resolving = meter.Snapshot();
        Assert.Equal((IndexStageSteps.Resolving, 120_000L, (long?)480_000), (resolving.Step, resolving.Done, resolving.Total));
        Assert.Equal(25, resolving.Percent);
    }

    [Fact]
    public void The_tracker_keeps_the_last_snapshot_of_a_finished_run_with_every_stage_settled()
    {
        var tracker = new IndexProgressTracker();
        var run = Guid.NewGuid();
        tracker.Report(new IndexProgress
        {
            RunId = run, ProjectId = "p", Phase = IndexPhases.Embedding, StartedAt = DateTimeOffset.UtcNow.AddMinutes(-3), EtaSeconds = 30,
            Stages = [Stage(IndexStages.Scan, IndexStageStates.Done, 9, 9), Stage(IndexStages.Embed, IndexStageStates.Running, 4, 9) with { QueueDepth = 2 },
                Stage(IndexStages.VectorIndex, IndexStageStates.Pending)],
        });
        Assert.Null(tracker.Finished(run));

        tracker.Complete("p", nameof(IndexRunStatus.Cancelled));
        Assert.Null(tracker.Get("p"));
        var finished = tracker.Finished(run)!;
        Assert.Equal(nameof(IndexRunStatus.Cancelled), finished.Outcome);
        Assert.NotNull(finished.FinishedAt);
        Assert.Null(finished.EtaSeconds);
        Assert.Equal([IndexStageStates.Done, IndexStageStates.Stopped, IndexStageStates.Pending], finished.Stages.Select(s => s.State));
        Assert.Equal(0, finished.Stages[1].QueueDepth);
        Assert.Same(finished, tracker.LastFinished("p"));
        Assert.Equal([finished], tracker.RecentlyFinished(5));

        // A new run of the project is live; the finished one stays available for its own page.
        var next = Guid.NewGuid();
        tracker.Report(new IndexProgress { RunId = next, ProjectId = "p", Phase = IndexPhases.Starting });
        Assert.Equal(next, tracker.Get("p")!.RunId);
        Assert.Equal(nameof(IndexRunStatus.Cancelled), tracker.Finished(run)!.Outcome);
    }

    [Fact]
    public void The_tracker_forgets_the_oldest_finished_runs_beyond_its_capacity()
    {
        var tracker = new IndexProgressTracker();
        var runs = new List<Guid>();
        for (var i = 0; i < IndexProgressTracker.FinishedCapacity + 5; i++)
        {
            var run = Guid.NewGuid();
            runs.Add(run);
            tracker.Report(new IndexProgress { RunId = run, ProjectId = "p" + (i % 3), Phase = IndexPhases.Indexing });
            tracker.Complete("p" + (i % 3));
        }
        Assert.Null(tracker.Finished(runs[0]));
        Assert.NotNull(tracker.Finished(runs[^1]));
        Assert.Equal(3, tracker.RecentlyFinished(10).Count);
    }

    [Fact]
    public void The_tracker_always_notifies_the_first_update_a_phase_change_and_the_end()
    {
        var tracker = new IndexProgressTracker();
        var seen = new List<string>();
        tracker.Changed += p => seen.Add(p.Phase);
        var run = Guid.NewGuid();
        IndexProgress At(string phase) => new() { RunId = run, ProjectId = "p", Phase = phase };
        tracker.Report(At(IndexPhases.Scanning));
        tracker.Report(At(IndexPhases.Scanning));
        tracker.Report(At(IndexPhases.Indexing));
        tracker.Report(At(IndexPhases.Completed));
        Assert.Equal([IndexPhases.Scanning, IndexPhases.Indexing, IndexPhases.Completed], seen);
    }

    [Fact]
    public void The_stages_stored_with_a_run_come_back_in_order_and_settled()
    {
        var started = DateTimeOffset.UtcNow.AddMinutes(-5);
        var stages = new[]
        {
            Stage(IndexStages.Scan, IndexStageStates.Done, 10, 10) with { ElapsedSeconds = 2, StartedAt = started, FinishedAt = started.AddSeconds(2) },
            Stage(IndexStages.Link, IndexStageStates.Running) with { Step = IndexStageSteps.Mentions, PerSecond = 3, EtaSeconds = 9 },
            Stage(IndexStages.Embed, IndexStageStates.Running, 4, 9),
        };
        var json = IndexRunStages.Serialize(stages);
        var parsed = IndexRunStages.Parse(json)!;
        Assert.Equal(3, parsed.Count);
        Assert.Equal((IndexStageStates.Done, 10L, (long?)10, "files", 2.0), (parsed[0].State, parsed[0].Done, parsed[0].Total, parsed[0].Unit, parsed[0].ElapsedSeconds!.Value));
        Assert.Equal(started.AddSeconds(2), parsed[0].FinishedAt);
        Assert.Equal(IndexStageSteps.Mentions, parsed[1].Step);
        Assert.Null(parsed[1].PerSecond);
        Assert.Null(IndexRunStages.Parse("not json"));
        Assert.Null(IndexRunStages.Parse(null));

        // A run interrupted by a restart while it worked: the stored stages that were working are stopped, the rest is listed as not started.
        var interrupted = new IndexRun { Status = IndexRunStatus.Interrupted, StartedAt = started, StagesJson = json };
        var shown = IndexRunStages.Of(interrupted)!;
        Assert.Equal(IndexStages.All, shown.Select(s => s.Stage));
        Assert.Equal(IndexStageStates.Stopped, shown.Single(s => s.Stage == IndexStages.Link).State);
        Assert.Null(shown.Single(s => s.Stage == IndexStages.Link).Step);
        Assert.Equal(IndexStageStates.Pending, shown.Single(s => s.Stage == IndexStages.Corpus).State);

        // A run recorded before the stages were stored: every stage, not recorded; a queued run: none.
        var older = new IndexRun { Status = IndexRunStatus.Succeeded, StartedAt = started, FinishedAt = started.AddMinutes(1) };
        Assert.All(IndexRunStages.Of(older)!, s => Assert.Equal(IndexStageStates.NotRecorded, s.State));
        Assert.Equal(IndexStages.All, IndexRunStages.Of(older)!.Select(s => s.Stage));
        Assert.Null(IndexRunStages.Of(new IndexRun { Status = IndexRunStatus.Queued }));
        var view = IndexRunSummary.From(older).ToProgress()!;
        Assert.Equal(nameof(IndexRunStatus.Succeeded), view.Outcome);
        Assert.Equal(100, view.OverallPercent);
        Assert.Null(IndexRunSummary.From(new IndexRun { Status = IndexRunStatus.Queued }).ToProgress());
    }

    [Fact]
    public void The_terminal_view_lists_every_stage_with_its_state()
    {
        var progress = new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "large", Phase = IndexPhases.Linking, FilesProcessed = 10, FilesTotal = 10,
            Stages =
            [
                Stage(IndexStages.Scan, IndexStageStates.Done, 10, 10) with { ElapsedSeconds = 2 },
                Stage(IndexStages.Link, IndexStageStates.Running) with { Step = IndexStageSteps.Mentions, PerSecond = 0 },
                Stage(IndexStages.Embed, IndexStageStates.Skipped),
            ],
        };
        var lines = IndexProgressText.Format(progress).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        var stageLines = lines.Skip(2).ToList();
        Assert.Equal(IndexStages.All.Count, stageLines.Count);
        for (var i = 0; i < IndexStages.All.Count; i++) Assert.Contains(" " + IndexStages.All[i].PadRight(12), stageLines[i], StringComparison.Ordinal);
        Assert.Contains("pending", stageLines[1], StringComparison.Ordinal);
        Assert.Contains("took 2s", stageLines[0], StringComparison.Ordinal);
        var link = stageLines[IndexStages.All.ToList().IndexOf(IndexStages.Link)];
        Assert.DoesNotContain("0 references", link, StringComparison.Ordinal);
        Assert.Contains("finding mentions in documents", link, StringComparison.Ordinal);
        Assert.DoesNotContain("/s", link, StringComparison.Ordinal);
        Assert.DoesNotContain("0/1", link, StringComparison.Ordinal);
        Assert.Contains("skipped", stageLines[IndexStages.All.ToList().IndexOf(IndexStages.Embed)], StringComparison.Ordinal);
    }
}
