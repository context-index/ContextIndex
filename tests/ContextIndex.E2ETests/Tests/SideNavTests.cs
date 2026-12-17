// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Web;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The side navigation's sections (Workspace, Monitoring, AI, Developers, Administration): headings in the accent colour with a
/// divider between sections in both themes, the "API docs" entry that opens <c>/api/docs</c> in a new tab, the collapsed sidebar,
/// the phone drawer and Arabic (right to left). With <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> the sidebar is captured in each state.
/// </summary>
public sealed class SideNavTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    private static readonly string[] AdminSections = ["NavWorkspace", "Monitoring", "NavAi", "NavDevelopers", "Administration"];
    private static readonly string[] ReaderSections = ["NavWorkspace", "Monitoring", "NavDevelopers"];

    // --ci-accent-text of the dark and light themes (css/tokens.css).
    private static readonly Dictionary<string, string> AccentText = new() { ["dark"] = "rgb(94, 234, 212)", ["light"] = "rgb(10, 116, 102)" };

    private static string Text(string key, string code = "en") => Resources.GetString(key, CultureInfo.GetCultureInfo(code))!;

    private static string? Screenshots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    private ILocator Navigation => Page.GetByTestId("side-nav");
    private ILocator Headings => Navigation.Locator(".ci-sidenav-heading");

    private ILocator ApiDocsLink(string code = "en") =>
        Navigation.GetByRole(AriaRole.Link, new() { Name = $"{Text("NavApiDocs", code)} {Text("ChatOpensInNewTab", code)}", Exact = true });

    private async Task SetThemeAsync(string theme)
    {
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", Themes.Effective(theme));
    }

    /// <summary>The colour, top border and padding of every section heading and section.</summary>
    private Task<string[][]> SectionStylesAsync() => Navigation.Locator(".ci-sidenav-section").EvaluateAllAsync<string[][]>(
        "ss => ss.map(s => { const h = s.querySelector('.ci-sidenav-heading'); const sc = getComputedStyle(s); const hc = getComputedStyle(h); " +
        "return [hc.color, sc.borderTopWidth, sc.borderTopStyle, String(h.getBoundingClientRect().height)]; })");

    [Fact]
    public async Task Administrator_sees_the_five_sections_with_their_entries_in_order()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/");
        Assert.Equal(AdminSections.Select(k => Text(k)), await Headings.AllTextContentsAsync());
        await OpenNavSectionsAsync();
        var monitoring = Navigation.GetByRole(AriaRole.List, new() { Name = "Monitoring", Exact = true });
        Assert.Equal(["Indexing Jobs", "Operations dashboard", "System monitor", "MCP analytics", "AI chat analytics", "API analytics", "Token analytics", "Search quality",
            "Reports", "My usage", "My notifications"], (await monitoring.Locator(".ci-nav-label").AllTextContentsAsync()).Select(t => t.Trim()));
        var ai = Navigation.GetByRole(AriaRole.List, new() { Name = Text("NavAi"), Exact = true });
        Assert.Equal(["Models & Embeddings", "Local AI models", "Model performance"], (await ai.Locator(".ci-nav-label").AllTextContentsAsync()).Select(t => t.Trim()));
        var developers = Navigation.GetByRole(AriaRole.List, new() { Name = Text("NavDevelopers"), Exact = true });
        Assert.Equal(["Integrations & MCP", "API docs", "API Access", "OAuth clients"],
            (await developers.Locator(".ci-nav-label").AllTextContentsAsync()).Select(t => t.Trim()));
        var administration = Navigation.GetByRole(AriaRole.List, new() { Name = Text("Administration"), Exact = true });
        await Expect(administration.GetByRole(AriaRole.Link, new() { Name = Text("Plugins"), Exact = true })).ToHaveAttributeAsync("href", "/admin/plugins");
        // The breadcrumb names the new section.
        await Navigation.GetByRole(AriaRole.Link, new() { Name = "Local AI models", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/admin/ai-models$"));
        await Expect(Page.Locator(".ci-breadcrumbs .ci-crumb-label").First).ToHaveTextAsync(Text("NavAi"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Reader_sees_no_section_with_administrator_entries_only()
    {
        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/");
        Assert.Equal(ReaderSections.Select(k => Text(k)), await Headings.AllTextContentsAsync());
        await Expect(Navigation.GetByText(Text("NavAi"), new() { Exact = true })).ToHaveCountAsync(0);
        await OpenNavSectionsAsync();
        var developers = Navigation.GetByRole(AriaRole.List, new() { Name = Text("NavDevelopers"), Exact = true });
        Assert.Equal(["Integrations & MCP", "API docs", "API Access"], (await developers.Locator(".ci-nav-label").AllTextContentsAsync()).Select(t => t.Trim()));
        await Expect(ApiDocsLink()).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Api_docs_opens_in_a_new_tab_from_the_side_nav()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/projects");
        await OpenNavSectionsAsync();
        var link = ApiDocsLink();
        await Expect(link).ToHaveAttributeAsync("href", "/api/docs");
        await Expect(link).ToHaveAttributeAsync("target", "_blank");
        await Expect(link).ToHaveAttributeAsync("rel", "noopener");
        await Expect(link.Locator(".ci-nav-newtab")).ToBeVisibleAsync();

        var docs = await Page.RunAndWaitForPopupAsync(() => link.ClickAsync());
        await docs.WaitForLoadStateAsync();
        Assert.Matches(new Regex("/api/docs/?$"), new Uri(docs.Url).AbsolutePath);
        await Expect(docs.Locator(".scalar-app").First).ToBeAttachedAsync(new() { Timeout = 30_000 });
        await docs.CloseAsync();
        // The application stays where it was; no entry is marked active for the other page.
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await Expect(link).Not.ToHaveAttributeAsync("aria-current", "page");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Headings_use_the_accent_colour_with_a_divider_between_sections_in_both_themes()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/");
        foreach (var theme in new[] { "light", "dark" })
        {
            await SetThemeAsync(theme);
            await Expect(Headings.First).ToBeVisibleAsync();
            var styles = await SectionStylesAsync();
            Assert.Equal(AdminSections.Length, styles.Length);
            Assert.All(styles, s => Assert.Equal(AccentText[Themes.Effective(theme)], s[0]));
            Assert.Equal("0px", styles[0][1]);
            Assert.All(styles.Skip(1), s => Assert.Equal(("1px", "solid"), (s[1], s[2])));
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Collapsed_sidebar_keeps_one_line_per_section_and_the_api_docs_link()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Collapse navigation" }).ClickAsync();
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-nav", "collapsed");
        var styles = await SectionStylesAsync();
        // The heading is the divider (a 1 px line); the section itself draws none, so there is never a double line.
        Assert.All(styles, s => Assert.Equal(("0px", "1"), (s[1], s[3])));
        var link = ApiDocsLink();
        await Expect(link).ToBeVisibleAsync();
        await Expect(link).ToHaveAttributeAsync("title", $"{Text("NavApiDocs")} {Text("ChatOpensInNewTab")}");
        await Expect(link.Locator(".ci-nav-newtab")).ToBeHiddenAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Expand navigation" }).ClickAsync();
        // Expanded again, the sections are as before: Developers is closed.
        await Expect(link).ToHaveCountAsync(0);
        await OpenNavSectionsAsync();
        await Expect(link.Locator(".ci-nav-newtab")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Phone_drawer_shows_the_sections_and_the_api_docs_link()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Open navigation" }).ClickAsync();
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-drawer", "open");
        var developers = Navigation.GetByText(Text("NavDevelopers"), new() { Exact = true });
        await developers.ScrollIntoViewIfNeededAsync();
        await Expect(developers).ToBeInViewportAsync();
        var styles = await SectionStylesAsync();
        Assert.All(styles.Skip(1), s => Assert.Equal("1px", s[1]));
        await OpenNavSectionsAsync();
        var link = ApiDocsLink();
        await link.ScrollIntoViewIfNeededAsync();
        await Expect(link).ToBeInViewportAsync();
        await Expect(link.Locator(".ci-nav-newtab")).ToBeVisibleAsync();
        var overflow = await Page.EvaluateAsync<int>("() => { const s = document.getElementById('ci-sidebar'); return s.scrollWidth - s.clientWidth; }");
        Assert.True(overflow <= 0, $"The drawer scrolls horizontally by {overflow} px.");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Arabic_headings_and_the_api_docs_link_are_translated_and_right_aligned()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        Assert.Equal(AdminSections.Select(k => Text(k, "ar")), await Headings.AllTextContentsAsync());
        await OpenNavSectionsAsync();
        var link = ApiDocsLink("ar");
        await Expect(link).ToBeVisibleAsync();
        await Expect(link).ToHaveAttributeAsync("target", "_blank");
        // Right to left: the heading starts at the right edge of the sidebar, the new-tab mark sits at the link's left end.
        var heading = await Headings.Nth(2).EvaluateAsync<double[]>(
            "h => { const r = h.getBoundingClientRect(); const range = document.createRange(); range.selectNodeContents(h); const t = range.getBoundingClientRect(); return [r.right, t.right, t.left, r.left]; }");
        Assert.True(heading[0] - heading[1] < 16, $"Heading text ends {heading[0] - heading[1]} px before the right edge.");
        var label = await link.Locator(".ci-nav-label").BoundingBoxAsync();
        var mark = await link.Locator(".ci-nav-newtab").BoundingBoxAsync();
        Assert.True(mark!.X + mark.Width <= label!.X + 1, "The new-tab mark is not on the left of the label.");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Sections_toggle_with_the_keyboard_and_keep_their_state_across_navigation_and_reload(string code)
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync($"/culture/set?culture={code}&returnUrl=%2F");
        // Closed, its entries are out of the accessibility tree and the tab order.
        var sections = Navigation.Locator("details.ci-sidenav-section");
        var open = Navigation.Locator("details.ci-sidenav-section[open] > summary");
        await Expect(open).ToHaveTextAsync([Text("NavWorkspace", code)]);
        await Expect(ApiDocsLink(code)).ToHaveCountAsync(0);

        var developers = Navigation.Locator("#nav-NavDevelopers");
        await developers.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(ApiDocsLink(code)).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Space");
        await Expect(ApiDocsLink(code)).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Space");
        await Expect(ApiDocsLink(code)).ToBeVisibleAsync();

        // In-app navigation: the same nodes, the target's section opens, nothing closes.
        await developers.EvaluateAsync("summary => window.previousToggle = summary");
        await Page.EvaluateAsync("Blazor.navigateTo('/admin/settings')");
        await Expect(open).ToHaveTextAsync([Text("NavWorkspace", code), Text("NavDevelopers", code), Text("Administration", code)]);
        Assert.True(await developers.EvaluateAsync<bool>("summary => summary === window.previousToggle"), "The sidebar was rebuilt.");

        // A reload restores the choice and keeps the current page's section open.
        await Navigation.Locator("#nav-NavWorkspace").ClickAsync();
        // The toggle runs on the server: wait for it (and its stored choice) before reloading.
        await Expect(open).ToHaveTextAsync([Text("NavDevelopers", code), Text("Administration", code)]);
        await GotoAsync("/admin/settings");
        await Expect(open).ToHaveTextAsync([Text("NavDevelopers", code), Text("Administration", code)]);

        // The icon rail shows every entry.
        await Page.Locator(".ci-topbar-collapse").ClickAsync();
        await Expect(open).ToHaveCountAsync(await sections.CountAsync());
        await Expect(ApiDocsLink(code)).ToBeVisibleAsync();
        await AssertHealthyAsync();
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
    }

    /// <summary>Screenshots of the sidebar (light, dark, Arabic, collapsed, phone drawer) when CONTEXTINDEX_E2E_SCREENSHOTS is set.</summary>
    [Fact]
    public async Task Side_nav_screenshots()
    {
        Assert.SkipWhen(Screenshots is null, "Set CONTEXTINDEX_E2E_SCREENSHOTS to a directory.");
        var directory = Screenshots!;
        Directory.CreateDirectory(directory);
        var sidebar = Page.Locator("#ci-sidebar");

        async Task ShootAsync(string name, bool page = false)
        {
            foreach (var theme in new[] { "light", "dark" })
            {
                await SetThemeAsync(theme);
                await Page.WaitForTimeoutAsync(300);
                var path = Path.Combine(directory, $"{name}-{theme}.png");
                if (page) await Page.ScreenshotAsync(new() { Path = path });
                else await sidebar.ScreenshotAsync(new() { Path = path });
            }
        }

        // Tall enough for the whole navigation of an administrator.
        await Page.SetViewportSizeAsync(1440, 2000);
        await GotoAsync("/");
        await ShootAsync("sidenav-en");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Collapse navigation" }).ClickAsync();
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-nav", "collapsed");
        await ShootAsync("sidenav-collapsed");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Expand navigation" }).ClickAsync();

        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await ShootAsync("sidenav-ar");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();

        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Open navigation" }).ClickAsync();
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-drawer", "open");
        await ShootAsync("sidenav-phone-top", page: true);
        await sidebar.EvaluateAsync("s => s.scrollTop = 700");
        await ShootAsync("sidenav-phone-middle", page: true);
        await AssertHealthyAsync();
    }
}
