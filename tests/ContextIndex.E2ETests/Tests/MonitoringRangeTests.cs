using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Long monitoring ranges in the browser: a custom range of one year on the system monitor (daily rollups, kept in the URL),
/// the retention tiers with storage estimates, and the diagnostics package as HTML and PDF. With <c>CONTEXTINDEX_E2E_SCREENSHOTS</c>
/// the views are captured in light and dark, in Arabic and on a phone.
/// </summary>
public sealed class MonitoringRangeTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private static readonly string[] Metrics =
    [
        ResourceMetrics.HostCpuPercent, ResourceMetrics.ProcessCpuPercent, ResourceMetrics.HostMemoryUsedBytes, ResourceMetrics.DiskActivePercent,
        ResourceMetrics.NetworkReceiveBytesPerSecond, ResourceMetrics.GpuUtilizationPercent,
    ];

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    /// <summary>A year of daily and 60 days of hourly rollups for this server's instance (a smooth seasonal pattern).</summary>
    private async Task SeedHistoryAsync()
    {
        var instance = Server.Services.GetRequiredService<MonitoringInstance>().Name;
        await Server.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            var now = DateTimeOffset.UtcNow;
            var today = Resolution.Floor(now, Resolution.Day);
            // Seeded once per server (the running server writes today's daily rows itself, so only older days tell).
            if (await db.MetricSamples.AnyAsync(m => m.ResolutionMinutes == Resolution.Day && m.Instance == instance && m.BucketStart < today.AddDays(-2))) return;
            foreach (var metric in Metrics)
            {
                var scale = metric switch
                {
                    ResourceMetrics.HostMemoryUsedBytes => 16e9 / 100,
                    ResourceMetrics.NetworkReceiveBytesPerSecond => 2e6 / 100,
                    _ => 1.0,
                };
                for (var d = 1; d < 400; d++)
                {
                    var average = (35 + 20 * Math.Sin(d / 58.0) + (metric == ResourceMetrics.ProcessCpuPercent ? -25 : 0)) * scale;
                    db.MetricSamples.Add(new MetricSample
                    {
                        ResolutionMinutes = Resolution.Day, BucketStart = today.AddDays(-d), Instance = instance, Metric = metric, Count = 86_400, Sum = Math.Max(1, average) * 86_400,
                        Min = Math.Max(0, average - 20 * scale), Max = average + 30 * scale, P95 = average + 18 * scale,
                    });
                }
            }
            await db.SaveChangesAsync();
        });
    }

    private static string LocalInput(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.Local).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);

    private async Task ShootAsync(string name, bool fullPage = true)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(400);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"{name}-{theme}.png"), FullPage = fullPage });
        }
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
    }

    [Fact]
    public async Task A_custom_one_year_range_on_the_system_monitor_reads_daily_rollups_and_survives_a_reload()
    {
        await SeedHistoryAsync();
        await Page.SetViewportSizeAsync(1600, 1000);
        await GotoAsync("/monitoring/system");
        await WaitForLoadedAsync();
        var presets = Page.GetByTestId("time-range-presets");
        await Expect(presets.GetByRole(AriaRole.Radio, new() { Name = "1 year" })).ToBeEnabledAsync();
        await presets.GetByRole(AriaRole.Radio, new() { Name = "Custom" }).ClickAsync();
        var now = DateTimeOffset.UtcNow;
        await Page.GetByTestId("time-range-from").FillAsync(LocalInput(now.AddDays(-365)));
        await Page.GetByTestId("time-range-to").FillAsync(LocalInput(now));
        await Page.GetByTestId("time-range-apply").ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex(@"range=custom&from=\d{4}-\d\d-\d\dT[\d%A:]+Z&to="));
        await Expect(Page.GetByTestId("resource-history")).ToContainTextAsync("Daily averages");
        await OpenTabAsync("monitoring.system", "processor");
        var cpu = Page.GetByTestId("cpu-chart");
        await Expect(cpu.GetByTestId("chart-resolution")).ToHaveTextAsync("Daily averages");
        await Expect(cpu.Locator("svg[role=img] polyline")).Not.ToHaveCountAsync(0);
        // Tooltips name the bucket's minimum, maximum and 95th percentile.
        var tooltips = await cpu.Locator("rect.ci-linechart-hit title").AllTextContentsAsync();
        Assert.Contains(tooltips, t => t.Contains("p95", StringComparison.Ordinal) && t.Contains("max", StringComparison.Ordinal));
        await Expect(Page.GetByTestId("time-range-summary")).ToBeVisibleAsync();
        await ShootAsync("monitor-1y-desktop");

        // The range is part of the URL: a reload (or a shared link) shows the same year.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("resource-history")).ToContainTextAsync("Daily averages");
        await Expect(Page.GetByTestId("time-range-presets").GetByRole(AriaRole.Radio, new() { Name = "Custom" })).ToHaveAttributeAsync("aria-checked", "true");

        // A preset replaces it; 24 h is read from minute buckets.
        await Page.GetByTestId("time-range-presets").GetByRole(AriaRole.Radio, new() { Name = "24 h" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("range=24h"));
        await Expect(Page.GetByTestId("resource-history")).ToContainTextAsync("Minute averages");

        // Phone: the picker wraps, nothing scrolls sideways.
        await Page.SetViewportSizeAsync(390, 844);
        await Page.GotoAsync("/monitoring/system?range=1y");
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("resource-history")).ToContainTextAsync("Daily averages");
        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"/monitoring/system?range=1y (390 px) scrolls horizontally by {overflow}px");
        await Page.GetByTestId("time-range-presets").GetByRole(AriaRole.Radio, new() { Name = "Custom" }).ClickAsync();
        await Expect(Page.GetByTestId("time-range-custom")).ToBeVisibleAsync();
        overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"the custom range fields (390 px) scroll horizontally by {overflow}px");
        await ShootAsync("monitor-1y-phone");
        await Page.SetViewportSizeAsync(1600, 1000);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_one_year_view_in_arabic_is_right_to_left()
    {
        await SeedHistoryAsync();
        await Page.SetViewportSizeAsync(1600, 1000);
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fmonitoring%2Fsystem%3Frange%3D1y");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await OpenTabAsync("monitoring.system", "processor");
        await Expect(Page.GetByTestId("cpu-chart").GetByTestId("chart-resolution")).ToHaveTextAsync("متوسطات يومية");
        await Expect(Page.GetByTestId("time-range-presets").GetByRole(AriaRole.Radio, new() { Name = "سنة واحدة" })).ToHaveAttributeAsync("aria-checked", "true");
        await ShootAsync("monitor-1y-arabic");
        await Page.SetViewportSizeAsync(390, 844);
        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"Arabic 1-year view (390 px) scrolls horizontally by {overflow}px");
        await ShootAsync("monitor-1y-arabic-phone");
        await GotoAsync("/admin/monitoring");
        await Expect(Page.GetByTestId("storage-estimate")).ToBeVisibleAsync();
        await ShootAsync("monitoring-settings-arabic-phone");
        await Page.SetViewportSizeAsync(1600, 1000);
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Retention_tiers_show_their_storage_cost_and_the_diagnostics_package_downloads_as_html_and_pdf()
    {
        await GotoAsync("/admin/monitoring");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Monitoring settings");
        var table = Page.GetByTestId("storage-estimate");
        await Expect(table).ToContainTextAsync("Resource history · daily rollups");
        await Expect(table).ToContainTextAsync("Audit log");
        // The estimate follows the retention while it is edited (before saving).
        var daily = Page.GetByTestId("estimate-resource.day");
        var before = await daily.TextContentAsync();
        var field = Page.Locator("#ms-day-rollup-retention-days");
        await field.FillAsync("3650");
        await field.BlurAsync();
        await Expect(daily).Not.ToHaveTextAsync(before ?? "");
        await Expect(Page.GetByTestId("retention-resource")).ToContainTextAsync("rows per day");
        await ShootAsync("monitoring-settings-desktop");

        await Page.GetByTestId("diagnostics-formats").ClickAsync();
        var htmlDownload = await Page.RunAndWaitForDownloadAsync(() => Page.GetByTestId("diagnostics-html").ClickAsync());
        Assert.EndsWith(".html", htmlDownload.SuggestedFilename, StringComparison.Ordinal);
        var htmlFile = Path.Combine(Server.Root, htmlDownload.SuggestedFilename);
        await htmlDownload.SaveAsAsync(htmlFile);
        var html = await File.ReadAllTextAsync(htmlFile);
        Assert.StartsWith("<!doctype html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ContextIndex diagnostics report", html, StringComparison.Ordinal);
        Assert.Contains("<svg", html, StringComparison.Ordinal);
        Assert.DoesNotContain(Server.DataDirectory, html, StringComparison.OrdinalIgnoreCase);

        await Page.GetByTestId("diagnostics-formats").ClickAsync();
        var pdfDownload = await Page.RunAndWaitForDownloadAsync(() => Page.GetByTestId("diagnostics-pdf").ClickAsync());
        Assert.EndsWith(".pdf", pdfDownload.SuggestedFilename, StringComparison.Ordinal);
        var pdfFile = Path.Combine(Server.Root, pdfDownload.SuggestedFilename);
        await pdfDownload.SaveAsAsync(pdfFile);
        var pdf = await File.ReadAllBytesAsync(pdfFile);
        Assert.True(pdf.Length > 2000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

        // The report opened in the browser: no requests leave the page.
        if (Screenshots is { } directory)
        {
            var report = await Context.NewPageAsync();
            var external = 0;
            report.Request += (_, request) => { if (!request.Url.StartsWith("file:", StringComparison.Ordinal)) external++; };
            await report.GotoAsync(new Uri(htmlFile).AbsoluteUri);
            await report.SetViewportSizeAsync(1200, 900);
            await report.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, "diagnostics-report-html.png"), FullPage = true });
            Assert.Equal(0, external);
            await report.CloseAsync();
        }
        await AssertHealthyAsync();
    }
}
