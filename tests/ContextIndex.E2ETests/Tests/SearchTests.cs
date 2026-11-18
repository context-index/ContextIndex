using System.Text.RegularExpressions;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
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
        await Expect(Page.Locator(".ci-page-header")).ToContainTextAsync("shop / code / database/schema.sql");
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
        await Expect(Page.GetByRole(AriaRole.Combobox, new() { Name = "Mode" })).ToHaveTextAsync("Keyword");
        await SelectAsync("Mode", label);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        if (parameter is null) await Expect(Page).ToHaveURLAsync(new Regex("/search\\?q=invoice$"));
        else await Expect(Page).ToHaveURLAsync(new Regex($"mode={parameter}"));
        // The chip next to the result count shows the mode that was actually used.
        await Expect(Page.Locator(".mud-chip").Filter(new() { HasTextRegex = new Regex($"^{label}$") }).First).ToBeVisibleAsync();
        await Expect(Results.First).ToBeVisibleAsync();
        await Expect(Page.GetByText("Semantic search is not available", new() { Exact = false })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Filters_restrict_results_and_survive_a_reload()
    {
        await GotoAsync("/search?q=orders&mode=keyword");
        await Expect(Results.Filter(new() { HasText = "legacy /" }).First).ToBeVisibleAsync();
        await Expect(Results.Filter(new() { HasText = "shop /" }).First).ToBeVisibleAsync();

        // Project filter.
        await MultiSelectAsync("Projects", "Shop system");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("project=shop"));
        await Expect(Results.Filter(new() { HasText = "legacy /" })).ToHaveCountAsync(0);
        await Expect(Results.Filter(new() { HasText = "shop /" }).First).ToBeVisibleAsync();

        // Kind filter.
        await MultiSelectAsync("Document kinds", "sql");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("kind=sql"));
        await Expect(Results).ToHaveCountAsync(1);
        await Expect(Results.First).ToContainTextAsync("database/schema.sql");

        // Path prefix (kind filter removed again).
        await Page.GetByRole(AriaRole.Combobox, new() { Name = "Document kinds" }).ClickAsync();
        await Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option, new() { Name = "sql", Exact = true }).ClickAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Page.GetByLabel("Path prefix").FillAsync("mobile");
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
        await Expect(Page.GetByRole(AriaRole.Combobox, new() { Name = "Mode" })).ToHaveTextAsync("Keyword");
        await Expect(Page.GetByRole(AriaRole.Combobox, new() { Name = "Projects" })).ToHaveValueAsync("Shop system");
        await Expect(Page.GetByLabel("Path prefix")).ToHaveValueAsync("mobile");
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

        var pagination = Page.Locator(".mud-pagination");
        await pagination.GetByRole(AriaRole.Button, new() { Name = "Page 3", Exact = false }).Or(pagination.GetByText("3", new() { Exact = true })).First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("page=3"));
        await Expect(Results).ToHaveCountAsync(SearchServerFixture.NoteCount - 20);
        var thirdPageTitles = await Results.Locator(".ci-result-title").AllInnerTextsAsync();
        Assert.Empty(firstPageTitles.Intersect(thirdPageTitles));

        await SelectAsync("Per page", "20");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("size=20"));
        Assert.DoesNotContain("page=", Page.Url, StringComparison.Ordinal);
        await Expect(Results).ToHaveCountAsync(20);
        await pagination.GetByText("2", new() { Exact = true }).ClickAsync();
        await Expect(Results).ToHaveCountAsync(SearchServerFixture.NoteCount - 20);

        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Combobox, new() { Name = "Per page" })).ToHaveTextAsync("20");
        await Expect(Results).ToHaveCountAsync(SearchServerFixture.NoteCount - 20);
        await AssertHealthyAsync();
    }

    private async Task MultiSelectAsync(string label, params string[] options)
    {
        await Page.GetByRole(AriaRole.Combobox, new() { Name = label, Exact = true }).ClickAsync();
        foreach (var option in options)
            await Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option, new() { Name = option, Exact = true }).ClickAsync();
        // Escape closes the list only while focus is still inside the select; otherwise close it by clicking outside.
        var openOptions = Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await Page.Keyboard.PressAsync("Escape");
            try
            {
                await Expect(openOptions).ToHaveCountAsync(0, new() { Timeout = 2_000 });
                return;
            }
            catch (PlaywrightException)
            {
                await Page.GetByRole(AriaRole.Heading, new() { Level = 1 }).First.ClickAsync();
            }
        }
        await Expect(openOptions).ToHaveCountAsync(0);
    }
}
