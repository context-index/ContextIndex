// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Testing;

/// <summary>
/// The documentation pages generated at every docs build and not committed (<c>docs-site/.gitignore</c>): the release-notes page of every
/// language, written by <c>docs-site/scripts/release-notes.cjs</c> (<c>pagePath</c>) from CHANGELOG.md, in the current docs and in every cut
/// version of the documentation (<c>versioned_docs/version-&lt;name&gt;</c>, <c>i18n/&lt;code&gt;/docusaurus-plugin-content-docs/version-&lt;name&gt;</c>). They quote old changelog lines
/// verbatim, so the tests that check the committed pages (German style, documented API routes) skip them; their source is checked by
/// the release-notes tests of the docs site. Exactly the generator's output paths are recognised, nothing else.
/// <para>Shared by the test projects (linked source file, <c>tests/Shared</c>).</para>
/// </summary>
public static class GeneratedDocsPages
{
    /// <summary>The document id of the generated page (<c>DOC_ID</c> of the generator).</summary>
    public const string ReleaseNotesDocId = "release-notes";

    /// <summary>The languages the generator writes (<c>LOCALES</c> of the generator).</summary>
    public static readonly IReadOnlyList<string> Locales = ["en", "de", "fr", "es", "it", "pt", "tr", "el", "ar"];

    /// <summary>The generated release-notes page of a language, as the generator writes it below <paramref name="siteDir"/>.</summary>
    public static string ReleaseNotesPage(string siteDir, string locale) => locale == "en"
        ? Path.Combine(siteDir, "docs", ReleaseNotesDocId + ".md")
        : Path.Combine(siteDir, "i18n", locale, "docusaurus-plugin-content-docs", "current", ReleaseNotesDocId + ".md");

    /// <summary>The generated release-notes page of a language in a cut version of the documentation (<c>0.9</c>), as the generator writes it.</summary>
    public static string ReleaseNotesPage(string siteDir, string locale, string version) => locale == "en"
        ? Path.Combine(siteDir, "versioned_docs", "version-" + version, ReleaseNotesDocId + ".md")
        : Path.Combine(siteDir, "i18n", locale, "docusaurus-plugin-content-docs", "version-" + version, ReleaseNotesDocId + ".md");

    /// <summary>The cut versions of the documentation (<c>docs-site/versions.json</c>), newest first; none before the first release is cut.</summary>
    public static IReadOnlyList<string> Versions(string siteDir)
    {
        var file = Path.Combine(siteDir, "versions.json");
        return File.Exists(file) ? System.Text.Json.JsonSerializer.Deserialize<string[]>(File.ReadAllText(file)) ?? [] : [];
    }

    /// <summary>Whether <paramref name="file"/> is one of the generated release-notes pages of the docs site in <paramref name="siteDir"/>.</summary>
    public static bool IsGenerated(string siteDir, string file)
    {
        var full = Path.GetFullPath(file);
        bool Same(string generated) => string.Equals(full, Path.GetFullPath(generated), StringComparison.OrdinalIgnoreCase);
        return Locales.Any(locale => Same(ReleaseNotesPage(siteDir, locale)) || Versions(siteDir).Any(version => Same(ReleaseNotesPage(siteDir, locale, version))));
    }
}
