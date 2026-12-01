// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The project's usage tab and "My usage" in the browser with the time range picker of the monitoring pages: one year read from the
/// daily request rollups, a custom range kept in the URL across a reload, a phone-width layout without sideways scrolling, Arabic
/// right to left, and the light and dark themes. With <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> the views are captured.
/// </summary>
public sealed class UsageRangeTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private const long ProjectPerDay = 1000;
    private const long McpPerDay = 50;

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    /// <summary>
    /// Daily request rollups of 400 days before yesterday: API requests of the shop project and MCP tool calls of the administrator
    /// (only daily rows, so a range read from hourly or minute buckets does not see them).
    /// </summary>
    private async Task SeedAsync()
    {
        var instance = Server.Services.GetRequiredService<MonitoringInstance>().Name;
        await Server.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            var today = Resolution.Floor(DateTimeOffset.UtcNow, Resolution.Day);
            if (await db.RequestMetrics.AnyAsync(r => r.ResolutionMinutes == Resolution.Day && r.Operation == "e2e:usage-range")) return;
            var admin = (await sp.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(AppServer.AdminUser))!.Id;
            for (var d = 2; d < 402; d++)
            {
                db.RequestMetrics.Add(Row(today.AddDays(-d), RequestChannels.Api, "e2e:usage-range", ProjectPerDay, instance, projectId: SeededServerFixture.ShopProject));
                db.RequestMetrics.Add(Row(today.AddDays(-d), RequestChannels.Mcp, "search_knowledge", McpPerDay, instance, userId: admin));
            }
            await db.SaveChangesAsync();
        });
    }

    private static RequestMetric Row(DateTimeOffset day, string channel, string operation, long count, string instance, string? projectId = null, string? userId = null) => new()
    {
        ResolutionMinutes = Resolution.Day, BucketStart = day, Instance = instance, Channel = channel, Transport = "http", Operation = operation, StatusCode = 200,
        ProjectId = projectId, UserId = userId, Count = count, DurationSumMs = count * 12, DurationMaxMs = 40,
        Histogram = "0,0,0," + count.ToString(CultureInfo.InvariantCulture),
    };

    private async Task<long> TotalAsync(ILocator scope)
    {
        var text = await scope.GetByTestId("total-requests").Locator(".ci-stat-value").TextContentAsync() ?? "";
        return long.Parse(Regex.Replace(text, "[^0-9]", ""), CultureInfo.InvariantCulture);
    }

    /// <summary>Waits (bounded) until the shown request total is in [<paramref name="min"/>, <paramref name="max"/>] (the view reloads after a range change).</summary>
    private async Task WaitForTotalAsync(ILocator scope, long min, long max)
    {
        long total = -1;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (await scope.GetByTestId("total-requests").CountAsync() > 0 && (total = await TotalAsync(scope)) >= min && total <= max) return;
            await Page.WaitForTimeoutAsync(200);
        }
        Assert.Fail($"The request total is {total}, expected {min}–{max}.");
    }

    private ILocator Presets => Page.GetByTestId("time-range-presets");

    private async Task AssertNoSidewaysScrollAsync(string what)
    {
        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"{what} scrolls horizontally by {overflow}px");
    }

    private async Task ShootAsync(string name)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, name + ".png"), FullPage = true });
    }

    /// <summary>Switches the theme and checks that the picker follows it (the light theme also for a dark request without the Dark Mode plugin).</summary>
    private async Task AssertThemesAsync(string name)
    {
        var colors = new Dictionary<string, string>();
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", Themes.Effective(theme));
            await Page.WaitForTimeoutAsync(300);
            colors[theme] = await Presets.EvaluateAsync<string>("e => getComputedStyle(e).color + ' / ' + getComputedStyle(document.body).backgroundColor");
            await ShootAsync($"{name}-{theme}");
        }
        // Without the Dark Mode plugin a dark request shows the light theme: the same colours, the text still distinct from the page.
        Assert.Equal(colors["light"], colors["dark"]);
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
    }

    [Fact]
    public async Task The_project_usage_tab_shows_a_year_from_daily_rollups_and_a_custom_range_survives_a_reload()
    {
        await SeedAsync();
        await Page.SetViewportSizeAsync(1600, 1000);
        await GotoAsync("/projects/shop/statistics?tab=usage");
        await WaitForInteractiveAsync();
        var usage = Page.GetByTestId("project-usage");
        await Expect(usage.GetByTestId("request-analytics")).ToBeVisibleAsync();
        await Expect(Presets.GetByRole(AriaRole.Radio, new() { Name = "24 h" })).ToHaveAttributeAsync("aria-checked", "true");
        Assert.True(await TotalAsync(usage) < ProjectPerDay, "the seeded daily rows are not part of the last 24 h");

        await Presets.GetByRole(AriaRole.Radio, new() { Name = "1 year" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("tab=usage.*range=1y|range=1y.*tab=usage"));
        await Expect(usage).ToContainTextAsync("One point per day.");
        await WaitForTotalAsync(usage, 362 * ProjectPerDay, 366 * ProjectPerDay + 10_000);

        // A custom range of 100 days ending 10 days ago (entered in the server's time zone, kept in the URL).
        await Presets.GetByRole(AriaRole.Radio, new() { Name = "Custom" }).ClickAsync();
        var now = DateTimeOffset.UtcNow;
        await Page.GetByTestId("time-range-from").FillAsync(LocalInput(now.AddDays(-110)));
        await Page.GetByTestId("time-range-to").FillAsync(LocalInput(now.AddDays(-10)));
        await Page.GetByTestId("time-range-apply").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"range=custom&from=\d{4}-\d\d-\d\dT[\d%A:]+Z&to="));
        await Expect(Page.GetByTestId("time-range-summary")).ToBeVisibleAsync();
        await WaitForTotalAsync(usage, 98 * ProjectPerDay, 102 * ProjectPerDay);
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Presets.GetByRole(AriaRole.Radio, new() { Name = "Custom" })).ToHaveAttributeAsync("aria-checked", "true");
        await Expect(Page.GetByTestId("project-usage").GetByTestId("request-analytics")).ToBeVisibleAsync();
        Assert.InRange(await TotalAsync(Page.GetByTestId("project-usage")), 98 * ProjectPerDay, 102 * ProjectPerDay);
        await AssertThemesAsync("project-usage-custom");

        // Phone: the picker wraps (also with the custom fields open), nothing scrolls sideways.
        await Page.SetViewportSizeAsync(390, 844);
        await Page.GotoAsync("/projects/shop/statistics?tab=usage&range=1y");
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("project-usage").GetByTestId("request-analytics")).ToBeVisibleAsync();
        await AssertNoSidewaysScrollAsync("the project usage tab (390 px)");
        await Presets.GetByRole(AriaRole.Radio, new() { Name = "Custom" }).ClickAsync();
        await Expect(Page.GetByTestId("time-range-custom")).ToBeVisibleAsync();
        await AssertNoSidewaysScrollAsync("the custom range fields on the project usage tab (390 px)");
        await ShootAsync("project-usage-phone");
        await Page.SetViewportSizeAsync(1600, 1000);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task My_usage_shows_a_year_of_mcp_calls_in_arabic_right_to_left_and_on_a_phone()
    {
        await SeedAsync();
        await Page.SetViewportSizeAsync(1600, 1000);
        await GotoAsync("/account/usage");
        await WaitForInteractiveAsync();
        await Expect(Presets.GetByRole(AriaRole.Radio, new() { Name = "30 days" })).ToHaveAttributeAsync("aria-checked", "true");
        await Presets.GetByRole(AriaRole.Radio, new() { Name = "1 year" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("range=1y"));
        await Expect(Page.GetByTestId("my-usage-export")).ToHaveAttributeAsync("href", "/api/v1/chat/usage.csv?range=1y");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "MCP" }).ClickAsync();
        var mcp = Page.GetByTestId("my-mcp-usage");
        await Expect(mcp).ToBeVisibleAsync();
        var year = long.Parse(Regex.Replace(await mcp.GetByTestId("my-mcp-requests").Locator(".ci-stat-value").TextContentAsync() ?? "", "[^0-9]", ""), CultureInfo.InvariantCulture);
        Assert.InRange(year, 362 * McpPerDay, 366 * McpPerDay + 1000);
        await AssertThemesAsync("my-usage-1y");

        // The chat usage export follows a custom range.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "AI chat" }).ClickAsync();
        await Presets.GetByRole(AriaRole.Radio, new() { Name = "Custom" }).ClickAsync();
        var now = DateTimeOffset.UtcNow;
        await Page.GetByTestId("time-range-from").FillAsync(LocalInput(now.AddDays(-20)));
        await Page.GetByTestId("time-range-to").FillAsync(LocalInput(now.AddDays(-5)));
        await Page.GetByTestId("time-range-apply").ClickAsync();
        await Expect(Page.GetByTestId("my-usage-export")).ToHaveAttributeAsync("href", new Regex(@"^/api/v1/chat/usage\.csv\?from=\d{4}-\d\d-\d\dT[\d%A.]+Z&to="));
        var csv = await Page.APIRequest.GetAsync(await Page.GetByTestId("my-usage-export").GetAttributeAsync("href") ?? "");
        Assert.Equal(200, csv.Status);

        // Arabic: right to left, the presets in Arabic, and no sideways scrolling on a phone.
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Faccount%2Fusage%3Frange%3D1y");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(Presets.GetByRole(AriaRole.Radio, new() { Name = "سنة واحدة" })).ToHaveAttributeAsync("aria-checked", "true");
        await ShootAsync("my-usage-arabic");
        await Page.SetViewportSizeAsync(390, 844);
        await AssertNoSidewaysScrollAsync("Arabic My usage (390 px)");
        await Presets.GetByRole(AriaRole.Radio, new() { Name = "مخصص" }).ClickAsync();
        await Expect(Page.GetByTestId("time-range-custom")).ToBeVisibleAsync();
        await AssertNoSidewaysScrollAsync("Arabic custom range fields on My usage (390 px)");
        await ShootAsync("my-usage-arabic-phone");
        await Page.SetViewportSizeAsync(1600, 1000);
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }

    private static string LocalInput(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.Local).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
}
