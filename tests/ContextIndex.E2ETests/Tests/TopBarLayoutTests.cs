using System.Text.Json;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The top bar stays on one line at desktop widths, also on pages with a three-level breadcrumb (the graph explorer) and in long
/// languages: the breadcrumb truncates its earlier segments with an ellipsis (the full text is the tooltip) and the search field
/// shrinks. On phones the breadcrumb is one line above the tools and the search field.
/// </summary>
public sealed class TopBarLayoutTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private static readonly string[] Pages = ["/graph/knowledge", "/graph/files?project=shop", "/chat"];

    /// <summary>The geometry of the top bar: its height, the token height, the rows of its parts and the breadcrumb's labels.</summary>
    private Task<JsonElement> MeasureAsync() => Page.EvaluateAsync<JsonElement>("""
        () => {
            const bar = document.querySelector('.ci-topbar');
            const box = e => e.getBoundingClientRect();
            const middle = e => { const r = box(e); return r.top + r.height / 2; };
            const items = [...bar.querySelectorAll('.ci-breadcrumbs li')];
            const labels = [...bar.querySelectorAll('.ci-crumb-label')];
            const crumbs = bar.querySelector('.ci-breadcrumbs');
            const search = bar.querySelector('.ci-command-slot');
            const tools = bar.querySelector('.ci-topbar-tools');
            return {
                height: box(bar).height,
                token: parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--ci-topbar-h')),
                crumbRows: new Set(items.map(i => Math.round(box(i).top))).size,
                crumbs: items.length,
                crumbsMiddle: middle(crumbs), searchMiddle: middle(search), toolsMiddle: middle(tools),
                crumbsStart: box(crumbs).left, crumbsEnd: box(crumbs).right, searchStart: box(search).left, searchEnd: box(search).right,
                searchWidth: box(search).width,
                truncated: labels.filter(l => l.scrollWidth > l.clientWidth + 1).length,
                titlesMatch: labels.every(l => l.title === l.textContent.trim()),
                scrollWidth: document.documentElement.scrollWidth, viewport: innerWidth,
            };
        }
        """);

    private async Task UseLanguageAsync(string code)
    {
        await Page.GotoAsync($"/culture/set?culture={code}&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", code);
    }

    private async Task OpenAsync(string path)
    {
        await GotoAsync(path);
        await Expect(Page.Locator(".ci-breadcrumbs li").First).ToBeVisibleAsync();
        // The graph explorer sets its view title as the third segment after it loaded.
        if (path.StartsWith("/graph/", StringComparison.Ordinal)) await Expect(Page.Locator(".ci-breadcrumbs li")).ToHaveCountAsync(3);
        // The geometry depends on the web fonts: measured before they had loaded (slower on a loaded machine), the labels had the
        // fallback font's widths.
        await Page.EvaluateAsync("async () => { await document.fonts.ready; }");
    }

    [Theory]
    [InlineData("en", 1440)]
    [InlineData("ar", 1440)]
    [InlineData("de", 1280)]
    [InlineData("ar", 1280)]
    [InlineData("en", 1920)]
    public async Task The_top_bar_is_one_line_at_desktop_widths(string language, int width)
    {
        await Page.SetViewportSizeAsync(width, 900);
        await UseLanguageAsync(language);
        foreach (var path in Pages)
        {
            await OpenAsync(path);
            var m = await MeasureAsync();
            var where = $"{path} ({language}, {width} px): {m}";
            Assert.True(m.GetProperty("height").GetDouble() <= m.GetProperty("token").GetDouble() + 0.5, "The top bar is one line high: " + where);
            Assert.Equal(1, m.GetProperty("crumbRows").GetInt32());
            // Breadcrumb, search and tools share the row.
            Assert.True(Math.Abs(m.GetProperty("crumbsMiddle").GetDouble() - m.GetProperty("searchMiddle").GetDouble()) < 4, where);
            Assert.True(Math.Abs(m.GetProperty("toolsMiddle").GetDouble() - m.GetProperty("searchMiddle").GetDouble()) < 4, where);
            Assert.True(m.GetProperty("searchWidth").GetDouble() >= 149, "The search field keeps a usable width: " + where);
            Assert.True(m.GetProperty("titlesMatch").GetBoolean(), "Every segment has its full text as tooltip: " + where);
            Assert.Equal(m.GetProperty("viewport").GetInt32(), m.GetProperty("scrollWidth").GetInt32());
            // Right to left: the breadcrumb starts at the right, the search field follows on its left.
            if (language == "ar") Assert.True(m.GetProperty("crumbsStart").GetDouble() > m.GetProperty("searchEnd").GetDouble() - 1, where);
            else Assert.True(m.GetProperty("crumbsEnd").GetDouble() < m.GetProperty("searchStart").GetDouble() + 1, where);
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_long_breadcrumb_truncates_its_earlier_segments_with_a_tooltip()
    {
        // German at 1280 px with the full sidebar: the tightest desktop top bar.
        await Page.SetViewportSizeAsync(1280, 900);
        await UseLanguageAsync("de");
        await OpenAsync("/graph/knowledge");
        var m = await MeasureAsync();
        Assert.True(m.GetProperty("truncated").GetInt32() >= 1, m.ToString());
        var middle = Page.Locator(".ci-breadcrumbs li").Nth(1).Locator(".ci-crumb-label");
        await Expect(middle).ToHaveAttributeAsync("title", "Architektur- & Graph-Explorer");
        Assert.True(await middle.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'"));
        // The current page keeps more of its text than the truncated segments before it: compared as the share of each label's text that is
        // visible, not as pixel widths (a short current page title can be narrower than a long truncated segment, depending on the fonts).
        var kept = await Page.Locator(".ci-breadcrumbs .ci-crumb-label").EvaluateAllAsync<double[]>(
            "es => es.map(e => e.scrollWidth > e.clientWidth ? e.clientWidth / e.scrollWidth : 1)");
        var shares = string.Join(", ", kept.Select(k => k.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.All(kept[..^1].Where(k => k < 1), k => Assert.True(kept[^1] > k, "The current page keeps a larger share of its text: " + shares));
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task On_a_phone_the_breadcrumb_is_one_line(string language)
    {
        await Page.SetViewportSizeAsync(390, 844);
        await UseLanguageAsync(language);
        foreach (var path in Pages)
        {
            await OpenAsync(path);
            var m = await MeasureAsync();
            var where = $"{path} ({language}, phone): {m}";
            Assert.Equal(1, m.GetProperty("crumbRows").GetInt32());
            Assert.True(m.GetProperty("searchMiddle").GetDouble() > m.GetProperty("crumbsMiddle").GetDouble() + 20, "The search field is below: " + where);
            Assert.True(m.GetProperty("titlesMatch").GetBoolean(), where);
            Assert.Equal(390, m.GetProperty("scrollWidth").GetInt32());
        }
        await AssertHealthyAsync();
    }
}
