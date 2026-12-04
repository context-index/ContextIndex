// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server with a reader account (with an e-mail address) and the e-mail channel set up (an unreachable relay: nothing is sent).</summary>
public sealed class NotificationServerFixture : ServerFixture
{
    public const string ReaderUser = "ntf-reader";
    public const string ReaderPassword = "Reader-Password-456";

    protected override async Task SeedAsync(AppServer app)
    {
        var readerId = await app.CreateUserAsync(ReaderUser, ReaderPassword, Roles.Reader);
        await app.WithScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ContextIndex.Modules.Identity.ApplicationUser>>();
            var reader = await users.FindByIdAsync(readerId);
            reader!.Email = "reader@example.com";
            await users.UpdateAsync(reader);
            var store = sp.GetRequiredService<NotificationSettingsStore>();
            var settings = (await store.GetAsync()).Clone();
            settings.Email = new EmailChannelSettings { Enabled = true, Host = "127.0.0.1", Port = 9, Security = SmtpSecurityModes.None, FromAddress = "ci@example.com" };
            await store.SaveAsync(settings, "e2e", null);
        });
    }
}

/// <summary>
/// Notifications in the browser: an administrator configures a webhook and presses Test (the receiver gets the message), a user
/// turns on e-mail for an event type; screenshots (light/dark, Arabic, phone) when CONTEXTINDEX_E2E_SCREENSHOTS is set.
/// </summary>
public sealed class NotificationTests(NotificationServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<NotificationServerFixture>(fixture, playwright), IClassFixture<NotificationServerFixture>
{
    [Fact]
    public async Task An_administrator_configures_a_webhook_and_the_test_reaches_the_receiver()
    {
        await using var receiver = await WebhookReceiver.StartAsync();
        await GotoAsync("/admin/notifications");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Notifications", Level = 1 })).ToBeVisibleAsync();

        // The receiver is a local, plain-http service: allow internal targets and http first.
        await Page.GetByTestId("ntf-allow-internal").CheckAsync();
        await Page.GetByTestId("ntf-allow-http").CheckAsync();
        await Page.GetByTestId("ntf-save").ClickAsync();
        await ExpectSnackbarAsync("The notification settings were saved.");

        await Page.GetByTestId("ntf-webhook-add").ClickAsync();
        var dialog = Page.GetByTestId("ntf-webhook-dialog");
        await dialog.GetByTestId("ntf-hook-name").FillAsync("Ops channel");
        await dialog.GetByTestId("ntf-hook-url").FillAsync(receiver.BaseUrl + "/hooks/ops?token=e2e-secret");
        await SelectAsync("Format", "Microsoft Teams (Workflows)", dialog);
        await Expect(dialog.GetByText("Post to a channel when a webhook request is received", new() { Exact = false })).ToBeVisibleAsync();
        await dialog.GetByTestId("ntf-hook-save").ClickAsync();
        await ExpectSnackbarAsync("The webhook was saved.");

        var row = Page.GetByTestId("ntf-webhook-row").Filter(new() { HasText = "Ops channel" });
        await Expect(row).ToContainTextAsync(receiver.BaseUrl);
        // The URL token is never shown.
        await Expect(Page.Locator("body")).Not.ToContainTextAsync("e2e-secret");
        await row.GetByTestId("ntf-webhook-test").ClickAsync();
        await Expect(Page.GetByTestId("ntf-webhook-test-result")).ToHaveAttributeAsync("data-success", "true");

        var request = await EventuallyAsync(() => Task.FromResult(receiver.Requests.LastOrDefault()), r => r.Body is not null, "webhook request");
        Assert.Equal("/hooks/ops?token=e2e-secret", request.Path);
        using var json = JsonDocument.Parse(request.Body);
        Assert.Equal("message", json.RootElement.GetProperty("type").GetString());
        Assert.Equal("application/vnd.microsoft.card.adaptive", json.RootElement.GetProperty("attachments")[0].GetProperty("contentType").GetString());

        // The delivery log lists the test message as sent.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Delivery history" }).ClickAsync();
        var logRow = Page.GetByTestId("ntf-log-row").Filter(new() { HasText = "Ops channel" }).First;
        await Expect(logRow).ToContainTextAsync("Sent");
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("ntf-mandatory")]
    [InlineData("ntf-admin-only")]
    [InlineData("ntf-default-webhook")]
    public async Task A_box_of_the_event_type_matrix_shows_the_save_bar_that_saves_and_discards(string box)
    {
        await GotoAsync("/admin/notifications?tab=types");
        var cell = Page.Locator($"[data-testid=ntf-type-row][data-type='{NotificationEventTypes.CpuHigh}'] input[data-testid={box}]");
        var bar = Page.Locator("[data-ui-id='admin.notifications.event-types.save-bar']");
        var before = await cell.IsCheckedAsync();
        await Expect(bar).ToHaveCountAsync(0);

        await cell.ClickAsync();
        await Expect(bar).ToBeVisibleAsync();
        await Page.Locator("[data-ui-id='admin.notifications.event-types.save-bar.discard']").ClickAsync();
        await Expect(bar).ToHaveCountAsync(0);
        await Expect(cell).ToBeCheckedAsync(new() { Checked = before });

        await cell.ClickAsync();
        await Page.GetByTestId("ntf-save-matrix").ClickAsync();
        await Expect(bar).ToHaveCountAsync(0);
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(cell).ToBeCheckedAsync(new() { Checked = !before });
        // The server is shared: the box goes back to what it was.
        await cell.ClickAsync();
        await Page.GetByTestId("ntf-save-matrix").ClickAsync();
        await Expect(bar).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_user_turns_on_email_for_an_event_type()
    {
        await SwitchUserAsync(NotificationServerFixture.ReaderUser, NotificationServerFixture.ReaderPassword);
        await GotoAsync("/account/notifications");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "My notifications", Level = 1 })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("myntf-email")).ToContainTextAsync("reader@example.com");
        // Event types for administrators only are not offered.
        await Expect(Page.Locator("[data-testid=myntf-row][data-type='resource.cpu']")).ToHaveCountAsync(0);

        var cell = Page.Locator("[data-testid=myntf-row][data-type='index.stale'] input[data-testid=myntf-cell-email]");
        await Expect(cell).Not.ToBeCheckedAsync();
        await cell.CheckAsync();
        await Expect(Page.Locator("[data-ui-id='account.notifications.subscriptions.save-bar.changed']")).ToBeVisibleAsync();
        await Page.GetByTestId("myntf-save").ClickAsync();
        await ExpectSnackbarAsync("The notification settings were saved.");
        await Expect(Page.Locator("[data-ui-id='account.notifications.subscriptions.save-bar.changed']")).ToHaveCountAsync(0);

        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("[data-testid=myntf-row][data-type='index.stale'] input[data-testid=myntf-cell-email]")).ToBeCheckedAsync();
        var stored = await Server.WithScopeAsync(async sp => await sp.GetRequiredService<INotificationsDb>().NotificationPreferences.AsNoTracking()
            .Where(p => p.EventType == NotificationEventTypes.IndexStale && p.Channel == NotificationChannels.Email).ToListAsync());
        var preference = Assert.Single(stored);
        Assert.True(preference.Enabled);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_pages_fit_a_phone_and_work_right_to_left()
    {
        foreach (var path in new[] { "/admin/notifications", "/account/notifications" })
        {
            await Page.SetViewportSizeAsync(390, 844);
            await GotoAsync(path);
            Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), path + " scrolls horizontally at 390 px");
        }
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Faccount%2Fnotifications");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"));
        await Expect(Page.Locator("body")).Not.ToContainTextAsync("My notifications");

        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
            await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, "my-notifications-ar-phone.png"), FullPage = true });
            await Page.SetViewportSizeAsync(1440, 1000);
            await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fadmin%2Fnotifications");
            await WaitForInteractiveAsync();
            await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, "admin-notifications-ar.png"), FullPage = true });
        }
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
    }

    [Fact]
    public async Task Screenshots_in_light_and_dark_mode()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        Directory.CreateDirectory(directory!);
        await Page.SetViewportSizeAsync(1440, 1000);
        foreach (var (path, name) in new[] { ("/admin/notifications", "admin-notifications"), ("/account/notifications", "my-notifications") })
        {
            await GotoAsync(path);
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(400);
                await Page.ScreenshotAsync(new() { Path = Path.Combine(directory!, $"{name}-{theme}.png"), FullPage = true });
            }
        }
        await GotoAsync("/admin/notifications");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Rules" }).ClickAsync();
        await Page.ScreenshotAsync(new() { Path = Path.Combine(directory!, "admin-notifications-types-dark.png"), FullPage = true });
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Delivery history" }).ClickAsync();
        await Page.WaitForTimeoutAsync(500);
        await Page.ScreenshotAsync(new() { Path = Path.Combine(directory!, "admin-notifications-log-dark.png"), FullPage = true });
        await Page.SetViewportSizeAsync(390, 844);
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
        await GotoAsync("/account/notifications");
        await Page.ScreenshotAsync(new() { Path = Path.Combine(directory!, "my-notifications-phone-light.png"), FullPage = true });
        await GotoAsync("/admin/notifications");
        await Page.ScreenshotAsync(new() { Path = Path.Combine(directory!, "admin-notifications-phone-light.png"), FullPage = true });
    }
}
