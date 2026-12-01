// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Usage;
using ContextIndex.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Tests;

/// <summary>
/// "Recently finished" on the indexing page: folded by default (the open/closed state comes from the browser storage of the user, and
/// storage that fails leaves it folded), open one compact row per run (the newest five, the rest behind "Show more"), each row's expander
/// shows the full view with every stage bar in its final state, and opening, expanding and "Show more" are counted as feature usage.
/// </summary>
public sealed class FinishedRunListTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly FeatureUsageCounters counters = new();

    public FinishedRunListTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddSingleton(counters);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    /// <summary>Finished runs of <paramref name="count"/> projects, newest first, every stage done.</summary>
    private static IReadOnlyList<IndexProgress> Runs(int count) => Enumerable.Range(1, count).Select(i =>
    {
        var finished = DateTimeOffset.UtcNow.AddMinutes(-i);
        return new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = $"project-{i}", Phase = IndexPhases.Completed, Outcome = nameof(IndexRunStatus.Succeeded),
            StartedAt = finished.AddSeconds(-125), FinishedAt = finished, FilesProcessed = 12_034, FilesTotal = 12_034, EmbeddingsDone = 40_120,
            EmbeddingsTotal = 40_120, OverallPercent = 100,
            Stages = IndexStages.All.Select(s => new IndexStageProgress(s, IndexStageStates.Done, 10, 10, null, null, 0, IndexStages.UnitOf(s)) { ElapsedSeconds = 5 }).ToList(),
        };
    }).ToList();

    private IRenderedComponent<FinishedRunList> Render(int count, string? user = "u1") =>
        context.Render<FinishedRunList>(p => p.Add(c => c.Runs, Runs(count)).Add(c => c.UserId, user));

    [Fact]
    public void Folded_by_default_then_one_compact_row_per_run_with_show_more_and_the_stages_on_demand()
    {
        var cut = Render(7);
        var toggle = cut.WaitForElement("[data-testid=finished-runs-toggle]");
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal("7", cut.Find("[data-testid=finished-runs-count]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=finished-run]"));

        toggle.Click();
        cut.WaitForAssertion(() => Assert.Equal(FinishedRunList.Shown, cut.FindAll("[data-testid=finished-run]").Count));
        Assert.Empty(cut.FindAll("li.ci-stage"));
        var row = cut.Find("[data-testid=finished-run]");
        Assert.Equal("project-1", row.GetAttribute("data-ui-key"));
        Assert.Equal("Succeeded", row.GetAttribute("data-outcome"));
        Assert.Contains("12,034", cut.Find("[data-testid=finished-run-files]").TextContent, StringComparison.Ordinal);
        Assert.Contains("40,120", cut.Find("[data-testid=finished-run-embeddings]").TextContent, StringComparison.Ordinal);
        Assert.Equal("2m 05s", cut.Find("[data-testid=finished-run-took]").TextContent);
        Assert.StartsWith("/indexing/runs/", cut.Find("[data-testid=finished-run-open]").GetAttribute("href"), StringComparison.Ordinal);
        Assert.Equal("Show 2 more", cut.Find("[data-testid=finished-runs-more]").TextContent.Trim());

        // The expander shows every stage bar of the run, in the pipeline's order, and hides them again.
        cut.Find("[data-testid=finished-run-expand]").Click();
        var stages = cut.FindAll("[data-testid=finished-run-stages] li.ci-stage");
        Assert.Equal(IndexStages.All, stages.Select(s => s.GetAttribute("data-ui-key")!).ToArray());
        Assert.All(stages, s => Assert.Equal(IndexStageStates.Done, s.GetAttribute("data-state")));
        Assert.Equal("true", cut.Find("[data-testid=finished-run-expand]").GetAttribute("aria-expanded"));
        cut.Find("[data-testid=finished-run-expand]").Click();
        Assert.Empty(cut.FindAll("li.ci-stage"));

        cut.Find("[data-testid=finished-runs-more]").Click();
        Assert.Equal(7, cut.FindAll("[data-testid=finished-run]").Count);
        Assert.Equal("Show fewer", cut.Find("[data-testid=finished-runs-more]").TextContent.Trim());

        // The open state is stored for the user; opening, expanding and "Show more" are counted (allow-listed keys).
        Assert.Contains(context.JSInterop.Invocations, i => i.Identifier == "localStorage.setItem" && Equals(i.Arguments[0], FinishedRunList.StateKey + "u1") && Equals(i.Arguments[1], "1"));
        var counts = counters.Snapshot();
        Assert.Equal(1, counts[FeatureUsageKeys.Key(FeatureUsageKeys.Feature, "indexing.finished-runs.opened")]);
        Assert.Equal(1, counts[FeatureUsageKeys.Key(FeatureUsageKeys.Feature, "indexing.finished-runs.run-expanded")]);
        Assert.Equal(1, counts[FeatureUsageKeys.Key(FeatureUsageKeys.Feature, "indexing.finished-runs.show-more")]);
    }

    [Fact]
    public void The_remembered_state_opens_the_list_and_failing_storage_leaves_it_folded()
    {
        context.JSInterop.Setup<string?>("localStorage.getItem", FinishedRunList.StateKey + "u1").SetResult("1");
        var open = Render(3);
        open.WaitForAssertion(() => Assert.Equal(3, open.FindAll("[data-testid=finished-run]").Count));
        Assert.Equal("true", open.Find("[data-testid=finished-runs-toggle]").GetAttribute("aria-expanded"));
        Assert.Empty(open.FindAll("[data-testid=finished-runs-more]"));

        context.JSInterop.Setup<string?>("localStorage.getItem", FinishedRunList.StateKey + "u2").SetException(new JSException("storage blocked"));
        var blocked = Render(3, "u2");
        var toggle = blocked.WaitForElement("[data-testid=finished-runs-toggle]");
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Nothing_is_shown_without_finished_runs()
    {
        var cut = Render(0);
        Assert.Empty(cut.FindAll("[data-testid=finished-runs]"));
    }
}
