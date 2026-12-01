// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Brand (docs/brand/README.md): icons, manifest and the wordmark font are served (also before sign-in) with their content types,
/// the sign-in page and the sidebar show the mark and wordmark in the theme's brand colours (mark only in the collapsed sidebar,
/// unmirrored and Latin on Arabic pages), and no request leaves the server for web fonts.
/// </summary>
public sealed class BrandE2ETests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    private const string LightFrame = "rgb(14, 143, 126)";

    [Theory]
    [InlineData("/favicon.svg", "image/svg+xml")]
    [InlineData("/favicon.ico", "image/x-icon")]
    [InlineData("/favicon-16x16.png", "image/png")]
    [InlineData("/favicon-32x32.png", "image/png")]
    [InlineData("/favicon-48x48.png", "image/png")]
    [InlineData("/apple-touch-icon.png", "image/png")]
    [InlineData("/icon-192.png", "image/png")]
    [InlineData("/icon-512.png", "image/png")]
    [InlineData("/site.webmanifest", "application/manifest+json")]
    [InlineData("/fonts/space-grotesk-latin.woff2", "font/woff2")]
    public async Task Brand_assets_are_served_before_sign_in_with_their_content_types(string path, string contentType)
    {
        await SwitchUserAsync(null, null);
        var response = await Context.APIRequest.GetAsync(path, new() { MaxRedirects = 0 });
        Assert.Equal(200, response.Status);
        Assert.StartsWith(contentType, response.Headers["content-type"], StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(await response.BodyAsync());
        if (path == "/favicon.svg") Assert.Contains("#5EEAD4", await response.TextAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sign_in_page_shows_the_brand_in_both_themes_and_loads_no_remote_fonts()
    {
        await SwitchUserAsync(null, null);
        var requests = new List<string>();
        Page.Request += (_, request) => { lock (requests) requests.Add(request.Url); };

        await Page.GotoAsync("/account/login");
        var brand = Page.Locator(".ci-auth-brand [data-testid=brand-logo]");
        await Expect(brand).ToBeVisibleAsync();
        await Expect(brand).ToHaveTextAsync("ContextIndex");
        await Expect(brand.Locator(".ci-wordmark-accent")).ToHaveTextAsync("Index");
        await Expect(brand.Locator("svg.ci-brand-mark")).ToHaveAttributeAsync("aria-hidden", "true");
        await Expect(Page.Locator("link[rel=icon][type='image/svg+xml']")).ToHaveAttributeAsync("href", "favicon.svg");
        await Expect(Page.Locator("link[rel=manifest]")).ToHaveAttributeAsync("href", "site.webmanifest");

        // The wordmark is set in the self-hosted Space Grotesk.
        Assert.True(await Page.EvaluateAsync<bool>(
            "async () => { await document.fonts.ready; return [...document.fonts].some(f => f.family.includes('Space Grotesk') && f.status === 'loaded'); }"));
        Assert.Equal("600", await brand.Locator(".ci-wordmark").EvaluateAsync<string>("e => getComputedStyle(e).fontWeight"));

        // The light theme (ContextIndex's only one) also under data-theme="dark" without a dark plugin theme: no half-dark brand colours.
        foreach (var (theme, frame) in new[] { ("dark", LightFrame), ("light", LightFrame) })
        {
            await Page.EvaluateAsync("t => document.documentElement.setAttribute('data-theme', t)", theme);
            Assert.Equal(frame, await StrokeAsync(brand.Locator(".ci-brand-frame")));
            Assert.Equal(frame, await brand.Locator(".ci-wordmark-accent").EvaluateAsync<string>("e => getComputedStyle(e).color"));
        }

        lock (requests)
        {
            Assert.DoesNotContain(requests, url => url.Contains("fonts.googleapis.com", StringComparison.OrdinalIgnoreCase)
                || url.Contains("fonts.gstatic.com", StringComparison.OrdinalIgnoreCase));
            Assert.All(requests, url => Assert.StartsWith(Server.BaseUrl.TrimEnd('/'), url, StringComparison.OrdinalIgnoreCase));
            // The preloaded wordmark font is the one the style sheet uses (one URL, no second download).
            Assert.Single(requests.Where(url => url.Contains("space-grotesk-latin.", StringComparison.Ordinal)).Distinct());
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Sidebar_shows_mark_and_wordmark_and_only_the_mark_when_collapsed()
    {
        await GotoAsync("/");
        var home = Page.GetByRole(AriaRole.Link, new() { Name = "ContextIndex home" });
        await Expect(home).ToBeVisibleAsync();
        await Expect(home).ToHaveAttributeAsync("href", "/");
        var mark = home.Locator("svg.ci-brand-mark");
        var wordmark = home.Locator(".ci-wordmark");
        await Expect(mark).ToBeVisibleAsync();
        await Expect(wordmark).ToHaveTextAsync("ContextIndex");

        foreach (var (theme, frame) in new[] { ("light", LightFrame), ("dark", LightFrame) })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-theme", Themes.Effective(theme));
            Assert.Equal(frame, await StrokeAsync(mark.Locator(".ci-brand-frame")));
        }

        await Page.GetByRole(AriaRole.Button, new() { Name = "Collapse navigation" }).ClickAsync();
        await Expect(Page.Locator(".ci-shell")).ToHaveAttributeAsync("data-nav", "collapsed");
        await Expect(mark).ToBeVisibleAsync();
        await Expect(wordmark).ToBeHiddenAsync();
        await Expect(home).ToHaveAccessibleNameAsync("ContextIndex home");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Expand navigation" }).ClickAsync();
        await Expect(wordmark).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Arabic_pages_keep_the_mark_unmirrored_and_the_wordmark_latin()
    {
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        var home = Page.Locator("a[data-testid=brand-home]");
        var mark = home.Locator("svg.ci-brand-mark");
        var wordmark = home.Locator(".ci-wordmark");
        await Expect(wordmark).ToHaveTextAsync("ContextIndex");
        Assert.Equal("ltr", await wordmark.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        // Wordmark letter spacing (-0.035em) survives the "no letter spacing" rule for Arabic text.
        Assert.NotEqual("0px", await wordmark.EvaluateAsync<string>("e => getComputedStyle(e).letterSpacing"));
        Assert.Equal("none", await mark.EvaluateAsync<string>("e => getComputedStyle(e).transform"));
        // The lockup starts on the right: the mark is right of the wordmark.
        var markBox = await mark.BoundingBoxAsync();
        var wordBox = await wordmark.BoundingBoxAsync();
        Assert.True(markBox!.X > wordBox!.X, $"mark at {markBox.X}, wordmark at {wordBox.X}");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "ltr");
        await AssertHealthyAsync();
    }

    private static Task<string> StrokeAsync(ILocator element) => element.EvaluateAsync<string>("e => getComputedStyle(e).stroke");
}
