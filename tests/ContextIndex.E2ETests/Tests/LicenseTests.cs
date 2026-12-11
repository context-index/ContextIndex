// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Core.Versioning;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Web;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A Reader besides the administrator: the license page is open to every signed-in user.</summary>
public sealed class LicenseServerFixture : ServerFixture
{
    public const string Reader = "license-reader";
    public const string Password = "License-Reader-Password-1";

    protected override async Task SeedAsync(AppServer app) => await app.CreateUserAsync(Reader, Password, Roles.Reader);
}

/// <summary>
/// The license in the app: "ContextIndex &lt;version&gt; · License" in the sidebar footer (expanded sidebar and phone drawer; hidden
/// while collapsed), the License entry of the user menu and the license page (<c>/license</c>) with CISAL 1.1 and the third-party
/// notices, in light and dark, right to left in Arabic with the English text left to right, and at phone width without horizontal
/// scrolling. Screenshots are saved when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> names a folder.
/// </summary>
public sealed class LicenseTests(LicenseServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<LicenseServerFixture>(fixture, playwright), IClassFixture<LicenseServerFixture>
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    private static string Text(string key, string code = "en") => Resources.GetString(key, CultureInfo.GetCultureInfo(code))!;

    private ILocator FooterLicense => Page.Locator("#ci-sidebar").GetByTestId("instance-license");

    private async Task ScreenshotAsync(string name)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(folder, name + ".png"), FullPage = false });
    }

    /// <summary>The license page with its heading, the CISAL summary and both documents.</summary>
    private async Task ExpectLicensePageAsync(string code = "en")
    {
        await Expect(Page).ToHaveURLAsync(new Regex("/license$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = Text("LicTitle", code), Level = 1, Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("lic-heading")).ToHaveTextAsync(Text("LicSummaryTitle", code));
        var text = Page.GetByTestId("lic-text");
        await Expect(text.GetByRole(AriaRole.Heading, new() { Name = "ContextIndex Source Available License (CISAL) 1.1", Level = 3 })).ToBeVisibleAsync();
        await Expect(text).ToContainTextAsync("22. License Identifier");
        await Expect(Page.GetByTestId("lic-notices")).ToContainTextAsync("Markdig");
    }

    private Task<int> HorizontalOverflowAsync() =>
        Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");

    [Fact]
    public async Task The_sidebar_footer_shows_the_version_and_opens_the_license()
    {
        await GotoAsync("/projects");
        var line = Page.Locator("#ci-sidebar").GetByTestId("instance-product");
        await Expect(line).ToBeVisibleAsync();
        await Expect(line).ToContainTextAsync(new Regex($@"ContextIndex\s+{Regex.Escape(ProductInfo.Current.Version)}\s+License"));
        // The "·" shows only between two parts on one line: never at the start of a line, where it is clipped with the space before
        // the part; the link itself is never clipped.
        var parts = await line.EvaluateAsync<double[][]>("""
            l => { const box = l.getBoundingClientRect(); const pad = parseFloat(getComputedStyle(l).paddingLeft);
                   return [...l.querySelectorAll('.ci-instance-part')].map(p => { const r = p.getBoundingClientRect(); const a = p.querySelector('a').getBoundingClientRect();
                   const sep = parseFloat(getComputedStyle(p, '::before').width);
                   return [Math.round(r.top), r.left, a.left, box.left + pad, sep, box.left, a.right, box.right]; }); }
            """);
        foreach (var part in parts)
        {
            Assert.True(part[2] >= part[5] && part[6] <= part[7], $"The link is clipped: {string.Join(", ", part)}");
            // A part at the start of a line has its separator outside the clip (left of the line's content start).
            if (Math.Abs(part[1] + part[4] - part[3]) < 1) Assert.True(part[1] + part[4] / 2 < part[5], $"The separator of a line start shows: {string.Join(", ", part)}");
        }
        // A release version ("1.4.0"; development builds carry a long commit suffix) fits on one line with the "·" between the parts.
        var release = await line.EvaluateAsync<double[]>("""
            l => { l.querySelector('[data-testid=instance-version]').textContent = '1.4.0';
                   const [first, second] = [...l.querySelectorAll('.ci-instance-part')];
                   const sep = second.getBoundingClientRect().left; const text = first.getBoundingClientRect().right;
                   return [first.getBoundingClientRect().top, second.getBoundingClientRect().top, sep - text, l.getBoundingClientRect().left]; }
            """);
        Assert.Equal(release[0], release[1], 1.0);
        Assert.True(Math.Abs(release[2]) < 1, $"The separator does not follow the version: {string.Join(", ", release)}");
        await line.ScrollIntoViewIfNeededAsync();
        await ScreenshotAsync("license-sidebar-footer-release");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(FooterLicense).ToHaveAttributeAsync("href", "/license");
        await Expect(FooterLicense).ToHaveAttributeAsync("title", Text("LicLinkTitle"));
        // One quiet line: the link uses the footer's small muted mono text, inside the sidebar.
        var style = await FooterLicense.EvaluateAsync<string[]>("a => { const s = getComputedStyle(a); return [s.fontSize, s.fontFamily]; }");
        Assert.Equal("11px", style[0]);
        Assert.Contains("Mono", style[1], StringComparison.OrdinalIgnoreCase);
        var overflow = await Page.EvaluateAsync<int>("() => { const s = document.getElementById('ci-sidebar'); return s.scrollWidth - s.clientWidth; }");
        Assert.True(overflow <= 0, $"The sidebar scrolls horizontally by {overflow} px.");
        await line.ScrollIntoViewIfNeededAsync();
        await ScreenshotAsync("license-sidebar-footer");

        await FooterLicense.ClickAsync();
        await ExpectLicensePageAsync();
        await Expect(Page.GetByTestId("lic-english-note")).ToHaveCountAsync(0);
        await Expect(Page.Locator(".ci-breadcrumbs")).ToContainTextAsync("License");
        await ScreenshotAsync("license-page");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_user_menu_opens_the_license_page_for_a_reader()
    {
        await SwitchUserAsync(LicenseServerFixture.Reader, LicenseServerFixture.Password);
        await GotoAsync("/projects");
        await Page.GetByTestId("user-menu").ClickAsync();
        var items = Page.GetByRole(AriaRole.Menuitem);
        // AllTextContentsAsync does not wait: read the items only once the menu has rendered its License entry.
        await Expect(Page.GetByRole(AriaRole.Menuitem, new() { Name = "License", Exact = true })).ToBeVisibleAsync();
        var names = (await items.AllTextContentsAsync()).Select(n => n.Trim()).ToList();
        var license = names.IndexOf("License");
        Assert.True(license > 0, string.Join(", ", names));
        Assert.StartsWith("Release notes", names[license - 1], StringComparison.Ordinal);
        await ScreenshotAsync("license-user-menu");

        await Page.GetByRole(AriaRole.Menuitem, new() { Name = "License", Exact = true }).ClickAsync();
        await ExpectLicensePageAsync();
        await Expect(Page.GetByRole(AriaRole.Menu)).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_collapsed_sidebar_hides_the_footer_and_the_user_menu_keeps_the_entry()
    {
        await GotoAsync("/projects");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Collapse navigation" }).ClickAsync();
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-nav", "collapsed");
        await Expect(FooterLicense).ToBeHiddenAsync();
        await Page.GetByTestId("user-menu").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Menuitem, new() { Name = "License", Exact = true })).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Expand navigation" }).ClickAsync();
        await Expect(FooterLicense).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task On_a_phone_the_drawer_shows_the_license_link_and_the_page_fits()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/projects");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Open navigation" }).ClickAsync();
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-drawer", "open");
        await FooterLicense.ScrollIntoViewIfNeededAsync();
        await Expect(FooterLicense).ToBeInViewportAsync();
        var overflow = await Page.EvaluateAsync<int>("() => { const s = document.getElementById('ci-sidebar'); return s.scrollWidth - s.clientWidth; }");
        Assert.True(overflow <= 0, $"The drawer scrolls horizontally by {overflow} px.");
        await ScreenshotAsync("license-phone-drawer");

        await FooterLicense.ClickAsync();
        await ExpectLicensePageAsync();
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-drawer", "closed");
        // The wide notices tables scroll inside their own region; the page itself does not scroll sideways.
        await Page.GetByTestId("lic-notices").ScrollIntoViewIfNeededAsync();
        Assert.True(await HorizontalOverflowAsync() <= 0, $"The license page scrolls horizontally by {await HorizontalOverflowAsync()} px at 390 px.");
        await ScreenshotAsync("license-page-phone");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task In_arabic_the_page_is_right_to_left_with_the_english_text_left_to_right_in_both_themes()
    {
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Flicense");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await ExpectLicensePageAsync("ar");
        await Expect(Page.GetByTestId("lic-english-note")).ToHaveTextAsync(Text("LicEnglishBinding", "ar"));
        await Expect(Page.GetByTestId("lic-text")).ToHaveAttributeAsync("dir", "ltr");
        var direction = await Page.GetByTestId("lic-text").EvaluateAsync<string>("e => getComputedStyle(e).direction");
        Assert.Equal("ltr", direction);
        // The footer line: the Arabic link, the product and version kept left to right.
        await Expect(FooterLicense).ToHaveTextAsync(Text("LicTitle", "ar"));
        await Expect(Page.Locator("#ci-sidebar .ci-instance-release")).ToHaveAttributeAsync("dir", "ltr");
        await Page.Locator("#ci-sidebar").GetByTestId("instance-product").ScrollIntoViewIfNeededAsync();
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", Themes.Effective(theme));
            // The text of the documents has its own colour on the card in both themes (not the page background's).
            var colours = await Page.GetByTestId("lic-text").EvaluateAsync<string[]>(
                "e => [getComputedStyle(e).color, getComputedStyle(document.body).backgroundColor]");
            Assert.NotEqual(colours[1], colours[0]);
            await ScreenshotAsync($"license-page-ar-{theme}");
        }
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await AssertHealthyAsync();
    }
}
