// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The global search of the top bar in the browser: Ctrl+K opens it, a symbol name shows code and symbol results without leaving
/// the page, Enter opens the selected result, typing quickly ends with the results of the last query, a setting opens its page with
/// the field focused, Arabic mirrors the listbox while paths and code stay left-to-right, phones get a full-screen sheet, and a
/// reader without grants sees no administrator groups and no project content.
/// </summary>
public sealed class GlobalSearchTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private ILocator Field => Page.GetByRole(AriaRole.Combobox, new() { Name = "Search everything" });
    private ILocator Listbox => Page.Locator("#ci-gs-list");
    private ILocator Group(string group) => Page.Locator($"[data-testid=gs-group-{group}]");
    private ILocator Searching => Page.GetByTestId("gs-searching");

    /// <summary>
    /// Loads a page and waits until the router has moved the focus to its heading (FocusOnNavigate, after the first interactive render).
    /// Ctrl+K before that focused the search, and the heading took the focus away again (the field stayed open but lost the typing).
    /// </summary>
    private new async Task GotoAsync(string path)
    {
        await base.GotoAsync(path);
        await NavigationFocusAsync();
    }

    private Task NavigationFocusAsync() => Expect(Page.Locator("main h1").First).ToBeFocusedAsync();

    /// <summary>Opens the global search with Ctrl+K and types the query (as a user would).</summary>
    private async Task SearchAsync(string query, int delay = 20)
    {
        await Page.Keyboard.PressAsync("ControlOrMeta+K");
        await Expect(Field).ToBeFocusedAsync();
        await Expect(Field).ToHaveAttributeAsync("aria-expanded", "true");
        await Page.Keyboard.TypeAsync(query, new() { Delay = delay });
        await Expect(Searching).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Ctrl_K_opens_the_search_and_a_symbol_shows_code_and_symbols_without_navigating()
    {
        await GotoAsync("/projects");
        await Expect(Field).ToHaveAttributeAsync("aria-expanded", "false");
        await SearchAsync("usp_CloseOrder");

        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        var code = Group("code").GetByRole(AriaRole.Option).Filter(new() { HasText = "schema.sql" }).First;
        await Expect(code).ToBeVisibleAsync();
        await Expect(code.Locator(".ci-gs-option-detail")).ToContainTextAsync(new Regex("database/schema\\.sql:\\d+"));
        await Expect(code.Locator("mark").First).ToHaveTextAsync(new Regex("usp_CloseOrder", RegexOptions.IgnoreCase));
        await Expect(code).ToContainTextAsync("Shop system");
        await Expect(Group("entities").GetByRole(AriaRole.Option).Filter(new() { HasText = "usp_CloseOrder" }).First).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("gs-status")).ToHaveTextAsync(new Regex("^\\d+ results?$"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Enter_opens_the_selected_result_and_without_a_selection_the_search_page()
    {
        await GotoAsync("/");
        await SearchAsync("usp_CloseOrder");
        // "Searching" can be gone between two keystrokes (a prefix's results arrived) before the last keystroke reached the server: ↓ then
        // chose from a prefix's results. The results lead with the expected file before the key is pressed.
        await Expect(Group("code").GetByRole(AriaRole.Option).First).ToContainTextAsync("schema.sql");
        await Expect(Searching).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("ArrowDown");
        var active = Listbox.Locator("[role=option][aria-selected=true]");
        await Expect(active).ToHaveCountAsync(1);
        await Expect(Field).ToHaveAttributeAsync("aria-activedescendant", (await active.GetAttributeAsync("id"))!);
        await Expect(active).ToContainTextAsync("schema.sql");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new Regex("/documents/\\d+\\?line=\\d+$"));
        await Expect(Page.Locator(".ci-line-hl")).ToContainTextAsync("usp_CloseOrder");
        await Expect(Field).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(Field).ToHaveValueAsync("");

        // Enter right after typing (nothing selected) opens the full search page with the query.
        await Page.Keyboard.PressAsync("ControlOrMeta+K");
        await Expect(Field).ToBeFocusedAsync();
        await Expect(Field).ToHaveAttributeAsync("aria-expanded", "true");
        await Page.Keyboard.TypeAsync("invoice archive");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new Regex("/search\\?q=invoice%20archive$"));
        // The navigation moves the focus to the page heading (after which a focus outside the search would close it).
        await Expect(Page.Locator("main h1")).ToBeFocusedAsync();

        // The search is remembered: the empty field offers it again.
        await Page.Keyboard.PressAsync("ControlOrMeta+K");
        await Expect(Page.Locator("[data-group=recent-searches] [role=option]").Filter(new() { HasText = "invoice archive" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-group=recent-items] [role=option]").Filter(new() { HasText = "schema.sql" })).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Listbox).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Typing_quickly_cancels_the_previous_queries_and_shows_the_last_one()
    {
        await GotoAsync("/projects");
        await Page.Keyboard.PressAsync("ControlOrMeta+K");
        // No delay between the keystrokes: every keystroke cancels the query of the previous one.
        await Page.Keyboard.TypeAsync("usp_CloseOrder", new() { Delay = 0 });
        await Expect(Searching).ToHaveCountAsync(0);
        await Expect(Field).ToHaveValueAsync("usp_CloseOrder");
        var options = Group("code").Locator("[role=option][data-kind=item]");
        await Expect(options.First).ToBeVisibleAsync();
        foreach (var mark in await Group("code").Locator("mark").AllInnerTextsAsync())
            Assert.Equal("usp_closeorder", mark.ToLowerInvariant());
        // Backspace to a shorter query and on: the panel follows the field.
        await Page.Keyboard.PressAsync("ControlOrMeta+A");
        await Page.Keyboard.TypeAsync("legacy", new() { Delay = 0 });
        await Expect(Searching).ToHaveCountAsync(0);
        await Expect(Group("projects").GetByRole(AriaRole.Option).Filter(new() { HasText = "Legacy docs" })).ToBeVisibleAsync();
        // The page stays responsive while typing: navigation works at once.
        await Page.Keyboard.PressAsync("Escape");
        await Page.GetByRole(AriaRole.Link, new() { Name = "Search", Exact = true }).First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/search$"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_setting_opens_its_page_with_the_field_focused()
    {
        await GotoAsync("/projects");
        await SearchAsync("indexing cpu limit");
        var setting = Group("pages").GetByRole(AriaRole.Option).First;
        await Expect(setting).ToContainTextAsync("Indexing CPU limit");
        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page).ToHaveURLAsync(new Regex("/admin/settings$"));
        await Expect(Page.Locator("#indexing-max-cpu")).ToBeFocusedAsync();

        // Tab moves to the next group, Escape closes.
        await SearchAsync("project");
        var active = Listbox.Locator("[role=option][aria-selected=true]");
        await Page.Keyboard.PressAsync("Tab");
        await Expect(active).ToHaveCountAsync(1);
        var first = await active.Locator("xpath=ancestor::*[@role='group'][1]").GetAttributeAsync("data-group");
        await Page.Keyboard.PressAsync("Tab");
        // The first option of the next group becomes active.
        await Expect(Listbox.Locator($"[role=group][data-group='{first}'] [role=option][aria-selected=true]")).ToHaveCountAsync(0);
        await Expect(active).ToHaveCountAsync(1);
        await Expect(Field).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Field).ToHaveAttributeAsync("aria-expanded", "false");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Arabic_mirrors_the_results_and_keeps_paths_and_code_left_to_right()
    {
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fprojects");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await WaitForInteractiveAsync();
        await NavigationFocusAsync();
        await Page.Keyboard.PressAsync("ControlOrMeta+K");
        await Expect(Field.Or(Page.Locator("[data-ci-gs-input]"))).ToBeFocusedAsync();
        await Page.Keyboard.TypeAsync("usp_CloseOrder", new() { Delay = 20 });
        await Expect(Searching).ToHaveCountAsync(0);
        var option = Page.Locator("[data-testid=gs-group-code] [role=option][data-kind=item]").First;
        await Expect(option).ToBeVisibleAsync();
        Assert.Equal("rtl", await Listbox.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        Assert.Equal("ltr", await option.Locator(".ci-gs-option-detail").EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        Assert.Equal("ltr", await option.Locator(".ci-gs-option-snippet").EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        // The icon is at the start (right) of the row.
        var row = (await option.BoundingBoxAsync())!;
        var icon = (await option.Locator(".ci-gs-option-icon").BoundingBoxAsync())!;
        Assert.True(icon.X > row.X + row.Width / 2, $"icon at {icon.X}, row {row.X}..{row.X + row.Width}");
        // The panel stays inside the viewport.
        var panel = (await Page.GetByTestId("gs-panel").BoundingBoxAsync())!;
        Assert.True(panel.X >= 0 && panel.X + panel.Width <= 1440, $"panel {panel.X}..{panel.X + panel.Width}");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("lang", "en");
    }

    [Fact]
    public async Task Phones_get_a_full_screen_sheet_without_horizontal_scrolling()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/projects");
        await Field.ClickAsync();
        await Expect(Field).ToHaveAttributeAsync("aria-expanded", "true");
        await Page.Keyboard.TypeAsync("shop", new() { Delay = 20 });
        await Expect(Searching).ToHaveCountAsync(0);
        var sheet = (await Page.GetByTestId("global-search").BoundingBoxAsync())!;
        Assert.Equal(0, sheet.X, 1);
        Assert.Equal(390, sheet.Width, 1);
        Assert.True(sheet.Height >= 800, $"sheet height {sheet.Height}");
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"));
        await Page.GetByTestId("gs-close").ClickAsync();
        await Expect(Field).ToHaveAttributeAsync("aria-expanded", "false");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_reader_without_grants_sees_no_administrator_groups_and_no_project_content()
    {
        await SwitchUserAsync(SeededServerFixture.ReaderUser, SeededServerFixture.ReaderPassword);
        await GotoAsync("/");
        await SearchAsync("admin");
        string[] administratorGroups = ["models", "plugins", "users", "oauth-clients", "audit"];
        foreach (var group in administratorGroups) await Expect(Group(group)).ToHaveCountAsync(0);
        await Expect(Listbox.Locator("[role=option]").Filter(new() { HasTextRegex = new Regex("Settings|Security audit|Users & Access") })).ToHaveCountAsync(0);

        await Page.Keyboard.PressAsync("ControlOrMeta+A");
        await Page.Keyboard.TypeAsync("usp_CloseOrder", new() { Delay = 20 });
        await Expect(Searching).ToHaveCountAsync(0);
        await Expect(Group("code")).ToHaveCountAsync(0);
        await Expect(Group("entities")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("gs-no-results")).ToContainTextAsync("No results for “usp_CloseOrder”");
        await Expect(Listbox).Not.ToContainTextAsync("Shop system");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Screenshots for the review (light and dark, Arabic, phone), written to the folder named by <c>CONTEXTINDEX_GS_SCREENSHOTS</c>;
    /// skipped without it.
    /// </summary>
    [Fact]
    public async Task Screenshots()
    {
        var folder = Environment.GetEnvironmentVariable("CONTEXTINDEX_GS_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(folder), "Set CONTEXTINDEX_GS_SCREENSHOTS to a folder to write the screenshots.");
        Directory.CreateDirectory(folder!);
        async Task ShotAsync(string name) => await Page.ScreenshotAsync(new() { Path = Path.Combine(folder!, name + ".png") });

        await Page.SetViewportSizeAsync(1440, 900);
        foreach (var theme in new[] { "dark", "light" })
        {
            await GotoAsync("/projects");
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await SearchAsync("order");
            await Page.Keyboard.PressAsync("ArrowDown");
            await Page.Keyboard.PressAsync("ArrowDown");
            await ShotAsync($"desktop-{theme}-results");
            await Page.Keyboard.PressAsync("ControlOrMeta+A");
            await Page.Keyboard.PressAsync("Backspace");
            await ShotAsync($"desktop-{theme}-recent");
            await Page.Keyboard.TypeAsync("cpu limit", new() { Delay = 20 });
            await Expect(Searching).ToHaveCountAsync(0);
            await ShotAsync($"desktop-{theme}-setting");
            await Page.Keyboard.PressAsync("ControlOrMeta+A");
            await Page.Keyboard.TypeAsync("qqzzxx", new() { Delay = 20 });
            await Expect(Searching).ToHaveCountAsync(0);
            await ShotAsync($"desktop-{theme}-no-results");
            await Page.Keyboard.PressAsync("Escape");
        }

        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fprojects");
        await WaitForInteractiveAsync();
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "dark");
        await Page.Keyboard.PressAsync("ControlOrMeta+K");
        await Page.Keyboard.TypeAsync("usp_CloseOrder", new() { Delay = 20 });
        await Expect(Searching).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("ArrowDown");
        await ShotAsync("desktop-arabic-results");
        await Page.Keyboard.PressAsync("Escape");
        await Page.SetViewportSizeAsync(390, 844);
        await Page.Locator("[data-ci-gs-input]").ClickAsync();
        await Page.Keyboard.PressAsync("ControlOrMeta+A");
        await Page.Keyboard.TypeAsync("shop", new() { Delay = 20 });
        await Expect(Searching).ToHaveCountAsync(0);
        await ShotAsync("phone-arabic-results");
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2Fprojects");
        await WaitForInteractiveAsync();
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
        await Page.Locator("[data-ci-gs-input]").ClickAsync();
        await Page.Keyboard.TypeAsync("shop", new() { Delay = 20 });
        await Expect(Searching).ToHaveCountAsync(0);
        await ShotAsync("phone-light-results");
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "dark");
        await ShotAsync("phone-dark-results");
    }
}
