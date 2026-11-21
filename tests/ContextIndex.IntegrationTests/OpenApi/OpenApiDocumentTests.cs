using System.Text.Json;
using System.Text.RegularExpressions;

namespace ContextIndex.IntegrationTests.OpenApi;

public sealed class OpenApiFixture : ContextIndexWebFactory, IAsyncLifetime
{
    public JsonElement Document { get; private set; }

    public async ValueTask InitializeAsync()
    {
        var adminId = await EnsureInitializedAsync();
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", await CreateApiKeyAsync(adminId));
        using var json = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken));
        Document = json.RootElement.Clone();
    }
}

/// <summary>The OpenAPI document describes every operation with a summary, its security and RFC 7807 problem responses.</summary>
public sealed partial class OpenApiDocumentTests(OpenApiFixture fixture) : IClassFixture<OpenApiFixture>
{
    private static readonly string[] Methods = ["get", "put", "post", "delete", "patch"];
    private static readonly HashSet<string> Anonymous = ["GET /api/v1/health"];

    private IEnumerable<(string Key, string Path, JsonElement Operation)> Operations() =>
        fixture.Document.GetProperty("paths").EnumerateObject().SelectMany(path => path.Value.EnumerateObject()
            .Where(m => Methods.Contains(m.Name)).Select(m => ($"{m.Name.ToUpperInvariant()} {path.Name}", path.Name, m.Value)));

    [Fact]
    public void The_document_stays_openapi_3_1()
    {
        // ASP.NET Core 11 would emit OpenAPI 3.2 by default; clients and generators of the published API expect 3.1.
        Assert.StartsWith("3.1.", fixture.Document.GetProperty("openapi").GetString(), StringComparison.Ordinal);
    }

    private static IReadOnlyList<string> Schemes(JsonElement operation) => operation.TryGetProperty("security", out var security)
        ? security.EnumerateArray().SelectMany(r => r.EnumerateObject().Select(p => p.Name)).ToList() : [];

    [Fact]
    public void Security_schemes_are_declared()
    {
        var schemes = fixture.Document.GetProperty("components").GetProperty("securitySchemes");
        var apiKey = schemes.GetProperty("ApiKey");
        Assert.Equal("apiKey", apiKey.GetProperty("type").GetString());
        Assert.Equal("header", apiKey.GetProperty("in").GetString());
        Assert.Equal("X-Api-Key", apiKey.GetProperty("name").GetString());
        var bearer = schemes.GetProperty("Bearer");
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.Equal("cookie", schemes.GetProperty("Cookie").GetProperty("in").GetString());
    }

    [Fact]
    public void Every_operation_has_a_summary_and_a_security_requirement_except_anonymous_health()
    {
        var operations = Operations().ToList();
        Assert.True(operations.Count > 30, $"only {operations.Count} operations");
        var missingSummary = operations.Where(o => !o.Operation.TryGetProperty("summary", out var s) || string.IsNullOrWhiteSpace(s.GetString())).Select(o => o.Key).ToList();
        Assert.True(missingSummary.Count == 0, "Without summary: " + string.Join(", ", missingSummary));
        var unsecured = operations.Where(o => !Anonymous.Contains(o.Key) && Schemes(o.Operation).Count == 0).Select(o => o.Key).ToList();
        Assert.True(unsecured.Count == 0, "Without security: " + string.Join(", ", unsecured));
        foreach (var key in Anonymous)
            Assert.Empty(Schemes(operations.Single(o => o.Key == key).Operation));
    }

