// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Web;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// UI languages (docs/LOCALIZATION.md): the language picker switches between all nine languages and the choice persists
/// (culture cookie), the picker works with the keyboard and on the sign-in page, Arabic is laid out right-to-left without
/// horizontal overflow (code and paths stay left-to-right), and Greek, Turkish and Arabic text uses the self-hosted fonts.
/// </summary>
public sealed class LanguageE2ETests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    private static string Text(string key, string code) => Resources.GetString(key, CultureInfo.GetCultureInfo(code))!;

    private ILocator Picker => Page.Locator("[data-testid=language-picker]").First;

    /// <summary>
    /// After a page load the router moves the focus to the page heading (FocusOnNavigate, after the first interactive render); the picker
    /// closes when the focus moves outside it, so a picker opened before that closed again ("element is not visible").
    /// </summary>
    private Task NavigationFocusAsync() => Expect(Page.Locator("main h1").First).ToBeFocusedAsync();

    private async Task ChooseLanguageAsync(string code)
    {
        await Picker.Locator("summary").ClickAsync();
        await Picker.GetByTestId("language-option-" + code).ClickAsync();
        // The link navigates to /culture/set and back: wait for the new page before the next navigation (which would cancel it).
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", code);
    }

    private async Task<string?> CultureCookieAsync() =>
        (await Context.CookiesAsync()).FirstOrDefault(c => c.Name == ".AspNetCore.Culture")?.Value;

    [Fact]
    public async Task Every_language_can_be_chosen_and_is_remembered()
    {
        await GotoAsync("/projects");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Projects", Level = 1 })).ToBeVisibleAsync();
        foreach (var language in UiLanguages.All.Skip(1).Append(UiLanguages.All[0]))
        {
            await ChooseLanguageAsync(language.Code);
            await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
            await WaitForInteractiveAsync();
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", language.Code);
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", language.Direction);
            await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = Text("Projects", language.Code), Level = 1 })).ToBeVisibleAsync();
            await Expect(Page.Locator("[data-testid=side-nav] a[href='/search']")).ToContainTextAsync(Text("Search", language.Code));
            // The picker shows the current flag and code, and marks the current language.
            await Expect(Picker.Locator(".ci-langpick-code")).ToHaveTextAsync(language.ShortCode);
            await Expect(Picker.Locator("summary img")).ToHaveAttributeAsync("src", language.FlagUrl);
            await Expect(Picker.Locator("summary")).ToHaveAttributeAsync("aria-label", new Regex(Regex.Escape(language.NativeName)));
            Assert.Equal($"c={language.Code}|uic={language.Code}", Uri.UnescapeDataString(await CultureCookieAsync() ?? ""));
        }

        // The choice survives navigation and reloads.
        await ChooseLanguageAsync("tr");
        await WaitForInteractiveAsync();
        await GotoAsync("/search");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = Text("Search", "tr"), Level = 1 })).ToBeVisibleAsync();
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "tr");
        await ChooseLanguageAsync("en");
        await WaitForInteractiveAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Search", Level = 1 })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_language_picker_works_with_the_keyboard()
    {
        await GotoAsync("/projects");
        await NavigationFocusAsync();
        var trigger = Picker.Locator("summary");
        var list = Picker.Locator(".ci-langpick-list");
        await Expect(trigger).ToHaveAccessibleNameAsync("Language: English");
        await trigger.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(list).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(list).ToBeHiddenAsync();
        await Expect(trigger).ToBeFocusedAsync();

        // ArrowDown opens the list at the current language; arrows, Home and End move between the languages.
        await Page.Keyboard.PressAsync("ArrowDown");
        await Expect(Picker.GetByTestId("language-option-en")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Expect(Picker.GetByTestId("language-option-de")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("End");
        await Expect(Picker.GetByTestId("language-option-el")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Expect(Picker.GetByTestId("language-option-en")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowUp");
        await Expect(Picker.GetByTestId("language-option-el")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Home");
        await Expect(Picker.GetByTestId("language-option-en")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("ArrowDown");
        await Expect(Picker.GetByTestId("language-option-ar")).ToBeFocusedAsync();
        await Expect(Picker.GetByRole(AriaRole.Link, new() { Name = "العربية" })).ToBeFocusedAsync();

        // A click outside closes the list.
        await Page.Locator("main h1").ClickAsync();
        await Expect(list).ToBeHiddenAsync();

        // Enter on a language switches.
        await trigger.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("Enter");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "de");
        await Expect(Picker.Locator("summary")).ToHaveAccessibleNameAsync("Sprache: Deutsch");
        await NavigationFocusAsync();
        await ChooseLanguageAsync("en");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_sign_in_page_has_the_language_picker()
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Sign in" })).ToBeVisibleAsync();
        await ChooseLanguageAsync("fr");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/login"));
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "fr");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = Text("SignIn", "fr") })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = Text("SignIn", "fr") })).ToBeVisibleAsync();

        // Arabic sign-in page: right-to-left, the language picker on the left.
        await ChooseLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        var picker = await Picker.BoundingBoxAsync();
        var card = await Page.Locator("main.ci-auth-card").BoundingBoxAsync();
        Assert.True(picker!.X < card!.X, "The tools of the sign-in page are at the top left in Arabic.");
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData(1440, 1000)]
    [InlineData(390, 844)]
    public async Task Arabic_is_laid_out_right_to_left(int width, int height)
    {
        await Page.SetViewportSizeAsync(width, height);
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fprojects%2Fshop");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "ar");
        await Expect(Page.Locator("main h1")).ToBeVisibleAsync();

        foreach (var path in new[] { "/projects/shop", "/", "/search?q=order", "/admin/settings", "/indexing" })
        {
            await GotoAsync(path);
            await Expect(Page.Locator("main h1").First).ToBeVisibleAsync();
            var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
            Assert.True(overflow <= 1, $"{path} scrolls horizontally by {overflow} px at {width} px in Arabic.");
        }

        // Paths and identifiers stay left-to-right inside the right-to-left page.
        await GotoAsync("/projects/shop");
        var mono = Page.Locator("main .ci-mono").First;
        await Expect(mono).ToBeVisibleAsync();
        Assert.Equal("ltr", await mono.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        Assert.Equal("rtl", await Page.Locator("main h1").EvaluateAsync<string>("e => getComputedStyle(e).direction"));

        if (width >= 1024)
        {
            // The sidebar is on the right; directional icons are mirrored.
            var sidebar = await Page.Locator("#ci-sidebar").BoundingBoxAsync();
            var main = await Page.Locator("#ci-main").BoundingBoxAsync();
            Assert.True(sidebar!.X > main!.X, $"Sidebar at x={sidebar.X}, content at x={main.X}: the sidebar should be on the right.");
            var transform = await Page.Locator(".ci-topbar-collapse svg").EvaluateAsync<string>("e => getComputedStyle(e).transform");
            Assert.StartsWith("matrix(-1", transform, StringComparison.Ordinal);
        }
        else
        {
            // The navigation drawer slides in from the right.
            await Page.Locator(".ci-topbar-drawer").ClickAsync();
            var sidebar = Page.Locator("#ci-sidebar");
            await Expect(sidebar).ToBeVisibleAsync();
            await Page.WaitForTimeoutAsync(300);
            var box = await sidebar.BoundingBoxAsync();
            Assert.True(box!.X + box.Width >= width - 1, $"Drawer at x={box.X}..{box.X + box.Width}: it should touch the right edge ({width}).");
            await Page.Keyboard.PressAsync("Escape");
        }
        await SaveScreenshotAsync($"ar-project-{width}");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await AssertHealthyAsync();
    }

    [Theory]
    [InlineData("el", "Inter", "Γ")]
    [InlineData("tr", "Inter", "ğ")]
    [InlineData("ar", "Noto Sans Arabic", "ع")]
    public async Task Greek_turkish_and_arabic_text_uses_the_self_hosted_fonts(string code, string family, string sample)
    {
        await Page.GotoAsync($"/culture/set?culture={code}&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", code);
        // The page uses characters of the script, so the browser loads the matching subset (unicode-range) from this server.
        var loaded = await Page.EvaluateAsync<bool>(
            "async ([family, sample]) => { await document.fonts.ready; await document.fonts.load(`16px \"${family}\"`, sample); " +
            "return [...document.fonts].some(f => f.family.replaceAll('\"', '') === family && f.status === 'loaded' && f.unicodeRange.length > 0 " +
            "&& document.fonts.check(`16px \"${family}\"`, sample)); }",
            new object[] { family, sample });
        Assert.True(loaded, $"{family} for '{sample}' was not loaded.");
        var text = await Page.Locator("[data-testid=side-nav]").InnerTextAsync();
        Assert.Contains(sample, text + await Page.Locator("main").InnerTextAsync(), StringComparison.Ordinal);
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Made_in_switzerland_is_shown_in_the_sidebar_and_on_the_sign_in_page()
    {
        await GotoAsync("/");
        var line = Page.Locator("#ci-sidebar [data-testid=made-in-switzerland]");
        await Expect(line).ToBeVisibleAsync();
        await Expect(line.Locator(".ci-sr-only")).ToHaveTextAsync("Made with love in Switzerland");
        await Expect(line.Locator(".ci-madein-visual")).ToHaveAttributeAsync("aria-hidden", "true");
        var swissFlag = await line.Locator("svg.ci-madein-flag").BoundingBoxAsync();
        Assert.True(swissFlag is { Width: > 0 } && Math.Abs(swissFlag.Width - swissFlag.Height) < 0.5, "The Swiss flag is square.");

        // Collapsed sidebar: heart and flag with the sentence as tooltip.
        await Page.Locator(".ci-topbar-collapse").ClickAsync();
        await Expect(line).ToHaveClassAsync(new Regex("ci-madein-compact"));
        await Expect(line).ToHaveAttributeAsync("title", "Made with love in Switzerland");
        await Expect(line.Locator("svg.ci-madein-flag")).ToBeVisibleAsync();
        await Page.Locator(".ci-topbar-collapse").ClickAsync();

        // Arabic: translated, laid out right-to-left (the flag ends the line on the left).
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await Expect(line.Locator(".ci-sr-only")).ToHaveTextAsync(Text("MadeInSwitzerland", "ar"));
        var heart = await line.Locator("svg.ci-madein-heart").BoundingBoxAsync();
        var flag = await line.Locator("svg.ci-madein-flag").BoundingBoxAsync();
        Assert.True(flag!.X < heart!.X, "In Arabic the flag follows the text on the left.");
        var sidebar = await Page.Locator("#ci-sidebar").BoundingBoxAsync();
        Assert.True(flag.X >= sidebar!.X && flag.X + flag.Width <= sidebar.X + sidebar.Width, "The line stays inside the sidebar.");

        // Sign-in page footer.
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        var footer = Page.Locator("footer.ci-auth-footer [data-testid=made-in-switzerland]");
        await Expect(footer).ToBeVisibleAsync();
        await Expect(footer.Locator(".ci-sr-only")).ToHaveTextAsync("Made with love in Switzerland");
        await Expect(footer).ToContainTextAsync("in Switzerland");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Screenshots_of_every_language()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        await Page.SetViewportSizeAsync(1440, 1000);
        foreach (var language in UiLanguages.All)
        {
            await Page.GotoAsync($"/culture/set?culture={language.Code}&returnUrl=%2F");
            await WaitForInteractiveAsync();
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
            await SaveScreenshotAsync($"overview-{language.Code}-light");
        }
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2F");
        await WaitForInteractiveAsync();
        var hit = await Fixture.FirstHitAsync("order", SeededServerFixture.ShopProject);
        foreach (var (path, name) in new[]
                 {
                     ("/", "overview"), ("/projects/shop", "project"), ("/search?q=order", "search"), ("/graph", "graph"),
                     ("/graph/knowledge?focus=" + Uri.EscapeDataString("table:sales.orders"), "graph-knowledge"),
                     ($"/documents/{hit.DocumentId}?line={hit.StartLine}", "document"), ("/admin/settings", "settings"), ("/indexing", "indexing"),
                     ("/admin/users", "users"), ("/operations", "operations"), ("/chat", "chat"), ("/admin/plugins", "plugins"), ("/admin/ai-models", "ai-models"),
                 })
        {
            await GotoAsync(path);
            await Page.WaitForTimeoutAsync(800);
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await SaveScreenshotAsync($"ar-{name}-{theme}");
            }
        }
        // Language picker opened (Arabic, dark) and the phone layout.
        await Picker.Locator("summary").ClickAsync();
        await SaveScreenshotAsync("ar-picker-dark");
        await Page.Keyboard.PressAsync("Escape");
        await Page.SetViewportSizeAsync(390, 844);
        foreach (var (path, name) in new[] { ("/", "overview"), ("/projects/shop", "project") })
        {
            await GotoAsync(path);
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
            await SaveScreenshotAsync($"ar-{name}-phone", fullPage: true);
        }
        await Page.Locator(".ci-topbar-drawer").ClickAsync();
        await Page.WaitForTimeoutAsync(400);
        await SaveScreenshotAsync("ar-drawer-phone");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await SwitchUserAsync(null, null);
        await Page.SetViewportSizeAsync(1440, 1000);
        foreach (var code in new[] { "ar", "de" })
        {
            await Page.GotoAsync($"/culture/set?culture={code}&returnUrl=%2Faccount%2Flogin");
            await SaveScreenshotAsync($"signin-{code}");
        }
    }

    private async Task SaveScreenshotAsync(string name, bool fullPage = false)
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        await Page.WaitForTimeoutAsync(300);
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"languages-{name}.png"), FullPage = fullPage });
    }
}
