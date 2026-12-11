// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Knowledge explorer: entity search, entity tabs (relationships, trace, impact, diagram), ambiguity, tables, hierarchy.</summary>
public sealed class ExplorerTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private const string OrdersTable = "table:sales.orders";

    [Theory]
    [InlineData("/projects/shop", "projects.id", "overview", "sources", "settings")]
    [InlineData("/projects/shop/statistics", "projects.id.statistics", "overview", "quality", "usage")]
    [InlineData("/explore/entity?key=table%3Asales.orders", "explore.entity", "overview", "relationships", "diagram")]
    [InlineData("/explore/table?name=sales.Orders", "explore.table", "columns", "relationships", "definitions")]
    public async Task Arabic_tabs_support_keyboard_at_phone_width_and_remember_the_last_view(
        string route, string pageId, string first, string next, string last)
    {
        await Page.SetViewportSizeAsync(320, 720);
        await GotoAsync("/culture/set?culture=ar&returnUrl=" + Uri.EscapeDataString(route));
        ILocator Tab(string key) => Page.Locator($"[data-ui-id='{pageId}.tab.{key}']");
        await Expect(Tab(first)).ToHaveAttributeAsync("aria-selected", "true");
        await Tab(first).PressAsync("ArrowLeft");
        await Expect(Tab(next)).ToBeFocusedAsync();
        await Expect(Tab(next)).ToHaveAttributeAsync("aria-selected", "true");
        await Tab(next).PressAsync("End");
        await Expect(Tab(last)).ToHaveAttributeAsync("aria-selected", "true");
        await Tab(last).PressAsync("Home");
        await Expect(Tab(first)).ToBeFocusedAsync();
        await Expect(Tab(first)).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Page).ToHaveURLAsync(new Regex(@"[?&]tab=" + first + "$"));
        await Tab(first).PressAsync("ArrowRight");
        await Expect(Tab(last)).ToHaveAttributeAsync("aria-selected", "true");
        // Remembering a tab runs after the panel renders. A full document navigation ends that circuit.
        await Page.WaitForFunctionAsync("""
            ([page, tab]) => Object.keys(localStorage).some(key =>
                key.startsWith('ci.tab.') && key.endsWith('.' + page) && localStorage.getItem(key) === tab)
            """, new[] { pageId, last });
        await GotoAsync(route);
        await Expect(Tab(last)).ToHaveAttributeAsync("aria-selected", "true");
        Assert.True(await Tab(last).Locator("..").EvaluateAsync<bool>("el => el.clientWidth <= 320"));
    }

    [Fact]
    public async Task Entities_can_be_searched_and_filtered_by_kind_and_project()
    {
        await GotoAsync("/explore");
        await Page.GetByLabel("Name or key").FillAsync("Order");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/explore\\?q=Order$"));
        var rows = Page.GetByTestId("entity-table").Locator("tbody tr");
        await Expect(rows.Filter(new() { HasText = "OrderService" }).First).ToBeVisibleAsync();
        await Expect(rows.Filter(new() { HasText = "Shop.Backend.OrderService" }).First).ToContainTextAsync("class");

        // Entity kinds are toggle chips (aria-pressed).
        var tableKind = Page.GetByRole(AriaRole.Group, new() { Name = "Entity kinds" }).GetByRole(AriaRole.Button, new() { Name = "table", Exact = true });
        await tableKind.ClickAsync();
        await Expect(tableKind).ToHaveAttributeAsync("aria-pressed", "true");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("kind=table"));
        await Expect(rows.Filter(new() { HasText = "OrderService" })).ToHaveCountAsync(0);
        await Expect(rows.Filter(new() { HasText = "sales.OrderLines" })).ToHaveCountAsync(1);
        foreach (var kind in await rows.Locator("td:nth-child(2)").AllInnerTextsAsync()) Assert.Equal("table", kind.Trim());

        // Exact name.
        await Page.GetByLabel("Name or key").FillAsync("Orders");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Exact name" }).CheckAsync();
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

        await Expect(Page.Locator("[data-ui-id='explore.entity.tab.overview']")).ToHaveAttributeAsync("aria-selected", "true");
        await Page.Locator("[data-ui-id='explore.entity.tab.relationships']").ClickAsync();
        var panel = Page.GetByRole(AriaRole.Tabpanel);
        await Expect(panel.GetByText(new Regex("^Incoming \\(\\d+\\)$"))).ToBeVisibleAsync();
        await Expect(panel).ToContainTextAsync("usp_CloseOrder");

        // Trace.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Trace" }).ClickAsync();
        var upstream = panel.GetByRole(AriaRole.Radiogroup, new() { Name = "Direction" }).GetByRole(AriaRole.Radio, new() { Name = "Upstream (used by)" });
        await upstream.ClickAsync();
        await Expect(upstream).ToBeCheckedAsync();
        await panel.GetByRole(AriaRole.Button, new() { Name = "Trace", Exact = true }).ClickAsync();
        await Expect(panel.GetByText(new Regex("^\\d+ entities · \\d+ relationships$"))).ToBeVisibleAsync();
        await Expect(panel.Locator("tbody tr").Filter(new() { HasText = "usp_CloseOrder" }).First).ToBeVisibleAsync();

        // Impact.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Impact" }).ClickAsync();
        await panel.GetByRole(AriaRole.Button, new() { Name = "Analyze impact" }).ClickAsync();
        await Expect(panel).ToContainTextAsync("usp_CloseOrder");

        // Diagram: node buttons over SVG edges with the root highlighted; selecting a node shows its evidence and links to it.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Diagram" }).ClickAsync();
        var graph = panel.GetByTestId("dependency-graph");
        await Expect(graph).ToBeVisibleAsync();
        await Expect(graph.Locator("button.ci-dnode-root")).ToHaveCountAsync(1);
        Assert.True(await graph.Locator("button.ci-dnode").CountAsync() > 1);
        Assert.True(await graph.Locator("path.ci-dedge").CountAsync() > 0);
        await Expect(panel.GetByText("Mermaid source")).ToBeVisibleAsync();
        await Expect(panel.GetByTestId("mermaid-source").Locator("pre code")).ToContainTextAsync("flowchart");

        var other = graph.Locator("button.ci-dnode:not(.ci-dnode-root)").Filter(new() { HasText = "usp_CloseOrder" }).First;
        var key = await other.GetAttributeAsync("data-key");
        Assert.False(string.IsNullOrEmpty(key));
        await other.ClickAsync();
        await Expect(other).ToHaveAttributeAsync("aria-pressed", "true");
        await panel.GetByRole(AriaRole.Link, new() { Name = "Open entity" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/explore/entity\\?key=" + Regex.Escape(Uri.EscapeDataString(key!))));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "usp_CloseOrder", Level = 1 })).ToBeVisibleAsync();

        // Back to the table.
        await Page.GoBackAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Orders", Level = 1 })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Ambiguous_names_list_the_candidates()
    {
        await GotoAsync("/explore/entity?key=OrdersApi");
        await Expect(Page.GetByText(new Regex("^\\d+ entities match\\. Choose the one you mean:$")).First).ToBeVisibleAsync();
        var candidates = Page.Locator(".ci-table tbody tr");
        Assert.True(await candidates.CountAsync() > 1);
        await candidates.Filter(new() { HasText = "type:dart:api/orders_api#ordersapi" }).GetByRole(AriaRole.Link).First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("key=type%3Adart%3Aapi%2Forders_api%23ordersapi$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "OrdersApi", Level = 1 })).ToBeVisibleAsync();

        await GotoAsync("/explore/entity?key=does-not-exist-anywhere");
        await Expect(Page.GetByRole(AriaRole.Alert).Or(Page.Locator(".ci-callout")).First).ToBeVisibleAsync();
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
        await Page.Locator("[data-ui-id='explore.table.tab.relationships']").ClickAsync();
        await Expect(Section("Indexes")).ToContainTextAsync("IX_Orders_CustomerId");
        await Expect(Section("Foreign keys")).ToContainTextAsync("Customers");
        await Expect(Page.Locator("#ci-main")).ToContainTextAsync("usp_CloseOrder");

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
        Page.Locator(".ci-section").Filter(new() { Has = Page.GetByText(new Regex($"^{Regex.Escape(title)}( \\(\\d+\\))?$")) }).Last;
}
