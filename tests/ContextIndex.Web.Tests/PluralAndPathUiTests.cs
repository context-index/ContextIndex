// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Localization;
using ContextIndex.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Counts with the plural rules of the UI language ("1 project", not "1 projects"; Arabic with its six forms), the detached HEAD shown
/// as a translated label, and source locations on one line with the file name kept, the full path in the tooltip and left to right.
/// </summary>
public sealed class PluralAndPathUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private IStringLocalizer<SharedResource> L => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    private static void Use(string code)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(code);
        CultureInfo.CurrentCulture = UiLanguages.FormattingCulture(code);
    }

    [Theory]
    [InlineData("en", 0, "other")]
    [InlineData("en", 1, "one")]
    [InlineData("en", 2, "other")]
    [InlineData("de", 1, "one")]
    [InlineData("tr", 1, "one")]
    [InlineData("pt", 0, "other")]
    [InlineData("pt", 1, "one")]
    [InlineData("fr", 0, "one")]
    [InlineData("fr", 1, "one")]
    [InlineData("fr", 2, "other")]
    [InlineData("ar", 0, "zero")]
    [InlineData("ar", 1, "one")]
    [InlineData("ar", 2, "two")]
    [InlineData("ar", 3, "few")]
    [InlineData("ar", 10, "few")]
    [InlineData("ar", 11, "many")]
    [InlineData("ar", 99, "many")]
    [InlineData("ar", 100, "other")]
    [InlineData("ar", 102, "other")]
    [InlineData("ar", 103, "few")]
    [InlineData("ar", 111, "many")]
    [InlineData("ar-SY", 2, "two")]
    public void Plural_rules_follow_cldr(string language, int count, string category) =>
        Assert.Equal(category, PluralRules.Select(language, count));

    [Fact]
    public void Fractions_use_the_other_form_except_in_french()
    {
        Assert.Equal(PluralRules.Other, PluralRules.Select("en", 1.5m));
        Assert.Equal(PluralRules.Other, PluralRules.Select("ar", 1.5m));
        Assert.Equal(PluralRules.One, PluralRules.Select("fr", 1.5m));
    }

    [Theory]
    [InlineData("no files in docs", "{0, plural, =0 {no files} one {# file} other {# files}} in {1}", 0, "docs")]
    [InlineData("1 file in docs", "{0, plural, =0 {no files} one {# file} other {# files}} in {1}", 1, "docs")]
    [InlineData("1,234 files in docs", "{0, plural, =0 {no files} one {# file} other {# files}} in {1}", "1,234", "docs")]
    [InlineData("1 file in docs", "{0, plural, =0 {no files} one {# file} other {# files}} in {1}", "1", "docs")]
    [InlineData("12.3k files in docs", "{0, plural, =0 {no files} one {# file} other {# files}} in {1}", "12.3k", "docs")]
    // A form with another argument, and literal braces outside plural arguments.
    [InlineData("{x} 1 run of shop", "{{x}} {0, plural, one {# run of {1}} other {# runs of {1}}}", 1L, "shop")]
    [InlineData("1 of 2 projects", "{0} of {1, plural, one {# project} other {# projects}}", 1, 2)]
    public void Plural_arguments_take_numbers_preformatted_numbers_exact_forms_and_further_placeholders(string expected, string pattern, object first, object second) =>
        Assert.Equal(expected, PluralFormat.Format(CultureInfo.GetCultureInfo("en"), "en", pattern, first, second));

    [Fact]
    public void An_ordinary_placeholder_is_not_a_plural_argument() => Assert.False(PluralFormat.HasPlural("{0} projects"));

    [Fact]
    public void Counts_use_the_singular_and_the_plural_in_english()
    {
        Use("en");
        Assert.Equal("1 project", L["ProjectCount", 1].Value);
        Assert.Equal("0 projects", L["ProjectCount", 0].Value);
        Assert.Equal("3 projects", L["ProjectCount", 3].Value);
        Assert.Equal("1 local branch · 1 remote", L["GitCounts", 1, 1].Value);
        Assert.Equal("2 local branches · 0 remotes", L["GitCounts", 2, 0].Value);
        Assert.Equal("1 uncommitted file", L["UncommittedFiles", 1].Value);
        Assert.Equal("1,234 projects", L["ProjectCount", 1234.ToString("N0", CultureInfo.CurrentCulture)].Value);
    }

    [Fact]
    public void Arabic_counts_use_all_six_plural_forms()
    {
        Use("ar");
        Assert.Equal("0 مشروع", L["ProjectCount", 0].Value);
        Assert.Equal("مشروع واحد", L["ProjectCount", 1].Value);
        Assert.Equal("مشروعان", L["ProjectCount", 2].Value);
        Assert.Equal("5 مشاريع", L["ProjectCount", 5].Value);
        Assert.Equal("11 مشروعًا", L["ProjectCount", 11].Value);
        Assert.Equal("100 مشروع", L["ProjectCount", 100].Value);
        Assert.Equal("فرع محلي واحد · مستودعان بعيدان", L["GitCounts", 1, 2].Value);
    }

    [Theory]
    [InlineData("de", 1, "1 Projekt")]
    [InlineData("de", 2, "2 Projekte")]
    [InlineData("fr", 0, "0 projet")]
    [InlineData("fr", 1, "1 projet")]
    [InlineData("fr", 2, "2 projets")]
    [InlineData("es", 1, "1 proyecto")]
    [InlineData("it", 1, "1 progetto")]
    [InlineData("pt", 1, "1 projeto")]
    [InlineData("el", 1, "1 έργο")]
    [InlineData("el", 2, "2 έργα")]
    [InlineData("tr", 2, "2 proje")]
    public void Every_language_uses_its_own_plural_forms(string code, int count, string expected)
    {
        Use(code);
        Assert.Equal(expected, L["ProjectCount", count].Value);
    }

    [Fact]
    public void Notifications_choose_the_form_in_the_recipients_language()
    {
        var localizer = new ResxNotificationTextLocalizer(context.Services.GetRequiredService<IStringLocalizerFactory>());
        var notification = new NotificationEvent
        {
            Type = "indexing_file_errors", Title = "1 file(s) of shop failed", Arguments = ["shop", "1"],
        };
        Assert.Equal("1 file of shop failed", localizer.Render("en", notification).Title);
        Assert.Equal("فشل ملف واحد في shop", localizer.Render("ar", notification).Title);
        Assert.Equal("3 files of shop failed", localizer.Render("en", notification with { Arguments = ["shop", "3"] }).Title);
    }

    [Fact]
    public void The_detached_head_is_shown_translated()
    {
        Use("en");
        Assert.Equal("detached HEAD", Ui.Branch(L, SourceRevision.DetachedBranch));
        Assert.Equal("main", Ui.Branch(L, "main"));
        Assert.Equal("1a2b3c4d5e (detached HEAD)", Ui.IndexedRevision(L, SourceRevision.DetachedBranch, "1a2b3c4d5e6f7a8b"));
        Assert.Equal("main @ 1a2b3c4", Ui.IndexedRevision(L, "main", "1a2b3c4d5e6f7a8b", commitLength: 7));
        Assert.Null(Ui.IndexedRevision(L, null, null));
        Use("ar");
        Assert.Equal("HEAD منفصل", Ui.Branch(L, SourceRevision.DetachedBranch));
    }

    [Theory]
    [InlineData("en", "detached HEAD", "1 local branch · 1 remote")]
    [InlineData("ar", "HEAD منفصل", "فرع محلي واحد · مستودع بعيد واحد")]
    public void Folder_editor_shows_a_detached_head_and_git_counts_in_the_ui_language(string code, string detached, string counts)
    {
        Use(code);
        var revision = new SourceRevision(true, @"C:\repo", @"C:\repo\.git", false, SourceRevision.DetachedBranch, "0123456789abcdef", null, false);
        var git = new GitFolderInfo(@"C:\repo", revision, 0, [new GitWorktreeInfo(@"C:\repo", SourceRevision.DetachedBranch, "0123456789abcdef", true),
            new GitWorktreeInfo(@"C:\repo-feature", "feature", "fedcba9876543210", false)], ["main"], ["origin"], null);
        var folder = new SourceFolder { Name = "docs", Path = @"C:\repo", LastIndexedAt = DateTimeOffset.UtcNow, LastIndexedBranch = SourceRevision.DetachedBranch,
            LastIndexedCommit = "0123456789abcdef" };
        var cut = context.Render<FolderEditor>(p => p.Add(c => c.Folder, folder).Add(c => c.ShowGit, true).Add(c => c.Git, git));
        Assert.DoesNotContain(SourceRevision.DetachedBranch, cut.Markup, StringComparison.Ordinal);
        Assert.Contains(detached, cut.Markup, StringComparison.Ordinal);
        Assert.Contains(counts, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Source_locations_keep_the_file_name_and_show_the_full_path_left_to_right()
    {
        Use("ar");
        var location = new EntityLocation(42, "shop", "code", "backend/src/Orders/OrderService.cs", 6, 13, "verified", Branch: SourceRevision.DetachedBranch,
            Commit: "0123456789abcdef");
        var cut = context.Render<LocationLink>(p => p.Add(c => c.Location, location));
        var path = One(cut, "[data-testid=location-path]");
        Assert.Equal("ltr", path.GetAttribute("dir"));
        Assert.Equal("shop/code/backend/src/Orders/", One(cut, ".ci-loc-head").TextContent);
        Assert.Equal("OrderService.cs:6-13", One(cut, ".ci-loc-tail").TextContent);
        var title = path.GetAttribute("title")!;
        Assert.StartsWith("shop/code/backend/src/Orders/OrderService.cs:6-13", title, StringComparison.Ordinal);
        Assert.Contains("HEAD منفصل", title, StringComparison.Ordinal);
        Assert.Contains("0123456789ab", title, StringComparison.Ordinal);
        Assert.Equal(("", "README.md"), Ui.SplitPath("README.md"));
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }
}
