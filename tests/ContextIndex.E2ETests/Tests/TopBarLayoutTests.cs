// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The top bar stays on one line at desktop widths, also on pages with a three-level breadcrumb (the graph explorer) and in long
/// languages: the breadcrumb truncates its earlier segments with an ellipsis (the full text is the tooltip) and the search field
/// shrinks. On phones the breadcrumb is one line above the tools and the search field. The Help icon (between the theme toggle and the
/// user menu) links to the docs page of the screen in the UI language, in a new tab; the user menu links to the docs start page.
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

    private const string Docs = "https://docs.contextindex.ch/";

    /// <summary>The version folder the help links of this build open (<c>next/</c> for a development build, <c>0.9/</c> for a 0.9 release).</summary>
    private static readonly string DocsVersion = new ContextIndex.Infrastructure.Configuration.DocumentationOptions().ResolveVersion() + "/";

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    /// <summary>With <c>CONTEXTINDEX_E2E_SCREENSHOTS</c>: the top bar in light and dark (for reviews of its look).</summary>
    private async Task ShootTopBarAsync(string name)
    {
        if (Screenshots is not { } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(300);
            await Page.Locator(".ci-topbar").ScreenshotAsync(new() { Path = Path.Combine(directory, $"{name}-{theme}.png") });
        }
    }

    [Fact]
    public async Task The_help_icon_opens_the_docs_page_of_the_screen_in_a_new_tab()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await UseLanguageAsync("en");
        await OpenAsync("/admin/models");
        var help = Page.GetByTestId("help-link");
        await Expect(help).ToBeVisibleAsync();
        await Expect(help).ToHaveAttributeAsync("href", Docs + "docs/" + DocsVersion + "user-guide/models-and-embeddings");
        await Expect(help).ToHaveAttributeAsync("target", "_blank");
        await Expect(help).ToHaveAttributeAsync("rel", "noopener noreferrer");
        await Expect(help).ToHaveAttributeAsync("title", "Help: documentation for this page");
        await Expect(help).ToHaveAccessibleNameAsync("Help: documentation for this page (opens in a new tab)");
        // Between the theme toggle and the user menu, the same size as the theme toggle.
        var order = await Page.Locator(".ci-topbar-tools > *").EvaluateAllAsync<string[]>("es => es.map(e => e.dataset.testid ?? e.className)");
        Assert.Equal(Array.IndexOf(order, "theme-switch") + 1, Array.IndexOf(order, "help-link"));
        var sizes = await Page.EvaluateAsync<double[]>("""
            () => ['help-link', 'theme-toggle'].flatMap(id => { const r = document.querySelector(`[data-testid=${id}]`).getBoundingClientRect(); return [r.width, r.height]; })
            """);
        Assert.Equal(sizes[2], sizes[0], 0.5);
        Assert.Equal(sizes[3], sizes[1], 0.5);

        // Keyboard: a link in the tab order right after the theme toggle.
        await Page.GetByTestId("theme-toggle").FocusAsync();
        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal("help-link", await Page.EvaluateAsync<string?>("() => document.activeElement?.dataset.testid"));

        // The link follows the screen without a page load.
        await Page.Locator("#ci-sidebar a[href='/projects']").ClickAsync();
        await Expect(help).ToHaveAttributeAsync("href", Docs + "docs/" + DocsVersion + "user-guide/projects");

        // The user menu: the start page of the documentation.
        await Page.GetByTestId("user-menu").ClickAsync();
        var entry = Page.GetByTestId("menu-documentation");
        await Expect(entry).ToBeVisibleAsync();
        await Expect(entry).ToHaveAttributeAsync("href", Docs);
        await Expect(entry).ToHaveAttributeAsync("target", "_blank");
        await Page.Keyboard.PressAsync("Escape");

        await OpenAsync("/projects");
        await ShootTopBarAsync("topbar-help-en");
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en", "Performance report")]
    [InlineData("ar", "تقرير الأداء")]
    public async Task User_menu_opens_the_localized_performance_report_in_a_new_tab(string language, string label)
    {
        await UseLanguageAsync(language);
        await Page.GetByTestId("user-menu").ClickAsync();
        var report = Page.Locator("[data-ui-id='user-menu.performance-report']");
        await Expect(report).ToContainTextAsync(label);
        var address = $"https://performance.contextindex.ch/{language}/";
        await Page.Context.RouteAsync(address, route => route.FulfillAsync(new() { ContentType = "text/html", Body = "<title>Report</title>" }));
        var popup = await Page.RunAndWaitForPopupAsync(() => report.ClickAsync());
        await Expect(popup).ToHaveURLAsync(address);
        await popup.CloseAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", language);
    }

    [Theory]
    [InlineData("de", "/admin/users", "de/docs/administration/users-and-access", "Hilfe: Dokumentation zu dieser Seite")]
    [InlineData("ar", "/chat", "ar/docs/user-guide/ai-chat", "المساعدة: توثيق هذه الصفحة")]
    public async Task The_help_icon_opens_the_docs_in_the_ui_language(string language, string path, string page, string title)
    {
        await Page.SetViewportSizeAsync(1280, 900);
        await UseLanguageAsync(language);
        await OpenAsync(path);
        var help = Page.GetByTestId("help-link");
        await Expect(help).ToHaveAttributeAsync("href", Docs + page.Replace("/docs/", "/docs/" + DocsVersion, StringComparison.Ordinal));
        await Expect(help).ToHaveAttributeAsync("title", title);
        if (language == "ar")
        {
            // Right to left: the tools are mirrored, the help icon stays between the theme toggle and the user menu (now on its left).
            var x = await Page.EvaluateAsync<double[]>("""
                () => ['theme-toggle', 'help-link', 'user-menu'].map(id => document.querySelector(`[data-testid=${id}]`).getBoundingClientRect().left)
                """);
            Assert.True(x[0] > x[1] && x[1] > x[2], string.Join(", ", x));
        }
        await ShootTopBarAsync($"topbar-help-{language}");
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en", 320)]
    [InlineData("en", 360)]
    [InlineData("en", 430)]
    [InlineData("ar", 320)]
    [InlineData("ar", 360)]
    [InlineData("ar", 430)]
    public async Task On_a_phone_the_support_heart_and_the_other_tools_fit_on_one_row(string language, int width)
    {
        await Page.SetViewportSizeAsync(width, 800);
        await UseLanguageAsync(language);
        await OpenAsync("/projects");
        // The heart is always there (only switching the support page off hides it), also on the smallest phones.
        await Expect(Page.GetByTestId("support-heart")).ToBeVisibleAsync();
        // The widest set: an administrator with the resource indicator.
        await Expect(Page.GetByTestId("resource-indicator")).ToBeVisibleAsync();
        // Below 360 px the help icon makes room; the user menu keeps the documentation entry.
        var help = Page.GetByTestId("help-link");
        if (width < 360)
        {
            await Expect(help).ToBeHiddenAsync();
            await Page.GetByTestId("user-menu").ClickAsync();
            await Expect(Page.GetByTestId("menu-documentation")).ToBeVisibleAsync();
            await Page.Keyboard.PressAsync("Escape");
        }
        else await Expect(help).ToBeVisibleAsync();
        var fit = await Page.EvaluateAsync<double[]>("""
            () => {
                const tools = [...document.querySelectorAll('.ci-topbar-tools > *')].map(e => e.getBoundingClientRect()).filter(r => r.width > 0);
                const heart = document.querySelector('[data-testid=support-heart]').getBoundingClientRect();
                const language = document.querySelector('[data-testid=language-picker-trigger]').getBoundingClientRect();
                return [new Set(tools.map(r => Math.round(r.top))).size, Math.min(...tools.map(r => r.left)), Math.max(...tools.map(r => r.right)),
                        document.documentElement.scrollWidth, Math.min(heart.width, heart.height), Math.min(language.width, language.height)];
            }
            """);
        var where = $"{language} at {width} px: {string.Join(", ", fit)}";
        Assert.True(fit[0] == 1, "The tools wrap: " + where);
        Assert.True(fit[1] >= 0 && fit[2] <= width, "A tool is outside the window: " + where);
        Assert.True(fit[3] == width, "The page scrolls sideways: " + where);
        // Touch targets stay 40 px; the language picker shows only its flag below 420 px but keeps its name.
        Assert.True(fit[4] >= 40 && fit[5] >= 40, "A touch target is smaller than 40 px: " + where);
        await Expect(Page.GetByTestId("language-picker-trigger")).ToHaveAttributeAsync("aria-label", new System.Text.RegularExpressions.Regex(".+"));
        await ShootTopBarAsync($"topbar-phone-{width}-{language}");
        await AssertHealthyAsync();
    }

    // ------------------------------------------------------------------ the support heart and closing the popups

    [Theory]
    [InlineData("en", "Do you like ContextIndex? Support the project")]
    [InlineData("ar", "هل أعجبك ContextIndex؟ ادعم المشروع")]
    public async Task The_support_heart_sits_between_the_notifications_and_the_language_and_opens_the_support_page(string language, string name)
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await UseLanguageAsync(language);
        await OpenAsync("/projects");
        var heart = Page.GetByTestId("support-heart");
        await Expect(heart).ToBeVisibleAsync();
        await Expect(heart).ToHaveAccessibleNameAsync(name);
        await Expect(heart).ToHaveAttributeAsync("title", name);
        await Expect(heart).ToHaveAttributeAsync("href", "/support");

        // In the reading order after the notifications and before the language; on screen from the start side (the right in Arabic).
        var order = await Page.Locator(".ci-topbar-tools > *").EvaluateAllAsync<string[]>("es => es.map(e => e.dataset.testid ?? e.className)");
        var index = Array.IndexOf(order, "support-heart");
        Assert.True(index > 0 && order[index - 1].Contains("ci-bell", StringComparison.Ordinal) && order[index + 1] == "language-picker", string.Join(", ", order));
        var x = await Page.EvaluateAsync<double[]>("""
            () => ['.ci-bell', '[data-testid=support-heart]', '[data-testid=language-picker]'].map(s => document.querySelector(s).getBoundingClientRect().left)
            """);
        if (language == "ar") Assert.True(x[0] > x[1] && x[1] > x[2], string.Join(", ", x));
        else Assert.True(x[0] < x[1] && x[1] < x[2], string.Join(", ", x));
        // The same size as the theme toggle.
        var sizes = await Page.EvaluateAsync<double[]>("""
            () => ['support-heart', 'theme-toggle'].flatMap(id => { const r = document.querySelector(`[data-testid=${id}]`).getBoundingClientRect(); return [r.width, r.height]; })
            """);
        Assert.Equal(sizes[2], sizes[0], 0.5);
        Assert.Equal(sizes[3], sizes[1], 0.5);

        await heart.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/support$"));
        await Expect(Page.GetByTestId("support-page")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_user_menu_closes_on_a_click_outside_on_escape_and_after_choosing_an_entry()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await UseLanguageAsync("en");
        await OpenAsync("/projects");
        var trigger = Page.GetByTestId("user-menu");
        var menu = Page.GetByRole(AriaRole.Menu);
        var heading = Page.GetByRole(AriaRole.Heading, new() { Level = 1 });

        // A click on the page below the top bar (before, the menu's backdrop only covered the top bar).
        await trigger.ClickAsync();
        await Expect(menu).ToBeVisibleAsync();
        await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "true");
        await heading.ClickAsync();
        await Expect(menu).ToHaveCountAsync(0);
        await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");

        // A tap in the top bar outside the menu (the breadcrumbs) closes it too.
        await trigger.ClickAsync();
        await Expect(menu).ToBeVisibleAsync();
        await Page.Locator(".ci-breadcrumbs").ClickAsync();
        await Expect(menu).ToHaveCountAsync(0);

        // Escape in the menu: closed, the focus back on the button.
        await trigger.ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Menuitem).First).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(menu).ToHaveCountAsync(0);
        await Expect(trigger).ToBeFocusedAsync();

        // Escape while the focus is elsewhere on the page (a mouse user whose browser does not focus clicked buttons).
        await trigger.ClickAsync();
        await Expect(menu).ToBeVisibleAsync();
        await Page.EvaluateAsync("() => document.activeElement?.blur()");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(menu).ToHaveCountAsync(0);
        await Expect(trigger).ToBeFocusedAsync();

        // Choosing an entry: the page opens and the menu is closed.
        await trigger.ClickAsync();
        await Page.GetByRole(AriaRole.Menuitem, new() { Name = "Profile" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/account/profile$"));
        await Expect(menu).ToHaveCountAsync(0);
        await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_language_list_and_the_notifications_close_on_a_click_outside_and_on_escape()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await UseLanguageAsync("en");
        await OpenAsync("/projects");
        var picker = Page.GetByTestId("language-picker");
        var pickerTrigger = Page.GetByTestId("language-picker-trigger");
        var heading = Page.GetByRole(AriaRole.Heading, new() { Level = 1 });

        await pickerTrigger.ClickAsync();
        await Expect(picker).ToHaveAttributeAsync("open", "");
        await heading.ClickAsync();
        await Expect(picker).Not.ToHaveAttributeAsync("open", "");

        await pickerTrigger.ClickAsync();
        await Expect(picker).ToHaveAttributeAsync("open", "");
        await Page.EvaluateAsync("() => document.activeElement?.blur()");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(picker).Not.ToHaveAttributeAsync("open", "");
        await Expect(pickerTrigger).ToBeFocusedAsync();

        // Opening the user menu closes the language list (one popup at a time).
        await pickerTrigger.ClickAsync();
        await Expect(picker).ToHaveAttributeAsync("open", "");
        await Page.GetByTestId("user-menu").ClickAsync();
        await Expect(picker).Not.ToHaveAttributeAsync("open", "");
        await Expect(Page.GetByRole(AriaRole.Menu)).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");

        // The notifications sheet: a click on the scrim beside it closes it; Escape as well.
        var bell = Page.GetByTestId("notification-bell");
        var sheet = Page.GetByTestId("notification-drawer");
        await bell.ClickAsync();
        await Expect(sheet).ToBeVisibleAsync();
        await Page.Mouse.ClickAsync(200, 450);
        await Expect(sheet).Not.ToBeVisibleAsync();
        await Expect(bell).ToHaveAttributeAsync("aria-expanded", "false");
        await bell.ClickAsync();
        await Expect(sheet).ToBeVisibleAsync();
        // A click inside the sheet keeps it open.
        await sheet.Locator(".ci-drawer-title").ClickAsync();
        await Expect(sheet).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(sheet).Not.ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}
