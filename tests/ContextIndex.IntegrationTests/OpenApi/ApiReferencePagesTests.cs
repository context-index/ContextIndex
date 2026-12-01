// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Web;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>
/// The API reference of the documentation site (docs-site/docs/http-api/reference and its translations under
/// docs-site/i18n/&lt;code&gt;/docusaurus-plugin-content-docs/current/http-api/reference) against the OpenAPI document of the code in
/// every UI language: every endpoint, parameter, request body, status code and schema of the document must be on the pages exactly
/// as <see cref="ApiReferenceGenerator"/> renders it from the document in that language (<c>/openapi/v1.json?lang=&lt;code&gt;</c>),
/// and every page must be in the sidebar. A new or changed endpoint, or a changed text in <c>ApiDocs.&lt;code&gt;.resx</c>, therefore
/// fails this test until the pages are regenerated.
/// <para>
/// Pending translations (<see cref="PendingTranslations"/>): the translated document shows the English text of a text without a
/// translation, so a regenerated page of a language has those texts in English; a page that only English has yet is pending (the
/// documentation site shows the English page), reported and a failure only with <c>CONTEXTINDEX_STRICT_TRANSLATIONS=1</c>.
/// </para>
/// <para>
/// Generator: with the environment variable <c>CONTEXTINDEX_API_REFERENCE_OUT</c> set to a <c>docs-site</c> directory (normally
/// <c>docs-site</c> of the repository), the test (re)writes the pages of every language there (<c>docs/http-api/reference</c> and
/// <c>i18n/&lt;code&gt;/docusaurus-plugin-content-docs/current/http-api/reference</c>). Only the part between the markers is replaced;
/// the front matter and the prose around the markers are kept. A page for a new tag starts with a short default introduction that
/// should be rewritten by hand.
/// </para>
/// </summary>
public sealed class ApiReferencePagesTests(LocalizedOpenApiFixture fixture) : IClassFixture<LocalizedOpenApiFixture>
{
    private const string OutputVariable = "CONTEXTINDEX_API_REFERENCE_OUT";

    /// <summary>The folder of the reference pages of a language below the documentation site directory.</summary>
    private static string ReferenceDirectory(string docsSite, string code) => code == UiLanguages.DefaultCode
        ? Path.Combine(docsSite, "docs", "http-api", "reference")
        : Path.Combine(docsSite, "i18n", code, "docusaurus-plugin-content-docs", "current", "http-api", "reference");

