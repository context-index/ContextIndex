// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.OpenApi;

public sealed class OpenApiFixture : OpenApiTestFactory, IAsyncLifetime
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
    // The download of an attachment link carries its own credential (the signed, short-lived token in the query).
    private static readonly HashSet<string> Anonymous = ["GET /api/v1/health", "GET /api/v1/attachments/download"];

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

    /// <summary>A management or administration operation: the browser session or an API key with <paramref name="scope"/> (never a read-only key).</summary>
    internal static void AssertScoped(JsonElement operation, string scope, string? key = null)
    {
        Assert.Equal(["ApiKey", "Bearer", "Cookie"], Schemes(operation).Order(StringComparer.Ordinal));
        Assert.True(operation.TryGetProperty("x-contextindex-api-key-scope", out var needed) && needed.GetString() == scope, key);
    }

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
    public void Knowledge_endpoints_accept_every_key_and_management_endpoints_only_scoped_keys()
    {
        var operations = Operations().ToDictionary(o => o.Key, o => o.Operation);
        Assert.Equal(["ApiKey", "Bearer", "Cookie"], Schemes(operations["GET /api/v1/search"]).Order(StringComparer.Ordinal));
        Assert.Equal(["ApiKey", "Bearer", "Cookie"], Schemes(operations["GET /api/v1/graph/impact"]).Order(StringComparer.Ordinal));
        foreach (var view in new[] { "files", "architecture", "knowledge", "cross-project", "{view}/mermaid" })
            Assert.Equal(["ApiKey", "Bearer", "Cookie"], Schemes(operations["GET /api/v1/graph/explorer/" + view]).Order(StringComparer.Ordinal));
        AssertScoped(operations["PUT /api/v1/admin/settings"], "admin");
        AssertScoped(operations["POST /api/v1/manage/projects"], "admin");
        AssertScoped(operations["POST /api/v1/account/api-keys"], "write");
        AssertScoped(operations["PUT /api/v1/manage/projects/{id}"], "write");
        // Database connectors, provisioning and migrations: browser sessions of administrators or API keys with the admin scope only.
        foreach (var key in new[] { "GET /api/v1/admin/database-connectors", "POST /api/v1/admin/database-connectors/{type}",
                     "POST /api/v1/admin/database-connectors/{type}/test", "DELETE /api/v1/admin/database-connectors/{type}", "PUT /api/v1/admin/storage/defaults",
                     "POST /api/v1/manage/projects/{projectId}/storage/change", "POST /api/v1/manage/projects/{projectId}/storage/revert",
                     "DELETE /api/v1/admin/storage/databases/{id}" })
            AssertScoped(operations[key], "admin", key);
        var test = operations["POST /api/v1/admin/database-connectors/{type}/test"].GetProperty("responses").GetProperty("200");
        Assert.Contains("ConnectorTestReport", test.GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.True(operations["POST /api/v1/manage/projects"].GetProperty("responses").TryGetProperty("409", out _));
    }

    [Fact]
    public void Chat_and_model_administration_need_a_session_or_a_scoped_key_and_are_documented()
    {
        var operations = Operations().ToList();
        var chat = operations.Where(o => o.Path.StartsWith("/api/v1/chat", StringComparison.Ordinal) || o.Path.StartsWith("/api/v1/admin/chat", StringComparison.Ordinal)).ToList();
        Assert.True(chat.Count >= 20, $"only {chat.Count} chat operations");
        foreach (var (key, _, operation) in chat)
        {
            AssertScoped(operation, key.Contains("/api/v1/admin/", StringComparison.Ordinal) ? "admin" : "write", key);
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
    public void Every_parameter_has_a_description_and_examples()
    {
        var incomplete = new List<string>();
        foreach (var (key, _, operation) in Operations())
        {
            if (!operation.TryGetProperty("parameters", out var parameters)) continue;
            foreach (var parameter in parameters.EnumerateArray())
            {
                var name = parameter.GetProperty("name").GetString();
                var described = parameter.TryGetProperty("description", out var description) && !string.IsNullOrWhiteSpace(description.GetString());
                var example = parameter.TryGetProperty("example", out _) || (parameter.TryGetProperty("examples", out var examples) && examples.EnumerateObject().Any());
                if (!described || !example) incomplete.Add($"{key} {name}");
            }
        }
        Assert.True(incomplete.Count == 0, "Without description or example (add them to ApiParameterCatalog): " + string.Join(", ", incomplete));
    }

    [Fact]
    public void Parameters_document_allowed_values_defaults_and_limits()
    {
        var search = Operations().Single(o => o.Key == "GET /api/v1/search").Operation.GetProperty("parameters").EnumerateArray()
            .ToDictionary(p => p.GetProperty("name").GetString()!);
        var mode = search["mode"];
        Assert.Equal(["hybrid", "keyword", "semantic"], mode.GetProperty("schema").GetProperty("enum").EnumerateArray().Select(v => v.GetString()));
        Assert.Equal("hybrid", mode.GetProperty("schema").GetProperty("default").GetString());
        foreach (var value in new[] { "`hybrid`: Keyword and semantic", "`keyword`: Full-text", "`semantic`: Embedding similarity" })
            Assert.Contains(value, mode.GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Equal(3, mode.GetProperty("examples").EnumerateObject().Count());
        Assert.True(search["q"].GetProperty("required").GetBoolean());
        Assert.Equal(1000, search["q"].GetProperty("schema").GetProperty("maxLength").GetInt32());
        Assert.Equal(1, search["page"].GetProperty("schema").GetProperty("minimum").GetInt32());
        Assert.Equal(10, search["pageSize"].GetProperty("schema").GetProperty("default").GetInt32());
        Assert.False(search["approvedOnly"].GetProperty("schema").GetProperty("default").GetBoolean());
        var trace = Operations().Single(o => o.Key == "GET /api/v1/graph/trace").Operation.GetProperty("parameters").EnumerateArray()
            .Single(p => p.GetProperty("name").GetString() == "direction");
        Assert.Equal("downstream", trace.GetProperty("schema").GetProperty("default").GetString());
    }

    [Fact]
    public void Every_json_request_body_has_named_examples()
    {
        var missing = new List<string>();
        foreach (var (key, _, operation) in Operations())
        {
            if (!operation.TryGetProperty("requestBody", out var body)) continue;
            foreach (var media in body.GetProperty("content").EnumerateObject().Where(m => m.Name.Contains("json", StringComparison.Ordinal)))
            {
                // Binary uploads (plugin packages and licenses) have no JSON example.
                if (media.Value.GetProperty("schema").GetRawText().Contains("schemas/Stream", StringComparison.Ordinal)) continue;
                if (!media.Value.TryGetProperty("examples", out var examples) || !examples.EnumerateObject().Any()) missing.Add(key);
            }
        }
        Assert.True(missing.Count == 0, "Without body examples (add them to ApiRequestExamples): " + string.Join(", ", missing));
        var keys = Operations().Single(o => o.Key == "POST /api/v1/account/api-keys").Operation.GetProperty("requestBody").GetProperty("content")
            .GetProperty("application/json").GetProperty("examples");
        Assert.Equal("CI pipeline", keys.GetProperty("ci").GetProperty("value").GetProperty("name").GetString());
        Assert.Equal(90, keys.GetProperty("ci").GetProperty("value").GetProperty("expiresInDays").GetInt32());
    }

    [Fact]
    public void Request_body_examples_are_valid_bodies_of_their_type()
    {
        var web = fixture.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
        var strict = new JsonSerializerOptions(web) { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
        var checkedExamples = 0;
        foreach (var type in Api.Documentation.ApiRequestExamples.Types)
        {
            foreach (var example in Api.Documentation.ApiRequestExamples.For(type))
            {
                var json = JsonSerializer.Serialize(example.Value, example.Value.GetType(), web);
                Assert.NotNull(JsonSerializer.Deserialize(json, type, strict));
                checkedExamples++;
            }
        }
        Assert.True(checkedExamples > 50, $"only {checkedExamples} examples");
    }

    [Fact]
    public void State_changing_session_operations_document_the_csrf_header()
    {
        static JsonElement? Csrf(JsonElement operation) => operation.TryGetProperty("parameters", out var parameters)
            ? parameters.EnumerateArray().Cast<JsonElement?>().FirstOrDefault(p => p!.Value.GetProperty("name").GetString() == "X-Requested-With") : null;
        var operations = Operations().ToDictionary(o => o.Key, o => o.Operation);
        var header = Csrf(operations["POST /api/v1/account/api-keys"]);
        Assert.NotNull(header);
        Assert.Equal("header", header.Value.GetProperty("in").GetString());
        Assert.True(header.Value.GetProperty("required").GetBoolean());
        Assert.Equal("ContextIndex", header.Value.GetProperty("schema").GetProperty("enum")[0].GetString());
        Assert.NotNull(Csrf(operations["PUT /api/v1/admin/settings"]));
        Assert.Null(Csrf(operations["GET /api/v1/admin/settings"]));
        Assert.Null(Csrf(operations["GET /api/v1/search"]));
    }

    [Fact]
    public void The_description_explains_authentication_and_errors()
    {
        var description = fixture.Document.GetProperty("info").GetProperty("description").GetString()!;
        foreach (var text in new[] { "Authorization: Bearer cix_", "/account/api-keys", "POST /api/v1/account/api-keys", "GET /api/v1/health", "401 Unauthorized",
                     "403 Forbidden", "X-Requested-With: ContextIndex", "application/problem+json", "The search text is required." })
            Assert.Contains(text, description, StringComparison.Ordinal);
        var bearer = fixture.Document.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer").GetProperty("description").GetString();
        Assert.Contains("Authorization: Bearer cix_", bearer, StringComparison.Ordinal);
        var examples = fixture.Document.GetProperty("components").GetProperty("examples");
        Assert.Equal("The search text is required.", examples.GetProperty("ValidationProblem").GetProperty("value").GetProperty("errors").GetProperty("q")[0].GetString());
        var badRequest = Operations().Single(o => o.Key == "GET /api/v1/search").Operation.GetProperty("responses").GetProperty("400").GetProperty("content")
            .GetProperty("application/problem+json").GetProperty("examples").GetProperty("ValidationProblem");
        Assert.Equal("#/components/examples/ValidationProblem", badRequest.GetProperty("$ref").GetString());
    }

    /// <summary>
    /// Routes named in the hand-written pages of the documentation site (docs/API.md moved there) exist. The generated API reference
    /// (docs-site/docs/http-api/reference) is left out: ApiReferencePagesTests compares it with the document as a whole.
    /// </summary>
    [Fact]
    public void Routes_documented_on_the_documentation_site_exist()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources are not available.");
        var site = Path.Combine(root!, "docs-site");
        var docs = Path.Combine(site, "docs");
        var reference = Path.Combine(docs, "http-api", "reference") + Path.DirectorySeparatorChar;
        // The generated release-notes page (not committed) quotes old changelog lines, with routes renamed since: skipped (GeneratedDocsPages).
        var markdown = string.Join('\n', Directory.EnumerateFiles(docs, "*.md*", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(reference, StringComparison.OrdinalIgnoreCase) && !GeneratedDocsPages.IsGenerated(site, f)).Order(StringComparer.Ordinal).Select(File.ReadAllText));
        var documented = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in DocumentedRoute().Matches(markdown))
        {
            var path = Normalize(match.Groups["path"].Value.Split('?')[0]);
            foreach (var method in match.Groups["methods"].Value.Split('/')) documented.Add(method + " " + path);
        }
        Assert.True(documented.Count > 30, $"only {documented.Count} documented routes parsed");
        var actual = Operations().Select(o => o.Key[..o.Key.IndexOf(' ')] + " " + Normalize(o.Path)).ToHashSet(StringComparer.Ordinal);
        // "`DELETE /api/v1/manage/projects…`" names a group of routes: at least one route must start with the prefix.
        var missing = documented.Where(d => d.EndsWith('…') ? !actual.Any(a => a.StartsWith(d.TrimEnd('…'), StringComparison.Ordinal)) : !actual.Contains(d))
            .Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Documented but not in the OpenAPI document: " + string.Join(", ", missing));
    }

    /// <summary>Route parameters compare by position only (<c>{id}</c> = <c>{runId}</c>).</summary>
    private static string Normalize(string path) => RouteParameter().Replace(path.TrimEnd('/'), "{}");

    [GeneratedRegex(@"`(?<methods>(?:GET|POST|PUT|DELETE|PATCH)(?:/(?:GET|POST|PUT|DELETE|PATCH))*) (?<path>/api/v1/[^`\s]*)`")]
    private static partial Regex DocumentedRoute();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
