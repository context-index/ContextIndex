// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Reflection;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Storage;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The knowledge reader of the real application with slow statistics, the way the SQLite store computes them for a large project (the
/// owner's 6 GB index: seconds, minutes on a busy machine): one computation at a time (the store's statistics gate), and the computation
/// stops when the request is cancelled (the store interrupts its statement once nobody waits for it anymore). Afterwards the real store
/// answers.
/// </summary>
public class SlowStatisticsReader : DispatchProxy
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static int computations, cancelled;

    /// <summary>How long one statistics computation takes (zero: as fast as the real store).</summary>
    public static TimeSpan Delay { get; set; }

    /// <summary>Computations started.</summary>
    public static int Computations => Volatile.Read(ref computations);

    /// <summary>Computations stopped because their request was cancelled (the page that asked was left).</summary>
    public static int Cancelled => Volatile.Read(ref cancelled);

    /// <summary>No computation runs now.</summary>
    public static bool Idle => Gate.CurrentCount == 1;

    private IKnowledgeIndexReader inner = default!;

    public static IKnowledgeIndexReader Wrap(IKnowledgeIndexReader inner)
    {
        var proxy = Create<IKnowledgeIndexReader, SlowStatisticsReader>();
        ((SlowStatisticsReader)(object)proxy).inner = inner;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod!.Name == nameof(IKnowledgeIndexReader.GetStatisticsAsync) && Delay > TimeSpan.Zero)
            return SlowStatisticsAsync((IReadOnlyCollection<string>)args![0]!, (CancellationToken)args[1]!);
        try
        {
            return targetMethod.Invoke(inner, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }

    private async Task<IReadOnlyList<ProjectKnowledgeStatistics>> SlowStatisticsAsync(IReadOnlyCollection<string> projects, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            Interlocked.Increment(ref computations);
            try
            {
                await Task.Delay(Delay, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref cancelled);
                throw;
            }
            return await inner.GetStatisticsAsync(projects, cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }
}

public sealed class SlowStatisticsServerFixture : SeededServerFixture
{
    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services => services.AddSingleton<IKnowledgeIndexReader>(sp =>
            SlowStatisticsReader.Wrap(sp.GetRequiredService<KnowledgeStoreRouter>())),
    };
}

/// <summary>
/// Regression (owner, "problem back"): on the indexing page, while the project status still waited for its knowledge counts (a 6 GB
/// index), going to another page took long, and the pages that show counts waited behind the left page's computation. Leaving the page
/// must be immediate, the left page's computation must stop, and the next page that needs counts must not queue behind it.
/// </summary>
public sealed class IndexingNavigationTests(SlowStatisticsServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SlowStatisticsServerFixture>(fixture, playwright), IClassFixture<SlowStatisticsServerFixture>
{
    [Fact]
    public async Task Leaving_the_indexing_page_while_its_counts_load_is_immediate_and_stops_their_computation()
    {
        await GotoAsync("/search");
        SlowStatisticsReader.Delay = TimeSpan.FromSeconds(60);
        try
        {
            var cancelledBefore = SlowStatisticsReader.Cancelled;
            await Page.EvaluateAsync("() => Blazor.navigateTo('/indexing')");
            // The status is there, its counts are still being read.
            await Expect(Page.GetByTestId("project-status-table")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("count-pending").First).ToBeVisibleAsync();
            Assert.False(SlowStatisticsReader.Idle);

            // Another page (the system monitor, which shows no counts) replaces it at once (Blazor.navigateTo: what a link click does).
            var clock = Stopwatch.StartNew();
            await Page.EvaluateAsync("p => Blazor.navigateTo(p)", "/monitoring/system");
            await Expect(Page.GetByTestId("project-status")).ToHaveCountAsync(0, new() { Timeout = 5_000 });
            await Expect(Page.GetByTestId("view-mode")).ToBeVisibleAsync(new() { Timeout = 5_000 });
            var left = clock.ElapsedMilliseconds;
            Assert.True(left < 1_000, $"Leaving the indexing page while its counts loaded took {left} ms");

            // The left page's computation stopped: the database is free for the next page.
            await EventuallyAsync(() => Task.FromResult(SlowStatisticsReader.Cancelled), c => c > cancelledBefore, "the left page's counts to be cancelled", 5_000);
            await EventuallyAsync(() => Task.FromResult(SlowStatisticsReader.Idle), idle => idle, "the statistics to be free", 5_000);

            // The next page that shows counts computes them right away instead of queueing behind the abandoned computation.
            SlowStatisticsReader.Delay = TimeSpan.Zero;
            clock.Restart();
            await Page.EvaluateAsync("p => Blazor.navigateTo(p)", "/projects");
            await Expect(Page.GetByTestId("project-list")).ToBeVisibleAsync(new() { Timeout = 5_000 });
            await Expect(Page.Locator("[data-testid=loading], .ci-skeleton, .ci-skeleton-line")).ToHaveCountAsync(0, new() { Timeout = 5_000 });
            Assert.True(clock.ElapsedMilliseconds < 5_000, $"The projects page waited {clock.ElapsedMilliseconds} ms for its counts");
            await AssertHealthyAsync();
        }
        finally
        {
            SlowStatisticsReader.Delay = TimeSpan.Zero;
        }
    }
}
