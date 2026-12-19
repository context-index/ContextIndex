// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Versioning;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Updates;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A server whose last update check (stored like a real one) found a newer release with hostile release notes. No network from the
/// background check: it is on by default, but the stored check is recent, so the next periodic check is a day away.
/// </summary>
public sealed class UpdatesServerFixture : ServerFixture
{
    public const string ReaderUser = "updates-reader";
    public const string ReaderPassword = "Reader-Password-456";
    public static string NewerVersion => $"{ProductInfo.Current.Semantic.Major}.{ProductInfo.Current.Semantic.Minor + 1}.0";

    protected override AppServerOptions Options => new() { Settings = new Dictionary<string, string?> { ["ContextIndex:Updates:Repository"] = "acme/contextindex" } };

    protected override async Task SeedAsync(AppServer app)
    {
        await app.CreateUserAsync(ReaderUser, ReaderPassword, Roles.Reader);
        var state = new UpdateCheckState
        {
            CheckedAt = DateTimeOffset.UtcNow.AddMinutes(-5), Success = true, Repository = "acme/contextindex",
            Releases =
            [
                new ReleaseInfo("v" + NewerVersion, NewerVersion, "ContextIndex " + NewerVersion, false, DateTimeOffset.UtcNow.AddDays(-1),
                    "https://github.com/acme/contextindex/releases/tag/v" + NewerVersion,
                    "## Added\n\n- Faster search\n\n<script>window.__pwned = true</script>\n\n[evil](javascript:window.__pwned=true)\n\n## Security\n\n- Fixed a path traversal.",
                    []),
            ],
        };
        await app.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.Settings.Add(new SettingEntry { Key = "updates.state", Value = JsonSerializer.Serialize(state, new JsonSerializerOptions(JsonSerializerDefaults.Web)) });
            await db.SaveChangesAsync();
        });
        // Evaluate once (as the background service does after start) so the navigation indicator is set.
        await app.Services.GetRequiredService<UpdateService>().GetStatusAsync(CancellationToken.None);
    }
}

