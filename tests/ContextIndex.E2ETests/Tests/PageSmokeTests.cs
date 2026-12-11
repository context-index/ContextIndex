// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Every routable page loads in a real browser without Blazor errors, console errors or failed requests.</summary>
public sealed class PageSmokeTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    public static TheoryData<string, string> AdministratorPages => new()
    {
        { "/", "Overview" },
        { "/search", "Search" },
        { "/search?q=orders", "Search" },
        { "/documents/{document}", "{documentTitle}" },
        { "/documents/{document}?line={line}", "{documentTitle}" },
        { "/explore", "Knowledge explorer" },
        { "/explore?q=Orders", "Knowledge explorer" },
        { "/explore/entity?key={entity}", "Orders" },
        { "/explore/table?name=sales.Orders", "Orders" },
        { "/explore/hierarchy?project=shop", "Documentation hierarchy" },
        { "/graph", "Architecture & graph explorer" },
        { "/graph/architecture", "Architecture map" },
        { "/graph/files?project=shop", "File graph" },
        { "/graph/knowledge?focus=table%3Asales.orders", "Knowledge graph" },
        { "/graph/cross-project", "Cross-project map" },
        { "/projects", "Projects" },
        { "/projects/shop", "Shop system" },
        { "/indexing", "Indexing" },
        { "/reports", "Reports" },
        { "/developers", "Connect your coding agents" },
        { "/account/api-keys", "API keys" },
        { "/account/profile", "Profile" },
        { "/admin/settings", "Settings" },
        { "/admin/database", "Database" },
        { "/admin/models", "Embedding models" },
        { "/admin/users", "Users & Access" },
        { "/admin/plugins", "Plugins" },
        { "/admin/plugins/settings", "Settings" },
        { "/admin/plugins/features", "Features" },
        { "/admin/plugins/store", "Plugin store" },
        { "/admin/audit", "Audit log" },
        { "/admin/diagnostics", "Diagnostics" },
        { "/admin/oauth-clients", "OAuth clients" },
        { "/admin/updates", "Updates" },
        { "/admin/ai-models", "Local AI models" },
        { "/chat", "AI chat" },
        { "/support", "Support ContextIndex" },
        { "/release-notes", "Release notes" },
        { "/license", "License" },
        { "/operations", "Operations dashboard" },
        { "/monitoring/system", "System monitor" },
        { "/monitoring/api", "API analytics" },
        { "/monitoring/mcp", "MCP analytics" },
        { "/monitoring/search", "Search quality" },
        { "/monitoring/models", "Model performance" },
        { "/admin/monitoring", "Monitoring settings" },
        { "/projects/shop/statistics", "Shop system: statistics & quality" },
        { "/indexing/runs/{run}", "Indexing run · shop" },
    };

    [Theory]
    [MemberData(nameof(AdministratorPages))]
    public async Task Page_loads_for_administrator_without_errors(string path, string heading)
    {
        var hit = await Fixture.FirstHitAsync("usp_CloseOrder", SeededServerFixture.ShopProject);
        var entity = (await Fixture.FindEntitiesAsync("Orders", "table")).First();
        path = path.Replace("{document}", hit.DocumentId.ToString(), StringComparison.Ordinal)
            .Replace("{line}", hit.StartLine.ToString(), StringComparison.Ordinal)
            .Replace("{entity}", Uri.EscapeDataString(entity.Key), StringComparison.Ordinal)
            .Replace("{run}", Fixture.ShopRun.Id.ToString("D"), StringComparison.Ordinal);
        heading = heading.Replace("{documentTitle}", hit.Title, StringComparison.Ordinal);

        await GotoAsync(path);

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 }).First).ToHaveTextAsync(heading);
        await WaitForLoadedAsync();
        await Expect(Page.GetByText("Page not found.")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Error_page_renders()
    {
        await Page.GotoAsync("/error");
        await Expect(Page.GetByText("An unexpected error occurred")).ToBeVisibleAsync();
        Assert.Empty(UnexpectedConsoleErrors());
    }

    [Fact]
    public async Task Unknown_route_shows_not_found()
    {
        AllowFailedRequest("/does-not-exist: HTTP 404");
        AllowConsoleError("404");
        await Page.GotoAsync("/does-not-exist");
        await Expect(Page.GetByText("Page not found.")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Reader_sees_no_administration_navigation_and_is_denied_on_admin_pages()
    {
        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await GotoAsync("/");
        var navigation = Page.Locator("[data-testid=side-nav]");
        await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Search" })).ToBeVisibleAsync();
        await Expect(navigation.GetByText("Administration")).ToHaveCountAsync(0);
        await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Settings" })).ToHaveCountAsync(0);
        // The support page is for every user.
        await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Support ContextIndex" })).ToBeVisibleAsync();
        await GotoAsync("/support");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Support ContextIndex", Level = 1 })).ToBeVisibleAsync();

        foreach (var path in new[] { "/admin/settings", "/admin/users", "/admin/audit", "/admin/oauth-clients", "/admin/ai-models" })
        {
            await GotoAsync(path);
            await Expect(Page).ToHaveURLAsync(new Regex("/account/denied"));
            await Expect(Page.GetByText("You do not have permission", new() { Exact = false })).ToBeVisibleAsync();
        }
        await AssertHealthyAsync();
    }
}
