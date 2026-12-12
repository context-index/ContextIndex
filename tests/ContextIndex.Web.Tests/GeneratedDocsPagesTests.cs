// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The tests of the committed documentation pages skip the generated release-notes pages (<see cref="GeneratedDocsPages"/>): exactly the
/// pages <c>docs-site/scripts/release-notes.cjs</c> writes, and no other page.
/// </summary>
public sealed partial class GeneratedDocsPagesTests
{
    private static string Site => Path.Combine(TestHost.RepositoryRoot(), "docs-site");

    [Fact]
    public void The_skipped_pages_are_the_output_paths_of_the_release_notes_generator()
    {
        // The document id, the languages and the two output paths are the generator's (pagePath) and the ones docs-site/.gitignore keeps
        // out of the repository.
        var generator = File.ReadAllText(Path.Combine(Site, "scripts", "release-notes.cjs"));
        Assert.Contains($"const DOC_ID = '{GeneratedDocsPages.ReleaseNotesDocId}';", generator, StringComparison.Ordinal);
        var locales = GeneratorLocales().Match(generator);
        Assert.True(locales.Success, "LOCALES of release-notes.cjs");
        Assert.Equal(GeneratedDocsPages.Locales, locales.Groups[1].Value.Split(',').Select(l => l.Trim().Trim('\'')));
        Assert.Contains("path.join(siteDir, 'docs', `${DOC_ID}.md`)", generator, StringComparison.Ordinal);
        Assert.Contains("path.join(siteDir, 'i18n', locale, 'docusaurus-plugin-content-docs', 'current', `${DOC_ID}.md`)", generator, StringComparison.Ordinal);
        var ignored = File.ReadAllLines(Path.Combine(Site, ".gitignore"));
        Assert.Contains("/docs/release-notes.md", ignored);
        Assert.Contains("/i18n/*/docusaurus-plugin-content-docs/current/release-notes.md", ignored);

        foreach (var locale in GeneratedDocsPages.Locales)
            Assert.True(GeneratedDocsPages.IsGenerated(Site, GeneratedDocsPages.ReleaseNotesPage(Site, locale)), locale);
        Assert.True(GeneratedDocsPages.IsGenerated(Site, Path.Combine(Site, "docs", "release-notes.md")));
        Assert.True(GeneratedDocsPages.IsGenerated(Site, Path.Combine(Site, "i18n", "de", "docusaurus-plugin-content-docs", "current", "release-notes.md")));
    }

    [Theory]
    [InlineData("docs/installation/release-notes.md")]
    [InlineData("docs/release-notes.mdx")]
    [InlineData("docs/release-notes-archive.md")]
    [InlineData("docs/releases.md")]
    [InlineData("docs/installation/client-agent-rollout.md")]
    [InlineData("docs/http-api/reference/release-notes.md")]
    [InlineData("i18n/de/docusaurus-plugin-content-docs/current/installation/release-notes.md")]
    [InlineData("i18n/de/docusaurus-plugin-content-docs/current/release-notes.mdx")]
    [InlineData("i18n/de/docusaurus-plugin-content-docs/current/installation/client-agent-rollout.md")]
    [InlineData("i18n/de/docusaurus-plugin-content-docs/version-1.0/release-notes.md")]
    [InlineData("i18n/de/docusaurus-plugin-content-blog/release-notes.md")]
    [InlineData("i18n/de/release-notes.md")]
    [InlineData("i18n/de/code.json")]
    [InlineData("i18n/en/docusaurus-plugin-content-docs/current/release-notes.md")]
    [InlineData("i18n/xx/docusaurus-plugin-content-docs/current/release-notes.md")]
    [InlineData("release-notes.md")]
    public void Every_other_page_is_still_checked(string relative)
    {
        Assert.False(GeneratedDocsPages.IsGenerated(Site, Path.Combine(Site, relative)), relative);
    }

    [Fact]
    public void A_release_notes_page_of_another_site_is_still_checked()
    {
        var other = Path.Combine(TestHost.RepositoryRoot(), "website");
        Assert.False(GeneratedDocsPages.IsGenerated(Site, Path.Combine(other, "docs", "release-notes.md")));
        Assert.False(GeneratedDocsPages.IsGenerated(Site, Path.Combine(other, "i18n", "de", "docusaurus-plugin-content-docs", "current", "release-notes.md")));
    }

    [Fact]
    public void No_committed_page_is_skipped()
    {
        // Whether or not the generated pages exist in this working tree: at most the nine generated pages are skipped, every other
        // Markdown page of the docs site (hundreds) is checked.
        var pages = Directory.EnumerateFiles(Path.Combine(Site, "docs"), "*.md*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(Site, "i18n"), "*.md*", SearchOption.AllDirectories)).ToList();
        var skipped = pages.Where(p => GeneratedDocsPages.IsGenerated(Site, p)).ToList();
        Assert.True(pages.Count > 500, $"{pages.Count} pages");
        Assert.True(skipped.Count <= GeneratedDocsPages.Locales.Count, string.Join(", ", skipped));
        Assert.All(skipped, p => Assert.Equal(GeneratedDocsPages.ReleaseNotesDocId + ".md", Path.GetFileName(p)));
    }

    [GeneratedRegex(@"const LOCALES = \[([^\]]*)\];")]
    private static partial Regex GeneratorLocales();
}