    [Fact]
    public void Knowledge_endpoints_accept_api_keys_and_management_endpoints_only_sessions()
    {
        var operations = Operations().ToDictionary(o => o.Key, o => o.Operation);
        Assert.Equal(["ApiKey", "Bearer", "Cookie"], Schemes(operations["GET /api/v1/search"]).Order(StringComparer.Ordinal));
        Assert.Equal(["ApiKey", "Bearer", "Cookie"], Schemes(operations["GET /api/v1/graph/impact"]).Order(StringComparer.Ordinal));
        foreach (var view in new[] { "files", "architecture", "knowledge", "cross-project", "{view}/mermaid" })
            Assert.Equal(["ApiKey", "Bearer", "Cookie"], Schemes(operations["GET /api/v1/graph/explorer/" + view]).Order(StringComparer.Ordinal));
        Assert.Equal(["Cookie"], Schemes(operations["PUT /api/v1/admin/settings"]));
        Assert.Equal(["Cookie"], Schemes(operations["POST /api/v1/manage/projects"]));
        Assert.Equal(["Cookie"], Schemes(operations["POST /api/v1/account/api-keys"]));
        // Database connectors, provisioning and migrations are never reachable with API keys or OAuth tokens.
        foreach (var key in new[] { "GET /api/v1/admin/database-connectors", "POST /api/v1/admin/database-connectors/{type}",
                     "POST /api/v1/admin/database-connectors/{type}/test", "DELETE /api/v1/admin/database-connectors/{type}", "PUT /api/v1/admin/storage/defaults",
                     "POST /api/v1/manage/projects/{projectId}/storage/change", "POST /api/v1/manage/projects/{projectId}/storage/revert",
                     "DELETE /api/v1/admin/storage/databases/{id}" })
            Assert.Equal(["Cookie"], Schemes(operations[key]));
        var test = operations["POST /api/v1/admin/database-connectors/{type}/test"].GetProperty("responses").GetProperty("200");
        Assert.Contains("ConnectorTestReport", test.GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.True(operations["POST /api/v1/manage/projects"].GetProperty("responses").TryGetProperty("409", out _));
    }

    [Fact]
    public void Chat_and_model_administration_need_a_browser_session_and_are_documented()
    {
        var operations = Operations().ToList();
        var chat = operations.Where(o => o.Path.StartsWith("/api/v1/chat", StringComparison.Ordinal) || o.Path.StartsWith("/api/v1/admin/chat", StringComparison.Ordinal)).ToList();
        Assert.True(chat.Count >= 20, $"only {chat.Count} chat operations");
        foreach (var (key, _, operation) in chat)
        {
            Assert.Equal(["Cookie"], Schemes(operation));
            Assert.True(operation.TryGetProperty("summary", out _), key);
        }
        var stream = operations.Single(o => o.Key == "POST /api/v1/chat/conversations/{id}/messages").Operation.GetProperty("responses").GetProperty("200");
        Assert.True(stream.GetProperty("content").TryGetProperty("text/event-stream", out _));
        foreach (var key in new[] { "GET /api/v1/admin/chat/models", "POST /api/v1/admin/chat/downloads", "DELETE /api/v1/admin/chat/models/{modelId}", "PUT /api/v1/admin/chat/settings",
                     "GET /api/v1/admin/chat/health", "GET /api/v1/admin/chat/huggingface/search", "PUT /api/v1/admin/chat/secrets/{name}", "POST /api/v1/chat/conversations/{id}/stop" })
            Assert.Contains(operations, o => o.Key == key);
        Assert.Contains("ChatModelsOverview", operations.Single(o => o.Key == "GET /api/v1/admin/chat/models").Operation.GetProperty("responses").GetProperty("200")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
    }

    [Fact]
    public void Api_operations_document_problem_responses_and_typed_results()
    {
        foreach (var (key, path, operation) in Operations().Where(o => o.Path.StartsWith("/api/v1/", StringComparison.Ordinal) && !Anonymous.Contains(o.Key)))
        {
            var responses = operation.GetProperty("responses");
            foreach (var status in new[] { "400", "401", "403", "404", "429" })
            {
                Assert.True(responses.TryGetProperty(status, out var response), $"{key}: no {status}");
                Assert.True(response.GetProperty("content").TryGetProperty("application/problem+json", out _), $"{key}: {status} is not a problem response");
            }
            Assert.True(responses.EnumerateObject().Any(r => r.Name.StartsWith('2')), $"{key}: no success response");
        }
        var search = Operations().Single(o => o.Key == "GET /api/v1/search").Operation.GetProperty("responses").GetProperty("200");
        Assert.Contains("SearchResponse", search.GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        var explorer = Operations().Single(o => o.Key == "GET /api/v1/graph/explorer/knowledge").Operation;
        Assert.Contains("ExplorerGraph", explorer.GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        var parameters = explorer.GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ToList();
        foreach (var name in new[] { "project", "focus", "expand", "depth", "direction", "kind", "relationKind", "minimumCertainty", "branch", "maxNodes", "maxEdges" })
            Assert.Contains(name, parameters);
        var settings = Operations().Single(o => o.Key == "GET /api/v1/admin/settings").Operation.GetProperty("responses").GetProperty("200");
        Assert.Contains("SystemSettings", settings.GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
    }

    [Fact]
    public void Routes_documented_in_API_md_exist()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources are not available.");
        var markdown = File.ReadAllText(Path.Combine(root!, "docs", "API.md"));
        var documented = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in DocumentedRoute().Matches(markdown))
        {
            var path = Normalize(match.Groups["path"].Value.Split('?')[0]);
            foreach (var method in match.Groups["methods"].Value.Split('/')) documented.Add(method + " " + path);
        }
        Assert.True(documented.Count > 30, $"only {documented.Count} documented routes parsed");
        var actual = Operations().Select(o => o.Key[..o.Key.IndexOf(' ')] + " " + Normalize(o.Path)).ToHashSet(StringComparer.Ordinal);
        var missing = documented.Where(d => !actual.Contains(d)).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Documented but not in the OpenAPI document: " + string.Join(", ", missing));
    }

    /// <summary>Route parameters compare by position only (<c>{id}</c> = <c>{runId}</c>).</summary>
    private static string Normalize(string path) => RouteParameter().Replace(path.TrimEnd('/'), "{}");

    [GeneratedRegex(@"`(?<methods>(?:GET|POST|PUT|DELETE|PATCH)(?:/(?:GET|POST|PUT|DELETE|PATCH))*) (?<path>/api/v1/[^`\s]*)`")]
    private static partial Regex DocumentedRoute();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
