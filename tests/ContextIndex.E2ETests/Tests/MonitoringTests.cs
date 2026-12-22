// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Observability UI: resource indicator → system monitor, operations dashboard, indexing run log (filters, export),
/// analytics filters and export, notifications, search quality, monitoring settings and permissions.
/// </summary>
public sealed class MonitoringTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private Task SelectMonitorTabAsync(string key) => Page.Locator($"[data-ui-id='monitoring.system.tab.{key}']").ClickAsync();

    [Fact]
    public async Task Resource_indicator_shows_live_values_and_opens_the_system_monitor()
    {
        await GotoAsync("/");
        var indicator = Page.GetByTestId("resource-indicator");
        await Expect(indicator).ToBeVisibleAsync();
        await Expect(indicator).ToContainTextAsync(new Regex(@"CPU\s+\d"));
        await Expect(indicator).ToContainTextAsync(new Regex(@"RAM\s+[\d.,]+ GB"));
        await Expect(indicator).ToHaveAttributeAsync("aria-label", new Regex("^System monitor: CPU"));

        await indicator.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/monitoring/system$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("System monitor");
        var kpis = Page.GetByTestId("resource-kpis");
        await Expect(kpis).ToContainTextAsync("CPU");
        await Expect(kpis).ToContainTextAsync("Memory");
        await Expect(kpis).ToContainTextAsync("Network");
        await SelectMonitorTabAsync("processor");
        await Expect(Page.GetByTestId("processor-facts")).ToContainTextAsync("Cores");
        await SelectMonitorTabAsync("disk");
        await Expect(Page.GetByTestId("disk-facts")).ToContainTextAsync("Database and index size");
        await SelectMonitorTabAsync("gpu");
        // GPU: either measured values or "unavailable" with the reason, never invented numbers.
        await Expect(Page.GetByTestId("gpu-facts")).ToContainTextAsync(new Regex("Utilization|Unavailable|No GPU"));
        // Whole computer vs ContextIndex vs other programs, so users see who uses the CPU.
        await SelectMonitorTabAsync("processor");
        var cpu = Page.GetByTestId("monitor-cpu");
        await Expect(cpu.GetByTestId("cpu-host")).ToContainTextAsync(new Regex(@"\d+(\.\d)? %"));
        await Expect(cpu.GetByTestId("cpu-process")).ToContainTextAsync(new Regex(@"\d+(\.\d)? %"));
        await Expect(cpu.GetByTestId("cpu-others")).ToContainTextAsync(new Regex(@"\d+(\.\d)? %"));

        // History ranges (raw samples or minute buckets for 1 h, minute buckets for 24 h, hourly rollups for 7 d).
        var range = Page.GetByTestId("time-range");
        await range.GetByRole(AriaRole.Radio, new() { Name = "1 h" }).ClickAsync();
        await Expect(Page.GetByTestId("resource-history")).ToContainTextAsync(new Regex("Raw samples|Minute averages"));
        await range.GetByRole(AriaRole.Radio, new() { Name = "24 h" }).ClickAsync();
        await Expect(Page.GetByTestId("resource-history")).ToContainTextAsync("Minute averages");
        await range.GetByRole(AriaRole.Radio, new() { Name = "7 days" }).ClickAsync();
        await Expect(Page.GetByTestId("resource-history")).ToContainTextAsync("Hourly averages");
        await Expect(Page.GetByTestId("sample-time")).ToContainTextAsync("stored history");

        // Back to live; pausing stops the updates.
        await range.GetByRole(AriaRole.Radio, new() { Name = "Live (5 min)" }).ClickAsync();
        await Expect(Page.GetByTestId("resource-history")).ToHaveCountAsync(0);
        await Page.GetByTestId("pause-live").ClickAsync();
        await Expect(Page.GetByTestId("sample-time")).ToContainTextAsync("live view paused");
        await Expect(Page.GetByTestId("pause-live")).ToHaveAttributeAsync("aria-pressed", "true");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task System_monitor_is_pushed_every_second_and_shows_devices()
    {
        await GotoAsync("/monitoring/system");
        await WaitForLoadedAsync();
        var status = Page.GetByTestId("sample-time");
        await Expect(status).ToContainTextAsync("one sample every 1 s");
        // Samples arrive without any user action (pushed by the monitor through the circuit).
        var first = await status.TextContentAsync();
        await EventuallyAsync(() => status.TextContentAsync(), text => text != first, "a newer sample");
        await SelectMonitorTabAsync("processor");
        var cpuChart = Page.GetByTestId("cpu-chart");
        // The chart moves with every sample (its summary names the time window up to the latest sample, in seconds).
        var firstSummary = await cpuChart.Locator("svg[role=img]").GetAttributeAsync("aria-label");
        await EventuallyAsync(() => cpuChart.Locator("svg[role=img]").GetAttributeAsync("aria-label"), summary => summary != firstSummary, "a newer live chart");

        // Per logical processor, volumes with the data directory, collection cost.
        await Expect(Page.GetByTestId("core-grid").Locator("li")).Not.ToHaveCountAsync(0);
        await SelectMonitorTabAsync("disk");
        await Expect(Page.GetByTestId("volume-table")).ToContainTextAsync("Data directory");
        await SelectMonitorTabAsync("processor");
        await Expect(Page.GetByTestId("collection-cost")).ToContainTextAsync(new Regex(@"ms per sample, every 1 s"));
        // Disks, network and sensors: real rows, or the reason why they are unavailable.
        await SelectMonitorTabAsync("disk");
        await Expect(Page.GetByTestId("monitor-disks")).ToContainTextAsync(new Regex("Active time|Not available|reports none"));
        await SelectMonitorTabAsync("overview");
        await Expect(Page.GetByTestId("monitor-network")).ToContainTextAsync(new Regex("Received|reports none"));
        await Expect(Page.GetByTestId("monitor-sensors")).ToContainTextAsync(new Regex("Hottest sensor|No temperature sensors"));

        // Network unit: bits (default) or bytes.
        await Page.GetByTestId("network-unit").GetByRole(AriaRole.Radio, new() { Name = "byte/s" }).ClickAsync();
        await Expect(Page.GetByTestId("network-unit").GetByRole(AriaRole.Radio, new() { Name = "byte/s" })).ToHaveAttributeAsync("aria-checked", "true");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Section_links_stay_on_the_system_monitor_scroll_to_the_section_and_focus_its_heading()
    {
        // The document base is "/": a bare "#cpu" would resolve to "/#cpu" and navigate home. Every section link keeps the page.
        await GotoAsync("/monitoring/system");
        await WaitForLoadedAsync();
        foreach (var id in new[] { "cpu", "memory", "disks", "network", "gpu", "sensors", "process" })
        {
            await SelectMonitorTabAsync("overview");
            var link = Page.GetByTestId($"section-link-{id}");
            await Expect(link).ToHaveAttributeAsync("href", new Regex($"/monitoring/system[?]tab=[a-z]+#{id}$"));
            await link.ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex($"/monitoring/system[?]tab=[a-z]+#{id}$"));
            await Expect(Page.Locator($"section#{id}")).ToBeInViewportAsync();
            await Expect(Page.Locator($"section#{id} .ci-section-title").First).ToBeFocusedAsync();
            await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("System monitor");
            await Page.EvaluateAsync("() => window.scrollTo(0, 0)");
        }

        // Keyboard: Enter on a section link (here the CPU tile's label) behaves the same.
        await SelectMonitorTabAsync("overview");
        await Page.Locator("[data-testid=resource-kpis] a.ci-stat-anchor").First.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new Regex("/monitoring/system[?]tab=processor#cpu$"));
        await Expect(Page.Locator("section#cpu .ci-section-title").First).ToBeFocusedAsync();

        // Back returns to the previous fragment of the same page.
        await Page.GoBackAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/monitoring/system[?]tab=overview$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("System monitor");

        // The skip link of the shell also stays on the page and moves the focus to the main landmark.
        await GotoAsync("/monitoring/system");
        await Page.Locator("a.ci-skip-link").FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new Regex("/monitoring/system#ci-main$"));
        await Expect(Page.Locator("#ci-main")).ToBeFocusedAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("System monitor");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task System_monitor_shows_every_gpu_and_npu_this_machine_reports()
    {
        // The machine's own devices (any vendor, or none): every device of the monitor's sample is listed, never only some of them; the
        // first two as cards, the others as compact rows that open into their card.
        await GotoAsync("/monitoring/system#gpu");
        await WaitForLoadedAsync();
        var devices = Server.Services.GetRequiredService<ContextIndex.Modules.Monitoring.SystemResources.IGpuUtilizationSource>().Current.Devices;
        if (devices.Count == 0)
        {
            await Expect(Page.GetByTestId("gpu-unavailable")).ToBeVisibleAsync();
        }
        else
        {
            await Expect(Page.Locator("[data-testid=gpu-cards] > [data-ui-id='monitoring.system.gpu.card']")).ToHaveCountAsync(Math.Min(devices.Count, 2));
            await Expect(Page.Locator("[data-ui-id='monitoring.system.gpu.row']")).ToHaveCountAsync(Math.Max(0, devices.Count - 2));
            foreach (var device in devices)
                await Expect(Page.Locator($"[data-ui-key='{device.Id}']").First).ToContainTextAsync(device.Name);
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task System_monitor_offers_tables_instead_of_charts_and_works_in_both_themes()
    {
        await GotoAsync("/monitoring/system");
        await WaitForLoadedAsync();
        await SelectMonitorTabAsync("processor");
        await Expect(Page.GetByTestId("cpu-chart").Locator("svg[role=img]")).ToHaveCountAsync(1);
        await Page.GetByTestId("view-mode").GetByRole(AriaRole.Radio, new() { Name = "Tables" }).ClickAsync();
        await Expect(Page.GetByTestId("cpu-chart").Locator("svg[role=img]")).ToHaveCountAsync(0);
        var table = Page.GetByTestId("cpu-chart").Locator(".ci-linechart-table");
        await Expect(table).ToBeVisibleAsync();
        await Expect(table.Locator("thead")).ToContainTextAsync("Whole computer");
        await Expect(table.Locator("thead")).ToContainTextAsync("ContextIndex");
        await SelectMonitorTabAsync("memory");
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", Themes.Effective(theme));
            await Expect(Page.GetByTestId("monitor-memory")).ToBeVisibleAsync();
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task System_monitor_in_arabic_is_right_to_left_and_fits_a_phone()
    {
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fmonitoring%2Fsystem");
        await WaitForInteractiveAsync();
        await WaitForLoadedAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await SelectMonitorTabAsync("processor");
        await Expect(Page.GetByTestId("monitor-cpu")).ToContainTextAsync("الحاسوب بأكمله");
        // Pushed samples keep the UI language (they are taken on the sampler thread).
        await Page.WaitForTimeoutAsync(3000);
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("مراقب النظام");
        await Expect(Page.GetByTestId("monitor-cpu")).ToContainTextAsync("الحاسوب بأكمله");
        // Numbers stay left-to-right inside the right-to-left layout.
        Assert.Equal("ltr", await Page.GetByTestId("cpu-host").Locator(".ci-num").EvaluateAsync<string>("el => getComputedStyle(el).direction"));
        await Page.SetViewportSizeAsync(390, 844);
        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"/monitoring/system (Arabic, 390 px) scrolls horizontally by {overflow}px");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Screenshots_of_the_system_monitor()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        Directory.CreateDirectory(directory!);
        foreach (var (name, width, height) in new[] { ("desktop", 1600, 1000), ("phone", 390, 844) })
        {
            await Page.SetViewportSizeAsync(width, height);
            await GotoAsync("/monitoring/system");
            await WaitForLoadedAsync();
            // Let the live window fill a little.
            await Page.WaitForTimeoutAsync(6000);
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(400);
                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"system-monitor-{name}-{theme}.png"), FullPage = true });
            }
        }
        await Page.SetViewportSizeAsync(1600, 1000);
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fmonitoring%2Fsystem");
        await WaitForInteractiveAsync();
        await Page.WaitForTimeoutAsync(3000);
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, "system-monitor-desktop-arabic.png"), FullPage = true });
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
    }

    [Fact]
    public async Task Operations_dashboard_is_linked_from_the_overview_and_shows_real_metrics()
    {
        await GotoAsync("/");
        await Page.GetByTestId("overview-operations-link").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/operations$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Operations dashboard");

        var kpis = Page.GetByTestId("operations-kpis");
        await Expect(kpis.Locator(".ci-stat").Filter(new() { HasText = "Projects" }).Locator(".ci-stat-value")).ToHaveTextAsync("2");
        await Expect(Page.GetByTestId("kpi-index-health")).ToContainTextAsync("0 failed");
        await Expect(Page.GetByTestId("panel-health")).ToContainTextAsync("Database");
        await Expect(Page.GetByTestId("panel-events")).ToContainTextAsync("shop");
        await Expect(Page.GetByTestId("panel-storage")).ToContainTextAsync("Database provider");

        // Panels link to the detail pages.
        await Page.GetByTestId("kpi-api").GetByRole(AriaRole.Link).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/monitoring/api$"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Run_log_can_be_filtered_searched_and_exported()
    {
        await GotoAsync("/indexing?project=shop");
        var row = Page.GetByTestId("runs-table").Locator("tbody tr").Filter(new() { HasText = "shop" }).First;
        await row.GetByTestId("run-log-link").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/indexing/runs/[0-9a-f-]{36}$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Indexing run · shop");
        await Expect(Page.GetByTestId("run-metrics")).ToContainTextAsync("Throughput");
        await Expect(Page.GetByTestId("phase-timings")).ToContainTextAsync("Scan");

        var log = Page.GetByTestId("run-log-table");
        await Expect(log).ToContainTextAsync("Run queued");
        await Expect(log).ToContainTextAsync("Phase scan");

        // Minimum level Information hides the Debug phase timings.
        await SelectAsync("Minimum level", "Information");
        await Expect(log.GetByText("Phase scan", new() { Exact = false })).ToHaveCountAsync(0);
        await Expect(log).ToContainTextAsync("Run started");

        // Text search.
        await SelectAsync("Minimum level", "Debug");
        await Page.GetByLabel("Search text").FillAsync("succeeded");
        await Page.GetByTestId("log-filters").GetByRole(AriaRole.Button, new() { Name = "Apply filters" }).ClickAsync();
        await Expect(Page.GetByTestId("log-total")).ToHaveTextAsync("1 entry");
        await Expect(log).ToContainTextAsync("Run Succeeded");

        // Exports carry the filters and are sanitized files.
        var csv = await Page.RunAndWaitForDownloadAsync(() => Page.GetByTestId("export-csv").ClickAsync());
        Assert.EndsWith(".csv", csv.SuggestedFilename, StringComparison.Ordinal);
        var csvText = await File.ReadAllTextAsync(await csv.PathAsync());
        Assert.StartsWith("timestamp,level,stage,component,path,line,attempts,message", csvText, StringComparison.Ordinal);
        Assert.Contains("Succeeded", csvText, StringComparison.Ordinal);
        Assert.DoesNotContain("Run queued", csvText, StringComparison.Ordinal);

        var json = await Page.RunAndWaitForDownloadAsync(() => Page.GetByTestId("export-json").ClickAsync());
        Assert.EndsWith(".json", json.SuggestedFilename, StringComparison.Ordinal);
        Assert.Contains("\"entries\"", await File.ReadAllTextAsync(await json.PathAsync()), StringComparison.Ordinal);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Run_history_can_be_filtered_by_status_and_kind()
    {
        await GotoAsync("/indexing");
        var history = Page.GetByTestId("run-history");
        await Expect(Page.GetByTestId("run-history-total")).ToContainTextAsync(new Regex(@"^\s*[2-9]\d* of [2-9]\d* matching runs"));

        await SelectAsync("Status", "Failed", history);
        await Expect(Page.GetByTestId("runs-table")).ToContainTextAsync("No indexing runs yet.");
        await Expect(Page.GetByTestId("run-history-total")).ToContainTextAsync("0 of 0");

        await SelectAsync("Status", "All statuses", history);
        await SelectAsync("Run kind", "Incremental", history);
        await Expect(Page.GetByTestId("runs-table").Locator("tbody tr").Filter(new() { HasText = "Succeeded" }).First).ToBeVisibleAsync();
        await history.GetByRole(AriaRole.Button, new() { Name = "Clear filters" }).ClickAsync();
        await Expect(SelectedOption("Run kind", history)).ToHaveTextAsync("Full and incremental");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Api_analytics_shows_requests_and_filters_and_exports_them()
    {
        await GotoAsync("/");
        // Real API traffic of this browser session (cookie authentication).
        for (var i = 0; i < 3; i++) Assert.True((await Page.APIRequest.GetAsync("/api/v1/projects")).Ok);

        await GotoAsync("/monitoring/api");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("API analytics");
        var groups = Page.GetByTestId("analytics-groups");
        await Expect(groups).ToContainTextAsync("GET /api/v1/projects");
        await Expect(Page.GetByTestId("total-requests").Locator(".ci-stat-value")).Not.ToHaveTextAsync("0");

        await SelectAsync("Group by", "Status code");
        await Expect(groups.Locator("tbody tr").First).ToContainTextAsync("200");
        await SelectAsync("Authentication method", "API key");
        await Expect(Page.GetByTestId("total-requests").Locator(".ci-stat-value")).ToHaveTextAsync("0");
        await SelectAsync("Authentication method", "Browser session");
        await Expect(Page.GetByTestId("total-requests").Locator(".ci-stat-value")).Not.ToHaveTextAsync("0");
        await Expect(Page.GetByTestId("export-requests-csv")).ToHaveAttributeAsync("href", new Regex("authMethod=cookie"));

        var download = await Page.RunAndWaitForDownloadAsync(() => Page.GetByTestId("export-requests-csv").ClickAsync());
        var text = await File.ReadAllTextAsync(await download.PathAsync());
        Assert.StartsWith("group,requests,", text, StringComparison.Ordinal);
        Assert.Contains("200,", text, StringComparison.Ordinal);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Mcp_analytics_marks_client_labels_as_untrusted_and_filters_by_transport()
    {
        await GotoAsync("/monitoring/mcp");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("MCP analytics");
        await Expect(Page.GetByTestId("mcp-sessions")).ToContainTextAsync("Active stdio sessions");
        await Expect(Page.GetByTestId("mcp-by-clientLabel")).ToContainTextAsync("self-reported (untrusted)");
        await SelectAsync("Transport", "stdio (local)");
        await Expect(Page.GetByTestId("export-mcp-csv")).ToHaveAttributeAsync("href", new Regex("transport=stdio"));
        await Expect(Page.GetByTestId("analytics-totals")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Notifications_are_listed_and_can_be_acknowledged()
    {
        await Server.WithScopeAsync(sp => sp.GetRequiredService<NotificationService>().RaiseAsync("e2e:disk", NotificationKinds.DiskLow, "warning",
            "Low disk space", "Only 4% of the data volume is free (e2e).", null, CancellationToken.None));

        await GotoAsync("/");
        var bell = Page.GetByTestId("notification-bell");
        await Expect(bell).ToHaveAttributeAsync("aria-label", new Regex(@"^Notifications \(\d+ unacknowledged\)$"));
        await bell.ClickAsync();
        var drawer = Page.GetByTestId("notification-drawer");
        await Expect(drawer).ToBeVisibleAsync();
        var item = drawer.GetByTestId("notification-item").Filter(new() { HasText = "Only 4% of the data volume is free (e2e)." });
        await Expect(item).ToContainTextAsync("Low disk space");
        await item.GetByRole(AriaRole.Button, new() { Name = "Acknowledge: Low disk space" }).ClickAsync();
        await ExpectSnackbarAsync("Notification acknowledged.");
        await Expect(item).ToContainTextAsync("Acknowledged by");
        await Expect(item.GetByRole(AriaRole.Button, new() { Name = "Acknowledge: Low disk space" })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Search_quality_reference_queries_can_be_added_evaluated_and_deleted()
    {
        await GotoAsync("/monitoring/search");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Search quality");
        await Expect(Page.GetByTestId("zero-result-queries")).ToContainTextAsync("Query text is not recorded");

        var form = Page.GetByTestId("reference-form");
        await form.GetByLabel("Query").FillAsync("usp_CloseOrder");
        await form.GetByLabel("Expected document path").FillAsync("database/schema.sql");
        await SelectAsync("Project", "shop", form);
        await SelectAsync("Mode", "Keyword", form);
        await form.GetByRole(AriaRole.Button, new() { Name = "Add reference query" }).ClickAsync();
        await ExpectSnackbarAsync("Reference query added.");
        var table = Page.GetByTestId("reference-table");
        await Expect(table).ToContainTextAsync("database/schema.sql");

        await Page.GetByTestId("evaluate-references").ClickAsync();
        await ExpectSnackbarAsync("Reference queries evaluated.");
        await Expect(Page.GetByTestId("evaluation-summary")).ToContainTextAsync("Hit@10");
        await Expect(table.Locator("tbody tr").First).ToContainTextAsync(new Regex(@"#\d+|not in top 10"));

        await table.GetByRole(AriaRole.Button, new() { Name = "Delete reference query usp_CloseOrder" }).ClickAsync();
        await ConfirmDialogAsync("Delete");
        await ExpectSnackbarAsync("Reference query deleted.");
        await Expect(table).ToContainTextAsync("No reference queries yet");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Monitoring_settings_are_validated_saved_and_retention_runs()
    {
        await GotoAsync("/admin/monitoring");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Monitoring settings");
        var stale = Page.GetByLabel("Index is stale after");
        await stale.FillAsync("0");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        // The message is shown at the field (which receives the focus) and listed in the summary with a link to it.
        await Expect(stale).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(stale).ToHaveAccessibleDescriptionAsync(new System.Text.RegularExpressions.Regex(@"Enter a value between 1 and 87600\."));
        await Expect(stale).ToBeFocusedAsync();
        await Expect(Page.GetByTestId("validation-summary").GetByTestId("validation-link")).ToContainTextAsync("Enter a value between 1 and 87600.");

        await stale.FillAsync("48");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Monitoring settings saved.");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.GetByLabel("Index is stale after")).ToHaveValueAsync("48");

        await Expect(Page.GetByTestId("budget-table")).ToContainTextAsync("Concurrent indexing runs");
        await Expect(Page.GetByTestId("diagnostics-package")).ToHaveAttributeAsync("href", "/api/v1/admin/monitoring/diagnostics-package");

        await Page.GetByTestId("run-retention").ClickAsync();
        await ConfirmDialogAsync("Run retention now");
        await ExpectSnackbarAsync("Retention applied.");
        await Expect(Page.GetByTestId("retention-result")).ToContainTextAsync("Removed");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Project_statistics_show_indexing_quality_and_usage()
    {
        await GotoAsync("/projects/shop");
        await Page.GetByRole(AriaRole.Link, new() { Name = "Statistics & quality" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects/shop/statistics$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("Shop system: statistics & quality");
        await Expect(Page.GetByTestId("project-kpis")).ToContainTextAsync("Files indexed");
        await Expect(Page.GetByTestId("reindex-estimate")).ToContainTextAsync("Estimated full rebuild");
        await Page.Locator("[data-ui-id='projects.id.statistics.tab.indexing']").ClickAsync();
        await Expect(Page.GetByTestId("statistics-runs").Locator("tbody tr").First).ToContainTextAsync("Succeeded");

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Knowledge quality" }).ClickAsync();
        await Expect(Page.GetByTestId("quality-score").Locator(".ci-stat-value")).ToHaveTextAsync(new Regex(@"^\d{1,3}$"));
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Usage" }).ClickAsync();
        await Expect(Page.GetByTestId("project-usage")).ToContainTextAsync("Requests");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Reader_sees_no_administrative_monitoring()
    {
        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await GotoAsync("/");
        await Expect(Page.GetByTestId("notification-bell")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("resource-indicator")).ToHaveCountAsync(0);
        var navigation = Page.GetByTestId("side-nav");
        await OpenNavSectionsAsync();
        await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Indexing Jobs" })).ToBeVisibleAsync();
        foreach (var name in new[] { "Operations dashboard", "System monitor", "MCP analytics", "API analytics", "Search quality", "Model performance", "Monitoring settings" })
            await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = name, Exact = true })).ToHaveCountAsync(0);

        foreach (var path in new[] { "/operations", "/monitoring/system", "/monitoring/api", "/monitoring/mcp", "/monitoring/search", "/monitoring/models", "/admin/monitoring" })
        {
            await GotoAsync(path);
            await Expect(Page).ToHaveURLAsync(new Regex("/account/denied"));
        }

        // The server enforces the administrator role on the API as well.
        AllowFailedRequest("/api/v1/admin/monitoring/resource-indicator: HTTP 403");
        AllowConsoleError("403");
        var response = await Page.APIRequest.GetAsync("/api/v1/admin/monitoring/resource-indicator");
        Assert.Equal(403, response.Status);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Phone_viewport_shows_a_compact_indicator_and_monitoring_pages_fit()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/monitoring/system");
        var indicator = Page.GetByTestId("resource-indicator");
        await Expect(indicator).ToBeVisibleAsync();
        await Expect(indicator.Locator(".ci-sysind-text")).ToBeHiddenAsync();
        await Expect(Page.GetByTestId("resource-kpis")).ToBeVisibleAsync();
        foreach (var path in new[] { "/monitoring/system", "/operations", "/indexing" })
        {
            await GotoAsync(path);
            await WaitForLoadedAsync();
            var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
            if (overflow > 0)
            {
                var offenders = await Page.EvaluateAsync<string[]>("""
                    () => [...document.querySelectorAll('body *')].filter(el => el.getBoundingClientRect().right > window.innerWidth + 1)
                      .slice(-8).map(el => `${Math.round(el.getBoundingClientRect().right)}px ${el.tagName.toLowerCase()}.${[...el.classList].join('.')}`)
                    """);
                Assert.Fail($"{path} scrolls horizontally by {overflow}px: {string.Join(", ", offenders)}");
            }
        }
        await AssertHealthyAsync();
    }
}
