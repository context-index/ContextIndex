// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Accessibility;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>An installation without an administrator (the first-run setup), with the Dark Mode theme offered.</summary>
public sealed class AccessibilityFirstRunFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { SeedAdministrator = false, ConfigureServices = PageAudit.OfferPluginUi };
}

/// <summary>Shared steps of the audits of pages that exist only in the middle of a sign-in or setup flow.</summary>
public abstract class AccessibilityFlowTests<TFixture>(TFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<TFixture>(fixture, playwright) where TFixture : ServerFixture
{
    protected List<string> Problems { get; } = [];

    /// <summary>Audits the open page in Arabic and then in English (it is left in English); <paramref name="path"/> loads it again.</summary>
    protected async Task AuditInBothLanguagesAsync(string name, string path)
    {
        foreach (var language in new[] { "ar", "en" })
        {
            await Page.GotoAsync($"/culture/set?culture={language}&returnUrl={Uri.EscapeDataString(path)}");
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", language);
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", language == "ar" ? "rtl" : "ltr");
            await Expect(Page.Locator("main h1").First).ToBeVisibleAsync();
            await PageAudit.CheckAsync(Page, name, language, Problems);
        }
    }

    protected void AssertNoProblems() => Assert.True(Problems.Count == 0, string.Join(Environment.NewLine, Problems));
}

/// <summary>Accessibility audit of the first-run setup: the database and administrator step, the recovery codes and the optional steps.</summary>
public sealed class AccessibilityFirstRunTests(AccessibilityFirstRunFixture fixture, PlaywrightFixture playwright)
    : AccessibilityFlowTests<AccessibilityFirstRunFixture>(fixture, playwright), IClassFixture<AccessibilityFirstRunFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    [Fact]
    public async Task First_run_setup_has_no_accessibility_problems()
    {
        // Every step of the setup page, also with its error summary.
        await AuditInBothLanguagesAsync("/account/setup", "/account/setup");
        await AuditInBothLanguagesAsync("/account/setup?error=token", "/account/setup?error=token");
        await AcceptSetupTokenAsync(Server.IssueSetupToken());
        await AuditInBothLanguagesAsync("/account/setup?step=database", "/account/setup?step=database");
        await AuditInBothLanguagesAsync("/account/setup?database=postgresql", "/account/setup?database=postgresql");
        await AuditInBothLanguagesAsync("/account/setup?step=usage", "/account/setup?step=usage");
        await AuditInBothLanguagesAsync("/account/setup?step=models", "/account/setup?step=models");
        await Page.GotoAsync("/account/setup?step=models");
        await ChooseSetupModelsAsync();
        await AuditInBothLanguagesAsync("/account/setup?step=administrator", "/account/setup?step=administrator");
        await AuditInBothLanguagesAsync("/account/setup?step=administrator&error=mismatch", "/account/setup?step=administrator&error=mismatch");

        await SubmitAdministratorAsync("admin", AppServer.AdminPassword);
        await Expect(Page).ToHaveURLAsync(new Regex(@"/account/recovery-codes\?setup=1$"));
        await AuditInBothLanguagesAsync("/account/recovery-codes?setup=1", "/account/recovery-codes?setup=1");
        await Page.GetByTestId("recovery-codes-saved-check").CheckAsync();
        await Page.GetByTestId("recovery-codes-continue").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/account/setup/email$"));
        await AuditInBothLanguagesAsync("/account/setup/email", "/account/setup/email");
        await AuditInBothLanguagesAsync("/account/setup/usage-statistics", "/account/setup/usage-statistics");
        AssertNoProblems();
    }
}

/// <summary>Accessibility audit of the second factor (set up, sign in with it) and of the OAuth consent page.</summary>
public sealed class AccessibilitySignInTests(AccessibilityServerFixture fixture, PlaywrightFixture playwright)
    : AccessibilityFlowTests<AccessibilityServerFixture>(fixture, playwright), IClassFixture<AccessibilityServerFixture>
{
    private const string Password = "Audit-Password-123";

    [Fact]
    public async Task The_second_factor_pages_have_no_accessibility_problems()
    {
        await CreateUserAsync("audit-factor");
        await PasswordAsync("audit-factor");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/recovery-codes"));
        await AuditInBothLanguagesAsync("/account/recovery-codes#new", "/account/recovery-codes");
        await SaveRecoveryCodesAsync();

        // The authenticator app of the profile page, with its QR code.
        await GotoAsync("/account/profile");
        var section = Page.GetByTestId("profile-security");
        await section.GetByTestId("security-add-authenticator-button").ClickAsync();
        var setup = section.GetByTestId("security-add-authenticator");
        await Expect(setup.GetByTestId("qr-code")).ToBeVisibleAsync();
        await PageAudit.CheckAsync(Page, "/account/profile#authenticator", "en", Problems);
        var key = (await setup.GetByTestId("authenticator-key").InnerTextAsync()).Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        await setup.GetByLabel("Code from the authenticator app").FillAsync(await TotpTiming.PreviousStepCodeAsync(key));
        await setup.GetByTestId("security-authenticator-confirm").ClickAsync();
        await Expect(setup).ToHaveCountAsync(0);

        await PasswordAsync("audit-factor");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/two-factor"));
        await AuditInBothLanguagesAsync("/account/two-factor", "/account/two-factor");

        // A user without a second factor while one is required: the required setup.
        await SetRequirementAsync(TwoFactorRequirement.Everyone);
        try
        {
            await CreateUserAsync("audit-required");
            await PasswordAsync("audit-required");
            await SaveRecoveryCodesAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/account/two-factor/setup"));
            await AuditInBothLanguagesAsync("/account/two-factor/setup#required", "/account/two-factor/setup");
        }
        finally
        {
            await SetRequirementAsync(TwoFactorRequirement.Optional);
        }
        AssertNoProblems();
    }

    [Fact]
    public async Task The_consent_page_has_no_accessibility_problems()
    {
        await GotoAsync("/admin/oauth-clients");
        await Page.GetByLabel("Display name").FillAsync("Audit client");
        await Page.GetByLabel("Client ID").FillAsync("audit-client");
        await Page.GetByLabel("Redirect URIs").FillAsync("http://127.0.0.1/callback");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Expect(Page.Locator("td").GetByText("audit-client", new() { Exact = true })).ToBeVisibleAsync();
        var authorize = "/connect/authorize?client_id=audit-client&response_type=code&redirect_uri=" + Uri.EscapeDataString("http://127.0.0.1:9/callback") +
                        "&scope=contextindex.read&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S256&state=a&resource=" +
                        Uri.EscapeDataString(Server.BaseUrl + "/mcp");
        await Page.GotoAsync(authorize);
        await Expect(Page).ToHaveURLAsync(new Regex("/account/consent"));
        var consent = new Uri(Page.Url).PathAndQuery;
        await AuditInBothLanguagesAsync("/account/consent#request", consent);
        AssertNoProblems();
    }

    private Task CreateUserAsync(string name) => Server.WithScopeAsync(async sp =>
        (await sp.GetRequiredService<UserService>().CreateAsync(AppServer.AdminScope, name, name, null, Password, Roles.Reader, CancellationToken.None)).Id);

    private async Task PasswordAsync(string user)
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password").FillAsync(Password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
    }

    private Task SetRequirementAsync(TwoFactorRequirement requirement) => Server.WithScopeAsync(async sp =>
    {
        var store = sp.GetRequiredService<SignInPolicyStore>();
        var policy = (await store.GetAsync()).Clone();
        policy.Requirement = requirement;
        await store.SaveAsync(policy, "e2e", null);
        return true;
    });
}
