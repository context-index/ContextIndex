// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using AngleSharp.Dom;
using System.Resources;
using System.Text.RegularExpressions;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The side navigation's sections (<see cref="NavCatalog"/>, <see cref="SideNav"/>): Workspace, Monitoring, AI, Developers and
/// Administration in this order with their entries for administrators and other users (a section with administrator entries only is
/// left out, heading included), the "API docs" entry that opens /api/docs in a new tab, the breadcrumb lookup, the accent headings
/// and their contrast, and the section names in every UI language.
/// </summary>
public sealed class SideNavUiTests : IAsyncDisposable
{
    private static readonly string WebRoot = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web");
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);
    private readonly BunitContext context = TestHost.Create();

    private static readonly (string Section, string[] Hrefs)[] AdminLayout =
    [
        ("NavWorkspace", ["/", "/projects", "/search", "/explore", "/impact", "/graph", "/chat", "/support", "/release-notes"]),
        ("Monitoring", ["/indexing", "/operations", "/monitoring/system", "/monitoring/mcp", "/monitoring/chat", "/monitoring/api", "/monitoring/tokens", "/monitoring/search",
            "/reports", "/account/usage", "/account/notifications"]),
        ("NavAi", ["/admin/models", "/admin/ai-models", "/monitoring/models"]),
        ("NavDevelopers", ["/developers", "/api/docs", "/account/api-keys", "/account/agent", "/admin/oauth-clients"]),
        ("Administration", ["/admin/plugins", "/admin/users", "/admin/sign-in", "/admin/client-agents", "/admin/audit", "/admin/diagnostics", "/admin/monitoring", "/admin/observability", "/admin/logs", "/admin/notifications", "/admin/database-connections",
            "/admin/database", "/admin/settings", "/admin/usage-statistics", "/admin/updates"]),
    ];

    private static readonly (string Section, string[] Hrefs)[] ReaderLayout =
    [
        ("NavWorkspace", ["/", "/projects", "/search", "/explore", "/impact", "/graph", "/chat", "/support", "/release-notes"]),
        ("Monitoring", ["/indexing", "/reports", "/account/usage", "/account/notifications"]),
        ("NavDevelopers", ["/developers", "/api/docs", "/account/api-keys", "/account/agent"]),
    ];

    public SideNavUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private IRenderedComponent<SideNav> Render(bool administrator, bool collapsed = false) =>
        context.Render<SideNav>(p => p.Add(c => c.IsAdministrator, administrator).Add(c => c.Collapsed, collapsed));

    /// <summary>Section heading keys (from the heading ids) with the hrefs of their links, in document order.</summary>
    private static (string Section, string[] Hrefs)[] Layout(IRenderedComponent<SideNav> cut) =>
        All(cut, ".ci-sidenav-section").Select(s => (
            s.QuerySelector(".ci-sidenav-heading")!.Id!["nav-".Length..],
            s.QuerySelectorAll("a.ci-nav-link").Select(a => a.GetAttribute("href")!).ToArray())).ToArray();

    private static void AssertLayout((string Section, string[] Hrefs)[] expected, (string Section, string[] Hrefs)[] actual)
    {
        Assert.Equal(expected.Select(e => e.Section), actual.Select(a => a.Section));
        foreach (var ((section, hrefs), (_, actualHrefs)) in expected.Zip(actual)) Assert.True(hrefs.SequenceEqual(actualHrefs), $"{section}: {string.Join(", ", actualHrefs)}");
    }

    [Fact]
    public void Administrator_sees_workspace_monitoring_ai_developers_and_administration_in_this_order()
    {
        var cut = Render(administrator: true);
        AssertLayout(AdminLayout, Layout(cut));
        Assert.Equal(["Workspace", "Monitoring", "AI", "Developers", "Administration"], All(cut, ".ci-sidenav-heading").Select(h => h.TextContent));
        // Every list is named by its heading.
        Assert.All(All(cut, ".ci-sidenav-section"), s => Assert.Equal(s.QuerySelector(".ci-sidenav-heading")!.Id, s.QuerySelector("ul")!.GetAttribute("aria-labelledby")));
    }

    [Fact]
    public void Other_users_see_no_section_whose_entries_are_all_for_administrators()
    {
        var cut = Render(administrator: false);
        AssertLayout(ReaderLayout, Layout(cut));
        Assert.Null(cut.Nodes.QuerySelector("#nav-NavAi"));
        Assert.Null(cut.Nodes.QuerySelector("#nav-Administration"));
        Assert.DoesNotContain(All(cut, ".ci-sidenav-heading"), h => h.TextContent is "AI" or "Administration");
        // Every visible entry is one a reader may open; the catalog marks the rest.
        Assert.All(NavCatalog.Sections.SelectMany(s => s.Entries).Where(e => !ReaderLayout.SelectMany(r => r.Hrefs).Contains(e.Href)),
            e => Assert.True(e.AdminOnly, e.Href));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Api_docs_opens_in_a_new_tab_with_an_external_mark_and_says_so(bool collapsed)
    {
        var cut = Render(administrator: false, collapsed);
        var link = One(cut, "a.ci-nav-link[href='/api/docs']");
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener", link.GetAttribute("rel"));
        Assert.Equal("API docs", link.QuerySelector(".ci-nav-label")!.TextContent);
        Assert.Equal("(opens in a new tab)", link.QuerySelector(".ci-sr-only")!.TextContent.Trim());
        Assert.Equal(Icons.External, link.QuerySelector("svg.ci-nav-newtab path")!.GetAttribute("d"));
        Assert.Equal("true", link.QuerySelector("svg.ci-nav-newtab")!.GetAttribute("aria-hidden"));
        Assert.Equal(collapsed ? "API docs (opens in a new tab)" : null, link.GetAttribute("title"));
        Assert.Null(link.GetAttribute("aria-current"));
        // The only new-tab entry; the application's pages stay router links.
        Assert.Single(All(cut, "a.ci-nav-link[target]"));
    }

    [Fact]
    public void Only_the_most_specific_entry_is_active_on_the_plugin_store_and_the_plugins_page()
    {
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/admin/plugins/store?plugin=contextindex.dark-mode");
        var cut = Render(administrator: true);
        Assert.Equal(["/admin/plugins"], All(cut, "a.ci-nav-active").Select(a => a.GetAttribute("href")));
        navigation.NavigateTo("/admin/plugins?tab=installed#plugin-catalog");
        cut.Render();
        Assert.Equal(["/admin/plugins"], All(cut, "a.ci-nav-active").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public void Api_docs_is_never_the_active_entry_and_the_other_entries_still_are()
    {
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/developers");
        var cut = Render(administrator: true);
        Assert.Equal(["/developers"], All(cut, "a.ci-nav-active").Select(a => a.GetAttribute("href")));
        navigation.NavigateTo("/api/docs");
        cut.Render();
        Assert.Empty(All(cut, "a.ci-nav-active"));
    }

    [Fact]
    public void Every_entry_is_found_for_breadcrumbs_in_its_own_section()
    {
        foreach (var section in NavCatalog.Sections)
            foreach (var entry in section.Entries)
            {
                var match = NavCatalog.Find(entry.Href.TrimStart('/'));
                Assert.NotNull(match);
                Assert.Equal((section.LabelKey, entry.Href), (match.Value.Section.LabelKey, match.Value.Entry.Href));
            }
        Assert.Equal(("NavDevelopers", "NavApiDocs"), NavCatalog.Find("api/docs") is { } docs ? (docs.Section.LabelKey, docs.Entry.LabelKey) : default);
        Assert.Equal("NavAi", NavCatalog.Find("monitoring/models?range=24h")!.Value.Section.LabelKey);
        Assert.Equal("Monitoring", NavCatalog.Find("monitoring/chat")!.Value.Section.LabelKey);
        Assert.Equal("Monitoring", NavCatalog.Find("reports")!.Value.Section.LabelKey);
        Assert.Equal("Administration", NavCatalog.Find("admin/plugins/sample")!.Value.Section.LabelKey);
        Assert.True(NavCatalog.IsNewTab("/api/docs"));
        Assert.False(NavCatalog.IsNewTab("/developers"));
        Assert.Single(NavCatalog.Sections.SelectMany(s => s.Entries), e => e.NewTab);
    }

    /// <summary>The heading keys of the open sections.</summary>
    private static string[] Open(IRenderedComponent<SideNav> cut) =>
        All(cut, "details.ci-sidenav-section[open] > summary").Select(s => s.Id!["nav-".Length..]).ToArray();

    [Fact]
    public void Only_the_first_section_and_the_one_of_the_current_page_start_open()
    {
        var cut = Render(administrator: true);
        Assert.Equal(["NavWorkspace"], Open(cut));
        // Every section's heading is its toggle, with a stable UI id.
        Assert.Equal(AdminLayout.Select(s => s.Section), All(cut, "summary[data-ui-id='layout.sidebar.section-toggle']").Select(s => s.GetAttribute("data-ui-key")));

        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/admin/settings?tab=general");
        cut.WaitForAssertion(() => Assert.Equal(["NavWorkspace", "Administration"], Open(cut)), TestHost.Wait);
        // A full load of such a page opens its section at once.
        Assert.Equal(["NavWorkspace", "Administration"], Open(Render(administrator: true)));
    }

    [Fact]
    public void A_toggle_is_kept_across_navigation_and_stored_and_the_icon_rail_shows_every_entry()
    {
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        var cut = Render(administrator: true);
        cut.Find("#nav-Monitoring").Click();
        cut.Find("#nav-NavWorkspace").Click();
        Assert.Equal(["Monitoring"], Open(cut));
        Assert.Contains(context.JSInterop.Invocations["localStorage.setItem"], i => Equals(i.Arguments[0], "ci-nav-Monitoring") && Equals(i.Arguments[1], "1"));
        Assert.Contains(context.JSInterop.Invocations["localStorage.setItem"], i => Equals(i.Arguments[0], "ci-nav-NavWorkspace") && Equals(i.Arguments[1], "0"));

        // Navigation opens the target's section and closes none.
        navigation.NavigateTo("/developers");
        cut.WaitForAssertion(() => Assert.Equal(["Monitoring", "NavDevelopers"], Open(cut)), TestHost.Wait);
        // Closed by hand, the current page's section stays closed until the page moves to another entry.
        cut.Find("#nav-NavDevelopers").Click();
        navigation.NavigateTo("/developers?tab=mcp");
        Assert.Equal(["Monitoring"], Open(cut));

        var rail = Render(administrator: true, collapsed: true);
        Assert.Equal(AdminLayout.Select(s => s.Section), Open(rail));
        Assert.All(All(rail, "summary"), s => Assert.Equal("-1", s.GetAttribute("tabindex")));
    }

    [Fact]
    public void A_stored_choice_is_restored_but_never_hides_the_current_page()
    {
        context.JSInterop.Setup<string?>("localStorage.getItem", "ci-nav-NavWorkspace").SetResult("0");
        context.JSInterop.Setup<string?>("localStorage.getItem", "ci-nav-NavAi").SetResult("1");
        context.JSInterop.Setup<string?>("localStorage.getItem", "ci-nav-Administration").SetResult("0");
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/admin/users");
        var cut = Render(administrator: true);
        cut.WaitForAssertion(() => Assert.Equal(["NavAi", "Administration"], Open(cut)), TestHost.Wait);
    }

    [Fact]
    public void Headings_use_the_accent_text_colour_with_a_divider_above_every_section_but_the_first()
    {
        var css = File.ReadAllText(Path.Combine(WebRoot, "Components", "UI", "SideNavSection.razor.css"));
        var links = File.ReadAllText(Path.Combine(WebRoot, "Components", "UI", "SideNav.razor.css"));
        string Rule(string selector)
        {
            var match = Regex.Match(css, "^" + Regex.Escape(selector) + @" \{([^}]*)\}", RegexOptions.Multiline);
            Assert.True(match.Success, selector);
            return match.Groups[1].Value;
        }
        Assert.Contains("color: var(--ci-accent-text)", Rule(".ci-sidenav-heading"), StringComparison.Ordinal);
        Assert.Contains("border-top: 1px solid var(--ci-border)", Rule(".ci-sidenav-section + .ci-sidenav-section"), StringComparison.Ordinal);
        // Collapsed: the heading stays the 1 px divider and the section draws no second line; links keep their colour.
        Assert.Contains("border-top: 0", Rule(".ci-sidenav-collapsed .ci-sidenav-section + .ci-sidenav-section"), StringComparison.Ordinal);
        Assert.Contains("height: 1px", Rule(".ci-sidenav-collapsed .ci-sidenav-heading"), StringComparison.Ordinal);
        Assert.Contains("color: var(--ci-text-2)", links, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("light")]
    public void Accent_heading_text_meets_wcag_aa_on_the_sidebar(string theme)
    {
        var tokens = File.ReadAllText(Path.Combine(WebRoot, "wwwroot", "css", "tokens.css"));
        var block = tokens[tokens.IndexOf($"[data-theme=\"{theme}\"]", StringComparison.Ordinal)..];
        string Token(string name) => Regex.Match(block, Regex.Escape(name) + @":\s*(#[0-9A-Fa-f]{6});").Groups[1].Value;
        var ratio = Contrast(Token("--ci-accent-text"), Token("--ci-sidebar"));
        Assert.True(ratio >= 4.5, $"{theme}: {ratio:0.00}:1");
    }

    private static double Contrast(string foreground, string background)
    {
        static double Luminance(string hex)
        {
            double Channel(int i)
            {
                var c = Convert.ToInt32(hex.Substring(1 + i * 2, 2), 16) / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(0) + 0.7152 * Channel(1) + 0.0722 * Channel(2);
        }
        var (a, b) = (Luminance(foreground), Luminance(background));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    [Theory]
    [InlineData("en", "Monitoring", "AI", "Developers", "API docs")]
    [InlineData("de", "Überwachung", "KI", "Entwickler", "API-Dokumentation")]
    [InlineData("fr", "Supervision", "IA", "Développeurs", "Documentation de l'API")]
    [InlineData("es", "Supervisión", "IA", "Desarrolladores", "Documentación de la API")]
    [InlineData("it", "Monitoraggio", "IA", "Sviluppatori", "Documentazione API")]
    [InlineData("pt", "Monitorização", "IA", "Programadores", "Documentação da API")]
    [InlineData("tr", "İzleme", "Yapay zekâ", "Geliştiriciler", "API belgeleri")]
    [InlineData("el", "Παρακολούθηση", "Τεχνητή νοημοσύνη", "Προγραμματιστές", "Τεκμηρίωση API")]
    [InlineData("ar", "المراقبة", "الذكاء الاصطناعي", "المطورون", "توثيق API")]
    public void Section_names_and_api_docs_are_translated(string code, string monitoring, string ai, string developers, string apiDocs)
    {
        var culture = CultureInfo.GetCultureInfo(code);
        Assert.Equal([monitoring, ai, developers, apiDocs], new[] { "Monitoring", "NavAi", "NavDevelopers", "NavApiDocs" }.Select(k => Resources.GetString(k, culture)));
        CultureInfo.CurrentUICulture = culture;
        var cut = Render(administrator: true);
        Assert.Equal(ai, One(cut, "#nav-NavAi").TextContent);
        Assert.Equal(apiDocs, One(cut, "a[href='/api/docs'] .ci-nav-label").TextContent);
        Assert.Equal(Resources.GetString("ChatOpensInNewTab", culture), One(cut, "a[href='/api/docs'] .ci-sr-only").TextContent.Trim());
    }
}
