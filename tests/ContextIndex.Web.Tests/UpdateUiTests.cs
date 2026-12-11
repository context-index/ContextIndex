// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>Release notes from GitHub are untrusted: rendered without HTML, images or unsafe links; the timeline is localized.</summary>
public sealed class UpdateUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public UpdateUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private const string Hostile = """
        # Title
        <script>alert('x')</script>
        <img src="https://tracker.example/pixel.gif" onerror="alert(1)">
        [click](javascript:alert(1)) [data](data:text/html;base64,PHNjcmlwdD4=) [ok](https://github.com/acme/contextindex/pull/1)
        ![logo](https://tracker.example/logo.png)
        <a href="https://evil.example" onclick="steal()">raw link</a>
        https://example.org/autolink and <https://example.org/angle>
        """;

    [Fact]
    public void Markdown_is_rendered_without_html_scripts_images_or_unsafe_links()
    {
        var html = SafeMarkdown.ToHtml(Hostile);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data:text", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"https://evil.example", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"https://github.com/acme/contextindex/pull/1\" rel=\"noopener noreferrer nofollow\" target=\"_blank\">ok</a>", html, StringComparison.Ordinal);
        Assert.Contains("href=\"https://example.org/autolink\"", html, StringComparison.Ordinal);
        Assert.Contains("href=\"https://example.org/angle\"", html, StringComparison.Ordinal);
        // The page's own headings stay above the notes' headings.
        Assert.Contains("<h3", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<h1", html, StringComparison.Ordinal);
        Assert.Equal("", SafeMarkdown.ToHtml(null));
        Assert.Equal("", SafeMarkdown.ToHtml("   "));
    }

    [Fact]
    public void Every_element_of_rendered_notes_is_on_an_allow_list()
    {
        var parser = new AngleSharp.Html.Parser.HtmlParser();
        var document = parser.ParseDocument("<body>" + SafeMarkdown.ToHtml(Hostile + "\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n- [x] done\n\n```\ncode\n```\n") + "</body>");
        string[] allowed = ["P", "A", "H3", "H4", "H5", "H6", "UL", "OL", "LI", "CODE", "PRE", "EM", "STRONG", "DEL", "TABLE", "THEAD", "TBODY", "TR", "TH", "TD", "INPUT", "BR", "HR", "BLOCKQUOTE"];
        foreach (var element in document.Body!.QuerySelectorAll("*"))
        {
            Assert.Contains(element.TagName, allowed);
            foreach (var attribute in element.Attributes)
                Assert.False(attribute.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase), attribute.Name);
            if (element.TagName == "INPUT") Assert.Equal("checkbox", element.GetAttribute("type"));
            if (element.TagName == "A") Assert.StartsWith("http", element.GetAttribute("href"), StringComparison.Ordinal);
        }
    }

    private static ReleaseInfo Release(string version, bool prerelease, string notes) =>
        new("v" + version, version, "ContextIndex " + version, prerelease, new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.Zero),
            "https://github.com/acme/contextindex/releases/tag/v" + version, notes, []);

    [Fact]
    public void The_timeline_marks_installed_latest_and_prerelease_versions()
    {
        var cut = context.Render<ReleaseTimeline>(p => p
            .Add(c => c.Releases, [Release("1.3.0-rc.1", true, "rc"), Release("1.2.0", false, "## Fixed\n\n- <b>bold</b>"), Release("1.1.0", false, "")])
            .Add(c => c.InstalledVersion, "1.1.0")
            .Add(c => c.LatestVersion, "1.3.0-rc.1"));
        var items = cut.FindAll("[data-testid=update-release]");
        Assert.Equal(["1.3.0-rc.1", "1.2.0", "1.1.0"], items.Select(i => i.GetAttribute("data-version")));
        Assert.Contains("Latest", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Prerelease", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Installed", items[2].TextContent, StringComparison.Ordinal);
        Assert.Contains("&lt;b&gt;bold&lt;/b&gt;", items[1].InnerHtml, StringComparison.Ordinal);
        Assert.All(cut.FindAll("a[target=_blank]"), a => Assert.Contains("noopener", a.GetAttribute("rel"), StringComparison.Ordinal));
    }

    [Fact]
    public void The_timeline_marks_releases_with_a_security_section()
    {
        var cut = context.Render<ReleaseTimeline>(p => p
            .Add(c => c.Releases, [Release("1.3.0", false, "### Added\n\n- feature"), Release("1.2.0", false, "### Security\n\n- Fixed a path traversal.")])
            .Add(c => c.InstalledVersion, "1.1.0"));
        var items = cut.FindAll("[data-testid=update-release]");
        Assert.Null(items[0].QuerySelector("[data-testid=update-release-security]"));
        Assert.Equal("Security", items[1].QuerySelector("[data-testid=update-release-security]")!.TextContent.Trim());

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pt");
        var localized = context.Render<ReleaseTimeline>(p => p.Add(c => c.Releases, [Release("1.2.0", false, "## Security\n\nFixed.")]));
        Assert.Equal("Segurança", localized.Find("[data-testid=update-release-security]").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "update.available", "Update available: ContextIndex 1.3.0")]
    [InlineData("en", "update.security", "Security update available: ContextIndex 1.3.0")]
    [InlineData("de", "update.security", "Sicherheitsupdate verfügbar: ContextIndex 1.3.0")]
    [InlineData("pt", "update.security", "Atualização de segurança disponível: ContextIndex 1.3.0")]
    public void The_bell_names_a_security_update(string language, string kind, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var localizer = context.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>();
        Assert.Equal(expected, MonitoringUi.NotificationTitle(localizer, kind, null, "ContextIndex 1.3.0"));
    }

    [Fact]
    public void The_timeline_is_localized_and_has_an_empty_state()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var cut = context.Render<ReleaseTimeline>(p => p.Add(c => c.Releases, [Release("1.2.0", true, "")]).Add(c => c.InstalledVersion, "1.2.0"));
        Assert.Contains("Installiert", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Vorabversion", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Auf GitHub ansehen", cut.Markup, StringComparison.Ordinal);

        var empty = context.Render<ReleaseTimeline>(p => p.Add(c => c.Releases, []));
        Assert.Contains("Keine Release-Informationen", empty.Markup, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
