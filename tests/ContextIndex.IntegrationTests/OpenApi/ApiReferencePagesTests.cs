using System.Text.Json;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>
/// The API reference of the documentation site (website/docs/http-api/reference) against the OpenAPI document of the code: every
/// endpoint, parameter, request body, status code and schema of the document must be on the pages exactly as
/// <see cref="ApiReferenceGenerator"/> renders it, and every page must be in the sidebar. A new or changed endpoint therefore fails
/// this test until the pages are regenerated.
/// <para>
/// Generator: with the environment variable <c>CONTEXTINDEX_API_REFERENCE_OUT</c> set to a directory (normally
/// <c>website/docs/http-api/reference</c> of the repository), the test (re)writes the pages there. Only the part between the
/// markers is replaced; the front matter and the prose around the markers are kept. A page for a new tag starts with a short default
/// introduction that should be rewritten by hand.
/// </para>
/// </summary>
public sealed class ApiReferencePagesTests(OpenApiFixture fixture) : IClassFixture<OpenApiFixture>
{
    private const string OutputVariable = "CONTEXTINDEX_API_REFERENCE_OUT";

    [Fact]
    public void The_api_reference_pages_match_the_openapi_document()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources are not available.");
        var directory = Path.Combine(root!, "website", "docs", "http-api", "reference");
        var pages = ApiReferenceGenerator.Generate(fixture.Document);

        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            foreach (var page in pages)
            {
                var target = Path.Combine(output, page.FileName);
                var current = Path.Combine(directory, page.FileName);
                var existing = File.Exists(target) ? File.ReadAllText(target) : File.Exists(current) ? File.ReadAllText(current) : null;
                File.WriteAllText(target, ApiReferenceGenerator.Merge(existing, page));
            }
        }

        var problems = new List<string>();
        foreach (var page in pages)
        {
            var path = Path.Combine(directory, page.FileName);
            if (!File.Exists(path))
            {
                problems.Add($"missing page: {page.FileName}");
                continue;
            }
            var actual = ApiReferenceGenerator.GeneratedPart(File.ReadAllText(path));
            if (actual is null)
            {
                problems.Add($"{page.FileName}: the generated part (between the markers) is missing");
                continue;
            }
            var expected = page.Generated.TrimEnd('\n') + "\n";
            if (actual == expected) continue;
            var expectedLines = expected.Split('\n').Where(l => l.Length > 0).ToList();
            var actualLines = actual.Split('\n').Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal);
            var expectedSet = expectedLines.ToHashSet(StringComparer.Ordinal);
            var missing = expectedLines.Where(l => !actualLines.Contains(l)).Distinct().ToList();
            var stale = actual.Split('\n').Where(l => l.Length > 0 && !expectedSet.Contains(l)).Distinct().ToList();
            problems.Add($"{page.FileName} is out of date ({missing.Count} lines missing or changed, {stale.Count} stale):"
                         + string.Concat(missing.Take(15).Select(l => "\n  missing: " + Shorten(l)))
                         + string.Concat(stale.Take(15).Select(l => "\n  stale:   " + Shorten(l))));
        }

        var known = pages.Select(p => p.FileName).ToHashSet(StringComparer.Ordinal);
        if (Directory.Exists(directory))
            foreach (var file in Directory.EnumerateFiles(directory, "*.md*").Select(Path.GetFileName).Where(f => !known.Contains(f!)))
                problems.Add($"stale page (no tag of the OpenAPI document; remove it and its sidebar entry): {file}");

        var sidebar = File.ReadAllText(Path.Combine(root!, "website", "sidebars.ts"));
        foreach (var page in pages.Where(p => !sidebar.Contains($"'{p.DocumentId}'", StringComparison.Ordinal)))
            problems.Add($"not in website/sidebars.ts: '{page.DocumentId}'");

        Assert.True(problems.Count == 0,
            "The API reference (website/docs/http-api/reference) does not match the OpenAPI document. Regenerate it: set "
            + $"{OutputVariable}={directory} and run this test again, then review the diff and the introductions of new pages.\n"
            + string.Join('\n', problems));
    }

    [Fact]
    public void Every_operation_declares_its_access_and_rate_limit()
    {
        string? Extension(string path, string method, string name) =>
            fixture.Document.GetProperty("paths").GetProperty(path).GetProperty(method).TryGetProperty(name, out var value) ? value.GetString() : null;

        foreach (var path in fixture.Document.GetProperty("paths").EnumerateObject())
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
        var health = fixture.Document.GetProperty("paths").GetProperty("/api/v1/health").GetProperty("get").GetProperty("responses").GetProperty("200");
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
