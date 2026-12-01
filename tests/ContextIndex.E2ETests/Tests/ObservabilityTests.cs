// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Administration → Observability and → Logs in the browser: settings with the second confirmation of a short interval, the log viewer
/// (search, details, related entries, security log and its integrity, the typed deletion). With <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> the
/// pages are captured in English and Arabic, light and dark, at 1440 and 390 pixels.
/// </summary>
public sealed class ObservabilityTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private async Task ShootAsync(string name)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var width in new[] { 1440, 390 })
        {
            await Page.SetViewportSizeAsync(width, width > 500 ? 1000 : 844);
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(300);
                await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, $"{name}-{width}-{theme}.png"), FullPage = true });
            }
        }
        await Page.SetViewportSizeAsync(1440, 1000);
        // No horizontal scrolling at phone width.
    }

    [Fact]
    public async Task Settings_page_saves_a_short_interval_only_after_a_second_confirmation_and_audits_it()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/admin/observability");
        await WaitForLoadedAsync();
        await Expect(Page.GetByTestId("obs-export-state")).ToBeVisibleAsync();
        await Expect(Page.Locator(".obs-group")).ToHaveCountAsync(ContextIndex.Core.Diagnostics.TelemetryCatalog.Groups.Count);
        await ShootAsync("observability-en");

        await Page.Locator("[data-ui-id='admin.observability.tab.export']").ClickAsync();
        var interval = Page.Locator("#obs-interval");
        await interval.FillAsync("2");
        // The warning shows while typing, before the field loses focus.
        await Expect(Page.GetByTestId("obs-interval-warning")).ToBeVisibleAsync();
        await interval.BlurAsync();
        await Page.GetByTestId("obs-save").ClickAsync();
        // The second confirmation names the interval (no raw placeholder); cancel keeps the stored value.
        await Expect(Dialog.Last).ToContainTextAsync("Export every 2 seconds?");
        await ConfirmDialogAsync("Cancel");
        Assert.Equal(10, (await Store().GetAsync()).ExportIntervalSeconds);
        await Page.GetByTestId("obs-save").ClickAsync();
        await ConfirmDialogAsync("Use the short interval");
        await ExpectSnackbarAsync("Observability settings saved and applied.");
        await EventuallyAsync(async () => (await Store().GetAsync()).ExportIntervalSeconds, v => v == 2, "the saved interval");
        using (var scope = Server.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var audit = await db.AuditEvents.AsNoTracking().Where(a => a.Action == "observability.short-interval-confirmed").ToListAsync();
            Assert.Contains(audit, a => a.Actor == AppServer.AdminUser || a.Actor.Length > 0);
        }

        await Page.Locator("[data-ui-id='admin.observability.tab.status']").ClickAsync();
        // Automatic deletion needs its own confirmation.
        await Page.Locator("#obs-app-retention").FillAsync("30");
        await Page.Locator("#obs-app-retention").BlurAsync();
        await Expect(Page.GetByTestId("obs-auto-delete-app")).ToBeVisibleAsync();
        await Page.GetByTestId("obs-save").ClickAsync();
        await ConfirmDialogAsync("Delete automatically");
        await ExpectSnackbarAsync("Observability settings saved and applied.");
        await EventuallyAsync(async () => (await Store().GetAsync()).LocalLogs.Retention.RetentionDays, v => v == 30, "the saved retention");

        // Restore the defaults for the other tests of this server.
        await Store().SaveAsync(new ObservabilitySettings(), null, "e2e", null);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Logs_page_searches_shows_details_and_the_security_log_and_guards_deletion()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        Server.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ContextIndex.E2E.Observability")
            .LogWarning("E2E log entry for the viewer {Marker}", "marker-4711");
        using (var auditScope = Server.Services.CreateScope())
            await auditScope.ServiceProvider.GetRequiredService<ContextIndex.Core.Auditing.IAuditLog>().WriteAsync(new ContextIndex.Core.Auditing.AuditEvent
            {
                Actor = "e2e-auditor", Action = "login.failed", Target = "e2e-auditor", Success = false,
            });
        await Server.Services.GetRequiredService<LogStore>().FlushAsync();
        await GotoAsync("/admin/logs");
        await Expect(Page.GetByTestId("logs-row").First).ToBeVisibleAsync();

        await Page.Locator("#logs-text").FillAsync("marker-4711");
        await Page.GetByTestId("logs-search").ClickAsync();
        await Expect(Page.GetByTestId("logs-row")).ToHaveCountAsync(1);
        await Page.GetByTestId("logs-open-entry").First.ClickAsync();
        var drawer = Page.GetByTestId("logs-entry");
        await Expect(drawer).ToContainTextAsync("ContextIndex.E2E.Observability");
        await Expect(Page.GetByTestId("logs-entry-message")).ToContainTextAsync("marker-4711");
        await Page.Keyboard.PressAsync("Escape");

        await Page.Locator("#logs-text").FillAsync("");
        await Page.GetByTestId("logs-search").ClickAsync();
        await ShootAsync("logs-en");

        // The security log holds the audit events (a failed sign-in written above); its hash chain is intact.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Security log" }).ClickAsync();
        await Expect(Page.GetByTestId("logs-row").Filter(new() { HasText = "e2e-auditor" }).First).ToBeVisibleAsync();
        await Page.GetByTestId("logs-verify").ClickAsync();
        await Expect(Page.GetByTestId("logs-chain-result")).ToContainTextAsync("intact");

        // Deletion: the button stays disabled until DELETE is typed.
        await Page.GetByTestId("logs-delete").ClickAsync();
        var confirm = Page.GetByTestId("logs-delete-confirm-button");
        await Expect(confirm).ToBeDisabledAsync();
        await Page.Locator("#logs-delete-confirm").FillAsync("delete");
        await Expect(confirm).ToBeDisabledAsync();
        await Page.Locator("#logs-delete-confirm").FillAsync("DELETE");
        await Expect(confirm).ToBeEnabledAsync();
        await Page.Keyboard.PressAsync("Escape");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Arabic_pages_are_right_to_left_and_fit_a_phone()
    {
        await GotoAsync("/culture/set?culture=ar&returnUrl=%2Fadmin%2Fobservability");
        await WaitForLoadedAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Page.Locator("[data-ui-id='admin.observability.tab.export']").ClickAsync();
        await Expect(Page.Locator(".obs-group").First).ToBeVisibleAsync();
        await ShootAsync("observability-ar");
        await Page.SetViewportSizeAsync(390, 844);
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "no horizontal scrolling at 390 px");
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/admin/logs");
        await Expect(Page.GetByTestId("logs-row").First).ToBeVisibleAsync();
        await ShootAsync("logs-ar");
        await Page.SetViewportSizeAsync(390, 844);
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "no horizontal scrolling at 390 px");
        await GotoAsync("/culture/set?culture=en&returnUrl=%2F");
    }

    private ObservabilitySettingsStore Store() => Server.Services.GetRequiredService<ObservabilitySettingsStore>();
}
