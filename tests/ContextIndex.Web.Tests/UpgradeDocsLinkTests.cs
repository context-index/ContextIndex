// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using static ContextIndex.Web.Tests.Dom;
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Web.Components.Pages.Admin;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The way to the full upgrade instructions in the upgrade section of Administration → Updates (<see cref="UpgradeDocsLink"/>): containers
/// link the Docker section and installer packages the section about packages of the docs page "Upgrading", in the UI language and the
/// build's documentation version; without a documentation address neither the sentence nor the link is rendered.
/// </summary>
public sealed class UpgradeDocsLinkTests : IAsyncDisposable
{
    private readonly ContextIndexOptions options = new();
    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private static readonly string[] Languages = ["ar", "de", "el", "es", "fr", "it", "pt", "tr"];

    public UpgradeDocsLinkTests()
    {
        context.Services.AddSingleton(options);
        UseCulture("en");
    }

    private static string Version => new DocumentationOptions().ResolveVersion() is { } version ? version + "/" : "";

    private IRenderedComponent<UpgradeDocsLink> Render(string anchor, string uiId) =>
        context.Render<UpgradeDocsLink>(p => p
            .Add(c => c.Anchor, anchor)
            .AddUnmatched("data-ui-id", uiId)
            .AddUnmatched("data-testid", "docs-link"));

    [Fact]
    public void A_container_links_the_docker_section_of_the_upgrading_page_in_a_new_tab()
    {
        var cut = Render(DocumentationLinks.UpgradingDockerAnchor, "admin.updates.upgrade.container.docs");

        var link = One(cut, "a[data-ui-id='admin.updates.upgrade.container.docs']");
        Assert.Equal($"https://docs.contextindex.ch/docs/{Version}installation/upgrading#docker", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        Assert.Equal("Upgrade instructions (opens in a new tab)", link.GetAttribute("aria-label"));
        Assert.Equal("Upgrade instructions", link.TextContent.Trim());
        Assert.Equal("The documentation has the full instructions, with the backup and the way back.",
            One(cut, "[data-testid=update-docs-hint]").TextContent.Trim());
    }

    [Fact]
    public void An_installer_package_links_the_section_about_packages()
    {
        var cut = Render(DocumentationLinks.UpgradingPackagesAnchor, "admin.updates.upgrade.package.docs");

        Assert.Equal($"https://docs.contextindex.ch/docs/{Version}installation/upgrading#installer-packages",
            One(cut, "a[data-ui-id='admin.updates.upgrade.package.docs']").GetAttribute("href"));
    }

    [Fact]
    public void The_link_and_its_sentence_follow_the_ui_language()
    {
        UseCulture("de");
        var cut = Render(DocumentationLinks.UpgradingDockerAnchor, "admin.updates.upgrade.container.docs");

        var link = One(cut, "a[data-ui-id='admin.updates.upgrade.container.docs']");
        Assert.Equal($"https://docs.contextindex.ch/de/docs/{Version}installation/upgrading#docker", link.GetAttribute("href"));
        Assert.Equal("Upgrade-Anleitung", link.TextContent.Trim());
        Assert.Equal("Die vollständige Anleitung mit Sicherung und Weg zurück steht in der Dokumentation.",
            One(cut, "[data-testid=update-docs-hint]").TextContent.Trim());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a url")]
    public void Nothing_is_rendered_without_a_documentation_address(string baseUrl)
    {
        options.Documentation.BaseUrl = baseUrl;
        var cut = Render(DocumentationLinks.UpgradingDockerAnchor, "admin.updates.upgrade.container.docs");

        Assert.Empty(All(cut, "a"));
        Assert.Empty(All(cut, "[data-testid=update-docs-hint]"));
    }

    [Fact]
    public void The_updates_page_links_the_docker_section_for_containers_and_the_package_section_for_installer_packages()
    {
        var page = File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components", "Pages", "Admin", "UpdatesPage.razor"));
        var container = Block(page, "admin.updates.upgrade.container\"", "admin.updates.upgrade.package\"");
        Assert.Contains("<UpgradeDocsLink Anchor=\"@DocumentationLinks.UpgradingDockerAnchor\" data-ui-id=\"admin.updates.upgrade.container.docs\"", container);
        var package = Block(page, "admin.updates.upgrade.package\"", "<UpdateInstallPanel");
        Assert.Contains("<UpgradeDocsLink Anchor=\"@DocumentationLinks.UpgradingPackagesAnchor\" data-ui-id=\"admin.updates.upgrade.package.docs\"", package);

        static string Block(string text, string start, string end)
        {
            var from = text.IndexOf(start, StringComparison.Ordinal);
            Assert.True(from >= 0, start);
            var to = text.IndexOf(end, from, StringComparison.Ordinal);
            Assert.True(to > from, end);
            return text[from..to];
        }
    }

    [Theory]
    [InlineData(DocumentationLinks.UpgradingDockerAnchor)]
    [InlineData(DocumentationLinks.UpgradingPackagesAnchor)]
    [InlineData("docker-run")]
    public void Every_language_of_the_upgrading_page_has_the_linked_section(string anchor)
    {
        var docsSite = Path.Combine(TestHost.RepositoryRoot(), "docs-site");
        var pages = new[] { Path.Combine(docsSite, "docs", "installation", "upgrading.md") }
            .Concat(Languages.Select(code => Path.Combine(docsSite, "i18n", code, "docusaurus-plugin-content-docs", "current", "installation", "upgrading.md")));
        foreach (var page in pages)
            Assert.True(Regex.IsMatch(File.ReadAllText(page), $@"^#+ .*\{{#{Regex.Escape(anchor)}\}}\s*$", RegexOptions.Multiline),
                $"{page} has no heading with the id '{anchor}'");
    }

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
