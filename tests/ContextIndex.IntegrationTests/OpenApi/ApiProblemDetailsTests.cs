// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>Shared host of the problem-details tests (Development or Production).</summary>
public abstract class ApiProblemFixture : WebTestFactory, IAsyncLifetime
{
    public string AdminKey { get; private set; } = "";
    public HttpClient Session { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var admin = await EnsureAdminAsync();
        await CreateIndexedProjectAsync("alpha", new Dictionary<string, string> { ["alpha.md"] = "# Alpha\n\nThe zanzibar procedure.\n" });
        AdminKey = await CreateKeyAsync(admin);
        Session = await LoginAsync("admin", AdminPassword);
    }

    /// <summary>Breaks the project database (renames a table) so that a query fails inside the database provider.</summary>
    public async Task<IAsyncDisposable> BreakProjectDatabaseAsync()
    {
        await RenameAsync("kn_documents", "kn_documents_moved");
        return new Restore(this);
    }

    private async Task RenameAsync(string from, string to)
    {
        var directory = Path.Combine(DataDirectory, "projects");
        var files = Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*.db") : [];
        foreach (var file in files.Prepend(Path.Combine(DataDirectory, "contextindex.db")))
        {
            await using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"ALTER TABLE {from} RENAME TO {to}";
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class Restore(ApiProblemFixture owner) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await owner.RenameAsync("kn_documents_moved", "kn_documents");
    }
}

public sealed class DevelopmentApiProblemFixture : ApiProblemFixture;

public sealed class ProductionApiProblemFixture : ApiProblemFixture
{
    protected override string EnvironmentName => "Production";
}

/// <summary>
/// Bad input on the HTTP API is an RFC 7807 problem naming the offending field, in Development and in Production; no response
/// contains a stack trace, the request headers or cookies (the developer exception page used to answer API binding errors).
/// </summary>
public abstract class ApiProblemDetailsTests<TFixture>(TFixture fixture) where TFixture : ApiProblemFixture
{
    private const string LeakHeader = "X-Leak-Probe";
    private const string LeakValue = "header-value-must-not-be-echoed";
    private const string LeakCookie = "cookie-value-must-not-be-echoed";
    private static readonly string[] Internals = ["   at ", ".cs:line", "Microsoft.AspNetCore", "BadHttpRequestException", "System.", LeakValue, LeakCookie, "Cookie:"];

