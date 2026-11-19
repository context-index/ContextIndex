using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Knowledge explorer: entity search, entity tabs (relationships, trace, impact, diagram), ambiguity, tables, hierarchy.</summary>
public sealed class ExplorerTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private const string OrdersTable = "table:sales.orders";

    [Fact]
    public async Task Entities_can_be_searched_and_filtered_by_kind_and_project()
    {
        await GotoAsync("/explore");
        await Page.GetByLabel("Name or key").FillAsync("Order");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/explore\\?q=Order$"));
        var rows = Page.Locator(".mud-table").Last.Locator("tbody tr");
        await Expect(rows.Filter(new() { HasText = "OrderService" }).First).ToBeVisibleAsync();
        await Expect(rows.Filter(new() { HasText = "Shop.Backend.OrderService" }).First).ToContainTextAsync("class");

        await ToggleMultiSelectAsync("Entity kinds", "table");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("kind=table"));
        await Expect(rows.Filter(new() { HasText = "OrderService" })).ToHaveCountAsync(0);
        await Expect(rows.Filter(new() { HasText = "sales.OrderLines" })).ToHaveCountAsync(1);
        foreach (var kind in await rows.Locator("td:nth-child(2)").AllInnerTextsAsync()) Assert.Equal("table", kind.Trim());

        // Exact name.
        await Page.GetByLabel("Name or key").FillAsync("Orders");
        await Page.GetByText("Exact name").ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("exact=true", RegexOptions.IgnoreCase));
        await Expect(rows).ToHaveCountAsync(1);
        await rows.First.GetByRole(AriaRole.Link, new() { Name = "Orders", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/explore/entity\\?key=table%3Asales.orders$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Orders", Level = 1 })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Entity_page_shows_relationships_trace_impact_and_an_interactive_diagram()
    {
        await GotoAsync("/explore/entity?key=" + Uri.EscapeDataString(OrdersTable));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Orders", Level = 1 })).ToBeVisibleAsync();
        await Expect(Page.GetByText("sales.Orders", new() { Exact = true }).First).ToBeVisibleAsync();

        // Relationships (default tab): the stored procedure and service code reference the table.
        var panel = Page.Locator(".mud-tabs-panels");
        await Expect(panel.GetByText(new Regex("^Incoming \\(\\d+\\)$"))).ToBeVisibleAsync();
        await Expect(panel).ToContainTextAsync("usp_CloseOrder");

        // Trace.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Trace" }).ClickAsync();
        await SelectAsync("Direction", "Upstream (used by)", panel);
        await panel.GetByRole(AriaRole.Button, new() { Name = "Trace", Exact = true }).ClickAsync();
        await Expect(panel.GetByText(new Regex("^\\d+ entities · \\d+ relationships$"))).ToBeVisibleAsync();
        await Expect(panel.Locator("tbody tr").Filter(new() { HasText = "usp_CloseOrder" }).First).ToBeVisibleAsync();

        // Impact.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Impact" }).ClickAsync();
        await panel.GetByRole(AriaRole.Button, new() { Name = "Analyze impact" }).ClickAsync();
        await Expect(panel).ToContainTextAsync("usp_CloseOrder");

        // Diagram: an SVG graph with the root highlighted; clicking a node opens that entity.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Diagram" }).ClickAsync();
        var svg = panel.Locator(".ci-graph svg");
        await Expect(svg).ToBeVisibleAsync();
        await Expect(svg.Locator("g.ci-node.ci-root")).ToHaveCountAsync(1);
        Assert.True(await svg.Locator("g.ci-node").CountAsync() > 1);
        Assert.True(await svg.Locator(".ci-edge").CountAsync() > 0);
        await Expect(panel.GetByText("Mermaid source")).ToBeVisibleAsync();
        await Expect(panel.Locator("pre code")).ToContainTextAsync("flowchart");

        var other = svg.Locator("g.ci-node:not(.ci-root)").Filter(new() { HasText = "usp_CloseOrder" }).First;
        var key = await other.GetAttributeAsync("data-key");
        Assert.False(string.IsNullOrEmpty(key));
        await other.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/explore/entity\\?key=" + Regex.Escape(Uri.EscapeDataString(key!))));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "usp_CloseOrder", Level = 1 })).ToBeVisibleAsync();

        // Keyboard: nodes are focusable links.
        await Page.GoBackAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Orders", Level = 1 })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Ambiguous_names_list_the_candidates()
    {
        await GotoAsync("/explore/entity?key=OrdersApi");
        await Expect(Page.GetByText(new Regex("^\\d+ entities match\\. Choose the one you mean:$"))).ToBeVisibleAsync();
        var candidates = Page.Locator(".mud-table tbody tr");
        Assert.True(await candidates.CountAsync() > 1);
        await candidates.Filter(new() { HasText = "type:dart:api/orders_api#ordersapi" }).GetByRole(AriaRole.Link).First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("key=type%3Adart%3Aapi%2Forders_api%23ordersapi$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "OrdersApi", Level = 1 })).ToBeVisibleAsync();

        await GotoAsync("/explore/entity?key=does-not-exist-anywhere");
        await Expect(Page.GetByRole(AriaRole.Alert).Or(Page.Locator(".mud-alert")).First).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Search similar entities", Exact = false }).Or(Page.GetByRole(AriaRole.Button, new() { Name = "Search similar", Exact = false })).First).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Table_details_show_columns_keys_indexes_and_usages()
    {
        await GotoAsync("/explore");
        await Page.GetByLabel("Table name").FillAsync("sales.Orders");
        // The Open button is enabled once the circuit has the typed name; submitting earlier would submit an empty name.
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Open", Exact = true })).ToBeEnabledAsync();
        await Page.GetByLabel("Table name").PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new Regex("/explore/table\\?name=sales.Orders$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Orders", Level = 1 })).ToBeVisibleAsync();

        var columns = Section("Columns");
        foreach (var column in new[] { "Id", "CustomerId", "Status", "Total" })
            await Expect(columns.Locator("tbody tr").Filter(new() { HasText = column }).First).ToBeVisibleAsync();
        await Expect(columns.Locator("tbody tr").Filter(new() { HasText = "Status" })).ToContainTextAsync("NVARCHAR");
        await Expect(Section("Indexes")).ToContainTextAsync("IX_Orders_CustomerId");
        await Expect(Section("Foreign keys")).ToContainTextAsync("Customers");
        await Expect(Page.Locator(".mud-main-content")).ToContainTextAsync("usp_CloseOrder");

        await Page.GetByRole(AriaRole.Link, new() { Name = "Entity view", Exact = true }).Or(Page.GetByRole(AriaRole.Button, new() { Name = "Entity view", Exact = true })).First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/explore/entity\\?key=table%3Asales.orders"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Documentation_hierarchy_tree_can_be_expanded_and_links_to_documents()
    {
        await GotoAsync("/explore/hierarchy?project=shop");
        var tree = Page.Locator("ul.ci-tree");
        await Expect(tree.GetByRole(AriaRole.Link, new() { Name = "Order Management", Exact = false }).First).ToBeVisibleAsync();
        await Expect(tree).ToContainTextAsync("1.1");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Expand all" }).ClickAsync();
        var child = tree.GetByRole(AriaRole.Link, new() { Name = "Closing orders", Exact = false });
        await Expect(child).ToBeVisibleAsync();
        await Expect(tree).ToContainTextAsync("1.1.1");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Collapse all" }).ClickAsync();
        await Expect(child).ToHaveCountAsync(0);
        await tree.GetByRole(AriaRole.Button, new() { Name = "Expand" }).First.ClickAsync();
        await Expect(child).ToBeVisibleAsync();

        // Project switch.
        await SelectAsync("Project", "Legacy docs");
        await Expect(tree).ToContainTextAsync("1.2.3");

        await GotoAsync("/explore/hierarchy?project=shop");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Expand all" }).ClickAsync();
        await tree.GetByRole(AriaRole.Link, new() { Name = "Closing orders", Exact = false }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/documents/\\d+\\?line=\\d+$"));
        await Expect(Page.Locator(".ci-line-hl")).ToContainTextAsync("Closing orders");
        await AssertHealthyAsync();
    }

    private ILocator Section(string title) =>
        Page.Locator(".mud-paper").Filter(new() { Has = Page.GetByText(new Regex($"^{Regex.Escape(title)}( \\(\\d+\\))?$")) }).Last;
}