/// <summary>Administration → Updates: installed build, availability, safe release notes, upgrade instructions and the navigation indicator.</summary>
public sealed class UpdatesTests(UpdatesServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<UpdatesServerFixture>(fixture, playwright), IClassFixture<UpdatesServerFixture>
{
    [Fact]
    public async Task The_navigation_marks_an_available_update_and_the_page_shows_it_safely()
    {
        await GotoAsync("/projects");
        await OpenNavSectionsAsync();
        var entry = Page.Locator("[data-testid=side-nav]").GetByRole(AriaRole.Link, new() { NameRegex = new Regex("Updates") });
        await Expect(entry).ToContainTextAsync("New");
        await Expect(Page.Locator("[data-testid=instance-version]")).ToHaveTextAsync(ProductInfo.Current.Version);

        await entry.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/admin/updates$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Updates", Level = 1 })).ToBeVisibleAsync();
        await Page.GetByTestId("update-check-now").ClickAsync();
        await Expect(Page.Locator("[data-ui-id='admin.updates.tab.available']")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Page.Locator("[data-testid=update-availability]")).ToHaveAttributeAsync("data-state", "available");
        await Expect(Page.Locator("[data-testid=update-availability]")).ToContainTextAsync($"ContextIndex {UpdatesServerFixture.NewerVersion} is available");
        // Its notes have a Security section: a warning instead of the information, and a badge on the release.
        await Expect(Page.GetByTestId("update-security")).ToContainTextAsync("security fixes");
        await Page.Locator("[data-ui-id='admin.updates.tab.history']").ClickAsync();
        await Expect(Page.GetByTestId("update-release-security")).ToHaveTextAsync("Security");
        await Page.Locator("[data-ui-id='admin.updates.tab.current']").ClickAsync();
        await Expect(Page.Locator("[data-testid=installed-version]")).ToHaveTextAsync(ProductInfo.Current.Version);
        await Page.Locator("[data-ui-id='admin.updates.tab.available']").ClickAsync();
        await Expect(Page.Locator("[data-testid=update-latest]")).ToHaveTextAsync(UpdatesServerFixture.NewerVersion);
        // A development build is marked as such.
        if (ProductInfo.Current.IsDevelopmentBuild)
            await Expect(Page.Locator("[data-testid=update-warning]").First).ToContainTextAsync("development build");

        // Release notes: Markdown rendered, scripts and javascript: links neutralized.
        await Page.Locator("[data-ui-id='admin.updates.tab.history']").ClickAsync();
        var notes = Page.Locator("[data-testid=update-release-notes-body]");
        await Expect(notes.GetByText("Faster search")).ToBeVisibleAsync();
        await Expect(notes.Locator("script")).ToHaveCountAsync(0);
        await Expect(notes.Locator("a[href^='javascript']")).ToHaveCountAsync(0);
        Assert.False(await Page.EvaluateAsync<bool>("() => window.__pwned === true"));

        // Honest upgrade path: download + manual steps (no install button), and the rollback warning.
        await Page.Locator("[data-ui-id='admin.updates.tab.available']").ClickAsync();
        var upgrade = Page.Locator("[data-testid=update-upgrade]");
        await Expect(upgrade).ToContainTextAsync("Manual installation");
        await Expect(upgrade).ToContainTextAsync("does not roll back database migrations");
        await Expect(upgrade.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("Install", RegexOptions.IgnoreCase) })).ToHaveCountAsync(0);
        // The release has no archive for this platform: no download is offered.
        await Expect(upgrade).ToContainTextAsync("no archive for this platform");

        // The periodic check is on by default on a new installation.
        await Page.Locator("[data-ui-id='admin.updates.tab.current']").ClickAsync();
        await Expect(Page.Locator("[data-testid=update-enabled] input, input[data-testid=update-enabled]").First).ToBeCheckedAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Settings_are_validated_and_saved()
    {
        await GotoAsync("/admin/updates");
        await Page.GetByLabel("Check interval").FillAsync("2");
        await Page.Locator("[data-testid=update-save]").ClickAsync();
        await ExpectSnackbarAsync("The check interval must be between 6 and 168 hours.");
        await Page.GetByLabel("Check interval").FillAsync("48");
        await SelectAsync("Channel", "Prerelease");
        await Page.Locator("[data-testid=update-save]").ClickAsync();
        await ExpectSnackbarAsync("Update settings saved.");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.GetByLabel("Check interval")).ToHaveValueAsync("48");
        await Expect(SelectedOption("Channel")).ToHaveTextAsync("Prerelease");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_update_notification_turns_update_notifications_off_and_says_how_to_turn_them_on_again()
    {
        var updates = Server.Services.GetRequiredService<UpdateService>();
        var settings = await updates.GetSettingsAsync(CancellationToken.None);
        await updates.GetStatusAsync(CancellationToken.None);
        try
        {
            await GotoAsync("/projects");
            await Page.GetByTestId("notification-bell").ClickAsync();
            var update = Page.Locator("[data-testid=notification-item][data-kind^='update.']");
            await Expect(update.First.GetByTestId("notification-update-turn-off-hint")).ToHaveTextAsync("You can turn them on again under Administration → Updates.");
            await update.First.GetByTestId("notification-update-turn-off").ClickAsync();
            await ExpectSnackbarAsync("Update notifications are off. Turn them on again under Administration → Updates.");
            await Expect(update).ToHaveCountAsync(0);
            var stored = await updates.GetSettingsAsync(CancellationToken.None);
            Assert.False(stored.Notify);
            Assert.Equal(settings.Enabled, stored.Enabled);

            // Administration → Updates shows it off, where it is turned on again.
            await GotoAsync("/admin/updates");
            await Expect(Page.GetByLabel("Notify administrators")).Not.ToBeCheckedAsync();
            await AssertHealthyAsync();
        }
        finally
        {
            await updates.SaveSettingsAsync(settings, "e2e", null, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Readers_cannot_open_the_updates_page()
    {
        await SwitchUserAsync(UpdatesServerFixture.ReaderUser, UpdatesServerFixture.ReaderPassword);
        await GotoAsync("/");
        await Expect(Page.Locator("[data-testid=side-nav]").GetByText("Updates")).ToHaveCountAsync(0);
        await Page.GotoAsync("/admin/updates");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/denied"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_page_fits_a_phone_screen_in_dark_mode()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await GotoAsync("/admin/updates");
        await Page.Locator("[data-ui-id='admin.updates.tab.history']").ClickAsync();
        await Expect(Page.Locator("[data-testid=update-release]").First).ToBeVisibleAsync();
        var overflow = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");
        Assert.False(overflow, "The updates page scrolls horizontally on a 390 px wide screen.");
        await AssertHealthyAsync();
    }
}
