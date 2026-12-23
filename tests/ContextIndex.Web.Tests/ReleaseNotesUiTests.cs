// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using static ContextIndex.Web.Tests.Dom;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.ReleaseNotes;
using ContextIndex.Web.Components.Pages;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.ReleaseNotes;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Release notes (/release-notes): the embedded changelog as versions, highlights first and the technical sections behind "All changes",
/// search with marked matches, the section filter, safe Markdown, the installed-version badge, the administrators' newer-release callout
/// and the per-user "What's new" indicator.
/// </summary>
public sealed class ReleaseNotesUiTests : IAsyncDisposable
{
    private readonly ContextIndexOptions options = new();
    private static readonly TimeSpan Wait = TestHost.Wait;
    private readonly BunitContext context = TestHost.Create();
    private readonly FakeStore store = new();
    private readonly FakeNewerRelease newer = new();
    private readonly FakeAuthentication authentication = new();

    private const string Changelog = """
        # Changelog

        ## [Unreleased]

        ### Highlights

        - **Watch the AI think** with the *Think* button.
        - Find anything with Ctrl+K.

        ### Added

        - AI chat **Think** toggle under the input (`aria-pressed`), remembered per user.
        - Global search in the top bar: results while typing.

        ### Fixed

        - The System monitor CPU matches Task Manager.

        ### Security

        - Hostile: <script>window.pwned = 1</script> ![pixel](https://tracker.example/p.png) [js](javascript:alert(1))
          [docs](https://example.org/docs) <img src="https://tracker.example/x.gif">

        ## [0.9.0-beta.1] - 2026-12-01

        ### Added

        - First beta with a thinking model.

        ### Fixed

        - Beta fix.

        ## [0.8.0] - 2026-10-15

        ### Changed

        - Older change.
        """;

    public ReleaseNotesUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddLogging();
        this.context.Services.AddSingleton<FeatureUsageCounters>();
        context.Services.AddSingleton<IReleaseNotesSeenStore>(store);
        context.Services.AddSingleton(options);
        context.Services.AddSingleton<INewerReleaseSource>(newer);
        context.Services.AddSingleton<AuthenticationStateProvider>(authentication);
        context.Services.AddScoped<WhatsNewState>();
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static ProductBuild Development => ProductInfo.Parse("0.9.0-dev+0123456789abcdef", null, null, null, null);

    private static ProductBuild Beta => ProductInfo.Parse("0.9.0-beta.1", ReleaseChannels.Prerelease, "2026-12-01T10:00:00Z", null, null);

