// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary>
/// "Plugin meters in this report" below the preview on Administration → Usage statistics (plugin API 1.6 usage channel): the plugin meters of the
/// previewed feature section as a table (first-party plugins by name, the third-party totals without names), the empty and the "feature usage not
/// included" states, the stable UI id, and the right-to-left rendering (Arabic) with the keys kept left-to-right.
/// </summary>
public sealed class UsagePluginMetersUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    private const string WithMeters = """
        {"schema":2,"features":{"from":"2026-11-27T00:00:00Z","to":"2026-11-28T00:00:00Z","counts":{
          "feature:plugin.gpu-top-bar.mode.selected":3,"feature:plugin.third-party.count":1250,"feature:plugin-usage.dropped.undeclared":2,
          "feature:search.hybrid":7,"page:/search":4},"settings":{}}}
        """;

    public UsagePluginMetersUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private IRenderedComponent<UsageStatisticsPanel> Render(string? preview) =>
        context.Render<UsageStatisticsPanel>(p => p
            .Add(c => c.Status, new UsageStatisticsStatus { Enabled = true, FeatureUsage = true, EndpointConfigured = true, EndpointSource = "configuration", ChainVerified = true, RetentionDays = 30 })
            .Add(c => c.PreviewJson, preview)
            .Add(c => c.SentReports, []));

    [Fact]
    public void The_plugin_meters_of_the_preview_are_listed_in_key_order_with_their_counts()
    {
        var cut = Render(WithMeters);
        var section = cut.Find("[data-ui-id='admin.usage-statistics.preview.plugin-meters']");
        Assert.Contains("Plugin meters in this report", section.TextContent, StringComparison.Ordinal);
        Assert.NotNull(cut.Find("[data-ui-id='admin.usage-statistics.preview']"));
        var keys = cut.FindAll("[data-testid=usage-plugin-meter-key]").Select(k => k.TextContent.Trim()).ToList();
        // Only plugin meters: no core feature keys and not the channel's own drop counts.
        Assert.Equal(["feature:plugin.gpu-top-bar.mode.selected", "feature:plugin.third-party.count"], keys);
        Assert.Equal(["3", "1,250"], cut.FindAll("[data-testid=usage-plugin-meter-count]").Select(c => c.TextContent.Trim()));
        Assert.Empty(cut.FindAll("[data-testid=usage-plugin-meters-empty]"));
    }

    [Fact]
    public void Without_plugin_meters_or_without_feature_usage_the_section_says_so()
    {
        var none = Render("""{"schema":2,"features":{"counts":{"feature:search.hybrid":1}}}""");
        Assert.Equal("No plugin has recorded a meter for this report yet.", none.Find("[data-testid=usage-plugin-meters-empty]").TextContent.Trim());
        Assert.Empty(none.FindAll("[data-testid=usage-plugin-meters-table]"));

        var off = Render("""{"schema":1,"buckets":[]}""");
        Assert.Equal("Plugin meters are part of the feature usage, which this report does not include.",
            off.Find("[data-testid=usage-plugin-meters-off]").TextContent.Trim());
    }

    [Fact]
    public void While_the_preview_loads_the_section_is_not_shown()
    {
        var cut = Render(null);
        Assert.Empty(cut.FindAll("[data-testid=usage-plugin-meters]"));
    }

    [Fact]
    public void Right_to_left_keeps_the_meter_keys_left_to_right()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar");
        var cut = Render(WithMeters);
        Assert.Contains("عدّادات المكوّنات في هذا التقرير", cut.Find("[data-testid=usage-plugin-meters]").TextContent, StringComparison.Ordinal);
        var key = cut.Find("[data-testid=usage-plugin-meter-key]");
        Assert.Equal("ltr", key.GetAttribute("dir"));
        Assert.Equal("feature:plugin.gpu-top-bar.mode.selected", key.TextContent.Trim());
        Assert.Contains("العدّاد", cut.Find("[data-testid=usage-plugin-meters-table]").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de", "Plugin-Zähler in diesem Bericht")]
    [InlineData("fr", "Compteurs des plugins dans ce rapport")]
    [InlineData("tr", "Bu rapordaki eklenti sayaçları")]
    public void The_section_is_localized(string language, string title)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = Render(WithMeters);
        Assert.Contains(title, cut.Find("[data-testid=usage-plugin-meters]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Unreadable_json_shows_no_meters()
    {
        Assert.Null(UsagePluginMeters.FromReportJson("{not json"));
        Assert.Null(UsagePluginMeters.FromReportJson(""));
        Assert.Empty(UsagePluginMeters.FromReportJson("""{"features":{"counts":{"feature:plugin.x":"many"}}}""")!);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
