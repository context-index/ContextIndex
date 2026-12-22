// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using static ContextIndex.Web.Tests.Dom;
using AngleSharp.Dom;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.Layout;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The Help icon of the top bar and the Documentation entry of the user menu (<see cref="DocumentationLinks"/>): every mapped docs page
/// exists in <c>docs-site/docs</c>, every screen with the top bar has a page, the address follows the screen and the UI language, and an
/// empty <c>ContextIndex:Documentation:BaseUrl</c> hides both.
/// </summary>
public sealed class DocumentationLinksTests : IAsyncDisposable
{
    private const string Site = DocumentationOptions.DefaultBaseUrl;

    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private static string DocsRoot => Path.Combine(TestHost.RepositoryRoot(), "docs-site", "docs");

    /// <summary>Screens with the top bar that have no page of their own: the help opens the start page of the site.</summary>
    private static readonly string[] WithoutPage = ["/ui-kit"];

    public static TheoryData<string> MappedPages() => new(DocumentationLinks.Pages.Select(p => p.Page).Concat(DocumentationLinks.Topics).Distinct());

    // ------------------------------------------------------------------ the map against the docs site

    [Theory]
    [MemberData(nameof(MappedPages))]
    public void Every_mapped_page_exists_in_the_docs_site(string page)
    {
        var candidates = new[] { page + ".md", page + ".mdx", Path.Combine(page, "index.md"), Path.Combine(page, "index.mdx") }
            .Select(c => Path.Combine(DocsRoot, c.Replace('/', Path.DirectorySeparatorChar)))
            .ToList();
        var file = candidates.FirstOrDefault(File.Exists);
        Assert.True(file is not null, $"No docs page for '{page}': expected one of {string.Join(", ", candidates)}");

        // The address is the file's path: a "slug:" or "id:" in the front matter would move the page away from the link.
        var frontMatter = Regex.Match(File.ReadAllText(file), @"\A---\r?\n(.*?)\r?\n---", RegexOptions.Singleline);
        Assert.True(frontMatter.Success, $"{file} has no front matter");
        Assert.DoesNotMatch(new Regex(@"^(slug|id)\s*:", RegexOptions.Multiline), frontMatter.Groups[1].Value);
    }

    [Fact]
    public void The_release_notes_page_is_generated_by_the_docs_build_and_listed_in_the_side_navigation()
    {
        // Not a file of docs-site/docs: docs-site/scripts/release-notes.cjs writes it from CHANGELOG.md at every build of the site.
        var site = Path.Combine(TestHost.RepositoryRoot(), "docs-site");
        var generator = File.ReadAllText(Path.Combine(site, "scripts", "release-notes.cjs"));
        Assert.Contains($"const DOC_ID = '{ContextIndex.Web.Components.Pages.ReleaseNotesPage.DocsPage}';", generator, StringComparison.Ordinal);
        Assert.Contains($"{{type: 'doc', id: '{ContextIndex.Web.Components.Pages.ReleaseNotesPage.DocsPage}'}}", File.ReadAllText(Path.Combine(site, "sidebars.ts")), StringComparison.Ordinal);
        Assert.Contains("writeReleaseNotesPages(", File.ReadAllText(Path.Combine(site, "docusaurus.config.ts")), StringComparison.Ordinal);
        Assert.Equal("https://docs.contextindex.ch/fr/docs/release-notes",
            DocumentationLinks.ForPage("https://docs.contextindex.ch/", ContextIndex.Web.Components.Pages.ReleaseNotesPage.DocsPage, CultureInfo.GetCultureInfo("fr")));
    }

    [Fact]
    public void Every_entry_of_the_side_navigation_has_a_docs_page()
    {
        var missing = NavCatalog.Sections.SelectMany(s => s.Entries).Where(e => DocumentationLinks.Find(e.Href) is null).Select(e => e.Href).ToList();
        Assert.True(missing.Count == 0, "Side navigation entries without a docs page in DocumentationLinks.Pages: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_screen_with_the_top_bar_has_a_docs_page()
    {
        // The routable components of the web interface except the sign-in, setup and error pages (AuthLayout: no top bar).
        var routes = typeof(MainLayout).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<LayoutAttribute>()?.LayoutType != typeof(AuthLayout))
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>())
            .Select(r => Regex.Replace(r.Template, @"\{[^}]+\}", "x"))
            .Distinct()
            .ToList();
        Assert.Contains("/admin/models", routes);
        var missing = routes.Where(r => DocumentationLinks.Find(r) is null && !WithoutPage.Contains(r)).ToList();
        Assert.True(missing.Count == 0, "Screens without a docs page in DocumentationLinks.Pages: " + string.Join(", ", missing));
        Assert.All(WithoutPage, r => Assert.Contains(r, routes));
    }

