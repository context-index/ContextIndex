using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server without any user (first-run setup mode).</summary>
public sealed class FirstRunServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { SeedAdministrator = false };
}

/// <summary>First-run setup: redirect, server-side validation, administrator creation, sign-out and sign-in.</summary>
public sealed class FirstRunSetupTests(FirstRunServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<FirstRunServerFixture>(fixture, playwright), IClassFixture<FirstRunServerFixture>
{
    private const string Password = "Setup-Password-2024";

    protected override (string User, string Password)? DefaultUser => null;

    [Fact]
    public async Task Setup_validates_input_creates_the_administrator_and_allows_sign_out_and_sign_in()
    {
        // Any UI URL redirects to the setup form while no administrator exists.
        await Page.GotoAsync("/projects");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/setup$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Welcome to ContextIndex" })).ToBeVisibleAsync();

        // Weak password (long enough for the browser, but fewer than 4 distinct characters): rejected by ASP.NET Identity.
        await FillSetupAsync("admin", "aaaaaaaaaaaa", "aaaaaaaaaaaa");
        await Expect(Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("different characters");

        // Mismatching confirmation.
        await FillSetupAsync("admin", Password, Password + "x");
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("The passwords do not match.");

        // Without the setup token (shown only in the console and the log): refused, also on this machine.
        await FillSetupAsync("admin", Password, Password, "AAAAA-BBBBB-CCCCC-DDDDD");
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("The setup token is invalid.");

        // Success: signed in, recovery codes saved, e-mail skipped, on the dashboard.
        await FillSetupAsync("admin", Password, Password);
        var codes = await CompleteSetupAfterAdministratorAsync();
        Assert.Equal(10, codes.Count);
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Overview", Level = 1 })).ToBeVisibleAsync();

        // Setup cannot be repeated.
        await Page.GotoAsync("/account/setup");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/login"));

        // Sign out.
        await GotoAsync("/");
        await SignOutAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/account/login"));
        await Page.GotoAsync("/indexing");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/login\\?returnUrl=%2Findexing", RegexOptions.IgnoreCase));

        // Wrong password, then the right one (returns to the requested page).
        await Page.GetByLabel("User name").FillAsync("admin");
        await Page.GetByLabel("Password").FillAsync("wrong-password-123");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("Invalid user name or password.");
        await Page.GetByLabel("User name").FillAsync("admin");
        await Page.GetByLabel("Password").FillAsync(Password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/indexing$"));
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Indexing", Level = 1 })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    private async Task FillSetupAsync(string user, string password, string confirmation, string? token = null)
    {
        await Page.Locator("#setupToken").FillAsync(token ?? Server.IssueSetupToken());
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await Page.GetByLabel("Confirm password").FillAsync(confirmation);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create administrator" }).ClickAsync();
        await Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
    }
}

/// <summary>Sign-in/out, role-based access, language and theme switching.</summary>
public sealed class AccountUiTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    [Fact]
    public async Task Anonymous_users_are_sent_to_the_login_page_and_wrong_passwords_are_rejected()
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/explore");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/login\\?returnUrl=%2Fexplore", RegexOptions.IgnoreCase));
        await Page.GetByLabel("User name").FillAsync(SeededServerFixture.ReaderUser);
        await Page.GetByLabel("Password").FillAsync("not-the-password");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("Invalid user name or password.");
        await Expect(Page).ToHaveURLAsync(new Regex("returnUrl=%2Fexplore", RegexOptions.IgnoreCase));

        await Page.GetByLabel("User name").FillAsync(SeededServerFixture.ReaderUser);
        await Page.GetByLabel("Password").FillAsync(SeededServerFixture.ReaderPassword);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/explore$"));
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Knowledge explorer", Level = 1 })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Reader_is_denied_on_administration_pages_also_after_in_app_navigation()
    {
        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await GotoAsync("/");
        await Expect(Page.Locator("[data-testid=side-nav]").GetByText("Administration")).ToHaveCountAsync(0);

        // Client-side (interactive router) navigation to an administrator page.
        await Page.EvaluateAsync("Blazor.navigateTo('/admin/users')");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/denied"));
        await Expect(Page.GetByText("You do not have permission to open this page.")).ToBeVisibleAsync();

        // Full page load.
        await Page.GotoAsync("/admin/plugins");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/denied"));
        await Expect(Page.GetByText("You do not have permission to open this page.")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Administrator_sees_the_administration_navigation()
    {
        await GotoAsync("/");
        var navigation = Page.Locator("[data-testid=side-nav]");
        await Expect(navigation.GetByText("Administration", new() { Exact = true })).ToBeVisibleAsync();
        foreach (var name in new[] { "Settings", "Database", "Models & Embeddings", "Users & Access", "Plugins", "Security & Audit", "Diagnostics" })
            await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = name, Exact = true })).ToBeVisibleAsync();
        await navigation.GetByRole(AriaRole.Link, new() { Name = "Security & Audit" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/admin/audit$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Audit log", Level = 1 })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Language_can_be_switched_between_english_and_german()
    {
        await GotoAsync("/projects");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Projects", Level = 1 })).ToBeVisibleAsync();

        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByRole(AriaRole.List, new() { Name = "Language" }).GetByRole(AriaRole.Link, new() { Name = "Deutsch" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Projekte", Level = 1 })).ToBeVisibleAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "de");
        await Expect(Page.Locator("[data-testid=side-nav]").GetByRole(AriaRole.Link, new() { Name = "Suche" })).ToBeVisibleAsync();

        // The choice survives navigation and reloads.
        await GotoAsync("/search");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Suche", Level = 1 })).ToBeVisibleAsync();

        await Expect(Page.GetByTestId("language-picker-trigger")).ToHaveAccessibleNameAsync("Sprache: Deutsch");
        await Page.GetByTestId("language-picker-trigger").ClickAsync();
        await Page.GetByRole(AriaRole.List, new() { Name = "Sprache" }).GetByRole(AriaRole.Link, new() { Name = "English" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/search$"));
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Search", Level = 1 })).ToBeVisibleAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "en");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Dark_mode_can_be_toggled_and_is_remembered()
    {
        await GotoAsync("/");
        // The default theme follows the operating system (dark in headless Chromium unless emulated otherwise).
        var initial = await BackgroundAsync();
        await Page.GetByTestId("theme-toggle").ClickAsync();
        await EventuallyAsync(BackgroundAsync, b => b != initial, "other theme background");
        var toggled = await BackgroundAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", new Regex("^(light|dark)$"));

        await GotoAsync("/projects");
        await EventuallyAsync(BackgroundAsync, b => b == toggled, "toggled theme after reload");

        await Page.GetByTestId("theme-toggle").ClickAsync();
        await EventuallyAsync(BackgroundAsync, b => b == initial, "initial theme background");
        await AssertHealthyAsync();
    }

    private Task<string> BackgroundAsync() =>
        Page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");
}
