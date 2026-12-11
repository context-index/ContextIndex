// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Architecture and graph explorer in a real browser: Cytoscape canvas, selection (mouse and keyboard), lazy expansion,
/// kind and certainty filters, grouping and collapsing, the evidence panel with source links, Mermaid export, the accessible
/// table alternative, both themes and small screens. With CONTEXTINDEX_E2E_SCREENSHOTS set, screenshots of every view in
/// the light and the dark theme are written to that directory.
/// </summary>
public sealed class GraphExplorerTests(GraphExplorerServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<GraphExplorerServerFixture>(fixture, playwright), IClassFixture<GraphExplorerServerFixture>
{
    private const string OrdersTable = "e:shop-db|table:sales.orders";

    private sealed record CanvasNode(string Id, string? Label, string Classes, string? Parent, double? X, double? Y, bool Visible, double? Left, double? Top);
    private sealed record CanvasEdge(string Id, string Source, string Target, string Classes);
    private sealed record CanvasSnapshot(List<CanvasNode> Nodes, List<CanvasEdge> Edges, double Zoom, List<string> Selected);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The rendered canvas (ids, classes and screen positions of nodes and edges).</summary>
    private async Task<CanvasSnapshot> SnapshotAsync()
    {
        var json = await Page.EvaluateAsync<string>("() => { const h = window.ciGraph && window.ciGraph.instances(); return h && h.length ? JSON.stringify(window.ciGraph.snapshot(h[h.length - 1])) : 'null'; }");
        return JsonSerializer.Deserialize<CanvasSnapshot>(json, Json) ?? new CanvasSnapshot([], [], 0, []);
    }

    private Task<CanvasSnapshot> CanvasWithAsync(Func<CanvasSnapshot, bool> condition, string what) =>
        EventuallyAsync(SnapshotAsync, condition, what);

    /// <summary>Clicks a node on the canvas at its rendered position (a real mouse click).</summary>
    private async Task ClickNodeAsync(string id, bool doubleClick = false)
    {
        await Page.GetByTestId("graph-canvas-host").ScrollIntoViewIfNeededAsync();
        // Positions are read from the canvas and clicked by coordinates. On slow runners the layout or the page scroll can still
        // move between reading and clicking, so a single click is retried (with fresh coordinates) until the node is selected.
        for (var attempt = 1; ; attempt++)
        {
            var node = (await CanvasWithAsync(s => s.Nodes.Any(n => n.Id == id && n.X is not null && n.Y is not null), "node " + id)).Nodes.Single(n => n.Id == id);
            var host = await Page.GetByTestId("graph-canvas-host").BoundingBoxAsync();
            Assert.NotNull(host);
            // Groups are clicked inside their border (their centre is usually covered by members).
            var group = node.Classes.Split(' ').Contains("group");
            var x = (float)(host!.X + (group ? node.Left!.Value + 6 : node.X!.Value));
            var y = (float)(host.Y + (group ? node.Top!.Value + 6 : node.Y!.Value));
            if (doubleClick)
            {
                await Page.Mouse.DblClickAsync(x, y);
                return;
            }
            await Page.Mouse.ClickAsync(x, y);
            var deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline)
            {
                if ((await SnapshotAsync()).Selected.Contains(id)) return;
                await Task.Delay(150);
            }
            if (attempt >= 4) throw new InvalidOperationException($"Node {id} was not selected after {attempt} clicks.");
        }
    }

    private async Task ScreenshotAsync(string name)
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        var viewport = Page.ViewportSize;
        // A tall viewport shows the parameters, the canvas and the evidence panel at once (full-page captures distort the sticky shell).
        await Page.SetViewportSizeAsync(1440, 1700);
        await Page.EvaluateAsync("() => window.scrollTo(0, 0)");
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(500);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"{name}-{theme}.png") });
        }
        if (viewport is not null) await Page.SetViewportSizeAsync(viewport.Width, viewport.Height);
    }

    [Fact]
    public async Task Landing_page_offers_the_four_views_from_the_navigation()
    {
        await GotoAsync("/");
        await Page.GetByTestId("side-nav").GetByRole(AriaRole.Link, new() { Name = "Architecture & graph explorer" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/graph$"));
        var landing = Page.GetByTestId("graph-landing");
        foreach (var title in new[] { "Architecture map", "File graph", "Knowledge graph", "Cross-project map" })
            await Expect(landing.GetByRole(AriaRole.Heading, new() { Name = title })).ToBeVisibleAsync();
        await landing.GetByRole(AriaRole.Link, new() { Name = "Open" }).First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/graph/architecture"));
        await Expect(Page.GetByTestId("graph-view-tabs").GetByRole(AriaRole.Link, new() { Name = "Architecture map" })).ToHaveAttributeAsync("aria-current", "page");
        await ScreenshotAsync("landing");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Architecture_map_shows_components_by_module_with_roles_and_cross_project_communication()
    {
        await GotoAsync("/graph/architecture");
        var canvas = await CanvasWithAsync(s => s.Nodes.Count > 5, "architecture nodes");
        // Projects and modules are groups; components carry their project-qualified ids.
        Assert.Contains(canvas.Nodes, n => n.Id == "p:shop-backend" && n.Classes.Contains("group"));
        Assert.Contains(canvas.Nodes, n => n.Id == OrdersTable && n.Classes.Contains("db"));
        var controller = canvas.Nodes.Single(n => n.Label == "OrdersController");
        // Inferred relations (contract matches between linked projects) are drawn dashed.
        Assert.Contains(canvas.Edges, e => e.Classes.Contains("inferred"));

        await ClickNodeAsync(controller.Id);
        var evidence = Page.GetByTestId("evidence-panel");
        await Expect(evidence.GetByTestId("evidence-subject")).ToHaveTextAsync("OrdersController");
        await Expect(evidence.GetByTestId("evidence-role")).ToHaveTextAsync("API controller");
        await Expect(evidence.GetByRole(AriaRole.Link, new() { NameRegex = new Regex("Orders\\.cs:\\d+") })).ToBeVisibleAsync();
        await ScreenshotAsync("architecture");

        // Collapse the backend project: its members are replaced by the group and edges are lifted to it.
        await ClickNodeAsync("p:shop-backend");
        await evidence.GetByTestId("evidence-collapse").ClickAsync();
        await CanvasWithAsync(s => s.Nodes.Any(n => n.Id == "p:shop-backend" && n.Classes.Contains("collapsed")) && s.Nodes.All(n => n.Id != controller.Id), "collapsed backend");
        await Page.GetByTestId("graph-expand-all").ClickAsync();
        await CanvasWithAsync(s => s.Nodes.Any(n => n.Id == controller.Id), "expanded backend");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Knowledge_graph_supports_selection_keyboard_expansion_filters_evidence_and_mermaid_export()
    {
        await GotoAsync("/graph/knowledge?focus=" + Uri.EscapeDataString("table:sales.orders"));
        var canvas = await CanvasWithAsync(s => s.Nodes.Any(n => n.Id == OrdersTable && n.Classes.Contains("focus")) && s.Edges.Count > 3, "knowledge graph");
        // The backend entity mapped to the table lives in another project (and database); it is a separate, project-qualified node.
        Assert.Contains(canvas.Nodes, n => n.Id.StartsWith("e:shop-backend|", StringComparison.Ordinal));
        var evidence = Page.GetByTestId("evidence-panel");
        await Expect(evidence.GetByTestId("evidence-subject")).ToHaveTextAsync("Orders");

        // Mouse selection of another node.
        var procedure = canvas.Nodes.Single(n => n.Label == "usp_CloseOrder");
        await ClickNodeAsync(procedure.Id);
        await Expect(evidence.GetByTestId("evidence-subject")).ToHaveTextAsync("usp_CloseOrder");
        await Expect(evidence.GetByTestId("evidence-edges")).ToContainTextAsync("reads");

        // Keyboard: the canvas is focusable; arrow keys move the selection.
        await Page.GetByTestId("graph-canvas-host").FocusAsync();
        var moved = false;
        foreach (var key in new[] { "ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown" })
        {
            await Page.Keyboard.PressAsync(key);
            await Page.WaitForTimeoutAsync(300);
            var selected = (await SnapshotAsync()).Selected;
            if (selected.Count == 1 && selected[0] != procedure.Id) { moved = true; break; }
        }
        Assert.True(moved, "the arrow keys did not move the selection");
        await Expect(evidence.GetByTestId("evidence-subject")).Not.ToHaveTextAsync("usp_CloseOrder");

        // Expansion (server side, lazy): incoming relations of the procedure.
        await ClickNodeAsync(procedure.Id);
        await evidence.GetByTestId("evidence-expand-in").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("expand=in%3Ae%3Ashop-db"));
        await Expect(Page.GetByTestId("graph-reset")).ToBeVisibleAsync();

        // Kind filter (client side): hide procedures.
        await CanvasWithAsync(s => s.Nodes.Any(n => n.Id == procedure.Id), "procedure after expansion");
        await Page.GetByTestId("graph-kind-filter").GetByRole(AriaRole.Button, new() { Name = "procedure", Exact = true }).ClickAsync();
        await CanvasWithAsync(s => s.Nodes.All(n => n.Id != procedure.Id), "procedure hidden");
        await Expect(Page.GetByTestId("graph-counts")).ToContainTextAsync("shown");
        await Page.GetByTestId("graph-kind-filter").GetByRole(AriaRole.Button, new() { Name = "procedure", Exact = true }).ClickAsync();

        // Node search highlights and selects the match.
        await Page.GetByTestId("graph-find").FillAsync("OrderLines");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Find", Exact = true }).ClickAsync();
        await Expect(Page.GetByTestId("graph-find-result")).ToHaveTextAsync(new Regex("^[1-9]\\d* match"));
        await Expect(evidence.GetByTestId("evidence-subject")).ToHaveTextAsync("OrderLines");
        await ScreenshotAsync("knowledge");

        // Evidence of a relationship (from the table view): rows with source location, certainty and an excerpt.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Table" }).ClickAsync();
        var edges = Page.GetByTestId("graph-edge-table");
        await edges.Locator("tbody tr").Filter(new() { HasText = "foreign_key" }).First.GetByRole(AriaRole.Button).ClickAsync();
        await Expect(evidence.GetByTestId("evidence-rows")).ToContainTextAsync("schema.sql");
        await Expect(evidence.Locator(".ci-certainty").First).ToBeVisibleAsync();
        await Expect(evidence.GetByTestId("evidence-excerpt")).ToBeVisibleAsync();
        await Expect(evidence.GetByTestId("evidence-open-source")).ToHaveAttributeAsync("href", new Regex("^/documents/\\d+\\?line=\\d+$"));
        var nodes = Page.GetByTestId("graph-node-table");
        await nodes.Locator("tbody tr").Filter(new() { HasText = "usp_CloseOrder" }).GetByRole(AriaRole.Button).First.ClickAsync();
        await Expect(evidence.GetByTestId("evidence-subject")).ToHaveTextAsync("usp_CloseOrder");
        await ScreenshotAsync("knowledge-table");

        // Mermaid export of what is shown.
        await Page.GetByTestId("graph-mermaid").ClickAsync();
        var dialog = Page.GetByTestId("graph-mermaid-dialog");
        await Expect(dialog.GetByTestId("graph-mermaid-source").Locator("pre code")).ToContainTextAsync("flowchart LR");
        await Expect(dialog.GetByTestId("graph-mermaid-source").Locator("pre code")).ToContainTextAsync("usp_CloseOrder");
        var download = await Page.RunAndWaitForDownloadAsync(() => dialog.GetByRole(AriaRole.Button, new() { Name = "Download Mermaid" }).ClickAsync());
        Assert.EndsWith(".mmd", download.SuggestedFilename);
        await Page.Keyboard.PressAsync("Escape");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task File_graph_shows_files_database_usage_and_a_files_dependencies()
    {
        await GotoAsync("/graph/files?project=shop-backend");
        var canvas = await CanvasWithAsync(s => s.Nodes.Any(n => n.Classes.Contains("file")), "file nodes");
        var file = canvas.Nodes.Single(n => n.Label == "Orders.cs");
        Assert.Contains(canvas.Nodes, n => n.Id == OrdersTable && n.Parent == "g:shop-backend/database");
        Assert.Contains(canvas.Edges, e => e.Source == file.Id && e.Target == OrdersTable);
        await ClickNodeAsync(file.Id);
        var evidence = Page.GetByTestId("evidence-panel");
        await Expect(evidence.GetByTestId("evidence-subject")).ToHaveTextAsync("Orders.cs");
        await ScreenshotAsync("files");

        // The schema file: incoming usage from the backend and the documentation projects.
        await GotoAsync("/graph/files?project=shop-db&focus=" + Uri.EscapeDataString("schema/schema.sql"));
        canvas = await CanvasWithAsync(s => s.Nodes.Any(n => n.Classes.Contains("focus")), "focused schema file");
        Assert.Contains(canvas.Nodes, n => n.Id == "p:shop-backend");
        Assert.Contains(canvas.Edges, e => e.Source == "p:shop-backend");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Cross_project_map_shows_each_project_database_links_and_resolved_relations()
    {
        await GotoAsync("/graph/cross-project");
        var canvas = await CanvasWithAsync(s => s.Nodes.Count(n => n.Id.StartsWith("p:", StringComparison.Ordinal)) == 4, "project nodes");
        Assert.Contains(canvas.Edges, e => e.Classes.Contains("declared"));
        Assert.Contains(canvas.Edges, e => e.Source == "p:shop-backend" && e.Target == "p:shop-db" && !e.Classes.Contains("declared"));
        await ClickNodeAsync("p:shop-db");
        var evidence = Page.GetByTestId("evidence-panel");
        await Expect(evidence.GetByTestId("evidence-subject")).ToHaveTextAsync("Shop database");
        await Expect(evidence).ToContainTextAsync("SQLite");
        await ScreenshotAsync("cross-project");

        // Entity-level details of one project's cross-project relations (never merged across projects).
        await evidence.GetByTestId("evidence-load-members").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("expand=p%3Ashop-db"));
        canvas = await CanvasWithAsync(s => s.Nodes.Any(n => n.Id == OrdersTable), "entity details");
        Assert.Contains(canvas.Nodes, n => n.Id.StartsWith("e:shop-backend|", StringComparison.Ordinal) && n.Parent == "p:shop-backend");
        await ScreenshotAsync("cross-project-details");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Small_screens_get_the_table_instead_of_the_canvas()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/graph/knowledge?focus=" + Uri.EscapeDataString("table:sales.orders"));
        await Expect(Page.GetByTestId("graph-node-table")).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "Table" })).ToHaveAttributeAsync("aria-selected", "true");
        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"horizontal overflow {overflow}px");
        await AssertHealthyAsync();
    }
}
