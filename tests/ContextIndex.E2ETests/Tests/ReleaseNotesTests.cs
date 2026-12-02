// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Core.Versioning;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.ReleaseNotes;
using ContextIndex.Web;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Users who last saw the release notes of an older version (they lived through an "upgrade" to the running build).</summary>
public sealed class ReleaseNotesServerFixture : ServerFixture
{
    public const string UpgradedUser = "rn-upgraded";
    public const string DismissingUser = "rn-dismissing";
    public const string ArabicUser = "rn-arabic";
    public const string Password = "Release-Notes-Password-1";

    protected override async Task SeedAsync(AppServer app)
    {
        foreach (var user in new[] { UpgradedUser, DismissingUser, ArabicUser })
        {
            var id = await app.CreateUserAsync(user, Password, Roles.Reader);
            await app.WithScopeAsync(sp => sp.GetRequiredService<IReleaseNotesSeenStore>().MarkSeenAsync(id, "0.1.0", CancellationToken.None));
        }
    }
}

/// <summary>
/// Release notes (/release-notes): opened from the user menu, search and section filter, the "What's new" indicator after an upgrade
/// (cleared by visiting, the notice dismissible), Arabic right-to-left with English notes and left-to-right code, and phone width.
/// Screenshots are saved when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> names a folder.
/// </summary>
public sealed class ReleaseNotesTests(ReleaseNotesServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ReleaseNotesServerFixture>(fixture, playwright), IClassFixture<ReleaseNotesServerFixture>
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    private static string Text(string key, string code) => Resources.GetString(key, CultureInfo.GetCultureInfo(code))!;

    private ILocator Dot => Page.GetByTestId("user-menu").Locator("[data-testid=whatsnew-dot]");

    private ILocator Notice => Page.GetByTestId("whatsnew-notice");

    private ILocator NavEntry => Page.Locator("[data-testid=side-nav]").GetByRole(AriaRole.Link, new() { NameRegex = new Regex("Release notes") });

    private async Task ScreenshotAsync(string name)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(folder, name + ".png"), FullPage = false });
    }

    [Fact]
    public async Task Opening_the_release_notes_from_the_user_menu_clears_the_whats_new_indicator()
    {
        await SwitchUserAsync(ReleaseNotesServerFixture.UpgradedUser, ReleaseNotesServerFixture.Password);
        await GotoAsync("/projects");

        // After the "upgrade": a dot on the avatar (and in the menu button's name), New in the navigation, the one-time notice.
        await Expect(Dot).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("user-menu")).ToHaveAttributeAsync("aria-label", new Regex("new release notes$"));
        await Expect(NavEntry).ToContainTextAsync("New");
        await Expect(Notice).ToContainTextAsync("ContextIndex was updated to v" + ProductInfo.Current.Version);
        await Expect(Notice.GetByRole(AriaRole.Link, new() { Name = "See what's new" })).ToHaveAttributeAsync("href", "/release-notes");
        await ScreenshotAsync("whats-new-indicator");

        await Page.GetByTestId("user-menu").ClickAsync();
        var item = Page.GetByRole(AriaRole.Menuitem, new() { NameRegex = new Regex("^Release notes") });
        await Expect(item).ToContainTextAsync("New");
        await item.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/release-notes$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Release notes", Level = 1 })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("rn-installed-badge")).ToHaveTextAsync("You are on v" + ProductInfo.Current.Version);
        // The versions since the last seen one (0.1.0) are marked; the installed one is the newest of them.
        await Expect(Page.GetByTestId("rn-new-since")).ToContainTextAsync("the versions after v0.1.0");
        await Expect(Page.GetByTestId("rn-release").First.GetByTestId("rn-new-for-you")).ToHaveTextAsync("New for you");
        await ScreenshotAsync("whats-new-since");
        // Visiting the page clears everything, also after a reload (a new circuit reads the stored state).
        await Expect(Dot).ToHaveCountAsync(0);
        await Expect(Notice).ToHaveCountAsync(0);
        await Expect(NavEntry).Not.ToContainTextAsync("New");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.GetByTestId("rn-new-since")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("rn-new-for-you")).ToHaveCountAsync(0);
        await GotoAsync("/projects");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Projects", Level = 1 })).ToBeVisibleAsync();
        await Expect(Dot).ToHaveCountAsync(0);
        await Expect(Notice).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("user-menu")).ToHaveAttributeAsync("aria-label", new Regex("^Account menu for rn-upgraded$"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Dismissing_the_notice_keeps_the_dot_until_the_notes_are_opened()
    {
        await SwitchUserAsync(ReleaseNotesServerFixture.DismissingUser, ReleaseNotesServerFixture.Password);
        await GotoAsync("/search");
        await Expect(Notice).ToBeVisibleAsync();

        await Notice.GetByRole(AriaRole.Button, new() { Name = "Dismiss the update notice" }).ClickAsync();

        await Expect(Notice).ToHaveCountAsync(0);
        await Expect(Dot).ToBeVisibleAsync();
        await GotoAsync("/projects");
        await Expect(Notice).ToHaveCountAsync(0);
        await Expect(Dot).ToBeVisibleAsync();

        // The version in the sidebar opens the notes too.
        await Page.GetByTestId("instance-version").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/release-notes$"));
        await Expect(Dot).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Search_marks_matches_and_the_section_filter_narrows_the_notes()
    {
        await Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await GotoAsync("/release-notes");
        var release = Page.GetByTestId("rn-release").First;
        // The newest release the page lists (an empty section is not shown): "Unreleased" on a development build while it has entries.
        var releases = ContextIndex.Web.ReleaseNotes.ReleaseNotesCatalog.FromEmbeddedResource().Releases;
        var newest = releases.First(r => r.Highlights?.Entries.Count > 0 || r.Changes.Any(s => s.Entries.Count > 0));
        await Expect(release).ToHaveAttributeAsync("data-version", newest.Label);
        if (newest.IsUnreleased) await Expect(release.GetByRole(AriaRole.Heading, new() { Level = 2 })).ToHaveTextAsync("In development");
        // A release without highlights (entries collected under [Unreleased] before a release adds them) shows its sections directly,
        // without the "All changes" toggle.
        if (newest.Highlights is not { Entries.Count: > 0 })
        {
            await Expect(release.GetByTestId("rn-highlights")).ToHaveCountAsync(0);
            await Expect(release.GetByTestId("rn-all-changes")).ToHaveCountAsync(0);
            await Expect(release.GetByTestId("rn-section").First).ToBeVisibleAsync();
            release = Page.Locator($"[data-testid=rn-release][data-version='{releases.First(r => r.Highlights?.Entries.Count > 0).Label}']");
        }
        // Highlights first; the technical sections behind "All changes".
        await Expect(release.GetByTestId("rn-highlights")).ToBeVisibleAsync();
        await Expect(release.GetByTestId("rn-changes")).ToHaveCountAsync(0);
        await ScreenshotAsync("release-notes-dark");
        var toggle = release.GetByTestId("rn-all-changes");
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");
        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(release.GetByTestId("rn-section").First).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Searchbox, new() { Name = "Search the release notes" }).FillAsync("Hugging Face");
        await Expect(Page.GetByTestId("rn-count")).ToContainTextAsync("Matching entries:");
        var entries = Page.GetByTestId("rn-entry");
        await Expect(entries.First).ToBeVisibleAsync();
        foreach (var text in await entries.AllInnerTextsAsync())
            Assert.Contains("hugging", text, StringComparison.OrdinalIgnoreCase);
        await Expect(entries.First.Locator("mark.ci-hl").First).ToHaveTextAsync(new Regex("^(Hugging|Face)$", RegexOptions.IgnoreCase));
        await ScreenshotAsync("release-notes-search");

        var fixedChip = Page.Locator("[data-testid=rn-filter][data-kind=Fixed]");
        await fixedChip.ClickAsync();
        await Expect(fixedChip).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Page.GetByTestId("rn-highlights")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("rn-section").First).ToHaveAttributeAsync("data-kind", "Fixed");
        foreach (var kind in await Page.GetByTestId("rn-section").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.kind)"))
            Assert.Equal("Fixed", kind);

        await Page.GetByTestId("rn-clear").ClickAsync();
        await Expect(fixedChip).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(Page.GetByRole(AriaRole.Searchbox, new() { Name = "Search the release notes" })).ToHaveValueAsync("");
        await Expect(Page.GetByTestId("rn-highlights").First).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-testid=rn-entry] mark")).ToHaveCountAsync(0);

        // Light theme as well.
        await Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await Page.EvaluateAsync("() => document.documentElement.dataset.theme = 'light'");
        await ScreenshotAsync("release-notes-light");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Arabic_is_right_to_left_with_english_notes_and_left_to_right_code()
    {
        await SwitchUserAsync(ReleaseNotesServerFixture.ArabicUser, ReleaseNotesServerFixture.Password);
        await Context.AddCookiesAsync([new Cookie { Name = ".AspNetCore.Culture", Value = Uri.EscapeDataString("c=ar|uic=ar"), Url = Server.BaseUrl }]);
        await GotoAsync("/projects");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        // The notice and the menu are localized too.
        await Expect(Notice).ToContainTextAsync(Text("RnNoticeOpen", "ar"));

        await GotoAsync("/release-notes");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = Text("RnTitle", "ar"), Level = 1 })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("rn-english-note")).ToContainTextAsync(Text("RnEnglishOnly", "ar"));
        await Expect(Page.GetByTestId("rn-highlights").First).ToContainTextAsync(Text("RnSectionHighlights", "ar"));
        // This user lived through an upgrade: the installed version is marked as new and its changes are open without a click.
        await Expect(Page.GetByTestId("rn-release").First.GetByTestId("rn-new-for-you")).ToHaveTextAsync(Text("RnNewForYou", "ar"));
        await Expect(Page.GetByTestId("rn-new-since")).ToContainTextAsync("v0.1.0");
        await Expect(Page.GetByTestId("rn-all-changes").First).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(Page.GetByTestId("rn-changes").First).ToBeVisibleAsync();

        // English notes are left-to-right lists inside the right-to-left page; inline code stays left-to-right.
        var lists = await Page.Locator("ul.ci-rn-entries, ul.ci-rn-highlight-list").EvaluateAllAsync<string[]>(
            "els => els.map(e => e.lang + '/' + getComputedStyle(e).direction)");
        Assert.NotEmpty(lists);
        Assert.All(lists, l => Assert.Equal("en/ltr", l));
        Assert.Equal("rtl", await Page.Locator(".ci-rn-toolbar").EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        Assert.Equal("ltr", await Page.Locator("[data-testid=rn-entry] code").First.EvaluateAsync<string>("e => getComputedStyle(e).direction"));
        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"The Arabic release notes scroll horizontally by {overflow}px.");
        await ScreenshotAsync("release-notes-arabic");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_page_fits_a_phone_screen()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await GotoAsync("/release-notes");
        await Expect(Page.GetByTestId("rn-highlights").First).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Searchbox, new() { Name = "Search the release notes" })).ToBeInViewportAsync();
        await ScreenshotAsync("release-notes-phone");
        await Page.GetByTestId("rn-all-changes").First.ClickAsync();
        await Expect(Page.GetByTestId("rn-changes").First).ToBeVisibleAsync();
        var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
        Assert.True(overflow <= 0, $"The release notes scroll horizontally by {overflow}px on a 390 px wide screen.");
        await Page.GetByTestId("rn-changes").First.ScrollIntoViewIfNeededAsync();
        await ScreenshotAsync("release-notes-phone-changes");
        await AssertHealthyAsync();
    }
}
