// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>API keys (create, copy, use, revoke) and the profile page (password change).</summary>
public sealed class AccountSelfServiceTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    [Fact]
    public async Task Api_key_is_shown_once_can_be_copied_works_read_only_and_can_be_revoked()
    {
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await GotoAsync("/account/api-keys");
        await Expect(Page.GetByText("No API keys yet", new() { Exact = false }).Or(Page.Locator(".ci-table tbody tr")).First).ToBeVisibleAsync();

        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("ci-tool");
        await ToggleMultiSelectAsync("Projects", "Shop system");
        await SelectAsync("Expiry", "Never expires");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create API key" }).ClickAsync();

        // The secret is shown exactly once.
        var dialog = Dialog;
        await Expect(dialog.GetByText("API key created")).ToBeVisibleAsync();
        var secretBox = dialog.Locator(".ci-secret");
        await Expect(secretBox).ToHaveTextAsync(new Regex("^cix_\\S{20,}$"));
        var secret = (await secretBox.InnerTextAsync()).Trim();
        await CopyAndReadClipboardAsync(dialog.GetByRole(AriaRole.Button, new() { Name = "Copy key" }), text => text == secret, "the key in the clipboard");
        await ExpectSnackbarAsync("Copied to the clipboard.");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "I have stored the key" }).ClickAsync();
        await Expect(Dialog).ToHaveCountAsync(0);
        await Expect(Page.GetByText(secret)).ToHaveCountAsync(0);

        // Listed with prefix and project scope, never with the secret.
        var row = Page.Locator(".ci-table tbody tr").Filter(new() { HasText = "ci-tool" });
        await Expect(row).ToContainTextAsync("shop");
        await Expect(row).ToContainTextAsync("Active");
        await Expect(row).ToContainTextAsync("Never");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("body")).Not.ToContainTextAsync(secret);

        // The key works for read-only API calls, limited to its projects, and cannot manage anything.
        using var http = new HttpClient { BaseAddress = Server.BaseUri };
        http.DefaultRequestHeaders.Add("X-Api-Key", secret);
        var search = await http.GetAsync("/api/v1/search?q=orders&mode=keyword");
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        using (var json = JsonDocument.Parse(await search.Content.ReadAsStringAsync()))
        {
            var projects = json.RootElement.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("projectId").GetString()).Distinct().ToList();
            Assert.Equal(["shop"], projects);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/v1/manage/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/v1/admin/settings")).StatusCode);

        // Revoke (with confirmation).
        await row.GetByRole(AriaRole.Button, new() { Name = "Revoke API key ci-tool", Exact = false }).Or(row.GetByRole(AriaRole.Button)).First.ClickAsync();
        await Expect(Dialog.GetByText("Clients using it lose access immediately.", new() { Exact = false })).ToBeVisibleAsync();
        await ConfirmDialogAsync("Revoke");
        await ExpectSnackbarAsync("API key \"ci-tool\" revoked.");
        await Expect(row).ToHaveCountAsync(0);
        await Page.GetByText("Show revoked").ClickAsync();
        await Expect(row).ToContainTextAsync("Revoked");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/v1/search?q=orders")).StatusCode);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Api_key_with_the_mcp_write_scope_shows_it_and_stays_read_only_on_the_http_api()
    {
        await GotoAsync("/account/api-keys");
        await Expect(Page).ToHaveTitleAsync("API keys · ContextIndex");
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("plugin-writer");
        var mcpWrite = Page.Locator("[data-ui-id='account.api-keys.create.mcp-write']");
        await Expect(mcpWrite).Not.ToBeCheckedAsync();
        await Page.GetByText("Plugin MCP tools may change data (mcp:write)").ClickAsync();
        await Expect(mcpWrite).ToBeCheckedAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create API key" }).ClickAsync();
        var secret = (await Dialog.Locator(".ci-secret").InnerTextAsync()).Trim();
        await Dialog.GetByRole(AriaRole.Button, new() { Name = "I have stored the key" }).ClickAsync();
        // The switch is reset for the next key; the list shows the scope under the access.
        await Expect(mcpWrite).Not.ToBeCheckedAsync();
        var row = Page.Locator(".ci-table tbody tr").Filter(new() { HasText = "plugin-writer" });
        await Expect(row.GetByTestId("api-key-mcp-write-badge")).ToHaveTextAsync("mcp:write");
        await Expect(row.GetByTestId("api-key-access")).ToContainTextAsync("Read only");
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            foreach (var (culture, width) in new[] { ("en", 1200), ("ar", 1200), ("ar", 390) })
            {
                await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Faccount%2Fapi-keys");
                await Page.SetViewportSizeAsync(width, 1400);
                foreach (var theme in new[] { "light", "dark" })
                {
                    await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    await Page.WaitForTimeoutAsync(400);
                    await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, $"api-keys-mcp-write-{culture}-{width}-{theme}.png"), FullPage = true });
                }
            }
            await GotoAsync("/culture/set?culture=en&returnUrl=%2Faccount%2Fapi-keys");
        }

        // Over the HTTP API the key only reads.
        using var http = new HttpClient { BaseAddress = Server.BaseUri };
        http.DefaultRequestHeaders.Add("X-Api-Key", secret);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/v1/search?q=orders&mode=keyword")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/v1/manage/projects")).StatusCode);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Password_change_rejects_a_wrong_current_password_and_the_new_one_works_for_sign_in()
    {
        const string user = "pw-user";
        const string oldPassword = "Old-Password-12345";
        const string newPassword = "New-Password-67890";
        await Server.CreateUserAsync(user, oldPassword, Roles.Reader);
        await SwitchUserAsync(user, oldPassword);
        await GotoAsync("/account/profile");
        var account = Page.GetByRole(AriaRole.Region, new() { Name = "Account" });
        await Expect(account).ToContainTextAsync(user);
        await Expect(account).ToContainTextAsync("Reader");
        // A reader cannot change the address, so the page says who can.
        await Expect(account).ToContainTextAsync("No e-mail address");
        await Expect(account).ToContainTextAsync("An administrator can add or change it.");

        var current = Page.GetByLabel("Current password");
        var next = Page.GetByLabel("New password");
        var confirm = Page.GetByLabel("Confirm password");
        var change = Page.GetByRole(AriaRole.Button, new() { Name = "Change password" });

        await current.FillAsync("not-my-password");
        await next.FillAsync(newPassword);
        await confirm.FillAsync(newPassword + "!");
        await Expect(Page.GetByText("The passwords do not match.")).ToBeVisibleAsync();
        await Expect(change).ToBeDisabledAsync();
        await confirm.FillAsync(newPassword);
        await change.ClickAsync();
        var currentField = Page.Locator(".ci-field").Filter(new() { Has = current });
        await Expect(currentField).ToContainTextAsync("Incorrect password.");

        await current.FillAsync(oldPassword);
        await change.ClickAsync();
        await ExpectSnackbarAsync("Your password was changed.");
        await Expect(current).ToHaveValueAsync("");

        // Sign out and back in: the old password is rejected, the new one works.
        await SignOutAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/account/login"));
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password").FillAsync(oldPassword);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("Invalid user name or password.");
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password").FillAsync(newPassword);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/$"));
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Overview", Level = 1 })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}