    [Fact]
    public void More_specific_routes_come_before_their_parents()
    {
        // The first match wins: "admin/database-connections" must not be shadowed by a route it starts with.
        var pages = DocumentationLinks.Pages;
        for (var i = 0; i < pages.Count; i++)
            for (var j = i + 1; j < pages.Count; j++)
                Assert.False(pages[i].Owns(pages[j].Route), $"'{pages[j].Route}' is below '{pages[i].Route}', which comes first: it never matches");
        Assert.Equal(pages.Count, pages.Select(p => p.Route).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    // ------------------------------------------------------------------ addresses

    [Theory]
    [InlineData("", "en", "https://docs.contextindex.ch/docs/user-guide/overview")]
    [InlineData("admin/models", "en", "https://docs.contextindex.ch/docs/user-guide/models-and-embeddings")]
    [InlineData("admin/models?tab=catalog#profiles", "de", "https://docs.contextindex.ch/de/docs/user-guide/models-and-embeddings")]
    [InlineData("projects/7/statistics", "ar", "https://docs.contextindex.ch/ar/docs/user-guide/projects")]
    [InlineData("search?q=order", "fr", "https://docs.contextindex.ch/fr/docs/user-guide/search")]
    [InlineData("documents/42", "it", "https://docs.contextindex.ch/it/docs/user-guide/search")]
    [InlineData("chat/0b9c4b8e-3b7f-4a52-9f43-1d7a2f6e0c11", "es", "https://docs.contextindex.ch/es/docs/user-guide/ai-chat")]
    [InlineData("admin/users", "pt", "https://docs.contextindex.ch/pt/docs/administration/users-and-access")]
    [InlineData("admin/settings", "el", "https://docs.contextindex.ch/el/docs/administration/settings")]
    [InlineData("monitoring/system", "tr", "https://docs.contextindex.ch/tr/docs/user-guide/system-monitor")]
    [InlineData("admin/database-connections", "en", "https://docs.contextindex.ch/docs/administration/database-connections")]
    [InlineData("admin/database", "en", "https://docs.contextindex.ch/docs/administration/database")]
    [InlineData("plugins/contextindex.dark-mode/overview", "en", "https://docs.contextindex.ch/docs/plugins/dark-mode")]
    [InlineData("plugins/contextindex.dark-mode/settings?tab=colours", "ar", "https://docs.contextindex.ch/ar/docs/plugins/dark-mode")]
    [InlineData("admin/plugins/details/contextindex.amd-acceleration", "de", "https://docs.contextindex.ch/de/docs/plugins/amd-acceleration")]
    [InlineData("admin/plugins/contextindex.nvidia-acceleration", "en", "https://docs.contextindex.ch/docs/plugins/nvidia-acceleration")]
    [InlineData("admin/plugins/store?plugin=contextindex.dark-mode#plugin-catalog", "ar", "https://docs.contextindex.ch/ar/docs/plugins/dark-mode")]
    [InlineData("admin/plugins/store?plugin=example.other", "en", "https://docs.contextindex.ch/docs/administration/plugin-store")]
    [InlineData("admin/plugins/details/example.other", "en", "https://docs.contextindex.ch/docs/administration/plugins")]
    [InlineData("plugins/example.other/page", "en", "https://docs.contextindex.ch/docs/administration/plugin-ui")]
    [InlineData("ui-kit", "en", "https://docs.contextindex.ch/")]
    [InlineData("ui-kit", "de", "https://docs.contextindex.ch/de/")]
    public void The_address_follows_the_screen_and_the_language(string path, string culture, string expected) =>
        Assert.Equal(expected, DocumentationLinks.For(Site, path, CultureInfo.GetCultureInfo(culture)));

    [Theory]
    [InlineData("https://docs.example.org", "https://docs.example.org/de/docs/user-guide/projects")]
    [InlineData("https://docs.example.org/contextindex", "https://docs.example.org/contextindex/de/docs/user-guide/projects")]
    [InlineData("  https://docs.example.org/contextindex//?x=1#top ", "https://docs.example.org/contextindex/de/docs/user-guide/projects")]
    [InlineData("http://intranet.local:8080/docs-mirror/", "http://intranet.local:8080/docs-mirror/de/docs/user-guide/projects")]
    public void Any_base_address_works_with_or_without_a_trailing_slash(string baseUrl, string expected) =>
        Assert.Equal(expected, DocumentationLinks.For(baseUrl, "projects", CultureInfo.GetCultureInfo("de-CH")));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("docs.example.org")]
    [InlineData("/docs")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://docs.example.org/")]
    public void Without_a_valid_base_address_there_is_no_link(string? baseUrl)
    {
        Assert.Null(DocumentationLinks.For(baseUrl, "projects", CultureInfo.GetCultureInfo("en")));
        Assert.Null(DocumentationLinks.StartPage(baseUrl, CultureInfo.GetCultureInfo("en")));
        Assert.Null(DocumentationLinks.ForPage(baseUrl, DocumentationLinks.CliInstallPage, CultureInfo.GetCultureInfo("en")));
    }

    [Theory]
    [InlineData("en", "https://docs.contextindex.ch/docs/cli/install")]
    [InlineData("ar", "https://docs.contextindex.ch/ar/docs/cli/install")]
    [InlineData("pt-PT", "https://docs.contextindex.ch/pt/docs/cli/install")]
    public void An_inline_topic_link_follows_the_ui_language(string culture, string expected) =>
        Assert.Equal(expected, DocumentationLinks.ForPage(Site, DocumentationLinks.CliInstallPage, CultureInfo.GetCultureInfo(culture)));

    [Fact]
    public void The_default_is_the_project_site_and_an_empty_value_turns_it_off()
    {
        Assert.Equal("https://docs.contextindex.ch/", new ContextIndexOptions().Documentation.BaseUrl);

        var options = new ContextIndexOptions();
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ContextIndex:Documentation:BaseUrl"] = "" }).Build()
            .GetSection(ContextIndexOptions.SectionName).Bind(options);
        Assert.Equal("", options.Documentation.BaseUrl);
        Assert.Null(DocumentationLinks.For(options.Documentation.BaseUrl, "projects", CultureInfo.GetCultureInfo("en")));
    }

    // ------------------------------------------------------------------ the version of the documentation

    private static ProductBuild Build(string informationalVersion, string channel) =>
        ProductInfo.Parse(informationalVersion, channel, null, null, null);

    [Theory]
    [InlineData("0.9.0", "stable", "0.9")]
    [InlineData("0.9.3", "stable", "0.9")]
    [InlineData("0.9.0-beta.7", "prerelease", "0.9")]
    [InlineData("0.10.0-rc.1", "prerelease", "0.10")]
    [InlineData("1.2.3", "stable", "1.2")]
    [InlineData("0.9.0-dev+0123456789abcdef", "dev", "next")]
    [InlineData("0.9.0", "dev", "next")]
    public void The_help_links_open_the_version_of_the_running_build(string version, string channel, string expected) =>
        Assert.Equal(expected, new DocumentationOptions().ResolveVersion(Build(version, channel)));

    [Theory]
    [InlineData("latest", null)]
    [InlineData(" LATEST ", null)]
    [InlineData("next", "next")]
    [InlineData("Next", "next")]
    [InlineData("0.8", "0.8")]
    [InlineData("12.34", "12.34")]
    // Not a version: the build's own is used, so a typo never breaks the help links.
    [InlineData("0.9.1", "0.9")]
    [InlineData("../x", "0.9")]
    [InlineData("", "0.9")]
    [InlineData(null, "0.9")]
    public void The_version_can_be_pinned_and_a_wrong_value_falls_back_to_the_build(string? configured, string? expected) =>
        Assert.Equal(expected, new DocumentationOptions { Version = configured }.ResolveVersion(Build("0.9.3", "stable")));

    [Fact]
    public void The_version_is_read_from_the_configuration_and_unset_by_default()
    {
        Assert.Null(new ContextIndexOptions().Documentation.Version);
        var options = new ContextIndexOptions();
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ContextIndex:Documentation:Version"] = "0.8" }).Build()
            .GetSection(ContextIndexOptions.SectionName).Bind(options);
        Assert.Equal("0.8", options.Documentation.ResolveVersion(Build("0.9.3", "stable")));
    }

    [Theory]
    [InlineData("admin/models", "en", "0.9", "https://docs.contextindex.ch/docs/0.9/user-guide/models-and-embeddings")]
    [InlineData("admin/models", "de", "0.9", "https://docs.contextindex.ch/de/docs/0.9/user-guide/models-and-embeddings")]
    [InlineData("search?q=order", "ar", "next", "https://docs.contextindex.ch/ar/docs/next/user-guide/search")]
    [InlineData("admin/models", "en", null, "https://docs.contextindex.ch/docs/user-guide/models-and-embeddings")]
    // A screen without a page opens the site's start page, which is the same for every version.
    [InlineData("ui-kit", "de", "0.9", "https://docs.contextindex.ch/de/")]
    // Only a version folder is added to the address, whatever the caller passes.
    [InlineData("projects", "en", "../../etc", "https://docs.contextindex.ch/docs/user-guide/projects")]
    [InlineData("projects", "en", "0.9/x", "https://docs.contextindex.ch/docs/user-guide/projects")]
    [InlineData("projects", "en", "", "https://docs.contextindex.ch/docs/user-guide/projects")]
    public void A_link_carries_the_version_it_is_asked_for(string path, string culture, string? version, string expected) =>
        Assert.Equal(expected, DocumentationLinks.For(Site, path, CultureInfo.GetCultureInfo(culture), version));

    [Fact]
    public void An_inline_topic_link_and_the_start_page_follow_the_same_rules()
    {
        Assert.Equal("https://docs.contextindex.ch/pt/docs/0.9/cli/install",
            DocumentationLinks.ForPage(Site, DocumentationLinks.CliInstallPage, CultureInfo.GetCultureInfo("pt-PT"), "0.9"));
        Assert.Equal("https://docs.contextindex.ch/docs/next/getting-started/first-run-setup",
            DocumentationLinks.ForPage(Site, DocumentationLinks.FirstRunSetupPage, CultureInfo.GetCultureInfo("en"), "next"));
        Assert.Equal("https://docs.contextindex.ch/fr/", DocumentationLinks.StartPage(Site, CultureInfo.GetCultureInfo("fr")));
    }

    [Fact]
    public void The_help_icon_opens_the_page_in_the_version_it_is_given()
    {
        UseCulture("en");
        Navigate("search");
        var cut = context.Render<HelpLink>(p => p.Add(c => c.BaseUrl, Site).Add(c => c.Version, "0.9"));
        Assert.Equal(Site + "docs/0.9/user-guide/search", One(cut, "a[data-testid=help-link]").GetAttribute("href"));
    }

    [Fact]
    public void The_documentation_site_is_versioned_by_the_same_folder_names()
    {
        // docs-site/scripts/docs-versions.cjs: the latest release is unprefixed, the others and main (next) are folders of docs/. The names the
        // application links to must be the names the site builds.
        var script = File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "docs-site", "scripts", "docs-versions.cjs"));
        Assert.Contains("name === 'current' ? 'next' : name", script, StringComparison.Ordinal);
        Assert.Equal("next", DocumentationOptions.NextVersion);
        Assert.True(DocumentationOptions.IsVersionFolder("0.9"));
        Assert.True(DocumentationOptions.IsVersionFolder("next"));
        Assert.False(DocumentationOptions.IsVersionFolder("latest"));
    }

