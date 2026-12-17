// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A first-run server that runs "in a container" (DOTNET_RUNNING_IN_CONTAINER=true, as the official image sets it).</summary>
public sealed class FirstRunContainerServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new()
    {
        SeedAdministrator = false, Settings = new Dictionary<string, string?> { ["DOTNET_RUNNING_IN_CONTAINER"] = "true" },
    };
}

/// <summary>A first-run server for the setup in Arabic on a phone.</summary>
public sealed class FirstRunArabicServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { SeedAdministrator = false };
}

/// <summary>
/// The first-run setup page step by step (the owner's report of 2026-12-10): one step at a time, no page reload, the problems of a post at
/// the top of the step (focused) and next to the field, the database test result next to its button, every value kept after a failed
/// test, a refused form and a reload (passwords never sent back), and the container hint for localhost.
/// </summary>
public sealed class FirstRunSetupStepsTests(FirstRunContainerServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<FirstRunContainerServerFixture>(fixture, playwright), IClassFixture<FirstRunContainerServerFixture>
{
    private const string PgPassword = "E2e-Steps-Pg-Secret-61";
    private const string AdminPasswordTyped = "E2e-Steps-Admin-Secret-62";

    protected override (string User, string Password)? DefaultUser => null;

    /// <summary>A marker on the window: it survives the enhanced form posts and is gone after a full page load.</summary>
    private Task MarkWindowAsync() => Page.EvaluateAsync("() => { window.ciSetupMarker = 1; }");

    private Task<bool> SameWindowAsync() => Page.EvaluateAsync<bool>("() => window.ciSetupMarker === 1");

    private async Task ExpectPostgresValuesAsync()
    {
        await Expect(Page.Locator("#pgHost")).ToHaveValueAsync("localhost");
        await Expect(Page.Locator("#pgPort")).ToHaveValueAsync("1");
        await Expect(Page.Locator("#pgUser")).ToHaveValueAsync("ci_owner");
        await Expect(Page.Locator("#pgDatabase")).ToHaveValueAsync("ci_kept");
        await Expect(Page.Locator("#pgSsl")).ToHaveValueAsync("disable");
        // The password is never sent back: the field is empty, the server keeps it (encrypted) for this setup.
        await Expect(Page.Locator("#pgPassword")).ToHaveValueAsync("");
        await Expect(Page.Locator("#pgPassword-help")).ToContainTextAsync("A password is kept for this setup");
        Assert.DoesNotContain(PgPassword, await Page.ContentAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_database_test_is_shown_where_the_user_looks_and_no_value_is_lost()
    {
        await Page.GotoAsync("/account/setup");
        await Expect(Page.GetByTestId("setup-steps").Locator("[aria-current=step]")).ToContainTextAsync("Setup token");
        await MarkWindowAsync();

        // A wrong token: the summary at the top of the step has the focus, the field shows the same message.
        await Page.Locator("#setupToken").FillAsync("AAAAA-BBBBB-CCCCC-DDDDD");
        await Page.GetByTestId("setup-token-continue").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("The setup token is invalid.");
        await Expect(Page.Locator("#setup-error")).ToBeFocusedAsync();
        await Expect(Page.Locator("#setupToken")).ToHaveAttributeAsync("aria-invalid", "true");
        await AcceptSetupTokenAsync(Server.IssueSetupToken());
        // The new step's heading receives the focus (screen readers announce it); the page was patched, not reloaded.
        await Expect(Page.Locator("#setup-step-title")).ToBeFocusedAsync();
        Assert.True(await SameWindowAsync());

        // PostgreSQL in a container with localhost: the hint appears while typing and the two Docker notes open.
        await Page.GetByTestId("setup-use-postgres").ClickAsync();
        await Expect(Page.Locator("#pgHost")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("setup-docker-hint")).ToBeHiddenAsync();
        await Expect(Page.GetByTestId("setup-host-notes").Locator("details")).ToHaveCountAsync(3);
        await Page.Locator("#pgHost").FillAsync("localhost");
        await Expect(Page.GetByTestId("setup-docker-hint")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("setup-host-note-compose")).ToHaveAttributeAsync("open", "");
        await Expect(Page.GetByTestId("setup-host-note-host")).ToHaveAttributeAsync("open", "");
        await Expect(Page.GetByTestId("setup-host-note-direct")).Not.ToHaveAttributeAsync("open", new Regex(".*"));
        await Page.Locator("#pgPort").FillAsync("1");
        await Page.Locator("#pgUser").FillAsync("ci_owner");
        await Page.Locator("#pgPassword").FillAsync(PgPassword);
        await Page.Locator("#pgDatabase").FillAsync("ci_kept");
        await Page.Locator("#pgSsl").SelectOptionAsync("disable");
        await Page.GetByTestId("setup-postgres-test").ClickAsync();

        // The result next to the test button with the exact reason; the summary at the top (focused) with the container hint first.
        await Expect(Page.GetByTestId("setup-test-result")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(Page.GetByTestId("setup-test-reasons")).ToContainTextAsync("localhost:1");
        await Expect(Page.Locator("#setup-error")).ToBeFocusedAsync();
        var summary = Page.GetByRole(AriaRole.Alert);
        await Expect(summary).ToContainTextAsync("Inside a container, localhost is the container itself");
        await Expect(summary).ToContainTextAsync("Server connectivity");
        await Expect(Page.GetByTestId("setup-docker-hint")).ToBeVisibleAsync();
        await ExpectPostgresValuesAsync();
        Assert.True(await SameWindowAsync());
        Assert.Matches("/account/setup\\?database=postgresql&result=\\d+$", Page.Url);

        // A reload of the address: the values, the summary and the result again (the password stays on the server).
        await Page.ReloadAsync();
        await Expect(Page.GetByTestId("setup-test-result")).ToBeVisibleAsync();
        await Expect(Page.Locator("#setup-error")).ToBeFocusedAsync();
        await ExpectPostgresValuesAsync();

        // The next test without typing the password again uses the kept one.
        await Page.GetByTestId("setup-postgres-test").ClickAsync();
        await Expect(Page.GetByTestId("setup-test-reasons")).ToContainTextAsync("localhost:1", new() { Timeout = 30_000 });
        await Expect(Page.GetByRole(AriaRole.Alert)).Not.ToContainTextAsync("A password is required.");

        // Back to SQLite, the usage statistics (feature usage off), the administrator: a refused form keeps the user name, never the passwords.
        await MarkWindowAsync();
        await Page.GetByTestId("setup-postgres-back").ClickAsync();
        await ContinueToAdministratorAsync();
        await Page.GetByTestId("setup-administrator-back").ClickAsync();
        await Expect(Page.GetByTestId("setup-models")).ToBeVisibleAsync();
        await Page.GetByTestId("setup-models-back").ClickAsync();
        await Expect(Page.GetByTestId("setup-usage")).ToBeVisibleAsync();
        await Page.Locator("#usageFeatureUsage").UncheckAsync();
        await Page.GetByTestId("setup-usage-continue").ClickAsync();
        await ChooseSetupModelsAsync();
        await Page.GetByLabel("Display name").FillAsync("The Owner");
        await SubmitAdministratorAsync("owner", AdminPasswordTyped, AdminPasswordTyped + "x");
        await Expect(Page.Locator("#setup-error")).ToBeFocusedAsync();
        await Expect(Page.Locator("#confirmPassword-error")).ToHaveTextAsync("The passwords do not match.");
        await Expect(Page.GetByLabel("User name")).ToHaveValueAsync("owner");
        await Expect(Page.GetByLabel("Display name")).ToHaveValueAsync("The Owner");
        await Expect(Page.GetByLabel("Password", new() { Exact = true })).ToHaveValueAsync("");
        Assert.DoesNotContain(AdminPasswordTyped, await Page.ContentAsync(), StringComparison.Ordinal);
        Assert.True(await SameWindowAsync());
        // The usage choice is kept when going back.
        await Page.GetByTestId("setup-administrator-back").ClickAsync();
        await Page.GetByTestId("setup-models-back").ClickAsync();
        await Expect(Page.Locator("#usageFeatureUsage")).Not.ToBeCheckedAsync();
        await Expect(Page.Locator("#usageStatistics")).ToBeCheckedAsync();
        await Page.GetByTestId("setup-usage-continue").ClickAsync();
        // The accepted models are kept too.
        await ChooseSetupModelsAsync();

        await SubmitAdministratorAsync("owner", AppServer.AdminPassword);
        await CompleteSetupAfterAdministratorAsync();
        var settings = await Server.WithScopeAsync(sp => sp.GetRequiredService<UsageStatisticsService>().GetSettingsAsync(CancellationToken.None));
        Assert.True(settings.Enabled);
        Assert.False(settings.FeatureUsage);
        await AssertHealthyAsync();
    }
}

/// <summary>The setup step by step in Arabic (right to left) at phone width.</summary>
public sealed class FirstRunSetupArabicTests(FirstRunArabicServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<FirstRunArabicServerFixture>(fixture, playwright), IClassFixture<FirstRunArabicServerFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    private string Arabic(string key)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        try
        {
            return Server.Services.GetRequiredService<IStringLocalizer<ContextIndex.Web.SharedResource>>()[key].Value;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private async Task ExpectNoHorizontalScrollAsync() =>
        Assert.False(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth + 1"));

    [Fact]
    public async Task The_steps_work_right_to_left_on_a_phone()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Faccount%2Fsetup");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(Page.GetByRole(AriaRole.Navigation, new() { Name = Arabic("SetupSteps") })).ToBeVisibleAsync();
        await Expect(Page.Locator("#setup-step-title")).ToHaveTextAsync(Arabic("SetupToken"));
        // The token stays left to right inside the right-to-left page.
        await Expect(Page.Locator("#setupToken")).ToHaveAttributeAsync("dir", "ltr");
        await ExpectNoHorizontalScrollAsync();

        await Page.Locator("#setupToken").FillAsync("AAAAA-BBBBB-CCCCC-DDDDD");
        await Page.GetByTestId("setup-token-continue").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToContainTextAsync(Arabic("SetupTokenInvalid"));
        await Expect(Page.Locator("#setup-error")).ToBeFocusedAsync();
        await AcceptSetupTokenAsync(Server.IssueSetupToken());
        await Expect(Page.Locator("#setup-step-title")).ToHaveTextAsync(Arabic("SetupDatabaseTitle"));

        // A failed test in Arabic: the summary, the result, the values kept; no horizontal scrolling at phone width.
        await Page.GetByTestId("setup-use-postgres").ClickAsync();
        await Page.Locator("#pgHost").FillAsync("127.0.0.1");
        await Page.Locator("#pgPort").FillAsync("1");
        await Page.Locator("#pgUser").FillAsync("ci_owner");
        await Page.Locator("#pgPassword").FillAsync("E2e-Arabic-Pg-Secret-63");
        await Page.GetByTestId("setup-postgres-test").ClickAsync();
        await Expect(Page.GetByTestId("setup-test-result")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(Page.Locator("#setup-error")).ToBeFocusedAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToContainTextAsync(Arabic("CheckConnectivity"));
        await Expect(Page.Locator("#pgUser")).ToHaveValueAsync("ci_owner");
        await ExpectNoHorizontalScrollAsync();
        await Page.ReloadAsync();
        await Expect(Page.Locator("#pgHost")).ToHaveValueAsync("127.0.0.1");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");

        // On to the administrator with the step indicator; the account is created in Arabic.
        await Page.GetByTestId("setup-postgres-back").ClickAsync();
        await Page.GetByTestId("setup-database-continue").ClickAsync();
        await Expect(Page.Locator("#setup-step-title")).ToHaveTextAsync(Arabic("SetupStepUsage"));
        await Page.GetByTestId("setup-usage-continue").ClickAsync();
        await Expect(Page.Locator("#setup-step-title")).ToHaveTextAsync(Arabic("SetupStepModels"));
        await ExpectNoHorizontalScrollAsync();
        await ChooseSetupModelsAsync();
        await Expect(Page.Locator("#setup-step-title")).ToHaveTextAsync(Arabic("SetupAdministratorTitle"));
        await ExpectNoHorizontalScrollAsync();
        await Page.Locator("#password").FillAsync(AppServer.AdminPassword);
        await Page.Locator("#confirmPassword").FillAsync(AppServer.AdminPassword);
        await Page.GetByTestId("setup-administrator-create").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/account/recovery-codes\?setup=1$"));
        await AssertHealthyAsync();
    }
}