    /// <summary>Registers the catalog (the last service) and makes the renderer interactive (which builds the service provider).</summary>
    private void UseCatalog(ProductBuild installed, string? changelog = Changelog)
    {
        context.Services.AddSingleton(new ReleaseNotesCatalog(changelog, installed));
        context.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    private IRenderedComponent<ReleaseNotesPage> RenderPage(bool administrator = false)
    {
        var state = authentication.SignIn("user-1", administrator);
        return context.Render<ReleaseNotesPage>(p => p.AddCascadingValue(state));
    }

    // The interactions are awaited: bUnit's synchronous Click() and Input() only queue the event when the renderer's dispatcher is busy
    // (here with the page's "mark as seen" after its first render), so under load the assertions read the markup before the event ran.
    private static Task ClickAsync(AngleSharp.Dom.IElement element) => element.ClickAsync(new MouseEventArgs());

    private static Task TypeAsync(AngleSharp.Dom.IElement element, string text) => element.InputAsync(new ChangeEventArgs { Value = text });

    private static IReadOnlyList<string> Versions(IRenderedComponent<ReleaseNotesPage> cut) =>
        All(cut, "[data-testid=rn-release]").Select(r => r.GetAttribute("data-version")!).ToList();

    [Fact]
    public async Task Installed_version_links_to_the_repository_and_counts_the_click()
    {
        this.UseCatalog(Beta);
        var page = this.RenderPage();
        var link = One(page, "[data-testid=rn-installed] a[data-ui-id='release-notes.installed.github']");
        Assert.Equal("https://github.com/context-index/ContextIndex", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        Assert.Equal("GitHub (opens in a new tab)", link.TextContent.Trim());
        await ClickAsync(link);
        Assert.Equal(1, this.context.Services.GetRequiredService<FeatureUsageCounters>().Snapshot()["feature:release-notes.github.opened"]);
    }

    [Fact]
    public async Task All_release_notes_open_the_documentation_page_in_the_users_language_and_count_the_click()
    {
        UseCatalog(Beta);
        var page = RenderPage();
        var link = One(page, "[data-testid=rn-installed] a[data-ui-id='release-notes.installed.all-release-notes']");
        Assert.Equal($"https://docs.contextindex.ch/docs/{new DocumentationOptions().ResolveVersion()}/release-notes", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        Assert.Equal("All release notes (opens in a new tab)", link.TextContent.Trim());
        await ClickAsync(link);
        Assert.Equal(1, this.context.Services.GetRequiredService<FeatureUsageCounters>().Snapshot()["feature:release-notes.docs.opened"]);

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var german = RenderPage();
        Assert.Equal($"https://docs.contextindex.ch/de/docs/{new DocumentationOptions().ResolveVersion()}/release-notes",
            One(german, "[data-ui-id='release-notes.installed.all-release-notes']").GetAttribute("href"));
    }

    [Fact]
    public void All_release_notes_is_hidden_without_a_documentation_address()
    {
        options.Documentation.BaseUrl = "";
        UseCatalog(Beta);
        Assert.Empty(All(RenderPage(), "[data-ui-id='release-notes.installed.all-release-notes']"));
    }

    [Fact]
    public void A_development_build_shows_in_development_first_and_the_installed_version_on_top()
    {
        UseCatalog(Development);
        var cut = RenderPage();

        Assert.Equal(["Unreleased", "0.9.0-beta.1", "0.8.0"], Versions(cut));
        Assert.Equal("You are on v0.9.0-dev+0123456789ab", One(cut, "[data-testid=rn-installed-badge]").TextContent.Trim());
        var releases = All(cut, "[data-testid=rn-release]");
        Assert.Contains("In development", releases[0].QuerySelector("h2")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("Development", releases[0].QuerySelector("[data-testid=rn-kind]")!.TextContent.Trim());
        Assert.Equal("Not released yet", releases[0].QuerySelector("[data-testid=rn-date]")!.TextContent.Trim());
        Assert.NotNull(releases[0].QuerySelector("[data-testid=rn-this-version]"));
        Assert.Equal("v0.9.0-beta.1", releases[1].QuerySelector("h2")!.TextContent.Trim());
        Assert.Equal("Beta", releases[1].QuerySelector("[data-testid=rn-kind]")!.TextContent.Trim());
        Assert.Equal("2026-12-01", releases[1].QuerySelector("time")!.GetAttribute("datetime"));
        Assert.Null(releases[1].QuerySelector("[data-testid=rn-this-version]"));
        Assert.Equal("Stable", releases[2].QuerySelector("[data-testid=rn-kind]")!.TextContent.Trim());
        // English UI: no note that the notes are English; the notes are marked as English, left-to-right text.
        Assert.Empty(All(cut, "[data-testid=rn-english-note]"));
        Assert.All(All(cut, "ul.ci-rn-entries, ul.ci-rn-highlight-list"), list =>
        {
            Assert.Equal("en", list.GetAttribute("lang"));
            Assert.Equal("ltr", list.GetAttribute("dir"));
        });
    }

    [Fact]
    public void A_release_build_shows_the_versions_up_to_its_own_and_never_unreleased()
    {
        UseCatalog(Beta);
        var cut = RenderPage();

        Assert.Equal(["0.9.0-beta.1", "0.8.0"], Versions(cut));
        Assert.Equal("You are on v0.9.0-beta.1", One(cut, "[data-testid=rn-installed-badge]").TextContent.Trim());
        var installed = One(cut, "[data-testid=rn-release][data-version='0.9.0-beta.1']");
        Assert.Contains("Installed here", installed.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Watch the AI think", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Highlights_come_first_and_the_technical_sections_are_collapsible()
    {
        UseCatalog(Development);
        var cut = RenderPage();
        var unreleased = One(cut, "[data-testid=rn-release][data-version=Unreleased]");

        var highlights = unreleased.QuerySelector("[data-testid=rn-highlights]")!;
        Assert.Equal(["Watch the AI think with the Think button.", "Find anything with Ctrl+K."],
            highlights.QuerySelectorAll("[data-testid=rn-entry]").Select(e => e.TextContent.Trim()));
        Assert.Contains("<strong>Watch the AI think</strong>", highlights.InnerHtml, StringComparison.Ordinal);
        Assert.Null(unreleased.QuerySelector("[data-testid=rn-changes]"));
        var toggle = One(cut, "[data-testid=rn-release][data-version=Unreleased] [data-testid=rn-all-changes]");
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Contains("All changes (4)", toggle.TextContent, StringComparison.Ordinal);

        await ClickAsync(toggle);
        toggle = One(cut, "[data-testid=rn-release][data-version=Unreleased] [data-testid=rn-all-changes]");
        Assert.Equal("true", toggle.GetAttribute("aria-expanded"));
        var changes = One(cut, "[data-testid=rn-release][data-version=Unreleased] [data-testid=rn-changes]");
        Assert.Equal(toggle.GetAttribute("aria-controls"), changes.Id);
        Assert.Equal(["Added", "Fixed", "Security"], changes.QuerySelectorAll("[data-testid=rn-section]").Select(s => s.GetAttribute("data-kind")));
        Assert.Equal(["New", "Bug fix", "Security"], changes.QuerySelectorAll("[data-testid=rn-section-badge]").Select(b => b.TextContent.Trim()));

        // Versions without highlights show their sections directly, without a toggle.
        var beta = One(cut, "[data-testid=rn-release][data-version='0.9.0-beta.1']");
        Assert.Null(beta.QuerySelector("[data-testid=rn-all-changes]"));
        Assert.NotNull(beta.QuerySelector("[data-testid=rn-changes]"));
        Assert.Null(beta.QuerySelector("[data-testid=rn-highlights]"));
    }

    [Fact]
    public async Task Search_keeps_matching_entries_marks_the_matches_and_says_how_many()
    {
        UseCatalog(Development);
        var cut = RenderPage();

        await TypeAsync(One(cut, "input[data-testid=rn-search]"), "think");

        // Matches in highlights and in the (now expanded) technical sections; other entries and versions are hidden.
        Assert.Equal(["Unreleased", "0.9.0-beta.1"], Versions(cut));
        var entries = All(cut, "[data-testid=rn-entry]").Select(e => e.TextContent.Trim()).ToList();
        Assert.Equal(["Watch the AI think with the Think button.", "AI chat Think toggle under the input (aria-pressed), remembered per user.",
            "First beta with a thinking model."], entries);
        var marks = All(cut, "[data-testid=rn-entry] mark.ci-hl").Select(m => m.TextContent).ToList();
        Assert.Contains("think", marks);
        Assert.Contains("Think", marks);
        Assert.Contains("<strong><mark class=\"ci-hl\">Think</mark></strong>", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("Matching entries: 3 (versions: 2)", One(cut, "[data-testid=rn-count]").TextContent.Trim());
        Assert.Equal("Matching entries: 3 (versions: 2)", One(cut, "[data-testid=rn-announcer]").TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=rn-all-changes]"));

        // Several words must all occur; the version name matches the whole version.
        await TypeAsync(One(cut, "input[data-testid=rn-search]"), "monitor cpu");
        Assert.Equal(["The System monitor CPU matches Task Manager."], All(cut, "[data-testid=rn-entry]").Select(e => e.TextContent.Trim()));
        await TypeAsync(One(cut, "input[data-testid=rn-search]"), "0.8.0");
        Assert.Equal(["0.8.0"], Versions(cut));
        Assert.Equal(["Older change."], All(cut, "[data-testid=rn-entry]").Select(e => e.TextContent.Trim()));

        await TypeAsync(One(cut, "input[data-testid=rn-search]"), "no such words here");
        Assert.NotNull(One(cut, "[data-testid=rn-no-match]"));
        Assert.Equal("No matching entries", One(cut, "[data-testid=rn-count]").TextContent.Trim());
        await ClickAsync(One(cut, "[data-testid=rn-clear]"));
        Assert.Equal(["Unreleased", "0.9.0-beta.1", "0.8.0"], Versions(cut));
        Assert.Empty(All(cut, "mark"));
    }

    [Fact]
    public async Task The_section_filter_shows_only_the_chosen_sections()
    {
        UseCatalog(Development);
        var cut = RenderPage();
        Assert.Equal(["Highlights", "Added", "Changed", "Fixed", "Security"], All(cut, "[data-testid=rn-filter]").Select(f => f.GetAttribute("data-kind")));
        Assert.All(All(cut, "[data-testid=rn-filter]"), f => Assert.Equal("false", f.GetAttribute("aria-pressed")));

        await ClickAsync(One(cut, "[data-testid=rn-filter][data-kind=Fixed]"));

        Assert.Equal("true", One(cut, "[data-testid=rn-filter][data-kind=Fixed]").GetAttribute("aria-pressed"));
        Assert.Equal(["Unreleased", "0.9.0-beta.1"], Versions(cut));
        Assert.Empty(All(cut, "[data-testid=rn-highlights]"));
        Assert.All(All(cut, "[data-testid=rn-section]"), s => Assert.Equal("Fixed", s.GetAttribute("data-kind")));
        Assert.Equal(["The System monitor CPU matches Task Manager.", "Beta fix."], All(cut, "[data-testid=rn-entry]").Select(e => e.TextContent.Trim()));

        // Two sections, together with a search.
        await ClickAsync(One(cut, "[data-testid=rn-filter][data-kind=Highlights]"));
        Assert.NotEmpty(All(cut, "[data-testid=rn-highlights]"));
        await TypeAsync(One(cut, "input[data-testid=rn-search]"), "ctrl");
        Assert.Equal(["Find anything with Ctrl+K."], All(cut, "[data-testid=rn-entry]").Select(e => e.TextContent.Trim()));
    }

    [Fact]
    public async Task Entries_are_rendered_without_html_scripts_images_or_unsafe_links()
    {
        UseCatalog(Development);
        var cut = RenderPage();
        await ClickAsync(One(cut, "[data-testid=rn-filter][data-kind=Security]"));
        var entry = One(cut, "[data-testid=rn-section][data-kind=Security] [data-testid=rn-entry]");

        Assert.Empty(entry.QuerySelectorAll("script"));
        Assert.Empty(entry.QuerySelectorAll("img"));
        Assert.Contains("&lt;script&gt;", entry.InnerHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("javascript:", entry.InnerHtml, StringComparison.OrdinalIgnoreCase);
        var link = Assert.Single(entry.QuerySelectorAll("a"));
        Assert.Equal("https://example.org/docs", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Contains("noopener noreferrer", link.GetAttribute("rel"), StringComparison.Ordinal);

        // Inline code stays code (kept left-to-right in Arabic by css/rtl.css).
        await ClickAsync(One(cut, "[data-testid=rn-filter][data-kind=Security]"));
        await ClickAsync(One(cut, "[data-testid=rn-filter][data-kind=Added]"));
        Assert.Contains("<code>aria-pressed</code>", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Highlighting_marks_matches_inside_markdown_and_keeps_the_text_escaped()
    {
        var html = SafeMarkdown.ToHtml("**Think** toggle `think --fast` and <b>thinking</b>", highlight: "think");
        Assert.Contains("<strong><mark class=\"ci-hl\">Think</mark></strong>", html, StringComparison.Ordinal);
        Assert.Contains("<code><mark class=\"ci-hl\">think</mark> --fast</code>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;b&gt;<mark class=\"ci-hl\">think</mark>ing&lt;/b&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", html, StringComparison.Ordinal);
        // A query of markup characters is matched as text, never written as markup.
        var hostile = SafeMarkdown.ToHtml("a <script> b", highlight: "<script>");
        Assert.DoesNotContain("<script>", hostile, StringComparison.Ordinal);
        Assert.Contains("<mark class=\"ci-hl\">&lt;script&gt;</mark>", hostile, StringComparison.Ordinal);
        Assert.Equal(SafeMarkdown.ToHtml("plain **text**"), SafeMarkdown.ToHtml("plain **text**", highlight: "   "));
    }

    [Fact]
    public void Administrators_see_a_newer_release_from_the_update_check_and_others_do_not()
    {
        UseCatalog(Beta);
        newer.Version = "0.9.0";

        var admin = RenderPage(administrator: true);
        admin.WaitForAssertion(() => Assert.Contains("Newer release available: v0.9.0", One(admin, "[data-testid=rn-newer]").TextContent, StringComparison.Ordinal), Wait);
        Assert.Equal("/admin/updates", One(admin, "[data-testid=rn-open-updates]").GetAttribute("href"));

        var reader = RenderPage(administrator: false);
        Assert.Empty(All(reader, "[data-testid=rn-newer]"));
        Assert.Equal(1, newer.Calls);

        newer.Version = null;
        var upToDate = RenderPage(administrator: true);
        upToDate.WaitForAssertion(() => Assert.Equal(2, newer.Calls), Wait);
        Assert.Empty(All(upToDate, "[data-testid=rn-newer]"));
    }

    [Fact]
    public void Other_languages_localize_the_page_and_say_that_the_notes_are_english()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        UseCatalog(Development);
        var cut = RenderPage();

        Assert.Contains("Versionshinweise", One(cut, "h1").TextContent, StringComparison.Ordinal);
        Assert.Contains("Die Versionshinweise sind auf Englisch geschrieben.", One(cut, "[data-testid=rn-english-note]").TextContent, StringComparison.Ordinal);
        Assert.Contains("In Entwicklung", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Das Wichtigste", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Watch the AI think", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_build_without_notes_says_so()
    {
        UseCatalog(Development, changelog: null);
        var cut = RenderPage();
        Assert.Contains("This build does not include the release notes.", One(cut, "[data-testid=rn-empty]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=rn-search]"));
    }

    [Fact]
    public async Task The_whats_new_indicator_shows_after_an_upgrade_and_opening_the_page_clears_it()
    {
        UseCatalog(Beta);
        store.Rows["user-1"] = new ReleaseNotesSeen("0.8.0", null, DateTimeOffset.UtcNow);
        _ = authentication.SignIn("user-1", administrator: false);
        var state = context.Services.GetRequiredService<WhatsNewState>();

        await state.LoadAsync(CancellationToken.None);
        Assert.True(state.HasUnseen);
        Assert.True(state.ShowNotice);

        var menu = context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice").Add(c => c.HasNews, state.HasUnseen));
        Assert.NotNull(One(menu, "[data-testid=whatsnew-dot]"));
        Assert.Equal("Account menu for alice, new release notes", One(menu, "[data-testid=user-menu]").GetAttribute("aria-label"));
        One(menu, "[data-testid=user-menu]").Click();
        Assert.Equal("/release-notes", One(menu, "[data-testid=menu-release-notes]").GetAttribute("href"));
        // The developers page (the API's URL and docs, MCP) is one click away from every page.
        Assert.Equal("/developers", One(menu, "[data-testid=menu-developers]").GetAttribute("href"));
        Assert.Equal("Developers: API & MCP", One(menu, "[data-testid=menu-developers]").TextContent.Trim());
        Assert.Equal("New", One(menu, "[data-testid=whatsnew-badge]").TextContent.Trim());

        var notice = context.Render<WhatsNewNotice>();
        Assert.Contains("ContextIndex was updated to v0.9.0-beta.1", One(notice, "[data-testid=whatsnew-notice]").TextContent, StringComparison.Ordinal);
        Assert.Equal("/release-notes", One(notice, "[data-testid=whatsnew-open]").GetAttribute("href"));

        // Opening the page marks the installed version as seen: the notice disappears, the store has the version.
        RenderPage();
        notice.WaitForAssertion(() => Assert.Empty(All(notice, "[data-testid=whatsnew-notice]")), Wait);
        Assert.False(state.HasUnseen);
        await StoredAsync(r => r.SeenVersion == "0.9.0-beta.1");

        var after = context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice").Add(c => c.HasNews, state.HasUnseen));
        Assert.Empty(All(after, "[data-testid=whatsnew-dot]"));
        Assert.Equal("Account menu for alice", One(after, "[data-testid=user-menu]").GetAttribute("aria-label"));
    }

    [Fact]
    public async Task The_versions_since_the_last_read_notes_are_marked_and_opened_until_the_next_visit()
    {
        UseCatalog(Development);
        store.Rows["user-1"] = new ReleaseNotesSeen("0.8.0", null, DateTimeOffset.UtcNow);

        var cut = RenderPage();

        // Unreleased (the installed development build) and 0.9.0-beta.1 came after 0.8.0; 0.8.0 itself was read already.
        cut.WaitForAssertion(() => Assert.Equal("New since your last visit: the notes of the versions after v0.8.0 are marked below. New versions: 2.",
            One(cut, "[data-testid=rn-new-since]").TextContent.Trim()), Wait);
        Assert.Equal(["Unreleased", "0.9.0-beta.1"],
            All(cut, "[data-testid=rn-release]").Where(r => r.QuerySelector("[data-testid=rn-new-for-you]") is not null).Select(r => r.GetAttribute("data-version")));
        Assert.Equal("New for you", One(cut, "[data-testid=rn-release][data-version=Unreleased] [data-testid=rn-new-for-you]").TextContent.Trim());
        // A new version's technical changes are open without a click.
        Assert.Equal("true", One(cut, "[data-testid=rn-release][data-version=Unreleased] [data-testid=rn-all-changes]").GetAttribute("aria-expanded"));
        Assert.NotNull(One(cut, "[data-testid=rn-release][data-version=Unreleased]").QuerySelector("[data-testid=rn-changes]"));

        // Opening the page records the installed version as read; the marks stay for this visit.
        await StoredAsync(r => r.SeenVersion == "0.9.0-dev");
        Assert.NotNull(One(cut, "[data-testid=rn-new-since]"));

        // The next visit (a new circuit) has nothing new.
        await using var next = TestHost.Create();
        next.Services.AddLogging();
        next.Services.AddSingleton<FeatureUsageCounters>();
        next.Services.AddSingleton<IReleaseNotesSeenStore>(store);
        next.Services.AddSingleton(options);
        next.Services.AddSingleton<INewerReleaseSource>(newer);
        next.Services.AddSingleton<AuthenticationStateProvider>(authentication);
        next.Services.AddScoped<WhatsNewState>();
        next.Services.AddSingleton(new ReleaseNotesCatalog(Changelog, Development));
        next.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
        var again = next.Render<ReleaseNotesPage>(p => p.AddCascadingValue(authentication.SignIn("user-1", administrator: false)));
        await next.Services.GetRequiredService<WhatsNewState>().LoadAsync(CancellationToken.None);
        again.WaitForAssertion(() => Assert.Equal(3, All(again, "[data-testid=rn-release]").Count), Wait);
        Assert.Empty(All(again, "[data-testid=rn-new-since]"));
        Assert.Empty(All(again, "[data-testid=rn-new-for-you]"));
        Assert.Equal("false", One(again, "[data-testid=rn-release][data-version=Unreleased] [data-testid=rn-all-changes]").GetAttribute("aria-expanded"));
    }

    [Theory]
    [InlineData("0.8.0", new[] { "0.9.0-beta.1" })]
    [InlineData("0.7.0", new[] { "0.9.0-beta.1", "0.8.0" })]
    [InlineData("0.9.0-beta.1", new string[0])]
    [InlineData("not-a-version", new string[0])]
    public void New_versions_are_those_after_the_last_read_up_to_the_installed_one(string seen, string[] expected)
    {
        var catalog = new ReleaseNotesCatalog(Changelog, Beta);
        Assert.Equal(expected, catalog.Releases.Where(r => catalog.IsNewSince(r, seen)).Select(r => r.Label));
        Assert.DoesNotContain(catalog.Releases, r => catalog.IsNewSince(r, null));
    }

    [Theory]
    [InlineData("de", "Neu seit deinem letzten Besuch: Die Hinweise zu den Versionen nach v0.8.0 sind unten markiert. Neue Versionen: 1.", "Neu für dich")]
    [InlineData("pt", "Novidades desde a tua última visita: as notas das versões posteriores a v0.8.0 estão assinaladas abaixo. Novas versões: 1.", "Novo para ti")]
    public void The_new_version_marks_are_localized(string language, string summary, string badge)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        UseCatalog(Beta);
        store.Rows["user-1"] = new ReleaseNotesSeen("0.8.0", null, DateTimeOffset.UtcNow);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(summary, One(cut, "[data-testid=rn-new-since]").TextContent.Trim()), Wait);
        Assert.Equal(badge, One(cut, "[data-testid=rn-new-for-you]").TextContent.Trim());
    }

    [Fact]
    public async Task Dismissing_the_notice_keeps_the_badge_until_the_notes_are_opened()
    {
        UseCatalog(Beta);
        store.Rows["user-1"] = new ReleaseNotesSeen("0.8.0", null, DateTimeOffset.UtcNow);
        _ = authentication.SignIn("user-1", administrator: false);
        var state = context.Services.GetRequiredService<WhatsNewState>();
        await state.LoadAsync(CancellationToken.None);

        var notice = context.Render<WhatsNewNotice>();
        One(notice, "[data-testid=whatsnew-dismiss]").Click();

        notice.WaitForAssertion(() => Assert.Empty(All(notice, "[data-testid=whatsnew-notice]")), Wait);
        Assert.True(state.HasUnseen);
        Assert.False(state.ShowNotice);
        await StoredAsync(r => r.NoticeDismissedVersion == "0.9.0-beta.1");
        Assert.Equal("0.8.0", store.Rows["user-1"].SeenVersion);

        // A new circuit: the badge again, the notice not.
        var evaluation = new ReleaseNotesCatalog(Changelog, Beta).Evaluate(store.Rows["user-1"]);
        Assert.Equal(new WhatsNewEvaluation(HasUnseen: true, ShowNotice: false, RecordBaseline: false), evaluation);
    }

    [Fact]
    public async Task A_user_without_a_record_is_recorded_silently_and_sees_no_indicator()
    {
        UseCatalog(Beta);
        _ = authentication.SignIn("new-user", administrator: false);
        var state = context.Services.GetRequiredService<WhatsNewState>();

        await state.LoadAsync(CancellationToken.None);

        Assert.False(state.HasUnseen);
        Assert.False(state.ShowNotice);
        Assert.Equal("0.9.0-beta.1", store.Rows["new-user"].SeenVersion);
        Assert.Empty(All(context.Render<WhatsNewNotice>(), "[data-testid=whatsnew-notice]"));
    }

    [Theory]
    [InlineData("0.9.0-beta.1", null, false, false)]
    [InlineData("0.9.0", null, false, false)]
    [InlineData("0.8.0", null, true, true)]
    [InlineData("0.9.0-alpha.3", "0.9.0-beta.1", true, false)]
    [InlineData("0.8.0", "0.8.5", true, true)]
    public void Seen_versions_are_compared_by_semver_precedence(string seen, string? dismissed, bool unseen, bool notice)
    {
        var evaluation = new ReleaseNotesCatalog(Changelog, Beta).Evaluate(new ReleaseNotesSeen(seen, dismissed, DateTimeOffset.UtcNow));
        Assert.Equal(unseen, evaluation.HasUnseen);
        Assert.Equal(notice, evaluation.ShowNotice);
        Assert.False(evaluation.RecordBaseline);
        // Development builds of one version line are one version: a new commit is not an update.
        Assert.False(new ReleaseNotesCatalog(Changelog, Development).Evaluate(new ReleaseNotesSeen("0.9.0-dev", null, DateTimeOffset.UtcNow)).HasUnseen);
        Assert.True(new ReleaseNotesCatalog(Changelog, Development).Evaluate(new ReleaseNotesSeen("x", null, DateTimeOffset.UtcNow)).RecordBaseline);
    }

    [Fact]
    public void The_embedded_changelog_is_the_repository_file()
    {
        var embedded = ReleaseNotesCatalog.ReadEmbedded();
        Assert.NotNull(embedded);
        Assert.Equal(File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "CHANGELOG.md")).ReplaceLineEndings(), embedded.ReplaceLineEndings());
        var catalog = ReleaseNotesCatalog.FromEmbeddedResource();
        Assert.True(catalog.Available);
        Assert.Empty(catalog.Document.Warnings);
        Assert.NotEmpty(catalog.Releases);
    }

    [Fact]
    public void Release_notes_are_in_the_navigation_and_its_breadcrumbs()
    {
        var match = NavCatalog.Find("release-notes");
        Assert.NotNull(match);
        Assert.Equal("NavReleaseNotes", match.Value.Entry.LabelKey);
        Assert.Equal("NavWorkspace", match.Value.Section.LabelKey);
        Assert.False(match.Value.Entry.AdminOnly);
    }

    /// <summary>
    /// Waits until user-1's stored row satisfies <paramref name="condition"/>. The write runs on the thread pool after the page or the
    /// notice rendered; a bUnit WaitForAssertion re-checks only when its component renders, so a write that landed after the last render
    /// was seen only when the wait timed out (the test was reported "canceled" after 10 s under load). This checks the store itself.
    /// </summary>
    private async Task StoredAsync(Func<ReleaseNotesSeen, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!(store.Rows.TryGetValue("user-1", out var row) && condition(row)))
        {
            Assert.True(DateTime.UtcNow < deadline, $"The release notes state was not stored: {(store.Rows.TryGetValue("user-1", out var last) ? last : null)}");
            await Task.Delay(20, Xunit.TestContext.Current.CancellationToken);
        }
    }

    private sealed class FakeStore : IReleaseNotesSeenStore
    {
        public ConcurrentDictionary<string, ReleaseNotesSeen> Rows { get; } = new();

        public Task<ReleaseNotesSeen?> GetAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.TryGetValue(userId, out var row) ? row : null);

        public Task<ReleaseNotesSeen> MarkSeenAsync(string userId, string version, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.AddOrUpdate(userId, _ => new ReleaseNotesSeen(version, null, DateTimeOffset.UtcNow), (_, r) => r with { SeenVersion = version }));

        public Task<ReleaseNotesSeen> DismissNoticeAsync(string userId, string version, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.AddOrUpdate(userId, _ => new ReleaseNotesSeen(null, version, DateTimeOffset.UtcNow), (_, r) => r with { NoticeDismissedVersion = version }));
    }

    private sealed class FakeNewerRelease : INewerReleaseSource
    {
        private int calls;

        public string? Version { get; set; }

        public int Calls => calls;

        public Task<string?> GetAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(Version);
        }
    }

    private sealed class FakeAuthentication : AuthenticationStateProvider
    {
        private Task<AuthenticationState> state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

        public Task<AuthenticationState> SignIn(string userId, bool administrator)
        {
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId), new(ClaimTypes.Name, userId) };
            if (administrator) claims.Add(new Claim(ClaimTypes.Role, Roles.Administrator));
            state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));
            return state;
        }

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => state;
    }
}
