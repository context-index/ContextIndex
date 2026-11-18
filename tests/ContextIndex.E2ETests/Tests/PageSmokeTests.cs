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
        { "/", "Dashboard" },
        { "/search", "Search" },
        { "/search?q=orders", "Search" },
        { "/documents/{document}", "{documentTitle}" },
        { "/documents/{document}?line={line}", "{documentTitle}" },
        { "/explore", "Knowledge explorer" },
        { "/explore?q=Orders", "Knowledge explorer" },
        { "/explore/entity?key={entity}", "Orders" },
        { "/explore/table?name=sales.Orders", "Orders" },
        { "/explore/hierarchy?project=shop", "Documentation hierarchy" },
        { "/projects", "Projects" },
        { "/projects/shop", "Shop system" },
        { "/indexing", "Indexing" },
        { "/reports", "Reports" },
        { "/developers", "Developers & MCP" },
        { "/account/api-keys", "API keys" },
        { "/account/profile", "Profile" },
        { "/admin/settings", "Settings" },
        { "/admin/database", "Database" },
        { "/admin/models", "Embedding models" },
        { "/admin/users", "Users & permissions" },
        { "/admin/plugins", "Plugins" },
        { "/admin/audit", "Audit log" },
        { "/admin/diagnostics", "Diagnostics" },
        { "/admin/oauth-clients", "OAuth clients" },
    };

    [Theory]
    [MemberData(nameof(AdministratorPages))]
    public async Task Page_loads_for_administrator_without_errors(string path, string heading)
    {
        var hit = await Fixture.FirstHitAsync("usp_CloseOrder", SeededServerFixture.ShopProject);
        var entity = (await Fixture.FindEntitiesAsync("Orders", "table")).First();
        path = path.Replace("{document}", hit.DocumentId.ToString(), StringComparison.Ordinal)
            .Replace("{line}", hit.StartLine.ToString(), StringComparison.Ordinal)
            .Replace("{entity}", Uri.EscapeDataString(entity.Key), StringComparison.Ordinal);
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
        var navigation = Page.Locator(".mud-navmenu");
        await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Search" })).ToBeVisibleAsync();
        await Expect(navigation.GetByText("Administration")).ToHaveCountAsync(0);
        await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Settings" })).ToHaveCountAsync(0);

        foreach (var path in new[] { "/admin/settings", "/admin/users", "/admin/audit", "/admin/oauth-clients" })
        {
            await GotoAsync(path);
            await Expect(Page).ToHaveURLAsync(new Regex("/account/denied"));
            await Expect(Page.GetByText("You do not have permission", new() { Exact = false })).ToBeVisibleAsync();
        }
        await AssertHealthyAsync();
    }

    /// <summary>Waits until no indeterminate progress bar (data loading) is visible.</summary>
    private async Task WaitForLoadedAsync() =>
        await Expect(Page.Locator(".mud-progress-linear.mud-progress-indeterminate")).ToHaveCountAsync(0);
}
