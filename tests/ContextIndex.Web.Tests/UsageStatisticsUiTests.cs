// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The usage statistics UI: the setup option (pre-selected, explained, with the preview link) and the administration panel (switch,
/// receiver states, "Send now" disabled without a receiver with the reason, the real preview JSON with a copy button, delete).
/// </summary>
public sealed class UsageStatisticsUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public UsageStatisticsUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static UsageStatisticsStatus Status(bool enabled = true, string source = "configuration", bool configured = true) => new()
    {
        Enabled = enabled, EndpointConfigured = configured, EndpointHost = configured ? "usage.example.org" : null, EndpointSource = source,
        PendingBuckets = 5, SentBuckets = 24, ChainVerified = true, RetentionDays = 30, LastResult = "sent", LastBatchBuckets = 24,
        LastAttemptAt = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero), InstallationId = "00000000-0000-4000-8000-000000000001",
    };

    [Fact]
    public void The_setup_option_is_preselected_explained_and_links_the_preview()
    {
        var cut = context.Render<UsageStatisticsSetupOption>();
        var option = cut.Find("[data-testid=setup-usage-statistics-option]");
        Assert.True(option.HasAttribute("checked"));
        Assert.Equal("usageStatistics", option.GetAttribute("name"));
        Assert.Equal("true", option.GetAttribute("value"));
        Assert.Equal("/account/setup/usage-statistics", cut.Find("[data-testid=setup-usage-preview-link]").GetAttribute("href"));
        Assert.Equal("_blank", cut.Find("[data-testid=setup-usage-preview-link]").GetAttribute("target"));
        var never = cut.Find("[data-testid=usage-statistics-never]").TextContent;
        foreach (var promise in new[] { "No personal data", "no file contents", "no project or file names", "no paths", "no search queries or prompts", "no user names", "IP addresses are not stored" })
            Assert.Contains(promise, never, StringComparison.Ordinal);
        Assert.Contains("only for statistics and to improve the product", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("A client whose source code is public cannot be made fully tamper-proof", cut.Find("[data-testid=usage-statistics-honesty]").TextContent,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de", "Anonyme Nutzungsstatistik teilen", "Keine personenbezogenen Daten")]
    [InlineData("ar", "مشاركة إحصاءات استخدام مجهولة الهوية", "لا بيانات شخصية")]
    [InlineData("el", "Κοινοποίηση ανώνυμων στατιστικών χρήσης", "Κανένα προσωπικό δεδομένο")]
    public void The_setup_option_is_localized(string language, string option, string never)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<UsageStatisticsSetupOption>();
        Assert.Contains(option, cut.Markup, StringComparison.Ordinal);
        Assert.Contains(never, cut.Find("[data-testid=usage-statistics-never]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_panel_switches_shows_the_real_preview_and_sends_and_deletes()
    {
        bool? switched = null;
        var sent = 0;
        var deleted = 0;
        const string json = "{\n  \"schema\": 1,\n  \"buckets\": []\n}";
        var cut = context.Render<UsageStatisticsPanel>(p => p
            .Add(c => c.Status, Status())
            .Add(c => c.PreviewJson, json)
            .Add(c => c.EnabledChanged, (bool value) => switched = value)
            .Add(c => c.SendNow, () => sent++)
            .Add(c => c.DeleteData, () => deleted++));

        Assert.Equal("usage.example.org", cut.Find("[data-testid=usage-receiver]").TextContent.Trim());
        Assert.Equal("5", cut.Find("[data-testid=usage-pending]").TextContent.Trim());
        Assert.Contains("Sent (24 hours)", cut.Find("[data-testid=usage-last-result]").TextContent, StringComparison.Ordinal);
        Assert.Equal("true", cut.Find("[data-testid=usage-chain]").GetAttribute("data-verified"));
        // The preview is the JSON exactly, read-only, with a copy button.
        var preview = cut.Find("[data-testid=usage-preview]");
        Assert.Equal(json, preview.QuerySelector("code")!.TextContent);
        Assert.NotNull(preview.QuerySelector("button"));
        Assert.Empty(preview.QuerySelectorAll("textarea, input"));

        await cut.InvokeAsync(() => cut.Find("[data-testid=usage-send-now]").Click());
        Assert.Equal(1, sent);
        await cut.InvokeAsync(() => cut.Find("[data-testid=usage-delete]").Click());
        Assert.Equal(1, deleted);
        await cut.InvokeAsync(() => cut.Find("[data-testid=usage-enabled]").Change(false));
        Assert.False(switched);
    }

    [Theory]
    [InlineData("off", "ContextIndex:UsageStatistics:Endpoint is empty")]
    [InlineData("development-build", "Development build")]
    [InlineData("placeholder", "no receiver yet")]
    [InlineData("invalid", "not an HTTPS address")]
    public void Without_a_receiver_send_now_is_disabled_with_the_reason(string source, string reason)
    {
        var cut = context.Render<UsageStatisticsPanel>(p => p.Add(c => c.Status, Status(source: source, configured: false)).Add(c => c.PreviewJson, "{}"));
        Assert.Contains(reason, cut.Find("[data-testid=usage-receiver]").TextContent, StringComparison.Ordinal);
        Assert.True(cut.Find("[data-testid=usage-send-now]").HasAttribute("disabled"));
        Assert.Contains("needs a receiver", cut.Find("[data-testid=usage-send-now-hint]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Disabled_statistics_say_so_and_cannot_be_sent()
    {
        var cut = context.Render<UsageStatisticsPanel>(p => p.Add(c => c.Status, Status(enabled: false) with { ChainVerified = false, ChainBrokenAtSequence = 7 }));
        Assert.Contains("nothing is collected or sent", cut.Find("[data-testid=usage-disabled-note]").TextContent, StringComparison.Ordinal);
        Assert.True(cut.Find("[data-testid=usage-send-now]").HasAttribute("disabled"));
        Assert.Contains("Turn usage statistics on", cut.Find("[data-testid=usage-send-now-hint]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Broken at hour no. 7", cut.Find("[data-testid=usage-chain]").TextContent, StringComparison.Ordinal);
        Assert.False(cut.Find("[data-testid=usage-enabled]").HasAttribute("checked"));
    }

    [Fact]
    public async Task Include_feature_usage_is_a_separate_switch_that_needs_the_statistics_on()
    {
        bool? included = null;
        var since = new DateTimeOffset(2026, 11, 22, 9, 0, 0, TimeSpan.Zero);
        var cut = context.Render<UsageStatisticsPanel>(p => p
            .Add(c => c.Status, Status() with { FeatureUsage = true, FeatureUsageSince = since })
            .Add(c => c.FeatureUsageChanged, (bool value) => included = value));
        var toggle = cut.Find("[data-testid=usage-feature-usage]");
        Assert.True(toggle.HasAttribute("checked"));
        Assert.False(toggle.HasAttribute("disabled"));
        Assert.Contains("Include feature usage", cut.Markup, StringComparison.Ordinal);
        Assert.NotEqual("Not included", cut.Find("[data-testid=usage-feature-since]").TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid=usage-feature-refused]"));
        await cut.InvokeAsync(() => cut.Find("[data-testid=usage-feature-usage]").Change(false));
        Assert.False(included);

        // Statistics off: the switch shows off and cannot be changed; a receiver that refused schema 2 is explained.
        var off = context.Render<UsageStatisticsPanel>(p => p.Add(c => c.Status, Status(enabled: false) with { FeatureUsage = true }));
        Assert.True(off.Find("[data-testid=usage-feature-usage]").HasAttribute("disabled"));
        Assert.False(off.Find("[data-testid=usage-feature-usage]").HasAttribute("checked"));
        Assert.Equal("Not included", off.Find("[data-testid=usage-feature-since]").TextContent.Trim());
        var refused = context.Render<UsageStatisticsPanel>(p => p.Add(c => c.Status, Status() with { FeatureUsage = true, FeatureUsageRefusedUntil = since.AddDays(7) }));
        Assert.Contains("does not accept feature usage yet", refused.Find("[data-testid=usage-feature-refused]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_explanation_lists_the_feature_usage_and_promises_no_click_tracking()
    {
        var cut = context.Render<UsageStatisticsSetupOption>();
        var option = cut.Find("[data-testid=setup-usage-feature-usage-option]");
        Assert.True(option.HasAttribute("checked"));
        Assert.Equal("usageFeatureUsage", option.GetAttribute("name"));
        var what = cut.Find("[data-testid=usage-statistics-what-features]").TextContent;
        foreach (var part in new[] { "page", "search by mode", "local or remote model", "PDF export", "MCP tool", "CLI command", "ranges" })
            Assert.Contains(part, what, StringComparison.Ordinal);
        Assert.Contains("No click tracking", cut.Find("[data-testid=usage-statistics-never-features]").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de", "Funktionsnutzung einbeziehen", "Kein Klick-Tracking")]
    [InlineData("pt", "Incluir a utilização de funcionalidades", "Sem registo de cliques")]
    [InlineData("ar", "تضمين استخدام الميزات", "لا تتبّع للنقرات")]
    public void The_feature_usage_texts_are_localized(string language, string option, string never)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<UsageStatisticsSetupOption>();
        Assert.Contains(option, cut.Markup, StringComparison.Ordinal);
        Assert.Contains(never, cut.Find("[data-testid=usage-statistics-never-features]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_page_tracker_counts_route_templates_once_per_address_and_never_the_address()
    {
        var counters = new ContextIndex.Core.Usage.FeatureUsageCounters();
        context.Services.AddSingleton(counters);
        context.Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Server", isInteractive: true));
        var navigation = context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        var page = typeof(ContextIndex.Web.Components.Pages.Projects.ProjectDetailPage);
        navigation.NavigateTo("/projects/sentinel-secret");
        var cut = context.Render<ContextIndex.Web.Components.Layout.FeatureUsageTracker>(p =>
            p.Add(c => c.RouteData, new Microsoft.AspNetCore.Components.RouteData(page, new Dictionary<string, object?> { ["Id"] = "sentinel-secret" })));
        cut.Render(p => p.Add(c => c.RouteData, new Microsoft.AspNetCore.Components.RouteData(page, new Dictionary<string, object?> { ["Id"] = "sentinel-secret" })));
        navigation.NavigateTo("/projects/other?tab=files");
        cut.Render(p => p.Add(c => c.RouteData, new Microsoft.AspNetCore.Components.RouteData(page, new Dictionary<string, object?> { ["Id"] = "other" })));
        var counts = counters.Snapshot();
        Assert.Equal(2, counts["page:/projects/{id}"]);
        Assert.DoesNotContain(counts.Keys, k => k.Contains("sentinel", StringComparison.Ordinal) || k.Contains("other", StringComparison.Ordinal));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
