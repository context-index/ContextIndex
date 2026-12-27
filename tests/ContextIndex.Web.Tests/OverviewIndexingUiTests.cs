// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Security.Claims;
using AngleSharp.Dom;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.TokenAnalytics;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Reports;
using ContextIndex.Web.Components.Pages;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The indexing parts of the overview (chart "Indexing throughput", "Recent activity"). Regression: the chart took the newest 24 runs of any
/// kind, and with the default schedule every project adds a run without a change every 30 minutes, so a run that had indexed changed files
/// left the chart after hours and only an empty grid stayed. A small run next to a large one was drawn a fraction of a pixel high, and a run
/// that ended within two seconds of the last load was never shown.
/// </summary>
public sealed class OverviewIndexingUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-overview-page-" + Guid.NewGuid().ToString("N"));
    private readonly string connectionString;
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    private readonly ManualTimers clock = new();

    public OverviewIndexingUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        Directory.CreateDirectory(directory);
        connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "management.db"), Pooling = false }.ToString();
        using (var db = CreateDb())
        {
            db.Database.Migrate();
            db.Projects.Add(new Project { Id = "alpha", Name = "Alpha" });
            db.SaveChanges();
        }

        var statistics = new IndexingPageLoadingTests.BlockingStatistics();
        statistics.Release();
        context.Services.AddScoped(_ => CreateDb());
        context.Services.AddScoped<IProjectsDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        context.Services.AddScoped<IIndexingDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        context.Services.AddScoped<IReportsDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton<IIndexProgressTracker, IndexProgressTracker>();
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IIndexingCoordinator>.Create(statistics));
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IKnowledgeIndexReader>.Create(statistics));
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IKnowledgeIndexWriter>.Create(statistics));
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IDomainEventPublisher>.Create(statistics));
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IAuditLog>.Create(statistics));
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IGitInspector>.Create(statistics));
        context.Services.AddScoped<StatisticsService>();
        context.Services.AddScoped<ProjectService>();
        context.Services.AddScoped<IndexStatusService>();
        context.Services.AddScoped<SourcePolicyService>();
        context.Services.AddSingleton<TimeProvider>(clock);
        context.Services.AddScoped<PageVisibility>();
        context.ComponentFactories.AddStub<PluginSlot>();
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Changed_files_stay_in_the_chart_when_scheduled_runs_without_changes_follow()
    {
        // The default schedule (a run every 30 minutes) for 15 hours after the last change.
        AddRuns([Run(minutesAgo: 1000, added: 120), Run(minutesAgo: 910, changed: 3), .. Enumerable.Range(0, 30).Select(i => Run(minutesAgo: 900 - i * 30))]);
        var cut = Render();

        Assert.Equal(["120", "3"], Values(cut));
        Assert.Contains("last 2 runs", One(cut, "[data-testid=throughput]").TextContent, StringComparison.Ordinal);
        // The activity list stays the history of the finished runs, with and without changes.
        Assert.Equal(6, All(cut, "[data-testid=recent-activity] li").Count);
    }

    [Fact]
    public void Queued_runs_do_not_push_the_finished_runs_out_of_the_page()
    {
        AddRuns([Run(minutesAgo: 60, changed: 5), .. Enumerable.Range(0, 30).Select(i => Run(minutesAgo: 30 - i, status: IndexRunStatus.Queued))]);
        var cut = Render();

        Assert.Equal(["5"], Values(cut));
        Assert.Single(All(cut, "[data-testid=recent-activity] li"));
    }

    [Fact]
    public void Without_any_changed_file_the_chart_says_so_instead_of_an_empty_grid()
    {
        AddRuns([.. Enumerable.Range(0, 3).Select(i => Run(minutesAgo: 90 - i * 30))]);
        var cut = Render();

        Assert.Empty(All(cut, "[data-testid=throughput] svg.ci-barchart-svg"));
        Assert.Contains("No data", One(cut, "[data-testid=throughput]").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_token_tiles_stay_empty_when_the_token_analytics_cannot_be_read()
    {
        AddRuns([Run(minutesAgo: 10, added: 1)]);
        var cut = Render();

        // No token analytics service is registered here: the page and its statistics still show.
        Assert.Equal("0", One(cut, "[data-testid=overview-mcp-calls] .ci-stat-value").TextContent.Trim());
        Assert.Equal("–", One(cut, "[data-testid=overview-tokens-returned] .ci-stat-value").TextContent.Trim());
        Assert.Equal("–", One(cut, "[data-testid=overview-tokens-saved] .ci-stat-value").TextContent.Trim());
        Assert.Equal(["1"], Values(cut));
    }

    [Fact]
    public void The_token_tiles_show_the_token_analytics_of_the_last_30_days()
    {
        using (var db = CreateDb())
        {
            db.TokenUsage.Add(new TokenUsageRecord
            {
                Timestamp = now, Day = DateOnly.FromDateTime(now.UtcDateTime).DayNumber, Channel = "mcp", Operation = "search",
                ClientKind = "local", CountingMethod = "chars4", ReturnedTokens = 1_500, NaiveTokens = 20_000,
            });
            db.SaveChanges();
        }
        context.Services.AddSingleton<ISettingsStore, DefaultSettings>();
        context.Services.AddSingleton(IndexingPageLoadingTests.Stub<IExtensionPointResolver>.Create(new IndexingPageLoadingTests.BlockingStatistics()));
        context.Services.AddSingleton<ExtensionStateStore>();
        context.Services.AddSingleton<TokenAnalyticsRecorder>();
        context.Services.AddSingleton<TokenAnalyticsService>();
        var counters = new FeatureUsageCounters();
        context.Services.AddSingleton(counters);
        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal("18.5k", One(cut, "[data-testid=overview-tokens-saved] .ci-stat-value").TextContent.Trim()));
        Assert.Equal("1,500", One(cut, "[data-testid=overview-tokens-returned] .ci-stat-value").TextContent.Trim());
        Assert.Contains("93 % less than the 20k without the index", One(cut, "[data-testid=overview-tokens-saved]").TextContent, StringComparison.Ordinal);

        // A finished run loads the figures again; the view of the tiles stays one use, counted under no other token analytics key.
        AddRuns([Run(minutesAgo: 0, added: 4)]);
        context.Services.GetRequiredService<IIndexProgressTracker>().Complete("alpha", nameof(IndexRunStatus.Succeeded));
        cut.WaitForAssertion(() => Assert.Equal(["4"], Values(cut)), TimeSpan.FromSeconds(10));
        var summaries = counters.Snapshot().Where(c => c.Key.StartsWith("feature:token-analytics.summary.", StringComparison.Ordinal));
        Assert.Equal([KeyValuePair.Create("feature:token-analytics.summary.overview", 1L)], summaries);
    }

    [Theory]
    [InlineData(999, "999")]
    [InlineData(12_400, "12.4k")]
    [InlineData(4_100_000, "4.1M")]
    [InlineData(2_500_000_000, "2.5B")]
    public void Large_figures_are_shortened(long value, string text) => Assert.Equal(text, Home.Figure(value));

    [Fact]
    public void A_small_run_next_to_a_large_one_has_a_visible_bar()
    {
        var cut = context.Render<BarChart>(p => p.Add(c => c.Title, "Runs").Add(c => c.Bars, [new ChartBar("first", 5000), new ChartBar("small", 1), new ChartBar("none", 0)]));

        var bars = All(cut, "rect.ci-barchart-bar");
        var heights = bars.Select(b => double.Parse(b.GetAttribute("height")!, CultureInfo.InvariantCulture)).ToList();
        Assert.True(heights[1] >= 2, $"The bar of one changed file is {heights[1]} px high");
        Assert.Equal(0, heights[2]);
        // The bar still stands on the axis.
        Assert.Equal(200, double.Parse(bars[1].GetAttribute("y")!, CultureInfo.InvariantCulture) + heights[1], 1);
    }

    [Fact]
    public void A_run_that_ends_right_after_the_page_was_loaded_is_shown_without_a_reload()
    {
        AddRuns([Run(minutesAgo: 60, added: 10)]);
        var cut = Render();
        Assert.Equal(["10"], Values(cut));

        // A watcher run of a few files takes less than two seconds: its end arrives right after the last load.
        AddRuns([Run(minutesAgo: 0, changed: 2)]);
        context.Services.GetRequiredService<IIndexProgressTracker>().Complete("alpha", nameof(IndexRunStatus.Succeeded));

        cut.WaitForAssertion(() => Assert.Equal(["10", "2"], Values(cut)));
    }

    [Fact]
    public async Task With_auto_refresh_on_the_page_reads_its_data_again_until_it_is_left()
    {
        context.JSInterop.Setup<string?>("localStorage.getItem", invocation => invocation.Arguments[0] is string key && key.StartsWith(Home.AutoRefreshKey, StringComparison.Ordinal))
            .SetResult("on:5");
        AddRuns([Run(minutesAgo: 60, added: 10)]);
        var cut = Render();
        cut.WaitForAssertion(() => Assert.Equal(1, clock.Active));

        // No indexing event announces this run: only the timer can bring it onto the page.
        AddRuns([Run(minutesAgo: 0, changed: 2)]);
        Assert.Equal(["10"], Values(cut));
        clock.Advance(TimeSpan.FromSeconds(5));
        cut.WaitForAssertion(() => Assert.Equal(["10", "2"], Values(cut)));

        await context.DisposeComponentsAsync();
        Assert.True(SpinWait.SpinUntil(() => clock.Active == 0, TestHost.Wait), "The timer is still alive after the page was left");
    }

    private IRenderedComponent<Home> Render()
    {
        var cut = context.Render<Home>();
        cut.WaitForAssertion(() => One(cut, "[data-testid=throughput]"));
        return cut;
    }

    /// <summary>The changed files of the bars, from the chart's data table.</summary>
    private static List<string> Values(IRenderedComponent<Home> cut) =>
        All(cut, "[data-testid=throughput] tbody tr").Select(row => row.QuerySelectorAll("td")[0].TextContent.Trim()).ToList();

    private IndexRun Run(int minutesAgo, int added = 0, int changed = 0, IndexRunStatus status = IndexRunStatus.Succeeded)
    {
        var queued = now.AddMinutes(-minutesAgo);
        var done = status != IndexRunStatus.Queued;
        return new IndexRun
        {
            ProjectId = "alpha", Trigger = IndexTrigger.Schedule, Status = status, QueuedAt = queued, StartedAt = done ? queued : null,
            FinishedAt = done ? queued.AddSeconds(1) : null, FilesAdded = added, FilesChanged = changed, FilesUnchanged = 200,
        };
    }

    private void AddRuns(IEnumerable<IndexRun> runs)
    {
        using var db = CreateDb();
        db.IndexRuns.AddRange(runs);
        db.SaveChanges();
    }

    private ContextIndexDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(options, connectionString);
        options.UseOpenIddict();
        options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }

    private sealed class DefaultSettings : ISettingsStore
    {
        public Task<SystemSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(new SystemSettings());
        public Task SaveAsync(SystemSettings settings, string? actor, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }
}
