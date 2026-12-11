// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using System.Reflection;
using System.Resources;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Versioning;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.About;
using ContextIndex.Web.Components.Layout;
using ContextIndex.Web.Components.Pages;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The license in the app: the "ContextIndex &lt;version&gt; · License" line of the sidebar footer (<see cref="InstanceCard"/>), the
/// License entry of the user menu and the license page (<c>/license</c>) with the embedded LICENSE.md (CISAL 1.1) and
/// THIRD-PARTY-NOTICES.md, English text in every UI language with a localized note that the English text is binding.
/// </summary>
public sealed class LicenseUiTests : IAsyncDisposable
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    private static readonly string[] Languages = ["en", "de", "ar", "fr", "it", "es", "pt", "el", "tr"];

    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    public LicenseUiTests() => UseCulture("en");

    public static TheoryData<string> AllLanguages() => new(Languages);

    private static string Text(string key, string code) => Resources.GetString(key, CultureInfo.GetCultureInfo(code))!;

    private static void UseCulture(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(code);
    }

    private static string Repository(string file) => File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), file));

    private IRenderedComponent<LicensePage> RenderPage(LicenseDocuments? documents = null)
    {
        this.context.Services.AddSingleton<FeatureUsageCounters>();
        context.Services.AddSingleton(documents ?? LicenseDocuments.FromEmbeddedResources());
        return context.Render<LicensePage>();
    }

    [Fact]
    public void Product_version_links_to_the_repository_and_counts_the_click()
    {
        var page = this.RenderPage();
        var link = One(page, "[data-testid=lic-version] + a[data-ui-id='license.summary.github']");
        Assert.Equal("https://github.com/context-index/ContextIndex", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        link.Click();
        Assert.Equal(1, this.context.Services.GetRequiredService<FeatureUsageCounters>().Snapshot()["feature:license.github.opened"]);
    }

    // ------------------------------------------------------------------ the user menu

    [Fact]
    public void The_user_menu_has_a_license_entry_after_the_release_notes()
    {
        var cut = context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice").Add(c => c.DocumentationBaseUrl, "https://docs.example.org"));
        One(cut, "[data-testid=user-menu]").Click();

        var entry = One(cut, "a[data-testid=menu-license]");
        Assert.Equal("/license", entry.GetAttribute("href"));
        Assert.Equal("menuitem", entry.GetAttribute("role"));
        // In the app (no new tab), with the document icon like the other entries' outline icons.
        Assert.Null(entry.GetAttribute("target"));
        Assert.Equal(Icons.FileText, entry.QuerySelector("svg.ci-icon path")!.GetAttribute("d"));
        Assert.Equal("License", entry.TextContent.Trim());

        var order = All(cut, "[role=menuitem]").Select(e => e.GetAttribute("data-testid") ?? e.TextContent.Trim()).ToList();
        Assert.Equal(order.IndexOf("menu-release-notes") + 1, order.IndexOf("menu-license"));
        Assert.Equal(order.IndexOf("menu-license") + 1, order.IndexOf("menu-documentation"));
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void The_user_menu_entry_is_named_in_every_ui_language(string code)
    {
        UseCulture(code);
        var cut = context.Render<UserMenu>(p => p.Add(c => c.UserName, "alice"));
        One(cut, "[data-testid=user-menu]").Click();
        Assert.Equal(Text("LicTitle", code), One(cut, "[data-testid=menu-license]").TextContent.Trim());
    }

    // ------------------------------------------------------------------ the sidebar footer

    [Fact]
    public void The_sidebar_footer_shows_the_product_version_and_a_license_link()
    {
        var cut = context.Render<InstanceCard>(p => p.Add(c => c.Version, "1.2.3"));

        var line = One(cut, "[data-testid=instance-product]");
        // Two parts; the "·" between them is drawn by the stylesheet (hidden when the license wraps to a line of its own).
        Assert.Equal("ContextIndex 1.2.3 License", string.Join(' ', line.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        Assert.Equal(2, line.QuerySelectorAll(".ci-instance-part").Length);
        var version = One(cut, "[data-testid=instance-version]");
        Assert.Equal("/release-notes", version.GetAttribute("href"));
        Assert.Equal("Version 1.2.3, open the release notes", version.GetAttribute("aria-label"));
        var license = One(cut, "a[data-testid=instance-license]");
        Assert.Equal("/license", license.GetAttribute("href"));
        Assert.Equal("Read the license (CISAL 1.1)", license.GetAttribute("title"));
        Assert.Null(license.GetAttribute("target"));
        // Product and version stay left to right in Arabic.
        Assert.Equal("ltr", One(cut, ".ci-instance-release").GetAttribute("dir"));
    }

    [Fact]
    public void The_sidebar_footer_defaults_to_the_running_build_and_keeps_the_mcp_lines()
    {
        var cut = context.Render<InstanceCard>(p => p.Add(c => c.RemoteMcpEnabled, true).Add(c => c.OAuthEnabled, true));
        Assert.Equal(ProductInfo.Current.Version, One(cut, "[data-testid=instance-version]").TextContent.Trim());
        Assert.Contains(Text("RemoteMcpEnabled", "en"), One(cut, ".ci-instance-line").TextContent, StringComparison.Ordinal);
        Assert.Contains(Text("McpHttpOAuth", "en"), One(cut, ".ci-instance-meta").TextContent, StringComparison.Ordinal);
        Assert.NotNull(One(cut, ".ci-instance-dot-on"));
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void The_sidebar_license_link_is_named_in_every_ui_language(string code)
    {
        UseCulture(code);
        var license = One(context.Render<InstanceCard>(p => p.Add(c => c.Version, "1.2.3")), "[data-testid=instance-license]");
        Assert.Equal(Text("LicTitle", code), license.TextContent.Trim());
        Assert.Equal(Text("LicLinkTitle", code), license.GetAttribute("title"));
    }

    [Fact]
    public void The_main_layout_renders_the_footer_card_of_the_sidebar()
    {
        var layout = File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components", "Layout", "ShellSidebar.razor"));
        Assert.Contains("<Footer>", layout, StringComparison.Ordinal);
        Assert.Contains("<InstanceCard RemoteMcpEnabled=\"@Options.RemoteMcp.Enabled\" OAuthEnabled=\"@Options.OAuth.Enabled\" />", layout, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ the license page

    [Fact]
    public void The_page_shows_cisal_and_the_full_license_text_in_english()
    {
        var cut = RenderPage();

        Assert.Equal("License", One(cut, "h1").TextContent.Trim());
        Assert.Equal("Source-available under CISAL 1.1", One(cut, "[data-testid=lic-heading]").TextContent.Trim());
        Assert.Equal("H2", One(cut, "[data-testid=lic-heading]").TagName);
        Assert.Contains("ContextIndex " + ProductInfo.Current.Version, One(cut, "[data-testid=lic-version]").TextContent, StringComparison.Ordinal);
        // Never called open source.
        Assert.DoesNotContain("is open source", cut.Markup, StringComparison.OrdinalIgnoreCase);

        var text = One(cut, "[data-testid=lic-text]");
        Assert.Equal("en", text.GetAttribute("lang"));
        Assert.Equal("ltr", text.GetAttribute("dir"));
        // The license's own title below the page's section heading, then its numbered sections, up to the last one.
        Assert.Equal("ContextIndex Source Available License (CISAL) 1.1", text.QuerySelector("h3")!.TextContent.Trim());
        var sections = text.QuerySelectorAll("h4").Select(h => h.TextContent.Trim()).ToList();
        Assert.Equal("1. Definitions", sections[0]);
        Assert.Equal("22. License Identifier", sections[^1]);
        Assert.Contains("LicenseRef-ContextIndex-SAL-1.1", text.TextContent, StringComparison.Ordinal);
        // English UI: no note about the binding language.
        Assert.Empty(All(cut, "[data-testid=lic-english-note]"));
    }

    [Fact]
    public void The_page_shows_the_third_party_notices_without_repeating_their_title()
    {
        var cut = RenderPage();

        var section = One(cut, "[data-testid=lic-notices-section]");
        Assert.Equal("Third-party notices", section.QuerySelector("h2")!.TextContent.Trim());
        var notices = One(cut, "[data-testid=lic-notices]");
        Assert.Equal("en", notices.GetAttribute("lang"));
        Assert.DoesNotContain(notices.QuerySelectorAll("h1, h2, h3"), h => h.TextContent.Trim() == "Third-party notices");
        Assert.NotEmpty(notices.QuerySelectorAll("table"));
        Assert.Contains("Markdig", notices.TextContent, StringComparison.Ordinal);
        Assert.Contains("SIL Open Font License 1.1", notices.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void The_page_title_and_headings_are_localized_and_the_text_stays_english(string code)
    {
        UseCulture(code);
        var cut = RenderPage();

        Assert.Equal(Text("LicTitle", code), One(cut, "h1").TextContent.Trim());
        Assert.Equal(Text("LicSummaryTitle", code), One(cut, "[data-testid=lic-heading]").TextContent.Trim());
        Assert.Equal(Text("LicTextHeading", code), One(cut, "[data-testid=lic-text-section] h2").TextContent.Trim());
        Assert.Equal(Text("LicNoticesHeading", code), One(cut, "[data-testid=lic-notices-section] h2").TextContent.Trim());
        Assert.Contains("CISAL 1.1", One(cut, "[data-testid=lic-heading]").TextContent, StringComparison.Ordinal);
        Assert.Equal("ContextIndex Source Available License (CISAL) 1.1", One(cut, "[data-testid=lic-text] h3").TextContent.Trim());
        if (code == "en") Assert.Empty(All(cut, "[data-testid=lic-english-note]"));
        else Assert.Equal(Text("LicEnglishBinding", code), One(cut, "[data-testid=lic-english-note]").TextContent.Trim());
    }

    [Fact]
    public void The_page_names_itself_in_the_breadcrumb()
    {
        RenderPage();
        Assert.Equal("License", context.Services.GetRequiredService<ShellState>().Leaf);
    }

    [Fact]
    public void A_build_without_the_documents_says_where_the_license_is()
    {
        var cut = RenderPage(new LicenseDocuments(null, null));

        Assert.Contains("LICENSE.md", One(cut, "[data-testid=lic-missing]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=lic-text]"));
        Assert.Empty(All(cut, "[data-testid=lic-notices-section]"));
        // The summary still says what the license is.
        Assert.Equal("Source-available under CISAL 1.1", One(cut, "[data-testid=lic-heading]").TextContent.Trim());
    }

    [Fact]
    public void A_long_license_is_never_cut_off_and_stays_safe_markdown()
    {
        var license = "# Title\n\n" + string.Concat(Enumerable.Repeat("Lorem ipsum dolor sit amet. ", 3000)) + "\n\nEND-OF-LICENSE <script>x()</script>";
        Assert.True(license.Length > 50_000);
        var cut = RenderPage(new LicenseDocuments(license, "# Third-party notices\n\nNotice body."));

        var text = One(cut, "[data-testid=lic-text]");
        Assert.Contains("END-OF-LICENSE", text.TextContent, StringComparison.Ordinal);
        Assert.Empty(text.QuerySelectorAll("script"));
        Assert.Equal("Notice body.", One(cut, "[data-testid=lic-notices]").TextContent.Trim());
    }

    // ------------------------------------------------------------------ shipping and access

    [Fact]
    public void The_build_embeds_the_repository_license_and_notices()
    {
        Assert.Equal(Repository("LICENSE.md").ReplaceLineEndings("\n"), LicenseDocuments.ReadEmbedded(LicenseDocuments.LicenseResource)!.ReplaceLineEndings("\n"));
        Assert.Equal(Repository("THIRD-PARTY-NOTICES.md").ReplaceLineEndings("\n"),
            LicenseDocuments.ReadEmbedded(LicenseDocuments.NoticesResource)!.ReplaceLineEndings("\n"));
        var documents = LicenseDocuments.FromEmbeddedResources();
        Assert.True(documents.Available);
        Assert.True(documents.HasNotices);
    }

    [Fact]
    public void The_page_is_open_to_every_signed_in_user_and_has_a_docs_page()
    {
        Assert.Equal("/license", typeof(LicensePage).GetCustomAttribute<RouteAttribute>()!.Template);
        // The same policy as the release notes: any signed-in user, no role.
        var authorize = typeof(LicensePage).GetCustomAttribute<AuthorizeAttribute>()!;
        Assert.Equal(Policies.Interactive, authorize.Policy);
        Assert.Null(authorize.Roles);
        Assert.Equal("user-guide/interface", DocumentationLinks.Find("license")!.Page);
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }
}
