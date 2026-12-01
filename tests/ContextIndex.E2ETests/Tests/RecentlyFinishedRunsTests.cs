// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Indexing.Coordination;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Seven projects whose finished runs the tests put into the server's real progress tracker.</summary>
public sealed class RecentlyFinishedServerFixture : ServerFixture
{
    public const int Projects = 7;

    protected override async Task SeedAsync(AppServer app)
    {
        for (var i = 1; i <= Projects; i++)
            await app.CreateProjectAsync($"p{i}", $"Project {i}", ("docs", app.CopyExample("legacy-docs", $"p{i}"), SourceKind.Documentation));
    }
}

/// <summary>
/// "Recently finished" on the indexing page stays small: folded by default (the open/closed state is remembered per user in the browser),
/// open it lists one compact row of a fixed height per finished run (outcome, project, finished at, duration, files, embeddings, a link to
/// the run page), the newest five first and the rest behind "Show more"; a row's expander shows the full view with every stage bar in its
/// final state, so nothing is lost. At a desktop width and at phone width, left to right and right to left. With
/// CONTEXTINDEX_E2E_SCREENSHOTS the folded, open and expanded states are pictured and their heights written to measure.txt.
/// Regression: three finished runs showed every stage bar of each run, about 1,700 px at 1280 px and 2,800 px at phone width.
/// </summary>
public sealed class RecentlyFinishedRunsTests(RecentlyFinishedServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<RecentlyFinishedServerFixture>(fixture, playwright), IClassFixture<RecentlyFinishedServerFixture>
{
    private const int Finished = 6;

    private IIndexProgressTracker Tracker => Server.Services.GetRequiredService<IIndexProgressTracker>();

    /// <summary>One finished run for each of six projects (all seven stages done, the third failed), p6 the newest.</summary>
    private void FinishRuns()
    {
        for (var i = 1; i <= Finished; i++)
        {
            var started = DateTimeOffset.UtcNow.AddMinutes(-60 + i * 5);
            var stages = IndexStages.All.Select(s => new IndexStageProgress(s, IndexStageStates.Done, 1_200 * i, 1_200 * i, null, null, 0, IndexStages.UnitOf(s))
            {
                ElapsedSeconds = 12 + i,
            }).ToList();
            Tracker.Report(new IndexProgress
            {
                RunId = Guid.NewGuid(), ProjectId = $"p{i}", Phase = IndexPhases.Completed, StartedAt = started, FinishedAt = started.AddSeconds(95 + i * 7),
                FilesTotal = 1_200 * i, FilesProcessed = 1_200 * i, EmbeddingsTotal = 3_400 * i, EmbeddingsDone = 3_400 * i, OverallPercent = 100,
                Errors = i == 3 ? 2 : 0, Stages = stages,
            });
            Tracker.Complete($"p{i}", i == 3 ? nameof(IndexRunStatus.Failed) : nameof(IndexRunStatus.Succeeded));
        }
    }

    [Theory]
    [InlineData("en", 1280)]
    [InlineData("en", 390)]
    [InlineData("ar", 390)]
    public async Task Recently_finished_is_folded_into_compact_rows_whose_stages_open_on_demand(string language, int width)
    {
        FinishRuns();
        await Page.SetViewportSizeAsync(width, 1000);
        await Page.GotoAsync($"/culture/set?culture={language}&returnUrl=%2Findexing");
        await WaitForInteractiveAsync();
        var section = Page.GetByTestId("finished-runs");
        var toggle = section.GetByTestId("finished-runs-toggle");
        var shots = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;
        var heights = new List<string>();
        async Task<double> MeasureAsync(string state)
        {
            var height = await section.EvaluateAsync<double>("e => e.getBoundingClientRect().height");
            heights.Add($"{state}={height.ToString("0.0", CultureInfo.InvariantCulture)}px");
            if (shots is not null)
            {
                Directory.CreateDirectory(shots);
                await Page.GetByTestId("indexing-now").ScreenshotAsync(new() { Path = Path.Combine(shots, $"finished-{language}-{width}-{state}.png") });
            }
            return height;
        }

        // Folded by default: only the header with the number of runs.
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(section.GetByTestId("finished-runs-count")).ToHaveTextAsync(Finished.ToString(CultureInfo.InvariantCulture));
        await Expect(section.GetByTestId("finished-run")).ToHaveCountAsync(0);
        Assert.True(await MeasureAsync("folded") < 60, string.Join(' ', heights));

        // Open: the newest five as one compact row each, no stage bars; the rest behind "Show more".
        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        var rows = section.GetByTestId("finished-run");
        await Expect(rows).ToHaveCountAsync(5);
        Assert.Equal(["p6", "p5", "p4", "p3", "p2"], await rows.EvaluateAllAsync<string[]>("rows => rows.map(r => r.dataset.uiKey)"));
        await Expect(section.Locator("li.ci-stage")).ToHaveCountAsync(0);
        var rowHeights = await section.Locator(".ci-finished-row").EvaluateAllAsync<double[]>("rows => rows.map(r => r.getBoundingClientRect().height)");
        Assert.Single(rowHeights.Distinct());
        Assert.InRange(rowHeights[0], 36, 64);
        var failed = rows.Nth(3);
        await Expect(failed).ToHaveAttributeAsync("data-outcome", nameof(IndexRunStatus.Failed));
        await Expect(failed.GetByTestId("finished-run-errors")).Not.ToBeEmptyAsync();
        await Expect(rows.First.GetByTestId("finished-run-files")).ToContainTextAsync(7_200.ToString("N0", ContextIndex.Web.UiLanguages.FormattingCulture(language)));
        await Expect(rows.First.GetByTestId("finished-run-open")).ToHaveAttributeAsync("href", new System.Text.RegularExpressions.Regex("^/indexing/runs/"));
        var more = section.GetByTestId("finished-runs-more");
        await Expect(more).ToBeVisibleAsync();
        Assert.True(await MeasureAsync("open") < 420, string.Join(' ', heights));
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the page scrolls sideways");

        // A row's expander shows the full view: every stage bar in its final state, in the pipeline's order.
        var stages = await OpenFinishedRunAsync("[data-ui-key=p6]");
        await Expect(stages).ToHaveAttributeAsync("data-outcome", nameof(IndexRunStatus.Succeeded));
        await Expect(stages.Locator("li.ci-stage")).ToHaveCountAsync(IndexStages.All.Count);
        await Expect(stages.Locator("li.ci-stage[data-state=done] .ci-stage-mark-done svg")).ToHaveCountAsync(IndexStages.All.Count);
        Assert.Equal(IndexStages.All, await stages.Locator("li.ci-stage").EvaluateAllAsync<string[]>("rows => rows.map(r => r.dataset.uiKey)"));
        await MeasureAsync("expanded");
        // The other rows keep their height while one is expanded.
        Assert.Single((await section.Locator(".ci-finished-row").EvaluateAllAsync<double[]>("rows => rows.map(r => r.getBoundingClientRect().height)")).Distinct());
        await rows.First.GetByTestId("finished-run-expand").ClickAsync();
        await Expect(section.Locator("li.ci-stage")).ToHaveCountAsync(0);

        // "Show more" lists the older runs, "Show fewer" folds them again.
        await more.ClickAsync();
        await Expect(rows).ToHaveCountAsync(Finished);
        await more.ClickAsync();
        await Expect(rows).ToHaveCountAsync(5);

        // The open list is remembered for this user (browser storage) across a reload.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(rows).ToHaveCountAsync(5);
        await toggle.ClickAsync();
        await Expect(section.GetByTestId("finished-run")).ToHaveCountAsync(0);
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");

        if (shots is not null)
            await File.AppendAllTextAsync(Path.Combine(shots, "measure.txt"), $"{DateTime.Now:O} {language} width={width} {string.Join(' ', heights)}{Environment.NewLine}");
        await AssertHealthyAsync();
    }
}
