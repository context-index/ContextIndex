// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Indexing.Coordination;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>One project whose live progress the tests drive through the server's real progress tracker (a simulated run).</summary>
public sealed class IndexingProgressServerFixture : ServerFixture
{
    protected override async Task SeedAsync(AppServer app) =>
        await app.CreateProjectAsync("alpha", "Alpha", ("docs", app.CopyExample("legacy-docs", "alpha"), SourceKind.Documentation));
}

/// <summary>
/// "Indexing now" during a run: every stage bar is there from the first update to after the run, in the pipeline's order (no bar appears or
/// vanishes as the run goes from stage to stage), and the card does not change its height or move while the counters, the phase, the time
/// left, the prepared batches, the steps and the current file change (layout-shift score 0, constant bounding box), in English, German,
/// Arabic (right to left) and Greek, on a desktop and at phone width. The run is simulated: its snapshots go through the server's real
/// progress tracker, so the page, the circuit and the browser are the real ones and every update can be timed. Regression: while linking
/// ran only three bars were shown, Scanning and Writing documents had vanished, and the card grew and shrank with the texts.
/// </summary>
public sealed class IndexingProgressLayoutTests(IndexingProgressServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<IndexingProgressServerFixture>(fixture, playwright), IClassFixture<IndexingProgressServerFixture>
{
    /// <summary>Longer than the tracker's notification interval, so every simulated update reaches the page.</summary>
    private static readonly TimeSpan Step = IndexProgressTracker.NotifyInterval + TimeSpan.FromMilliseconds(120);

    private const string RecorderScript = """
        () => {
            const section = () => document.querySelector('[data-testid=indexing-now]');
            const card = () => document.querySelector('[data-testid=indexing-now] [role=status] [data-testid=index-progress]');
            const state = { samples: [], shift: 0, moved: 0, sources: [], timer: 0 };
            const observer = new PerformanceObserver(list => {
                for (const e of list.getEntries()) {
                    if (e.hadRecentInput) continue;
                    const s = section();
                    const sources = (e.sources || []).filter(x => x.node && s && s.contains(x.node));
                    if (sources.length === 0) continue;
                    state.shift += e.value;
                    // A box that moved or changed its size (text nodes count when only their text changes, see the summary).
                    const geometry = x => [x.currentRect.x - x.previousRect.x, x.currentRect.y - x.previousRect.y, x.currentRect.width - x.previousRect.width,
                        x.currentRect.height - x.previousRect.height].some(d => Math.abs(d) >= 0.5);
                    if (sources.some(x => x.node.nodeType === 1 && geometry(x))) state.moved += e.value;
                    for (const x of sources) {
                        const el = x.node.nodeType === 3 ? x.node.parentElement : x.node;
                        const name = `${x.node.nodeName}<${el.nodeName}.${(el.getAttribute('class') || '').split(' ').filter(c => !c.startsWith('b-')).slice(0, 2).join('.')}>`;
                        state.sources.push(`${name} dx=${Math.round(x.currentRect.x - x.previousRect.x)} dy=${Math.round(x.currentRect.y - x.previousRect.y)} dw=${Math.round(x.currentRect.width - x.previousRect.width)} dh=${Math.round(x.currentRect.height - x.previousRect.height)} '${(x.node.textContent || '').slice(0, 30)}'`);
                    }
                }
            });
            observer.observe({ type: 'layout-shift', buffered: false });
            const sample = () => {
                const c = card();
                const s = section();
                if (!c || !s) { state.samples.push(null); return; }
                const box = c.getBoundingClientRect();
                const rows = [...c.querySelectorAll('li.ci-stage')];
                state.samples.push({
                    height: box.height, top: box.top - s.getBoundingClientRect().top, section: s.getBoundingClientRect().height,
                    stages: rows.map(r => r.dataset.uiKey).join(','), states: rows.map(r => r.dataset.state).join(','),
                    rows: [...c.querySelectorAll('.ci-stage-head')].map(h => Math.round(h.getBoundingClientRect().height * 10) / 10).join(','),
                    percent: (() => { const p = c.querySelector('[data-testid=progress-percent]').getBoundingClientRect(); return Math.round(p.left) + ':' + Math.round(p.top - box.top); })(),
                    text: c.querySelector('[data-testid=progress-counts]').textContent,
                });
            };
            sample();
            state.timer = setInterval(sample, 40);
            state.stop = () => { clearInterval(state.timer); observer.disconnect(); sample(); return JSON.stringify({ samples: state.samples, shift: state.shift, moved: state.moved, sources: state.sources }); };
            window.__ciProgress = state;
        }
        """;

    private sealed record Sample(double Height, double Top, double Section, string Stages, string States, string Rows, string Percent, string Text);

    private sealed record Recording(List<Sample?> Samples, double Shift, double Moved, List<string> Sources)
    {
        public string Describe()
        {
            var text = new StringBuilder();
            text.Append(CultureInfo.InvariantCulture, $"layout-shift {Shift:0.0000} (boxes that moved: {Moved:0.0000}); {Samples.Count} samples\n");
            foreach (var source in Sources.Distinct().Take(20)) text.Append("  ").Append(source).Append('\n');
            foreach (var group in Samples.OfType<Sample>().GroupBy(s => (s.Height, s.Rows, s.Percent)).Take(10))
                text.Append(CultureInfo.InvariantCulture, $"  height {group.Key.Height:0.#} rows [{group.Key.Rows}] percent {group.Key.Percent}: {group.Count()}× e.g. '{group.First().Text}' {group.First().States}\n");
            return text.ToString();
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private IIndexProgressTracker Tracker => Server.Services.GetRequiredService<IIndexProgressTracker>();

    /// <summary>
    /// The snapshots of a whole run, as the pipeline reports them (every stage in every update): the scan discovering files without a total,
    /// the file stage, code analysis, linking finding mentions (no total) and resolving references, embedding with its prepared batches and an
    /// estimate that comes and goes, a device pause with its reason, the vector index, and the end; with a current file of changing length,
    /// errors that appear and every phase.
    /// </summary>
    private static List<IndexProgress> Run(Guid runId)
    {
        var started = DateTimeOffset.UtcNow;
        var list = new List<IndexProgress>();
        const long files = 47_527, documents = 31_200, references = 480_000, texts = 499_153;
        string[] paths = ["src/a.md", "docs/architecture/decisions/0042-a-very-long-decision-record-name-that-goes-on-and-on-and-on.md", "x.md"];
        IndexStageProgress S(string stage, string state, long done = 0, long? total = null, double? rate = null, double? eta = null, int queue = 0) =>
            new(stage, state, done, total, rate, eta, queue, IndexStages.UnitOf(stage))
            {
                ElapsedSeconds = state == IndexStageStates.Pending ? null : 30 + done % 97, QueuedItems = queue * 192,
                QueueDevice = queue > 0 ? EmbeddingDeviceKinds.Gpu : null,
            };
        void Add(string phase, int errors, params IndexStageProgress[] stages)
        {
            var i = list.Count;
            list.Add(new IndexProgress
            {
                RunId = runId, ProjectId = "alpha", Phase = phase, StartedAt = started,
                FilesTotal = (int)(stages[0].Total ?? stages[0].Done), FilesProcessed = (int)stages[1].Done,
                EmbeddingsTotal = (int)(stages[5].Total ?? 0), EmbeddingsDone = (int)stages[5].Done, Errors = errors,
                CurrentSource = "docs", CurrentFile = i % 4 == 3 ? null : paths[i % paths.Length],
                Stages = stages, OverallPercent = Math.Min(99.9, i * 4.1), EtaSeconds = i % 3 == 0 ? null : 14_000 - i * 400,
            });
        }
        const string P = IndexStageStates.Pending, R = IndexStageStates.Running, W = IndexStageStates.Waiting, D = IndexStageStates.Done;
        var pendingAfterScan = new[] { S(IndexStages.Parse, P), S(IndexStages.Write, P), S(IndexStages.Corpus, P), S(IndexStages.Link, P), S(IndexStages.Embed, P), S(IndexStages.VectorIndex, P) };
        Add(IndexPhases.Starting, 0, [S(IndexStages.Scan, P), .. pendingAfterScan]);
        for (var k = 1; k <= 3; k++)
            Add(IndexPhases.Scanning, 0, [S(IndexStages.Scan, R, k * 12_000) with { Step = IndexStageSteps.Discovering }, .. pendingAfterScan]);
        var scanned = S(IndexStages.Scan, D, files, files);
        for (var k = 1; k <= 6; k++)
        {
            var parsed = files * k / 6;
            Add(IndexPhases.Indexing, k > 3 ? 2 : 0, scanned,
                S(IndexStages.Parse, k == 6 ? D : R, parsed, files, 61.5 * k, k % 2 == 0 ? null : 600 - k * 90) with { Workers = Workers("parse", k == 6 ? 0 : 8 - k % 3, 8) },
                S(IndexStages.Write, k == 6 ? D : R, documents * k / 6, documents * k / 6 + (k == 6 ? 0 : 400), 40.2),
                S(IndexStages.Corpus, P), S(IndexStages.Link, P),
                S(IndexStages.Embed, k % 2 == 0 ? R : W, 300 * k, texts / 20 * k, k > 2 ? 19.2 : null, k > 3 ? 24_000 : null, k % 3 == 0 ? 0 : 4) with
                {
                    EstimatedTotal = k is > 1 and < 6 ? texts + k * 1_000 : null, ComputedAhead = k % 2 == 0 ? 384 : 0, Workers = Workers("gpu", k % 2, 2),
                },
                S(IndexStages.VectorIndex, P));
        }
        var parseDone = S(IndexStages.Parse, D, files, files);
        var writeDone = S(IndexStages.Write, D, documents, documents);
        for (var k = 1; k <= 3; k++)
            Add(IndexPhases.AnalyzingCorpus, 2, scanned, parseDone, writeDone,
                S(IndexStages.Corpus, k == 3 ? D : R, k, 3) with { Current = k == 3 ? null : $"C# semantic model · docs folder number {k}" }, S(IndexStages.Link, P),
                S(IndexStages.Embed, R, 2_000 + 1_000 * k, texts, 21.5, null, 4), S(IndexStages.VectorIndex, P));
        var corpusDone = S(IndexStages.Corpus, D, 3, 3);
        for (var k = 0; k < 2; k++)
            Add(IndexPhases.Linking, 2, scanned, parseDone, writeDone, corpusDone, S(IndexStages.Link, R, 0, null, 0) with { Step = IndexStageSteps.Mentions },
                S(IndexStages.Embed, R, 6_000 + 1_000 * k, texts, 21.5, 13_940, k), S(IndexStages.VectorIndex, P));
        for (var k = 1; k <= 3; k++)
            Add(IndexPhases.Linking, 2, scanned, parseDone, writeDone, corpusDone,
                S(IndexStages.Link, k == 3 ? D : R, references * k / 3, references, 8_000) with { Step = k == 3 ? null : IndexStageSteps.Resolving },
                S(IndexStages.Embed, R, 9_000 + 1_000 * k, texts, 21.5, 13_000, 4), S(IndexStages.VectorIndex, P));
        var linkDone = S(IndexStages.Link, D, references, references);
        Add(IndexPhases.Embedding, 2, scanned, parseDone, writeDone, corpusDone, linkDone,
            S(IndexStages.Embed, IndexStageStates.Paused, 20_090, texts) with { Note = "The embedding model waits for the GPU that made the stored vectors (it is busy right now); it continues when the GPU is free." },
            S(IndexStages.VectorIndex, P));
        for (var k = 1; k <= 3; k++)
            Add(IndexPhases.Embedding, 2, scanned, parseDone, writeDone, corpusDone, linkDone, S(IndexStages.Embed, k == 3 ? D : R, texts * k / 3, texts, 1_234.5, 3_600 / k, 4),
                S(IndexStages.VectorIndex, P));
        var embedDone = S(IndexStages.Embed, D, texts, texts);
        Add(IndexPhases.BuildingVectorIndex, 2, scanned, parseDone, writeDone, corpusDone, linkDone, embedDone, S(IndexStages.VectorIndex, R) with { Step = IndexStageSteps.BuildingIndex });
        return list;
    }

    /// <summary>The workers of a stage: <paramref name="busy"/> of <paramref name="count"/> work on an item.</summary>
    private static List<IndexWorkerProgress> Workers(string prefix, int busy, int count) =>
        Enumerable.Range(1, count).Select(i => new IndexWorkerProgress($"{prefix}-{i}", $"{prefix} {i}", i <= busy ? IndexStageStates.Running : IndexStageStates.Waiting,
            i * 10, 2, i <= busy ? "item" : null, prefix == "gpu" ? "gpu: GPU 0" : null)).ToList();

    private async Task<Recording> RecordRunAsync(Guid runId)
    {
        var updates = Run(runId);
        // The first update starts the run on the page; the recording covers every later one.
        Tracker.Report(updates[0]);
        var card = Page.GetByTestId("indexing-now").Locator("[role=status] [data-testid=index-progress]");
        await Expect(card).ToHaveAttributeAsync("data-run", runId.ToString());
        await Expect(card.Locator("li.ci-stage")).ToHaveCountAsync(IndexStages.All.Count);
        // The card's appearance (and the section's row for all runs above it) is painted before the recording starts: its layout-shift
        // entry belongs to the start of the run, not to an update.
        await Page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(r, 250))))");
        await Page.EvaluateAsync(RecorderScript);
        foreach (var update in updates.Skip(1))
        {
            await Task.Delay(Step, TestContext.Current.CancellationToken);
            Tracker.Report(update with { UpdatedAt = DateTimeOffset.UtcNow });
        }
        // The last update is on the page.
        await Expect(card.Locator("[data-testid=stage-vector-index]")).ToHaveAttributeAsync("data-state", IndexStageStates.Running);
        await Task.Delay(Step, TestContext.Current.CancellationToken);
        var json = await Page.EvaluateAsync<string>("() => window.__ciProgress.stop()");
        // The card as a picture when CONTEXTINDEX_E2E_SCREENSHOTS names a folder (after the recording: no influence on it).
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            var size = Page.ViewportSize;
            await Page.GetByTestId("indexing-now").ScreenshotAsync(new()
            {
                Path = Path.Combine(directory, $"indexing-progress-{await Page.Locator("html").GetAttributeAsync("lang")}-{size?.Width}.png"),
            });
        }
        return JsonSerializer.Deserialize<Recording>(json, Json)!;
    }

    [Theory]
    [InlineData("en", 1280)]
    [InlineData("de", 1280)]
    [InlineData("ar", 1280)]
    [InlineData("el", 1280)]
    [InlineData("en", 390)]
    [InlineData("ar", 390)]
    [InlineData("de", 700)]
    public async Task Every_stage_bar_stays_in_its_place_and_the_card_keeps_its_height_during_the_whole_run(string language, int width)
    {
        await Page.SetViewportSizeAsync(width, 1000);
        await Page.GotoAsync($"/culture/set?culture={language}&returnUrl=%2Findexing");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", language);
        var runId = Guid.NewGuid();
        var recording = await RecordRunAsync(runId);
        var samples = recording.Samples.OfType<Sample>().ToList();

        // Every update showed every stage, in the pipeline's order, from the first update to the last.
        Assert.True(samples.Count >= 30, $"only {samples.Count} samples\n{recording.Describe()}");
        Assert.Equal(recording.Samples.Count, samples.Count);
        var order = string.Join(',', IndexStages.All);
        Assert.All(samples, s => Assert.Equal(order, s.Stages));
        // The stages went through their states (not started → running → done) while the run worked.
        Assert.Contains(samples, s => s.States.Split(',').All(st => st == IndexStageStates.Pending));
        Assert.Contains(samples, s => s.States.StartsWith("done,done,done,done,done,done,running", StringComparison.Ordinal));

        // No layout shift: no element of the section moves or changes its size (the layout-shift entries of the browser whose sources include
        // a box with a different place or size), and the card, its rows, the percent and the whole section keep their size and place. The
        // browser also reports a text node whose text changes in a right-aligned slot (numbers, Arabic) as shifted, with unchanged boxes:
        // that part of the score is only the new text and stays below the threshold the other layout tests use.
        Assert.True(recording.Moved == 0, recording.Describe());
        Assert.True(recording.Shift < 0.1, recording.Describe());
        Assert.True(samples.Max(s => s.Height) - samples.Min(s => s.Height) < 0.5, "card height changed\n" + recording.Describe());
        Assert.True(samples.Max(s => s.Section) - samples.Min(s => s.Section) < 0.5, "section height changed\n" + recording.Describe());
        Assert.True(samples.Max(s => s.Top) - samples.Min(s => s.Top) < 0.5, "card moved\n" + recording.Describe());
        Assert.Single(samples.Select(s => s.Rows).Distinct());
        Assert.Single(samples.Select(s => s.Percent).Distinct());
        // The counters of the head line use the culture's digit grouping, like the stage rows.
        Assert.Contains(samples, s => s.Text.Contains(47_527.ToString("N0", Ui(language)), StringComparison.Ordinal));

        // After the run: the view stays, every stage in its final state with a check mark.
        var final = Run(runId)[^1];
        Tracker.Report(final with
        {
            Phase = IndexPhases.Completed, OverallPercent = 100, EtaSeconds = null, CurrentFile = null,
            Stages = final.Stages.Select(s => s with { State = IndexStageStates.Done, Done = s.Total ?? s.Done }).ToList(),
        });
        Tracker.Complete("alpha", nameof(IndexRunStatus.Succeeded));
        // "Recently finished" is folded (one compact row per run); the row's expander shows the full view.
        var finished = await OpenFinishedRunAsync($"[data-run='{runId}']");
        await Expect(finished).ToBeVisibleAsync();
        await Expect(finished).ToHaveAttributeAsync("data-outcome", nameof(IndexRunStatus.Succeeded));
        await Expect(finished.Locator("li.ci-stage")).ToHaveCountAsync(IndexStages.All.Count);
        await Expect(finished.Locator("li.ci-stage[data-state=done] .ci-stage-mark-done svg")).ToHaveCountAsync(IndexStages.All.Count);
        Assert.Equal(IndexStages.All, await finished.Locator("li.ci-stage").EvaluateAllAsync<string[]>("rows => rows.map(r => r.dataset.uiKey)"));
        await AssertHealthyAsync();
    }

    private static CultureInfo Ui(string language) => ContextIndex.Web.UiLanguages.FormattingCulture(language);

    [Fact]
    public async Task The_bars_move_calmly_pause_in_hidden_tabs_and_stand_still_under_reduced_motion()
    {
        await Page.SetViewportSizeAsync(1280, 1000);
        await GotoAsync("/indexing");
        var runId = Guid.NewGuid();
        var update = Run(runId)[13];
        Tracker.Report(update);
        var card = Page.GetByTestId("indexing-now").Locator("[role=status] [data-testid=index-progress]");
        await Expect(card).ToHaveAttributeAsync("data-run", runId.ToString());
        const string Motion = """
            card => {
                const fill = sel => card.querySelector(`[data-testid=${sel}] .ci-progress-fill`);
                const shimmer = getComputedStyle(fill('stage-bar-embed'), '::after');
                const pulse = getComputedStyle(fill('stage-bar-link'));
                const determinate = getComputedStyle(fill('stage-bar-parse'));
                return JSON.stringify({
                    shimmer: shimmer.animationName, shimmerDuration: shimmer.animationDuration, shimmerState: shimmer.animationPlayState,
                    pulse: pulse.animationName, pulseDuration: pulse.animationDuration, pulseState: pulse.animationPlayState,
                    width: determinate.width === getComputedStyle(fill('stage-bar-parse').parentElement).width, transition: determinate.transitionProperty,
                });
            }
            """;
        // Full motion: a slow shimmer on running bars, a slow pulse where no count exists (linking finds mentions), transform-only fills.
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.NoPreference });
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(card).ToHaveAttributeAsync("data-run", runId.ToString());
        using (var motion = JsonDocument.Parse(await card.EvaluateAsync<string>(Motion)))
        {
            var m = motion.RootElement;
            Assert.StartsWith("ci-calm-shimmer", m.GetProperty("shimmer").GetString(), StringComparison.Ordinal);
            Assert.InRange(Seconds(m.GetProperty("shimmerDuration").GetString()!), 2.5, 3.0);
            Assert.StartsWith("ci-calm-pulse", m.GetProperty("pulse").GetString(), StringComparison.Ordinal);
            Assert.InRange(Seconds(m.GetProperty("pulseDuration").GetString()!), 2.5, 3.0);
            Assert.True(m.GetProperty("width").GetBoolean(), "a determinate fill keeps its full width (it moves with transform)");
            Assert.Equal("transform", m.GetProperty("transition").GetString());
        }
        // A hidden tab: every animation of the bars is paused.
        await Page.EvaluateAsync("() => document.documentElement.classList.add('ci-tab-hidden')");
        using (var hidden = JsonDocument.Parse(await card.EvaluateAsync<string>(Motion)))
        {
            Assert.Equal("paused", hidden.RootElement.GetProperty("shimmerState").GetString());
            Assert.Equal("paused", hidden.RootElement.GetProperty("pulseState").GetString());
        }
        await Page.EvaluateAsync("() => document.documentElement.classList.remove('ci-tab-hidden')");

        // Reduced motion: nothing moves.
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(card).ToHaveAttributeAsync("data-run", runId.ToString());
        using (var reduced = JsonDocument.Parse(await card.EvaluateAsync<string>(Motion)))
        {
            Assert.Equal("none", reduced.RootElement.GetProperty("shimmer").GetString());
            Assert.Equal("none", reduced.RootElement.GetProperty("pulse").GetString());
        }
        Tracker.Complete("alpha", nameof(IndexRunStatus.Cancelled));
        // "Recently finished" is folded (one compact row per run); the row's expander shows the full view.
        var finished = await OpenFinishedRunAsync($"[data-run='{runId}']");
        await Expect(finished).ToHaveAttributeAsync("data-outcome", nameof(IndexRunStatus.Cancelled));
        // A cancelled run: the stages that were working are stopped, the others keep their state; none is removed.
        await Expect(finished.Locator("li.ci-stage")).ToHaveCountAsync(IndexStages.All.Count);
        await Expect(finished.Locator("li.ci-stage[data-state=stopped]")).Not.ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    /// <summary>
    /// A real run of the project, then a server restart (the in-memory progress is gone): the indexing page ("Recently finished"), the run
    /// page, the project page ("Last run") and its statistics still show every stage bar in its final state, from the stages stored with the
    /// run; a run recorded before they were stored shows every stage as "not recorded".
    /// </summary>
    [Fact]
    public async Task Every_stage_bar_survives_a_server_restart()
    {
        var run = await Server.IndexAndWaitAsync("alpha");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        Assert.False(string.IsNullOrEmpty(run.StagesJson));
        await Fixture.RestartAsync(new Dictionary<string, string?>());
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);

        async Task ExpectAllStagesAsync(ILocator view)
        {
            await Expect(view).ToBeVisibleAsync();
            await Expect(view).ToHaveAttributeAsync("data-outcome", nameof(IndexRunStatus.Succeeded));
            await Expect(view.Locator("li.ci-stage")).ToHaveCountAsync(IndexStages.All.Count);
            Assert.Equal(IndexStages.All, await view.Locator("li.ci-stage").EvaluateAllAsync<string[]>("rows => rows.map(r => r.dataset.uiKey)"));
            var states = await view.Locator("li.ci-stage").EvaluateAllAsync<string[]>("rows => rows.map(r => r.dataset.state)");
            Assert.All(states, s => Assert.True(s is IndexStageStates.Done or IndexStageStates.Skipped, $"stored state {s}"));
            await Expect(view.Locator("[data-testid=stage-scan] .ci-stage-mark-done svg")).ToHaveCountAsync(1);
        }

        await GotoAsync("/indexing");
        await ExpectAllStagesAsync(await OpenFinishedRunAsync($"[data-run='{run.Id}']"));
        await GotoAsync("/indexing/runs/" + run.Id);
        await ExpectAllStagesAsync(Page.GetByTestId("run-progress").GetByTestId("index-progress"));
        await GotoAsync("/projects/alpha");
        await ExpectAllStagesAsync(Page.Locator("[data-ui-id='projects.id.indexing-now'] [data-testid=index-progress]"));
        await GotoAsync("/projects/alpha/statistics");
        await ExpectAllStagesAsync(Page.Locator("[data-ui-id='projects.id.statistics.indexing-now'] [data-testid=index-progress]"));

        // A run recorded before the stages were stored with it.
        await Server.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndex.Modules.Indexing.IIndexingDb>();
            var stored = await db.IndexRuns.SingleAsync(r => r.Id == run.Id);
            stored.StagesJson = null;
            await db.SaveChangesAsync();
        });
        await GotoAsync("/indexing/runs/" + run.Id);
        var older = Page.GetByTestId("run-progress").GetByTestId("index-progress");
        await Expect(older.Locator("li.ci-stage")).ToHaveCountAsync(IndexStages.All.Count);
        await Expect(older.Locator($"li.ci-stage[data-state='{IndexStageStates.NotRecorded}']")).ToHaveCountAsync(IndexStages.All.Count);
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Two runs side by side: each is a card with its own accent colour; the head says the project and its current stage (a chip with its
    /// icon), then the labelled counters (files, embeddings with the estimate of the final total, workers); every stage row has its icon and
    /// its workers; "All running indexing" adds the files, texts and workers of all runs and what the server uses (CPU, every GPU, a link to
    /// the system monitor); both "Whole run" and "All running indexing" explain themselves in a hint. With CONTEXTINDEX_E2E_SCREENSHOTS the
    /// section is pictured in the dark and the light theme.
    /// </summary>
    [Theory]
    [InlineData("en", 1280)]
    [InlineData("ar", 1280)]
    [InlineData("en", 390)]
    [InlineData("ar", 390)]
    public async Task Several_runs_are_cards_with_their_accent_workers_estimates_devices_and_totals(string language, int width)
    {
        await Page.SetViewportSizeAsync(width, 1400);
        await Page.GotoAsync($"/culture/set?culture={language}&returnUrl=%2Findexing");
        await WaitForInteractiveAsync();
        var runs = new[] { (Id: Guid.NewGuid(), Project: "alpha"), (Id: Guid.NewGuid(), Project: "beta-docs") };
        foreach (var (id, project) in runs)
            Tracker.Report(Run(id)[project == "alpha" ? 7 : 11] with { ProjectId = project, UpdatedAt = DateTimeOffset.UtcNow });
        var section = Page.GetByTestId("indexing-now");
        var cards = section.Locator("[role=status] [data-testid=index-progress]");
        await Expect(cards).ToHaveCountAsync(2);
        var accents = await cards.EvaluateAllAsync<string[]>("cards => cards.map(c => getComputedStyle(c).borderInlineStartColor)");
        Assert.NotEqual(accents[0], accents[1]);
        Assert.All(await cards.EvaluateAllAsync<string[]>("cards => cards.map(c => c.className)"), c => Assert.Contains("ci-progress-card", c, StringComparison.Ordinal));

        var alpha = cards.Nth(0);
        await Expect(alpha.GetByTestId("progress-phase").Locator(".ci-progress-chip svg")).ToHaveCountAsync(1);
        await Expect(alpha.Locator("li.ci-stage .ci-stage-name svg.ci-stage-icon")).ToHaveCountAsync(IndexStages.All.Count);
        await Expect(alpha.GetByTestId("stage-count-embed")).ToContainTextAsync("≈");
        await Expect(alpha.GetByTestId("progress-embeddings")).ToContainTextAsync("≈");
        await Expect(alpha.GetByTestId("stage-workers-parse")).ToContainTextAsync(8.ToString(CultureInfo.InvariantCulture));
        await Expect(alpha.GetByTestId("progress-workers")).ToContainTextAsync(10.ToString(CultureInfo.InvariantCulture));
        await Expect(alpha.GetByTestId("stage-bar-embed-buffer")).ToHaveCountAsync(1);
        // The administrator sees what each run and the server use.
        await Expect(alpha.GetByTestId("run-resources-alpha")).ToBeVisibleAsync();
        var overall = section.GetByTestId("indexing-overall-panel");
        await Expect(overall.GetByTestId("indexing-overall")).ToHaveAttributeAsync("data-runs", "2");
        await Expect(overall.GetByTestId("indexing-overall-workers")).ToContainTextAsync(10.ToString(CultureInfo.InvariantCulture));
        await Expect(overall.GetByTestId("indexing-overall-server-link")).ToHaveAttributeAsync("href", "/monitoring/system");
        // The server line fills in with the live clock (or says that monitoring is off on this server).
        await Expect(overall.Locator("[data-testid=indexing-overall-server-host-cpu], [data-testid=indexing-overall-server-off]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

        // The hints explain the two totals.
        await alpha.GetByTestId("whole-run-hint").Locator("button").ClickAsync();
        await Expect(alpha.GetByTestId("whole-run-hint-text")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await overall.GetByTestId("indexing-overall-hint").Locator("button").ClickAsync();
        await Expect(overall.GetByTestId("indexing-overall-hint-text")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");

        // Nothing sticks out of the page at phone width.
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the page scrolls sideways");

        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            // Let the live line tick once and the bars glide to their values.
            await Page.WaitForTimeoutAsync(2_000);
            foreach (var theme in new[] { "dark", "light" })
            {
                await Page.EvaluateAsync("t => document.documentElement.setAttribute('data-theme', t)", theme);
                await Page.WaitForTimeoutAsync(300);
                await section.ScreenshotAsync(new() { Path = Path.Combine(directory, $"indexing-cards-{language}-{width}-{theme}.png") });
            }
        }
        foreach (var (id, project) in runs) Tracker.Complete(project, nameof(IndexRunStatus.Cancelled));
        await AssertHealthyAsync();
    }

    private static double Seconds(string duration) =>
        double.Parse(duration.Split(',')[0].Trim().TrimEnd('s'), CultureInfo.InvariantCulture);
}