    // ------------------------------------------------------------------ the Help icon

    [Theory]
    [InlineData("admin/models", "en", "https://docs.contextindex.ch/docs/user-guide/models-and-embeddings",
        "Help: documentation for this page", "(opens in a new tab)")]
    [InlineData("projects", "de", "https://docs.contextindex.ch/de/docs/user-guide/projects",
        "Hilfe: Dokumentation zu dieser Seite", "(öffnet in einem neuen Tab)")]
    [InlineData("chat", "ar", "https://docs.contextindex.ch/ar/docs/user-guide/ai-chat",
        "المساعدة: توثيق هذه الصفحة", "(يُفتح في علامة تبويب جديدة)")]
    [InlineData("admin/users", "pt", "https://docs.contextindex.ch/pt/docs/administration/users-and-access",
        "Ajuda: documentação desta página", "(abre num novo separador)")]
    public void Help_icon_opens_the_page_of_the_screen_in_a_new_tab(string path, string culture, string href, string title, string newTab)
    {
        UseCulture(culture);
        Navigate(path);
        var cut = context.Render<HelpLink>(p => p.Add(c => c.BaseUrl, Site));

        var link = One(cut, "a[data-testid=help-link]");
        Assert.Equal(href, link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        Assert.Equal(title, link.GetAttribute("title"));
        Assert.Equal($"{title} {newTab}", link.GetAttribute("aria-label"));
        // Looks like the icon buttons of the top bar: a secondary icon button with the question mark (the glyph is not mirrored in Arabic).
        Assert.Contains("ci-btn-secondary", link.ClassName, StringComparison.Ordinal);
        Assert.Contains("ci-btn-icon", link.ClassName, StringComparison.Ordinal);
        Assert.Equal(Icons.Help, One(cut, "a[data-testid=help-link] svg path").GetAttribute("d"));
    }

    [Fact]
    public void Help_icon_follows_the_navigation()
    {
        UseCulture("en");
        Navigate("search");
        var cut = context.Render<HelpLink>(p => p.Add(c => c.BaseUrl, Site));
        Assert.Equal(Site + "docs/user-guide/search", One(cut, "a[data-testid=help-link]").GetAttribute("href"));

        Navigate("admin/audit");
        cut.WaitForAssertion(() =>
            Assert.Equal(Site + "docs/administration/security-and-audit", One(cut, "a[data-testid=help-link]").GetAttribute("href")));

        Navigate("ui-kit");
        cut.WaitForAssertion(() => Assert.Equal(Site, One(cut, "a[data-testid=help-link]").GetAttribute("href")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    public void Help_icon_is_hidden_without_a_documentation_address(string? baseUrl)
    {
        UseCulture("en");
        Navigate("projects");
        var cut = context.Render<HelpLink>(p => p.Add(c => c.BaseUrl, baseUrl));
        Assert.Empty(All(cut, "[data-testid=help-link]"));
        Assert.Equal("", cut.Markup.Trim());
    }

    // ------------------------------------------------------------------ the user menu

    [Theory]
    [InlineData("en", "https://docs.contextindex.ch/", "Documentation")]
    [InlineData("de", "https://docs.contextindex.ch/de/", "Dokumentation")]
    [InlineData("ar", "https://docs.contextindex.ch/ar/", "التوثيق")]
    [InlineData("tr", "https://docs.contextindex.ch/tr/", "Dokümantasyon")]
    public void User_menu_opens_the_documentation_start_page(string culture, string href, string label)
    {
        UseCulture(culture);
        var cut = context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice").Add(c => c.DocumentationBaseUrl, Site));
        One(cut, "[data-testid=user-menu]").Click();

        var entry = One(cut, "a[data-testid=menu-documentation]");
        Assert.Equal(href, entry.GetAttribute("href"));
        Assert.Equal("_blank", entry.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", entry.GetAttribute("rel"));
        Assert.Equal("menuitem", entry.GetAttribute("role"));
        Assert.Equal(label, entry.QuerySelector(".ci-menu-item-text > span")!.ChildNodes[0].TextContent.Trim());
        Assert.NotNull(entry.QuerySelector(".ci-sr-only"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void User_menu_has_no_documentation_entry_without_an_address(string? baseUrl)
    {
        UseCulture("en");
        var cut = context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice").Add(c => c.DocumentationBaseUrl, baseUrl));
        One(cut, "[data-testid=user-menu]").Click();
        Assert.NotEmpty(All(cut, "[data-testid=menu-release-notes]"));
        Assert.Empty(All(cut, "[data-testid=menu-documentation]"));
    }

    [Theory]
    [InlineData("en", "Performance report")]
    [InlineData("de", "Leistungsbericht")]
    [InlineData("ar", "تقرير الأداء")]
    [InlineData("el", "Αναφορά επιδόσεων")]
    [InlineData("es", "Informe de rendimiento")]
    [InlineData("fr", "Rapport de performances")]
    [InlineData("it", "Rapporto sulle prestazioni")]
    [InlineData("pt", "Relatório de desempenho")]
    [InlineData("tr", "Performans raporu")]
    public void Performance_report_opens_in_the_current_language_and_counts_the_click(string culture, string label)
    {
        UseCulture(culture);
        var counters = new FeatureUsageCounters();
        this.context.Services.AddSingleton(counters);
        var menu = this.context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice"));
        One(menu, "[data-testid=user-menu]").Click();
        var entry = One(menu, "a[data-ui-id='user-menu.performance-report']");
        Assert.Equal($"https://performance.contextindex.ch/{culture}/", entry.GetAttribute("href"));
        Assert.Equal("_blank", entry.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", entry.GetAttribute("rel"));
        Assert.StartsWith(label, entry.TextContent.Trim(), StringComparison.Ordinal);
        Assert.NotNull(entry.QuerySelector(".ci-sr-only"));
        Assert.Empty(counters.Snapshot());
        entry.Click();
        Assert.Equal(1, counters.Snapshot()["feature:user-menu.performance-report.opened"]);
    }

    [Theory]
    [InlineData("en", "(opens in a new tab)")]
    [InlineData("ar", "(يُفتح في علامة تبويب جديدة)")]
    [InlineData("de", "(öffnet in einem neuen Tab)")]
    [InlineData("el", "(ανοίγει σε νέα καρτέλα)")]
    [InlineData("es", "(se abre en una pestaña nueva)")]
    [InlineData("fr", "(s'ouvre dans un nouvel onglet)")]
    [InlineData("it", "(si apre in una nuova scheda)")]
    [InlineData("pt", "(abre num novo separador)")]
    [InlineData("tr", "(yeni sekmede açılır)")]
    public void GitHub_follows_the_performance_report_and_counts_the_click(string culture, string newTabHint)
    {
        UseCulture(culture);
        var counters = new FeatureUsageCounters();
        this.context.Services.AddSingleton(counters);
        var menu = this.context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice"));
        One(menu, "[data-testid=user-menu]").Click();
        var link = One(menu, "[data-ui-id='user-menu.performance-report'] + a[data-ui-id='user-menu.github']");
        Assert.Equal("https://github.com/context-index/ContextIndex", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        Assert.Equal("menuitem", link.GetAttribute("role"));
        Assert.Equal("-1", link.GetAttribute("tabindex"));
        Assert.Equal($"GitHub {newTabHint}", link.TextContent.Trim());
        Assert.Equal($"GitHub {newTabHint}", link.GetAttribute("title"));
        Assert.Empty(counters.Snapshot());
        link.Click();
        Assert.Equal(1, counters.Snapshot()["feature:user-menu.github.opened"]);
    }

    // ------------------------------------------------------------------ the top bar

    [Fact]
    public void Top_bar_shows_the_help_icon_between_the_theme_and_the_user_menu()
    {
        UseCulture("en");
        context.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
        Navigate("admin/models");
        var cut = context.Render<TopBar>(p => p.Add(c => c.Crumbs, [new Crumb("AI"), new Crumb("Models")]).Add(c => c.UserName, "alice")
            .Add(c => c.DocumentationBaseUrl, Site));
        var tools = One(cut, ".ci-topbar-tools").Children.Select(e => e.GetAttribute("data-testid") ?? e.ClassName).ToList();
        var help = tools.IndexOf("help-link");
        Assert.True(tools.IndexOf("theme-switch") >= 0 && help > tools.IndexOf("theme-switch"), string.Join(", ", tools));
        Assert.Equal(Site + "docs/user-guide/models-and-embeddings", One(cut, "[data-testid=help-link]").GetAttribute("href"));

        var hidden = context.Render<TopBar>(p => p.Add(c => c.Crumbs, [new Crumb("AI")]).Add(c => c.UserName, "alice").Add(c => c.DocumentationBaseUrl, ""));
        Assert.Empty(All(hidden, "[data-testid=help-link]"));
    }

    private void Navigate(string path) => context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/" + path);

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }
}
