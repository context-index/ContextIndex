// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.TokenAnalytics;
using ContextIndex.Web.Components.Shared;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The free token analytics summary (Monitoring > Token analytics and My usage > Tokens): the key figures, the tokens per day and the table
/// by channel from a summary of counts, the estimate shown only where one exists, the stable UI ids of the catalog, the right-to-left
/// rendering in Arabic, and the mapping of the range picker to whole UTC days.
/// </summary>
public sealed class TokenAnalyticsUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    private static TokenAnalyticsSummary Summary() => new()
    {
        Range = "30d", From = new DateOnly(2026, 11, 1), To = new DateOnly(2026, 11, 30), Enabled = true, RawRetentionDays = 90,
        OldestDay = new DateOnly(2026, 10, 2),
        Totals = new TokenAnalyticsTotals(1234, 56_000, 900_000, 1000, 50_000, 4321, 9000, 1200),
        ByDay = [new TokenAnalyticsDay(new DateOnly(2026, 11, 2), 600, 30_000, 500_000, 470_000), new TokenAnalyticsDay(new DateOnly(2026, 11, 3), 634, 26_000, 400_000, 380_000)],
        ByChannel =
        [
            new TokenAnalyticsChannelTotals("chat", new TokenAnalyticsTotals(34, 6000, 0, 0, 0, 40, 5000, 0)),
            new TokenAnalyticsChannelTotals("mcp", new TokenAnalyticsTotals(1200, 50_000, 900_000, 1000, 50_000, 4281, 4000, 1200)),
        ],
    };

    private IRenderedComponent<TokenUsageSummaryView> Render(string culture, TokenAnalyticsSummary? summary = null)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        return context.Render<TokenUsageSummaryView>(p => p.Add(c => c.Summary, summary ?? Summary()).Add(c => c.TestId, "t").Add(c => c.UiId, "monitoring.tokens.summary"));
    }

    [Fact]
    public void The_summary_shows_the_figures_the_days_and_the_channels_with_an_estimate_only_where_one_exists()
    {
        var cut = Render("en");
        Assert.Contains("1,234", One(cut, "[data-testid=t-calls]").TextContent, StringComparison.Ordinal);
        Assert.Contains("56,000", One(cut, "[data-testid=t-returned]").TextContent, StringComparison.Ordinal);
        Assert.Contains("1,200 of 1,234 calls are estimated", One(cut, "[data-testid=t-returned]").TextContent, StringComparison.Ordinal);
        Assert.Contains("900,000", One(cut, "[data-testid=t-naive]").TextContent, StringComparison.Ordinal);
        // Saved: the estimate minus the tokens returned of the calls that have one (900,000 - 50,000).
        Assert.Contains("850,000", One(cut, "[data-testid=t-saved]").TextContent, StringComparison.Ordinal);
        Assert.Contains("94 % of the estimate", One(cut, "[data-testid=t-saved]").TextContent, StringComparison.Ordinal);
        One(cut, "[data-testid=t-days]");

        var rows = All(cut, "[data-testid=t-channels] tbody tr");
        Assert.Equal(2, rows.Count);
        var chat = rows.Single(r => r.TextContent.Contains("AI chat", StringComparison.Ordinal));
        Assert.Equal("–", chat.Children[3].TextContent.Trim());
        var mcp = rows.Single(r => r.TextContent.Contains("MCP", StringComparison.Ordinal));
        Assert.Equal("850,000", mcp.Children[4].TextContent.Trim());
        Assert.Contains("characters / 4", One(cut, "[data-testid=t-method]").TextContent, StringComparison.Ordinal);

        // The stable ids of the feature catalog.
        One(cut, "[data-ui-id='monitoring.tokens.summary']");
        One(cut, "[data-ui-id='monitoring.tokens.summary.kpis']");
        One(cut, "[data-ui-id='monitoring.tokens.summary.per-day']");
        One(cut, "[data-ui-id='monitoring.tokens.summary.by-channel']");
    }

    [Fact]
    public void Arabic_renders_the_summary_in_arabic_with_logical_layout_only()
    {
        var cut = Render("ar");
        Assert.Contains("الاستدعاءات", One(cut, "[data-testid=t-calls]").TextContent, StringComparison.Ordinal);
        Assert.Contains("الوحدات النصية المُعادة", One(cut, "[data-testid=t-returned]").TextContent, StringComparison.Ordinal);
        Assert.Contains("حسب القناة", One(cut, "[data-testid=t-channels]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Tokens returned", cut.Markup, StringComparison.Ordinal);
        // No physical direction in the markup of the view: the shared components lay it out with logical properties (dir="rtl" mirrors it).
        Assert.DoesNotContain("text-align:left", cut.Markup.Replace(" ", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("margin-left", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("padding-right", cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de", "Auswertung der Suchqualität", "Suchvorbereitung")]
    [InlineData("ar", "تقييم جودة البحث", "تهيئة البحث")]
    public void System_channels_render_in_the_selected_language(string culture, string evaluation, string warmup)
    {
        var summary = Summary() with
        {
            ByChannel = new[] { "evaluation", "warm-up", "custom" }.Select(channel =>
                new TokenAnalyticsChannelTotals(channel, Summary().Totals)).ToList(),
        };
        var cut = Render(culture, summary);
        Assert.Equal([evaluation, warmup, "custom"], All(cut, "[data-testid=t-channels] tbody tr td:first-child")
            .Select(cell => cell.TextContent.Trim()));
    }

    [Fact]
    public void The_range_picker_maps_to_whole_utc_days()
    {
        var now = new DateTimeOffset(2026, 11, 28, 23, 30, 0, TimeSpan.FromHours(-2));
        Assert.Equal("365d", TokenAnalyticsUi.Query(new TimeRangeSelection("1y"), now).Range);
        Assert.Equal("30d", TokenAnalyticsUi.Query(new TimeRangeSelection("30d"), now).Range);
        var today = TokenAnalyticsUi.Query(new TimeRangeSelection("24h"), now);
        Assert.Equal((null, new DateOnly(2026, 11, 29), new DateOnly(2026, 11, 29)), (today.Range, today.From, today.To));
        var custom = TokenAnalyticsUi.Query(new TimeRangeSelection(TimeRangeSelection.Custom, new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 10, 31, 23, 0, 0, TimeSpan.Zero)), now);
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)), (custom.From, custom.To));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
