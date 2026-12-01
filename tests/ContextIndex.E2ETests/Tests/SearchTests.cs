// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>The seeded example projects plus <c>notes</c>: 25 documents mentioning invoices (for pagination).</summary>
public sealed class SearchServerFixture : SeededServerFixture
{
    public const int NoteCount = 25;

    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        var notes = Path.Combine(app.Root, "sources", "notes");
        Directory.CreateDirectory(notes);
        for (var i = 1; i <= NoteCount; i++)
            await File.WriteAllTextAsync(Path.Combine(notes, $"note-{i:00}.md"),
                $"# Note {i}\n\nGeneral remarks.\n\n## Billing\n\nEvery invoice number {i} is archived for ten years.\n");
        await app.CreateProjectAsync("notes", "Notes", ("notes", notes, SourceKind.Documentation));
        await app.IndexAndWaitAsync("notes");
    }
}

/// <summary>Full-text/semantic search UI: modes, filters, paging, URL state and opening results.</summary>
public sealed class SearchTests(SearchServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SearchServerFixture>(fixture, playwright), IClassFixture<SearchServerFixture>
{
    private ILocator Results => Page.Locator(".ci-result");

    private ILocator ModeOption(string label) =>
        Page.GetByRole(AriaRole.Radiogroup, new() { Name = "Mode" }).GetByRole(AriaRole.Radio, new() { Name = label, Exact = true });

    /// <summary>Opens the filter panel (it opens by itself when the URL carries filters).</summary>
    private async Task OpenFiltersAsync()
    {
        var toggle = Page.Locator("button[aria-controls=search-filters]");
        if (await toggle.GetAttributeAsync("aria-expanded") != "true") await toggle.ClickAsync();
        await Expect(Page.GetByTestId("search-filters")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Query_shows_results_and_opening_one_highlights_the_line()
    {
        await GotoAsync("/search");
        await Page.GetByLabel("Query").FillAsync("usp_CloseOrder");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/search\\?q=usp_CloseOrder$"));
        await Expect(Page.GetByText(new Regex("^\\d+ results for \"usp_CloseOrder\"$"))).ToBeVisibleAsync();

        var schema = Results.Filter(new() { HasText = "database/schema.sql" }).First;
        await Expect(schema).ToBeVisibleAsync();
        await Expect(schema.Locator(".ci-excerpt")).ToContainTextAsync("usp_CloseOrder");
        var open = schema.GetByRole(AriaRole.Link, new() { NameRegex = new Regex("^Open at line \\d+$") });
        var line = int.Parse(Regex.Match(await open.InnerTextAsync(), "\\d+").Value, System.Globalization.CultureInfo.InvariantCulture);
        await open.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/documents/\\d+\\?line={line}$"));
        await Expect(Page.Locator(".ci-page-header")).ToContainTextAsync(new Regex("shop\\s*·\\s*code/database/schema\\.sql"));
        var highlighted = Page.Locator(".ci-line-hl");
        await Expect(highlighted).ToHaveAttributeAsync("data-line", line.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await Expect(highlighted).ToBeInViewportAsync();
        await Expect(Page.Locator($"#L{line}")).ToContainTextAsync("usp_CloseOrder");

        // Browser back returns to the results.
        await Page.GoBackAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/search\\?q=usp_CloseOrder$"));
        await Expect(Results.First).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("Keyword", "keyword")]
    [InlineData("Semantic", "semantic")]
    [InlineData("Hybrid", null)]
    public async Task Search_modes_can_be_switched(string label, string? parameter)
    {
        await GotoAsync("/search?q=invoice&mode=keyword");
        await Expect(ModeOption("Keyword")).ToBeCheckedAsync();
        await ModeOption(label).ClickAsync();
        await Expect(ModeOption(label)).ToBeCheckedAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        if (parameter is null) await Expect(Page).ToHaveURLAsync(new Regex("/search\\?q=invoice$"));
        else await Expect(Page).ToHaveURLAsync(new Regex($"mode={parameter}"));
        // The badge next to the result count shows the mode that was actually used.
        await Expect(Page.Locator(".ci-badge").Filter(new() { HasTextRegex = new Regex($"^{label}$") }).First).ToBeVisibleAsync();
        await Expect(Results.First).ToBeVisibleAsync();
        await Expect(Page.GetByText("Semantic search is not available", new() { Exact = false })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Filters_restrict_results_and_survive_a_reload()
    {
        await GotoAsync("/search?q=orders&mode=keyword");
        await Expect(Results.Filter(new() { HasText = "legacy ·" }).First).ToBeVisibleAsync();
        await Expect(Results.Filter(new() { HasText = "shop ·" }).First).ToBeVisibleAsync();

        // Project filter.
        await OpenFiltersAsync();
        await ToggleMultiSelectAsync("Projects", "Shop system");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("project=shop"));
        await Expect(Results.Filter(new() { HasText = "legacy ·" })).ToHaveCountAsync(0);
        await Expect(Results.Filter(new() { HasText = "shop ·" }).First).ToBeVisibleAsync();

        // Kind filter.
        await ToggleMultiSelectAsync("Document kinds", "sql");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("kind=sql"));
        await Expect(Results).ToHaveCountAsync(1);
        await Expect(Results.First).ToContainTextAsync("database/schema.sql");

        // Path prefix (kind filter removed again).
        await ToggleMultiSelectAsync("Document kinds", "sql");
        await Page.GetByRole(AriaRole.Textbox, new() { Name = "Path prefix" }).FillAsync("mobile");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("path=mobile"));
        await Expect(Results).ToHaveCountAsync(1);
        await Expect(Results.First).ToContainTextAsync("mobile/lib/api/orders_api.dart");

        // URL state round trip: a reload restores the query, mode and filters and runs the search.
        var url = Page.Url;
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        Assert.Equal(url, Page.Url);
        await Expect(Page.GetByLabel("Query")).ToHaveValueAsync("orders");
        await Expect(ModeOption("Keyword")).ToBeCheckedAsync();
        await Expect(Page.GetByRole(AriaRole.Group, new() { Name = "Active filters" })).ToContainTextAsync("Shop system");
        await Expect(Page.GetByRole(AriaRole.Group, new() { Name = "Projects" }).First.GetByRole(AriaRole.Checkbox, new() { Name = "Shop system", Exact = true })).ToBeCheckedAsync();
        await Expect(Page.GetByRole(AriaRole.Textbox, new() { Name = "Path prefix" })).ToHaveValueAsync("mobile");
        await Expect(Results).ToHaveCountAsync(1);
        await Expect(Results.First).ToContainTextAsync("orders_api.dart");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Results_are_paged_and_page_size_can_be_changed()
    {
        await GotoAsync("/search?q=invoice&mode=keyword&project=notes");
        await Expect(Page.GetByText($"{SearchServerFixture.NoteCount} results for \"invoice\"")).ToBeVisibleAsync();
        await Expect(Results).ToHaveCountAsync(10);
        var firstPageTitles = await Results.Locator(".ci-result-title").AllInnerTextsAsync();

        var pagination = Page.GetByTestId("pagination");
        await pagination.GetByRole(AriaRole.Button, new() { Name = "Page 3", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("page=3"));
        await Expect(Results).ToHaveCountAsync(SearchServerFixture.NoteCount - 20);
        var thirdPageTitles = await Results.Locator(".ci-result-title").AllInnerTextsAsync();
        Assert.Empty(firstPageTitles.Intersect(thirdPageTitles));

        await OpenFiltersAsync();
        await SelectAsync("Per page", "20");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("size=20"));
        Assert.DoesNotContain("page=", Page.Url, StringComparison.Ordinal);
        await Expect(Results).ToHaveCountAsync(20);
        await pagination.GetByRole(AriaRole.Button, new() { Name = "Page 2", Exact = true }).ClickAsync();
        await Expect(Results).ToHaveCountAsync(SearchServerFixture.NoteCount - 20);

        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(SelectedOption("Per page")).ToHaveTextAsync("20");
        await Expect(Results).ToHaveCountAsync(SearchServerFixture.NoteCount - 20);
        await AssertHealthyAsync();
    }

    /// <summary>
    /// A slow search (query embedding blocked synchronously, like a cold local model or a large project's vector load) must
    /// neither hold back the page's loading state nor navigation away from it: the next page renders with its data at once, and
    /// leaving the page cancels the search, which stops right away instead of running to its end.
    /// </summary>
    [Fact]
    public async Task Navigating_away_from_a_slow_search_is_immediate_and_cancels_it()
    {
        var embeddings = Server.Services.GetServices<ContextIndex.Core.Plugins.IEmbeddingProviderFactory>().OfType<HashEmbeddingProviderFactory>().Single();
        embeddings.QueryStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        embeddings.QueryCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        embeddings.QueryDelay = TimeSpan.FromSeconds(20);
        try
        {
            await GotoAsync("/search");
            await Page.GetByLabel("Query").FillAsync("archived invoice remarks");
            await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
            await Expect(Page.GetByTestId("search-loading")).ToBeVisibleAsync(new() { Timeout = 5_000 });
            await embeddings.QueryStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            await Page.Locator("a.ci-nav-link[href='/projects']").ClickAsync();
            await Expect(Page.GetByTestId("project-list")).ToBeVisibleAsync(new() { Timeout = 10_000 });
            var navigation = stopwatch.Elapsed;
            // Measured ~20-60 ms; the threshold leaves room for loaded CI machines. Before the fix the click waited for the
            // whole search (20 s here: the page's cancellation token could only be cancelled after it).
            Assert.True(navigation < TimeSpan.FromSeconds(2), $"Navigation took {navigation.TotalMilliseconds:0} ms.");
            await embeddings.QueryCancelled.Task.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"The abandoned search stopped after {stopwatch.ElapsedMilliseconds} ms.");
            await AssertHealthyAsync();
        }
        finally
        {
            embeddings.QueryDelay = TimeSpan.Zero;
        }
    }
}