    private HttpClient KeyClient()
    {
        var client = fixture.CreateKeyClient(fixture.AdminKey);
        client.DefaultRequestHeaders.Add(LeakHeader, LeakValue);
        client.DefaultRequestHeaders.Add("Cookie", "probe=" + LeakCookie);
        return client;
    }

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode}: {body}");
        Assert.True(response.Content.Headers.ContentType?.MediaType == "application/problem+json",
            $"{(int)response.StatusCode} {response.Content.Headers.ContentType} {string.Join("; ", response.Headers.Concat(response.Content.Headers).Select(h => h.Key + "=" + string.Join(",", h.Value)))}: {body}");
        foreach (var fragment in Internals) Assert.DoesNotContain(fragment, body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);
        var problem = json.RootElement.Clone();
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        // Every problem is complete: a type and a human-readable detail (docs/API.md, "Errors").
        Assert.True(problem.TryGetProperty("type", out var type) && !string.IsNullOrWhiteSpace(type.GetString()), body);
        Assert.True(problem.TryGetProperty("detail", out var detail) && !string.IsNullOrWhiteSpace(detail.GetString()), body);
        Assert.True(problem.TryGetProperty("traceId", out _), body);
        return problem;
    }

    private static string Error(JsonElement problem, string field) =>
        string.Join(" | ", problem.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()));

    [Theory]
    [InlineData("/api/v1/search")]
    [InlineData("/api/v1/search?q=")]
    [InlineData("/api/v1/search?q=%20%20")]
    [InlineData("/api/v1/search?mode=keyword")]
    public async Task A_missing_or_blank_search_text_names_the_field(string url)
    {
        var problem = await ProblemAsync(await KeyClient().GetAsync(url, TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.Equal("q: The search text is required.", problem.GetProperty("detail").GetString());
        Assert.Equal("The search text is required.", Error(problem, "q"));
    }

    [Fact]
    public async Task Unknown_enum_values_list_the_allowed_values()
    {
        var problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/search?q=orders&mode=fuzzy", TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.Equal("'fuzzy' is not allowed. Allowed values: hybrid, keyword, semantic.", Error(problem, "mode"));
        problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/graph/trace?key=table:x&direction=sideways&minimumCertainty=maybe",
            TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.Contains("downstream, upstream, both", Error(problem, "direction"), StringComparison.Ordinal);
        Assert.Contains("verified, documented, inferred", Error(problem, "minimumCertainty"), StringComparison.Ordinal);
        // Accepted spellings keep working (case-insensitive values and documented aliases).
        Assert.Equal(HttpStatusCode.OK, (await KeyClient().GetAsync("/api/v1/search?q=zanzibar&mode=KEYWORD", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Numbers_that_cannot_be_bound_or_are_out_of_range_name_the_field()
    {
        var problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/search?q=orders&page=abc", TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.True(Error(problem, "page") == "'abc' is not valid here: expected a whole number.", problem.GetRawText());
        problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/search?q=orders&page=0&pageSize=-5", TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.Equal("Must be at least 1.", Error(problem, "page"));
        Assert.Equal("Must be at least 1.", Error(problem, "pageSize"));
        problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/projects/alpha/documents?offset=-1", TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.Equal("Must be at least 0.", Error(problem, "offset"));
        problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/projects/alpha/documents?sourceId=not-a-guid", TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.Contains("expected a GUID", Error(problem, "sourceId"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Service_validation_messages_are_attributed_to_their_parameter()
    {
        var problem = await ProblemAsync(await fixture.Session.GetAsync("/api/v1/admin/monitoring/requests?groupBy=planet", TestContext.Current.CancellationToken),
            HttpStatusCode.BadRequest);
        Assert.StartsWith("groupBy must be one of", Error(problem, "groupBy"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Malformed_json_bodies_point_at_the_position_or_field()
    {
        var problem = await ProblemAsync(await fixture.Session.PostAsync("/api/v1/account/api-keys",
            new StringContent("{\"name\": \"ci\", ", Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.StartsWith("The request body is not valid JSON (line 1, position", Error(problem, "body"), StringComparison.Ordinal);

        problem = await ProblemAsync(await fixture.Session.PostAsync("/api/v1/account/api-keys",
            new StringContent("{\"name\": \"ci\", \"expiresInDays\": \"soon\"}", Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.True(problem.GetProperty("errors").TryGetProperty("expiresInDays", out _), problem.GetRawText());
        Assert.StartsWith("Expected a whole number", Error(problem, "expiresInDays"), StringComparison.Ordinal);

        problem = await ProblemAsync(await fixture.Session.PostAsync("/api/v1/account/api-keys",
            new StringContent("", Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.Equal("A JSON request body is required.", Error(problem, "body"));

        problem = await ProblemAsync(await fixture.Session.PostAsync("/api/v1/account/api-keys",
            new StringContent("name=ci", Encoding.UTF8, "text/plain"), TestContext.Current.CancellationToken), HttpStatusCode.UnsupportedMediaType);
        Assert.Contains("Content-Type: application/json", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Body_less_error_statuses_get_a_problem_body()
    {
        var anonymous = fixture.CreateClient();
        var problem = await ProblemAsync(await anonymous.GetAsync("/api/v1/search?q=orders", TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized);
        Assert.Contains("Authorization: Bearer", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/admin/settings", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden);
        Assert.Contains("browser session", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/no-such-endpoint", TestContext.Current.CancellationToken), HttpStatusCode.NotFound);
        Assert.Contains("No API endpoint matches GET /api/v1/no-such-endpoint", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Service_validation_problems_name_the_first_error_in_the_detail()
    {
        var problem = await ProblemAsync(await fixture.Session.PostAsJsonAsync("/api/v1/manage/projects", new { id = "Not a valid id!", name = "x" },
            TestContext.Current.CancellationToken), HttpStatusCode.BadRequest);
        Assert.Equal("Validation failed", problem.GetProperty("title").GetString());
        Assert.StartsWith("Id: ", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.True(problem.GetProperty("errors").TryGetProperty("Id", out _), problem.GetRawText());
    }

    [Fact]
    public async Task Problems_without_a_detail_of_their_own_are_completed()
    {
        // A conflict an endpoint answers with status only, and a status the framework knows no type for.
        var completed = new Microsoft.AspNetCore.Mvc.ProblemDetails { Status = 429 };
        Api.ApiProblems.Complete(completed, 429);
        Assert.Equal(Api.ApiProblems.TooManyRequestsType, completed.Type);
        Assert.Equal("Too Many Requests", completed.Title);
        Assert.Equal("Too many requests. Wait before retrying.", completed.Detail);
        var validation = new Microsoft.AspNetCore.Http.HttpValidationProblemDetails(new Dictionary<string, string[]> { ["name"] = ["Required."] }) { Status = 400 };
        Api.ApiProblems.Complete(validation, 400);
        Assert.Equal("name: Required.", validation.Detail);
        Assert.Equal("about:blank", validation.Type);
        var unknown = new Microsoft.AspNetCore.Mvc.ProblemDetails();
        Api.ApiProblems.Complete(unknown, 418);
        Assert.Equal(418, unknown.Status);
        Assert.False(string.IsNullOrWhiteSpace(unknown.Detail));
        // Through the host: the framework's own 405 of an API route.
        var problem = await ProblemAsync(await KeyClient().DeleteAsync("/api/v1/search?q=x", TestContext.Current.CancellationToken), HttpStatusCode.MethodNotAllowed);
        Assert.Contains("DELETE is not supported", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("cix_notavalidkeynotavalidkeynotavalid")]
    public async Task Every_401_carries_a_www_authenticate_challenge(string? key)
    {
        var client = fixture.CreateClient();
        foreach (var url in new[] { "/api/v1/search?q=orders", "/api/v1/projects", "/openapi/v1.json" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (key is not null) request.Headers.Add("X-Api-Key", key);
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            var challenge = Assert.Single(response.Headers.WwwAuthenticate);
            Assert.Equal("Bearer", challenge.Scheme);
            Assert.Contains("realm=\"ContextIndex\"", challenge.Parameter, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Unexpected_errors_are_a_generic_problem_without_internals()
    {
        await using (await fixture.BreakProjectDatabaseAsync())
        {
            var problem = await ProblemAsync(await KeyClient().GetAsync("/api/v1/projects/alpha/documents", TestContext.Current.CancellationToken),
                HttpStatusCode.InternalServerError);
            Assert.Equal(Core.Security.SafeErrors.GenericMessage, problem.GetProperty("detail").GetString());
            Assert.DoesNotContain("kn_documents", problem.GetRawText(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Valid_requests_are_unchanged()
    {
        var search = await KeyClient().GetFromJsonAsync<JsonElement>("/api/v1/search?q=zanzibar&mode=keyword&project=alpha&page=1&pageSize=5",
            TestContext.Current.CancellationToken);
        Assert.True(search.GetProperty("results").GetArrayLength() > 0);
    }
}

public sealed class DevelopmentApiProblemDetailsTests(DevelopmentApiProblemFixture fixture)
    : ApiProblemDetailsTests<DevelopmentApiProblemFixture>(fixture), IClassFixture<DevelopmentApiProblemFixture>;

public sealed class ProductionApiProblemDetailsTests(ProductionApiProblemFixture fixture)
    : ApiProblemDetailsTests<ProductionApiProblemFixture>(fixture), IClassFixture<ProductionApiProblemFixture>;

/// <summary>The API reference stays available only to signed-in users and is configured for offline use and API keys.</summary>
public sealed class ApiReferencePageTests(DevelopmentApiProblemFixture fixture) : IClassFixture<DevelopmentApiProblemFixture>
{
    [Fact]
    public async Task Signed_in_users_get_the_offline_reference_that_prefers_the_bearer_scheme()
    {
        var response = await fixture.Session.GetAsync("/api/docs/", TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, html);
        foreach (var setting in new[] { "\"preferredSecurityScheme\":[\"Bearer\"]", "\"telemetry\":false", "\"agent\":{\"disabled\":true}", "\"mcp\":{\"disabled\":true}",
                     "\"withDefaultFonts\":false", "\"persistAuth\":false" })
            Assert.Contains(setting, html, StringComparison.Ordinal);
        Assert.DoesNotContain("https://", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Access_to_the_reference_and_the_document_is_unchanged()
    {
        var anonymous = fixture.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.NotEqual(HttpStatusCode.OK, (await anonymous.GetAsync("/api/docs/", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken)).StatusCode);
        var key = fixture.CreateKeyClient(fixture.AdminKey);
        // API keys can read the document but not the interactive page.
        Assert.Equal(HttpStatusCode.OK, (await key.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await key.GetAsync("/api/docs/", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await fixture.Session.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Theory]
    [InlineData("Bearer ", false)]
    [InlineData("Bearer    ", false)]
    [InlineData("Bearer eyJhbGciOi.token", true)]
    public void A_bearer_header_without_a_token_is_no_credential(string authorization, bool oauthToken)
    {
        // With OAuth enabled, any "Bearer ..." used to select the access-token scheme, so an empty token field of an API client
        // turned a signed-in browser request into a 401; a blank token now leaves the session cookie in charge.
        var options = new Infrastructure.Configuration.ContextIndexOptions();
        options.OAuth.Enabled = true;
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Request.Path = "/api/v1/projects";
        context.Request.Headers.Authorization = authorization;
        var scheme = Web.ContextIndexWebHost.SelectScheme(context, options);
        Assert.Equal(oauthToken ? Web.Security.OAuth.OAuthConstants.TokenScheme : Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme, scheme);
    }
}
