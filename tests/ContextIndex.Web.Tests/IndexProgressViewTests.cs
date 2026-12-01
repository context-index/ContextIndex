// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The live progress of a run: EVERY stage of the pipeline has its bar from the first update to after the run, in the pipeline's order and
/// with its state (not started, running, done with a check mark, skipped, failed, stopped); each bar is filled with done / real total and
/// says its percent; a stage whose rate is still being measured says it is estimating; a stage without a total (linking while it finds
/// mentions, the scan while it discovers files) shows what it does instead of "0 / 1 0 % 0.0/s"; the batches prepared for the model say what
/// they hold and where they wait (in every language, plural forms included); the counters use the UI culture's separators everywhere.
/// </summary>
public sealed class IndexProgressViewTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public IndexProgressViewTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static IndexProgress Progress(double? embedEta, int queued = 4) => new()
    {
        RunId = Guid.NewGuid(), ProjectId = "dotnet-runtime", Phase = IndexPhases.Embedding, FilesProcessed = 37_000, FilesTotal = 37_000,
        EmbeddingsDone = 25_183, EmbeddingsTotal = 490_540, OverallPercent = 12.4, EtaSeconds = embedEta,
        Stages =
        [
            new IndexStageProgress(IndexStages.Parse, IndexStageStates.Done, 37_000, 37_000, null, null, 0, "files") { ElapsedSeconds = 900 },
            new IndexStageProgress(IndexStages.Embed, IndexStageStates.Running, 25_183, 490_540, 19.2, embedEta, queued, "texts")
            {
                QueuedItems = queued * 192, QueueDevice = EmbeddingDeviceKinds.Gpu, ElapsedSeconds = 1_320,
            },
        ],
    };

    /// <summary>A run while it links: the file stage is done, linking finds mentions (no total yet), embedding runs, the vector index waits.</summary>
    private static IndexProgress Linking(string? outcome = null) => new()
    {
        RunId = Guid.NewGuid(), ProjectId = "large", Phase = IndexPhases.Linking, FilesProcessed = 47_527, FilesTotal = 47_527,
        EmbeddingsDone = 20_090, EmbeddingsTotal = 499_153, OverallPercent = 31, Outcome = outcome,
        StartedAt = DateTimeOffset.UtcNow.AddMinutes(-20), FinishedAt = outcome is null ? null : DateTimeOffset.UtcNow,
        Stages =
        [
            new IndexStageProgress(IndexStages.Scan, IndexStageStates.Done, 47_527, 47_527, null, null, 0, "files") { ElapsedSeconds = 12 },
            new IndexStageProgress(IndexStages.Parse, IndexStageStates.Done, 47_527, 47_527, null, null, 0, "files") { ElapsedSeconds = 600 },
            new IndexStageProgress(IndexStages.Write, IndexStageStates.Done, 31_200, 31_200, null, null, 0, "documents") { ElapsedSeconds = 610 },
            new IndexStageProgress(IndexStages.Corpus, IndexStageStates.Done, 3, 3, null, null, 0, "analyzers") { ElapsedSeconds = 120 },
            new IndexStageProgress(IndexStages.Link, IndexStageStates.Running, 0, null, 0, null, 0, "references") { ElapsedSeconds = 300, Step = IndexStageSteps.Mentions },
            new IndexStageProgress(IndexStages.Embed, IndexStageStates.Running, 20_090, 499_153, 21.5, 13_940, 4, "texts") { ElapsedSeconds = 1_100, QueuedItems = 768, QueueDevice = EmbeddingDeviceKinds.Gpu },
            new IndexStageProgress(IndexStages.VectorIndex, IndexStageStates.Pending, 0, null, null, null, 0, "indexes"),
        ],
    };

    /// <summary>
    /// Only the icons of the stages that work right now breathe (".ci-motion.ci-stage-alive": paused off-screen and in hidden tabs, still under
    /// reduced motion); done, waiting and pending stages are still, and every icon keeps its wrapper (no layout shift when a stage starts). After
    /// the run nothing breathes.
    /// </summary>
    [Fact]
    public void Only_the_icons_of_running_stages_breathe()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Linking()).Add(c => c.ShowProject, false));
        string[] Alive() => cut.FindAll("li.ci-stage").Where(e => e.QuerySelector(".ci-stage-icon-wrap")!.ClassList.Contains("ci-stage-alive"))
            .Select(e => e.GetAttribute("data-ui-key")!).ToArray();
        Assert.Equal([IndexStages.Link, IndexStages.Embed], Alive());
        Assert.Equal(IndexStages.All.Count, cut.FindAll("li.ci-stage .ci-stage-icon-wrap svg.ci-stage-icon").Count);
        Assert.Contains("ci-motion", cut.Find("[data-testid='stage-icon-link']").ClassList);
        Assert.DoesNotContain("ci-motion", cut.Find("[data-testid='stage-icon-scan']").ClassList);

        var finished = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Linking(nameof(IndexRunStatus.Succeeded))).Add(c => c.ShowProject, false));
        Assert.Empty(finished.FindAll(".ci-stage-alive"));
    }

    private static string[] StageOrder(IRenderedComponent<IndexProgressView> cut) =>
        cut.FindAll("li.ci-stage").Select(e => e.GetAttribute("data-ui-key")!).ToArray();

    [Fact]
    public void Each_stage_bar_is_done_of_the_real_total_with_its_percent_the_eta_and_the_prepared_batches()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Progress(24_237)).Add(c => c.ShowProject, false).Add(c => c.Detailed, true));
        var bar = cut.Find("[data-testid='stage-bar-embed']");
        Assert.Equal("5", bar.GetAttribute("aria-valuenow"));
        Assert.Contains("25,183 / 490,540 (5.1 %)", bar.GetAttribute("aria-valuetext"), StringComparison.Ordinal);
        Assert.Equal("5.1 %", cut.Find("[data-testid='stage-percent-embed']").TextContent);
        Assert.Equal("25,183 / 490,540 texts", cut.Find("[data-testid='stage-count-embed']").TextContent);
        Assert.Equal("100 %", cut.Find("[data-testid='stage-percent-parse']").TextContent);
        Assert.Equal("about 6h 43m left", cut.Find("[data-testid='stage-eta-embed']").TextContent.Replace(' ', ' '));
        Assert.Equal("19.2/s", cut.Find("[data-testid='stage-rate-embed']").TextContent);
        Assert.Equal("4 batches (≈ 768 texts) ready for the GPU", cut.Find("[data-testid='stage-detail-embed']").TextContent);
        Assert.Equal("12", cut.Find("[data-testid='overall-progress-bar']").GetAttribute("aria-valuenow"));
        Assert.DoesNotContain("queued", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stage_without_a_stable_rate_says_it_is_estimating()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Progress(null, queued: 1)).Add(c => c.ShowProject, false));
        Assert.Equal("estimating time left…", cut.Find("[data-testid='stage-eta-embed']").TextContent);
        Assert.Equal("estimating time left…", cut.Find("[data-testid='overall-eta']").TextContent);
        Assert.Equal("1 batch (≈ 192 texts) ready for the GPU", cut.Find("[data-testid='stage-detail-embed']").TextContent);
    }

    [Fact]
    public void Every_stage_has_its_bar_in_the_pipeline_order_also_before_it_starts_and_in_the_compact_view()
    {
        // Only two stages reported (older code): the others are there as "not started".
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Progress(24_237)).Add(c => c.ShowProject, false));
        Assert.Equal(IndexStages.All, StageOrder(cut));
        Assert.Equal(IndexStageStates.Pending, cut.Find("[data-testid='stage-scan']").GetAttribute("data-state"));
        Assert.Equal("not started", cut.Find("[data-testid='stage-state-scan']").TextContent);
        Assert.Equal("0", cut.Find("[data-testid='stage-bar-scan']").GetAttribute("aria-valuenow"));
        Assert.Equal("", cut.Find("[data-testid='stage-count-scan']").TextContent);
        Assert.Equal(IndexStageStates.Done, cut.Find("[data-testid='stage-parse']").GetAttribute("data-state"));
        Assert.NotNull(cut.Find("[data-testid='stage-parse'] .ci-stage-mark-done svg"));
        Assert.Equal("took 15m 00s", cut.Find("[data-testid='stage-eta-parse']").TextContent);

        // A run whose stages have not reported yet shows every stage waiting to start.
        var starting = new IndexProgress { RunId = Guid.NewGuid(), ProjectId = "p", Phase = IndexPhases.Starting };
        cut.Render(p => p.Add(c => c.Progress, starting));
        Assert.Equal(IndexStages.All, StageOrder(cut));
        Assert.All(cut.FindAll("li.ci-stage"), e => Assert.Equal(IndexStageStates.Pending, e.GetAttribute("data-state")));
    }

    [Fact]
    public void Linking_without_a_total_shows_what_it_does_and_no_rate_or_time_left()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Linking()).Add(c => c.ShowProject, false));
        Assert.Equal(IndexStages.All, StageOrder(cut));
        // No count while it finds mentions (the slot stays, empty): never "0 references".
        Assert.Equal("", cut.Find("[data-testid='stage-count-link']").TextContent);
        Assert.Equal("", cut.Find("[data-testid='stage-percent-link']").TextContent);
        Assert.Equal("", cut.Find("[data-testid='stage-rate-link']").TextContent);
        Assert.Equal("", cut.Find("[data-testid='stage-eta-link']").TextContent);
        Assert.Equal("finding mentions in the documents…", cut.Find("[data-testid='stage-detail-link']").TextContent);
        // No count to fill the bar with: no value (a calm pulse), never "0 / 1".
        Assert.Null(cut.Find("[data-testid='stage-bar-link']").GetAttribute("aria-valuenow"));
        Assert.Contains("ci-progress-calm", cut.Find("[data-testid='stage-bar-link']").ClassName, StringComparison.Ordinal);
        Assert.DoesNotContain("0 / 1", cut.Find("[data-testid='stage-link']").TextContent, StringComparison.Ordinal);

        // Resolving: references resolved of all references.
        var resolving = Linking() with
        {
            Stages = Linking().Stages.Select(s => s.Stage == IndexStages.Link ? s with { Done = 120_000, Total = 480_000, Step = IndexStageSteps.Resolving } : s).ToList(),
        };
        cut.Render(p => p.Add(c => c.Progress, resolving));
        Assert.Equal("120,000 / 480,000 references", cut.Find("[data-testid='stage-count-link']").TextContent);
        Assert.Equal("25 %", cut.Find("[data-testid='stage-percent-link']").TextContent);
        Assert.Equal("resolving references", cut.Find("[data-testid='stage-detail-link']").TextContent);
    }

    [Fact]
    public void The_scan_counts_the_files_found_so_far_while_it_still_discovers()
    {
        var scanning = new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "p", Phase = IndexPhases.Scanning,
            Stages = [new IndexStageProgress(IndexStages.Scan, IndexStageStates.Running, 12_034, null, 3_000, null, 0, "files") { Step = IndexStageSteps.Discovering }],
        };
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, scanning).Add(c => c.ShowProject, false));
        Assert.Equal("12,034 files", cut.Find("[data-testid='stage-count-scan']").TextContent);
        Assert.Equal("still discovering files…", cut.Find("[data-testid='stage-detail-scan']").TextContent);
        Assert.Equal("", cut.Find("[data-testid='stage-rate-scan']").TextContent);
    }

    [Fact]
    public void The_head_line_uses_the_culture_separators_like_the_stage_rows()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Linking()));
        Assert.Equal("Files 47,527 / 47,527 · Embeddings 20,090 / 499,153", cut.Find("[data-testid='progress-counts']").GetAttribute("title"));
        Assert.Equal("47,527 / 47,527", cut.Find("[data-testid='progress-files'] .ci-pc-value").TextContent);
        Assert.Equal("20,090 / 499,153", cut.Find("[data-testid='progress-embeddings'] .ci-pc-value").TextContent);

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de");
        cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Linking()));
        Assert.Equal("Dateien 47.527 / 47.527 · Embeddings 20.090 / 499.153", cut.Find("[data-testid='progress-counts']").GetAttribute("title"));
        Assert.Equal("20.090 / 499.153 Texte", cut.Find("[data-testid='stage-count-embed']").TextContent);
    }

    [Fact]
    public void A_finished_run_keeps_every_stage_bar_with_its_final_state()
    {
        var done = Linking("Succeeded") with
        {
            OverallPercent = 100,
            Stages = Linking().Stages.Select(s => s.Stage == IndexStages.VectorIndex
                ? s with { State = IndexStageStates.Skipped }
                : s with { State = IndexStageStates.Done, Done = s.Total ?? s.Done, Step = null }).ToList(),
        };
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, done).Add(c => c.OnCancel, (Guid _) => { }).Add(c => c.OnPause, (Guid _) => { }));
        Assert.Equal(IndexStages.All, StageOrder(cut));
        Assert.Equal(6, cut.FindAll("li.ci-stage[data-state='done'] .ci-stage-mark-done svg").Count);
        Assert.Equal("skipped", cut.Find("[data-testid='stage-state-vector-index']").TextContent);
        Assert.Equal("100", cut.Find("[data-testid='stage-bar-link']").GetAttribute("aria-valuenow"));
        Assert.Equal("Succeeded", cut.Find("[data-testid='index-progress']").GetAttribute("data-outcome"));
        Assert.Equal(IndexStageStates.Done, cut.Find("[data-testid='stage-total']").GetAttribute("data-state"));
        Assert.StartsWith("took ", cut.Find("[data-testid='overall-eta']").TextContent, StringComparison.Ordinal);
        // No buttons for a run that ended, its details instead.
        Assert.Empty(cut.FindAll("[data-testid='pause-run']"));
        Assert.NotNull(cut.Find("[data-testid='finished-run-details']"));
    }

    [Fact]
    public void A_run_recorded_before_the_stages_were_stored_shows_every_stage_as_not_recorded()
    {
        var older = new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "p", Phase = IndexPhases.Completed, Outcome = "Succeeded", OverallPercent = 100,
            StartedAt = DateTimeOffset.UtcNow.AddHours(-3), FinishedAt = DateTimeOffset.UtcNow.AddHours(-2), Stages = IndexStages.NotRecorded(),
        };
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, older));
        Assert.Equal(IndexStages.All, StageOrder(cut));
        Assert.All(cut.FindAll("li.ci-stage"), e => Assert.Equal(IndexStageStates.NotRecorded, e.GetAttribute("data-state")));
        Assert.Equal("not recorded", cut.Find("[data-testid='stage-state-embed']").TextContent);
        Assert.Equal("", cut.Find("[data-testid='stage-count-embed']").TextContent);
        Assert.Equal("", cut.Find("[data-testid='stage-eta-embed']").TextContent);
        Assert.Equal("0", cut.Find("[data-testid='stage-bar-embed']").GetAttribute("aria-valuenow"));
        Assert.Equal(IndexStageStates.Done, cut.Find("[data-testid='stage-total']").GetAttribute("data-state"));
        Assert.Equal("took 1h 00m", cut.Find("[data-testid='overall-eta']").TextContent);
    }

    [Fact]
    public void Pause_keeps_its_place_while_the_run_pauses()
    {
        var pausing = Linking() with { Phase = IndexPhases.Pausing };
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, pausing).Add(c => c.OnCancel, (Guid _) => { }).Add(c => c.OnPause, (Guid _) => { }));
        Assert.True(cut.Find("[data-testid='pause-run']").HasAttribute("disabled"));
    }

    [Fact]
    public void Every_row_has_all_its_slots_whatever_it_shows()
    {
        // The slots for optional parts are always rendered (empty when there is nothing to say), so a value that appears never moves the others.
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Linking()).Add(c => c.ShowProject, false));
        foreach (var row in cut.FindAll(".ci-stage-head"))
        {
            var slots = row.Children.Select(c => c.ClassList.First(n => n.StartsWith("ci-stage-", StringComparison.Ordinal))).ToArray();
            Assert.Equal(["ci-stage-mark", "ci-stage-name", "ci-stage-state", "ci-stage-count", "ci-stage-pct", "ci-stage-rate", "ci-stage-workers", "ci-stage-time", "ci-stage-detail"], slots);
        }
        Assert.NotNull(cut.Find("[data-testid='progress-file']"));
        // The head's counter line keeps a slot for every counter (files, embeddings, workers, errors), also when there is nothing to count.
        Assert.Equal(["progress-files", "progress-embeddings", "progress-workers", "progress-errors"],
            cut.Find("[data-testid='progress-counts']").Children.Select(c => c.GetAttribute("data-testid")).ToArray());
    }

    [Theory]
    [InlineData("ar", 1, "دفعة واحدة جاهزة للمعالجة على GPU")]
    [InlineData("ar", 2, "دفعتان جاهزتان للمعالجة على GPU")]
    [InlineData("ar", 4, "4 دفعات جاهزة للمعالجة على GPU")]
    [InlineData("de", 4, "4 Stapel (≈ 768 Texte) bereit für die GPU")]
    [InlineData("fr", 1, "1 lot prêt pour le GPU")]
    [InlineData("pt", 4, "4 lotes prontos para a GPU")]
    public void The_prepared_batches_are_said_in_every_language(string language, int batches, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Progress(24_237, batches)).Add(c => c.ShowProject, false));
        Assert.Contains(expected, cut.Find("[data-testid='stage-detail-embed']").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("ar")]
    [InlineData("el")]
    [InlineData("fr")]
    [InlineData("pt")]
    [InlineData("it")]
    [InlineData("es")]
    [InlineData("tr")]
    public void Every_stage_state_count_and_step_is_said_in_every_language(string language)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
        var states = IndexStageStates.All;
        // Running, waiting, done, skipped, running (linking: its step), paused, stopped (not started: the other tests).
        var stages = IndexStages.All.Select((s, i) => new IndexStageProgress(s, s == IndexStages.Link ? IndexStageStates.Running : states[(i + 1) % states.Count],
            1_234, 5_678, null, null, 0, IndexStages.UnitOf(s))
        {
            Step = s == IndexStages.Link ? IndexStageSteps.Resolving : null, ElapsedSeconds = 10,
        }).ToList();
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "p", Phase = IndexPhases.Linking, Stages = stages,
        }));
        foreach (var stage in stages)
        {
            Assert.False(string.IsNullOrWhiteSpace(cut.Find($"[data-testid='stage-state-{stage.Stage}']").TextContent));
            var count = cut.Find($"[data-testid='stage-count-{stage.Stage}']").TextContent;
            if (stage.State is not (IndexStageStates.Pending or IndexStageStates.Skipped))
            {
                Assert.Contains(1_234.ToString("N0", CultureInfo.CurrentCulture), count, StringComparison.Ordinal);
                Assert.Contains(5_678.ToString("N0", CultureInfo.CurrentCulture), count, StringComparison.Ordinal);
                Assert.Matches(@"\p{L}", count);
            }
        }
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid='stage-detail-link']").TextContent));
    }

    /// <summary>A run while it parses: 8 parse workers (6 busy) and 2 embedding sessions on the GPU, the embedding total estimated.</summary>
    private static IndexProgress Parsing() => new()
    {
        RunId = Guid.NewGuid(), ProjectId = "workers-test", Phase = IndexPhases.Indexing, FilesProcessed = 3_000, FilesTotal = 47_527,
        EmbeddingsDone = 14_435, EmbeddingsTotal = 27_293, OverallPercent = 6.5, StartedAt = DateTimeOffset.UtcNow.AddMinutes(-4),
        Stages =
        [
            new IndexStageProgress(IndexStages.Scan, IndexStageStates.Done, 47_527, 47_527, null, null, 0, "files") { ElapsedSeconds = 12 },
            new IndexStageProgress(IndexStages.Parse, IndexStageStates.Running, 3_000, 47_527, 120, 370, 0, "files")
            {
                ElapsedSeconds = 30,
                Workers = Enumerable.Range(1, 8).Select(i => new IndexWorkerProgress($"parse-{i}", $"Worker {i}",
                    i <= 6 ? IndexStageStates.Running : IndexStageStates.Waiting, 300, 12, i <= 6 ? "src/a.cs" : null)).ToList(),
            },
            new IndexStageProgress(IndexStages.Write, IndexStageStates.Running, 2_900, 3_000, null, null, 0, "documents") { ElapsedSeconds = 30 },
            new IndexStageProgress(IndexStages.Corpus, IndexStageStates.Running, 1, 3, null, null, 0, "analyzers")
            {
                ElapsedSeconds = 20, Current = "C# semantic model · src",
            },
            new IndexStageProgress(IndexStages.Embed, IndexStageStates.Running, 14_435, 27_293, 400, 1_200, 0, "texts")
            {
                ElapsedSeconds = 30, EstimatedTotal = 490_000, ComputedAhead = 384,
                Workers =
                [
                    new IndexWorkerProgress("gpu#1", "gpu · session 1", IndexStageStates.Running, 7_400, 200, "192 texts", "gpu: RTX 5080"),
                    new IndexWorkerProgress("gpu#2", "gpu · session 2", IndexStageStates.Waiting, 7_419, 200, null, "gpu: RTX 5080"),
                ],
            },
        ],
    };

    [Fact]
    public void The_embedding_total_is_estimated_from_the_start_and_says_what_it_rests_on()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Parsing()));
        Assert.Equal("14,435 / ≈ 490,000 texts", cut.Find("[data-testid='stage-count-embed']").TextContent);
        Assert.Contains("27,293 found so far", cut.Find("[data-testid='stage-count-embed']").GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal("14,435 / ≈ 490,000", cut.Find("[data-testid='progress-embeddings'] .ci-pc-value").TextContent);
        // The bar is measured against the estimate (14,435 of 490,000 ≈ 2.9 %), not against the texts found so far (53 %).
        Assert.Equal("3", cut.Find("[data-testid='stage-bar-embed']").GetAttribute("aria-valuenow"));
        Assert.Equal("2.9 %", cut.Find("[data-testid='stage-percent-embed']").TextContent);
    }

    [Fact]
    public void Workers_are_counted_per_stage_and_for_the_run_with_how_many_are_busy()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Parsing()));
        Assert.Equal("8 workers", cut.Find("[data-testid='stage-workers-parse']").TextContent);
        Assert.Contains("6 busy now", cut.Find("[data-testid='stage-workers-parse']").GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal("2 workers", cut.Find("[data-testid='stage-workers-embed']").TextContent);
        Assert.Contains("model sessions", cut.Find("[data-testid='stage-workers-embed']").GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal("", cut.Find("[data-testid='stage-workers-write']").TextContent);
        Assert.Equal("10 workers", cut.Find("[data-testid='progress-workers'] .ci-pc-value").TextContent);
        Assert.Contains("7 of them busy", cut.Find("[data-testid='progress-workers']").GetAttribute("title"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_embedding_bar_moves_with_every_computed_batch_and_the_code_analysis_says_what_it_analyzes()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Parsing()));
        var buffer = cut.Find("[data-testid='stage-bar-embed-buffer']");
        Assert.Contains("--ci-b:3.02%", buffer.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Contains("+384 computed, being written", cut.Find("[data-testid='stage-detail-embed']").TextContent, StringComparison.Ordinal);
        Assert.Equal("now: C# semantic model · src", cut.Find("[data-testid='stage-detail-corpus']").TextContent);
        Assert.Equal("1 / 3 analyzers", cut.Find("[data-testid='stage-count-corpus']").TextContent);
        Assert.Contains("once per source folder", cut.Find("[data-testid='stage-count-corpus']").GetAttribute("title"), StringComparison.Ordinal);
        // A stage that ended has no lighter part.
        var done = Parsing() with { Outcome = "Succeeded", FinishedAt = DateTimeOffset.UtcNow, Stages = IndexStages.Settle(Parsing().Stages, "Succeeded") };
        cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, done));
        Assert.Empty(cut.FindAll("[data-testid='stage-bar-embed-buffer']"));
        Assert.Equal("", cut.Find("[data-testid='progress-workers']").TextContent.Trim());
    }

    [Fact]
    public void The_head_has_two_lines_the_project_with_the_current_stage_chip_and_the_labelled_counters()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Parsing()).Add(c => c.Accent, 5)
            .Add(c => c.Resources, (RenderFragment)(b => b.AddMarkupContent(0, "<span data-testid='uses'>GPU</span>"))));
        var view = cut.Find("[data-testid='index-progress']");
        Assert.Contains("ci-progress-card", view.ClassList);
        Assert.Contains("ci-run-accent-1", view.ClassList);
        Assert.Equal("workers-test", cut.Find(".ci-progress-title a").TextContent);
        var chip = cut.Find("[data-testid='progress-phase'] .ci-progress-chip");
        Assert.Equal("Indexing files", chip.TextContent.Trim());
        Assert.NotNull(chip.QuerySelector("svg"));
        Assert.Equal("Files", cut.Find("[data-testid='progress-files'] .ci-pc-label").TextContent);
        Assert.NotNull(cut.Find(".ci-progress-resources [data-testid='uses']"));
        // Every stage row has its icon.
        Assert.Equal(IndexStages.All.Count, cut.FindAll("li.ci-stage .ci-stage-name svg.ci-stage-icon").Count);
        // Whole run explains itself (and All running indexing) in a hint.
        Assert.Contains("All running indexing", cut.Find("[data-testid='whole-run-hint-text']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_whole_run_bar_of_a_running_run_never_moves_backwards()
    {
        var first = Parsing();
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, first with { OverallPercent = 40 }));
        cut.Render(p => p.Add(c => c.Progress, first with { OverallPercent = 35 }));
        Assert.Equal("40 %", cut.Find("[data-testid='progress-percent']").TextContent);
        Assert.Equal("40", cut.Find("[data-testid='overall-progress-bar']").GetAttribute("aria-valuenow"));
        cut.Render(p => p.Add(c => c.Progress, first with { OverallPercent = 41.5 }));
        Assert.Equal("42 %", cut.Find("[data-testid='progress-percent']").TextContent);
        // Another run of the project starts from its own value.
        cut.Render(p => p.Add(c => c.Progress, first with { RunId = Guid.NewGuid(), OverallPercent = 2 }));
        Assert.Equal("2 %", cut.Find("[data-testid='progress-percent']").TextContent);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("ar")]
    [InlineData("el")]
    [InlineData("fr")]
    [InlineData("pt")]
    [InlineData("it")]
    [InlineData("es")]
    [InlineData("tr")]
    public void Workers_estimates_and_hints_are_said_in_every_language(string language)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Parsing()));
        var count = cut.Find("[data-testid='stage-count-embed']").TextContent;
        Assert.Contains("≈", count, StringComparison.Ordinal);
        Assert.Contains(490_000.ToString("N0", CultureInfo.CurrentCulture), count, StringComparison.Ordinal);
        Assert.Matches(@"\p{L}", count);
        Assert.Matches(@"\p{L}", cut.Find("[data-testid='stage-workers-parse']").TextContent);
        Assert.Contains("8", cut.Find("[data-testid='stage-workers-parse']").GetAttribute("title"), StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid='progress-files'] .ci-pc-label").TextContent));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid='whole-run-hint-text']").TextContent));
        foreach (var key in new[] { "RunFilesLabel", "RunEmbeddingsLabel", "WorkersCount", "StageNow", "ComputedAhead", "WholeRunHint", "EstimatedTotalHint" })
            Assert.DoesNotContain(key, cut.Markup, StringComparison.Ordinal);
        if (language != "en")
        {
            Assert.DoesNotContain("8 workers", cut.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("found so far", cut.Markup, StringComparison.Ordinal);
        }
    }
}