    [Fact]
    public void The_api_reference_pages_match_the_openapi_document_in_every_language()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources are not available.");
        var docsSite = Path.Combine(root!, "docs-site");
        var output = Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } value ? value : null;
        var problems = new List<string>();
        // A page that only English has is pending (the documentation site shows the English page in that language).
        var pending = new List<string>();
        IReadOnlyList<ApiReferenceGenerator.Page> english = [];

        foreach (var code in UiLanguages.All.Select(l => l.Code))
        {
            var document = code == UiLanguages.DefaultCode ? fixture.English : fixture.Localized[code];
            var pages = ApiReferenceGenerator.Generate(document, code);
            if (code == UiLanguages.DefaultCode) english = pages;
            var directory = ReferenceDirectory(docsSite, code);
            var shown = Path.GetRelativePath(root!, directory).Replace('\\', '/');

            if (output is not null)
            {
                var target = ReferenceDirectory(output, code);
                Directory.CreateDirectory(target);
                foreach (var page in pages)
                {
                    var file = Path.Combine(target, page.FileName);
                    var current = Path.Combine(directory, page.FileName);
                    var existing = File.Exists(file) ? File.ReadAllText(file) : File.Exists(current) ? File.ReadAllText(current) : null;
                    File.WriteAllText(file, ApiReferenceGenerator.Merge(existing, page));
                }
            }

            foreach (var page in pages)
            {
                var path = Path.Combine(directory, page.FileName);
                if (!File.Exists(path))
                {
                    if (code == UiLanguages.DefaultCode) problems.Add($"missing page: {shown}/{page.FileName}");
                    else pending.Add($"{shown}/{page.FileName}");
                    continue;
                }
                var actual = ApiReferenceGenerator.GeneratedPart(File.ReadAllText(path));
                if (actual is null)
                {
                    problems.Add($"{shown}/{page.FileName}: the generated part (between the markers) is missing");
                    continue;
                }
                var expected = page.Generated.TrimEnd('\n') + "\n";
                if (actual == expected) continue;
                var expectedLines = expected.Split('\n').Where(l => l.Length > 0).ToList();
                var actualLines = actual.Split('\n').Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal);
                var expectedSet = expectedLines.ToHashSet(StringComparer.Ordinal);
                var missing = expectedLines.Where(l => !actualLines.Contains(l)).Distinct().ToList();
                var stale = actual.Split('\n').Where(l => l.Length > 0 && !expectedSet.Contains(l)).Distinct().ToList();
                problems.Add($"{shown}/{page.FileName} is out of date ({missing.Count} lines missing or changed, {stale.Count} stale):"
                             + string.Concat(missing.Take(15).Select(l => "\n  missing: " + Shorten(l)))
                             + string.Concat(stale.Take(15).Select(l => "\n  stale:   " + Shorten(l))));
            }

            var known = pages.Select(p => p.FileName).ToHashSet(StringComparer.Ordinal);
            if (Directory.Exists(directory))
                foreach (var file in Directory.EnumerateFiles(directory, "*.md*").Select(Path.GetFileName).Where(f => !known.Contains(f!)))
                    problems.Add($"stale page (no tag of the OpenAPI document; remove it in every language and its sidebar entry): {shown}/{file}");
        }

        var sidebar = File.ReadAllText(Path.Combine(docsSite, "sidebars.ts"));
        foreach (var page in english.Where(p => !sidebar.Contains($"'{p.DocumentId}'", StringComparison.Ordinal)))
            problems.Add($"not in docs-site/sidebars.ts: '{page.DocumentId}'");

        Assert.True(problems.Count == 0,
            "The API reference (docs-site/docs/http-api/reference and its translations) does not match the OpenAPI document. Regenerate it: set "
            + $"{OutputVariable}={docsSite} and run this test again, then review the diff and the introductions of new pages.\n"
            + string.Join('\n', problems));
        PendingTranslations.Report("API reference pages", pending);
    }

    [Fact]
    public void Translated_pages_keep_the_anchors_links_and_code_of_the_english_pages()
    {
        var english = ApiReferenceGenerator.Generate(fixture.English);
        foreach (var language in UiLanguages.All.Where(l => l.Code != UiLanguages.DefaultCode))
        {
            var translated = ApiReferenceGenerator.Generate(fixture.Localized[language.Code], language.Code);
            Assert.Equal(english.Select(p => p.FileName), translated.Select(p => p.FileName));
            foreach (var (source, page) in english.Zip(translated))
            {
                Assert.Equal(Machine(source.Generated, Anchor()), Machine(page.Generated, Anchor()));
                Assert.Equal(Machine(source.Generated, LinkTarget()), Machine(page.Generated, LinkTarget()));
                Assert.Equal(Machine(source.Generated, CodeBlock()), Machine(page.Generated, CodeBlock()));
                Assert.Equal(source.Generated.Split('\n').Length, page.Generated.Split('\n').Length);
            }
            Assert.NotEqual(english[0].Generated, translated[0].Generated);
        }

        static List<string> Machine(string text, System.Text.RegularExpressions.Regex pattern) => pattern.Matches(text).Select(m => m.Value).ToList();
    }

    private static System.Text.RegularExpressions.Regex Anchor() => new(@"\{#[a-z0-9-]+\}");

    private static System.Text.RegularExpressions.Regex LinkTarget() => new(@"\]\([^)\s]*\)");

    private static System.Text.RegularExpressions.Regex CodeBlock() => new("```[a-z]*\\n[\\s\\S]*?\\n```");

    [Fact]
    public void Every_operation_declares_its_access_and_rate_limit()
    {
        string? Extension(string path, string method, string name) =>
            fixture.English.GetProperty("paths").GetProperty(path).GetProperty(method).TryGetProperty(name, out var value) ? value.GetString() : null;

        foreach (var path in fixture.English.GetProperty("paths").EnumerateObject())
            foreach (var operation in path.Value.EnumerateObject().Where(o => o.Value.ValueKind == JsonValueKind.Object))
                Assert.Contains(Extension(path.Name, operation.Name, "x-contextindex-access"), new[] { "public", "read", "session", "administrator" });
        Assert.Equal("public", Extension("/api/v1/health", "get", "x-contextindex-access"));
        Assert.Null(Extension("/api/v1/health", "get", "x-contextindex-rate-limit"));
        Assert.Equal("read", Extension("/api/v1/search", "get", "x-contextindex-access"));
        Assert.Equal("api", Extension("/api/v1/search", "get", "x-contextindex-rate-limit"));
        Assert.Equal("session", Extension("/api/v1/account/api-keys", "post", "x-contextindex-access"));
        Assert.Equal("administrator", Extension("/api/v1/manage/projects", "post", "x-contextindex-access"));
        Assert.Equal("administrator", Extension("/api/v1/admin/settings", "put", "x-contextindex-access"));
        Assert.Equal("plugin-admin", Extension("/api/v1/admin/plugins", "get", "x-contextindex-rate-limit"));
        var health = fixture.English.GetProperty("paths").GetProperty("/api/v1/health").GetProperty("get").GetProperty("responses").GetProperty("200");
        Assert.Contains("HealthResponse", health.GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
    }

    [Fact]
    public void Prose_from_the_document_cannot_break_the_mdx_pages()
    {
        Assert.Equal("Unknown project \\{0\\} &lt;b> `{id}` and `` a`{b} ``", ApiReferenceGenerator.Prose("Unknown project {0} <b> `{id}` and `` a`{b} ``"));
        Assert.Equal("a \\| b<br/>c", ApiReferenceGenerator.Cell("a | b\n\nc"));
        Assert.Equal("get-documents-id", ApiReferenceGenerator.Slug("get documents/{id}"));
        var page = new ApiReferenceGenerator.Page("x.mdx", "http-api/reference/x", "---\ntitle: X\n---\n\nIntro.\n", "| a |\n");
        var created = ApiReferenceGenerator.Merge(null, page);
        Assert.StartsWith("---\ntitle: X\n---\n\nIntro.\n\n" + ApiReferenceGenerator.BeginMarker, created, StringComparison.Ordinal);
        var edited = created.Replace("Intro.", "Hand-written intro.", StringComparison.Ordinal) + "\nHand-written outro.\n";
        var regenerated = ApiReferenceGenerator.Merge(edited, page with { Generated = "| b |\n" });
        Assert.Contains("Hand-written intro.", regenerated, StringComparison.Ordinal);
        Assert.Contains("Hand-written outro.", regenerated, StringComparison.Ordinal);
        Assert.Equal("| b |\n", ApiReferenceGenerator.GeneratedPart(regenerated));
    }

    private static string Shorten(string line) => line.Length <= 200 ? line : line[..200] + "…";
}
