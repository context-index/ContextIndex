// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// The HTTP API of database connectors, project databases and migrations: administrator sessions only (API keys, including an
/// administrator's, and maintainers are refused), no secrets in responses, problem responses, and the end-to-end flows.
/// </summary>
public sealed class StorageApiTests : IClassFixture<StorageApiTests.Fixture>
{
    private const string Secret = "Api-Test-Secret-91!";
    private readonly Fixture fixture;

    public StorageApiTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminId { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            AdminId = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("api-a", new Dictionary<string, string> { ["a.md"] = "# Alpha\n\nThe ledger reconciles warehouse invoices.\n" });
            await CreateIndexedProjectAsync("api-b", new Dictionary<string, string> { ["b.md"] = "# Beta\n\nThe ledger exports warehouse reports.\n" });
        }
    }

    /// <summary>Writes real responses for the API documentation when CONTEXTINDEX_API_EXAMPLES names a file.</summary>
    private static void Example(string title, string json)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_API_EXAMPLES") is not { Length: > 0 } file) return;
        using var document = JsonDocument.Parse(json);
        var pretty = JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
        File.AppendAllText(file, $"### {title}\n\n```json\n{pretty}\n```\n\n");
    }

    private static object Profile(int port = 1) => new
    {
        host = "127.0.0.1", port, username = "ci_owner", password = Secret, sslMode = "prefer", certificateValidation = "full", connectTimeoutSeconds = 2,
    };

    [Fact]
    public async Task Connector_endpoints_are_for_administrator_sessions_only_and_never_return_secrets()
    {
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var maintainerName = "maint-" + Guid.NewGuid().ToString("N")[..6];
        await fixture.CreateUserAsync(maintainerName, ContextIndex.Core.Security.Roles.Maintainer);
        var maintainer = await fixture.LoginAsync(maintainerName, WebTestFactory.UserPassword);
        var adminKey = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.AdminId));

        foreach (var client in new[] { maintainer, adminKey })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/database-connectors")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/admin/database-connectors/postgresql", Profile())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/admin/database-connectors/postgresql/test", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/storage/jobs")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/manage/projects/api-a/storage/plan", new { targetProvider = "sqlite" })).StatusCode);
        }
        // State changes from a browser session need the CSRF header.
        var noCsrf = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.PostAsJsonAsync("/api/v1/admin/database-connectors/postgresql", Profile())).StatusCode);

        var created = await admin.PostAsJsonAsync("/api/v1/admin/database-connectors/postgresql", Profile());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Secret, body);
        Assert.DoesNotContain("password\":\"", body);
        using (var json = JsonDocument.Parse(body)) Assert.True(json.RootElement.GetProperty("hasPassword").GetBoolean());
        Example("POST /api/v1/admin/database-connectors/postgresql → 201", body);

        var second = await admin.PostAsJsonAsync("/api/v1/admin/database-connectors/postgresql", Profile());
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("application/problem+json", second.Content.Headers.ContentType?.MediaType);
        var conflict = await second.Content.ReadAsStringAsync();
        Assert.Contains("already exists", conflict);
        Example("Second profile → 409", conflict);

        var test = await admin.PostAsJsonAsync("/api/v1/admin/database-connectors/postgresql/test", new { });
        Assert.Equal(HttpStatusCode.OK, test.StatusCode);
        var report = await test.Content.ReadFromJsonAsync<JsonElement>();
        var connectivity = report.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "connectivity");
        Assert.Equal("Failed", connectivity.GetProperty("status").GetString());
        Assert.DoesNotContain(Secret, report.GetRawText());
        Example("POST /api/v1/admin/database-connectors/postgresql/test → 200 (server unreachable)", report.GetRawText());

        var list = await admin.GetStringAsync("/api/v1/admin/database-connectors");
        Assert.DoesNotContain(Secret, list);
        Assert.Contains("\"supported\":true", list);

        var invalid = await admin.PutAsJsonAsync("/api/v1/admin/database-connectors/postgresql", new { host = "", port = 0, username = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/admin/database-connectors/postgresql")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/admin/database-connectors/postgresql")).StatusCode);
    }

    [Fact]
    public async Task Unavailable_postgresql_returns_a_problem_with_the_sqlite_fallback_which_must_be_confirmed()
    {
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var project = new { id = "api-fallback", name = "API fallback", indexingMode = "Manual", folders = Array.Empty<object>() };
        var rejected = await admin.PostAsJsonAsync("/api/v1/manage/projects?storage=postgresql", project);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("storage-unavailable", problem.GetProperty("code").GetString());
        Assert.Equal("sqlite", problem.GetProperty("fallbackProvider").GetString());
        Assert.NotEmpty(problem.GetProperty("reasons").EnumerateArray());
        Example("POST /api/v1/manage/projects?storage=postgresql → 409", problem.GetRawText());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/projects/api-fallback")).StatusCode);

        var accepted = await admin.PostAsJsonAsync("/api/v1/manage/projects?storage=sqlite&fallbackConfirmed=true&fallbackReason=no%20connector", project);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        var status = await admin.GetFromJsonAsync<JsonElement>("/api/v1/manage/projects/api-fallback/storage");
        Assert.Equal("sqlite", status.GetProperty("storage").GetString());
        Assert.Equal("no connector", status.GetProperty("fallbackReason").GetString());
        Example("GET /api/v1/manage/projects/api-fallback/storage → 200", status.GetRawText());
        Assert.Equal("sqlite", (await admin.GetFromJsonAsync<JsonElement>("/api/v1/projects/api-fallback")).GetProperty("storage").GetString());
    }

    [Fact]
    public async Task A_database_change_runs_in_the_background_after_both_confirmations()
    {
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var plan = await admin.PostAsJsonAsync("/api/v1/manage/projects/api-b/storage/plan", new { targetProvider = "sqlite", method = "copy" });
        Assert.Equal(HttpStatusCode.OK, plan.StatusCode);
        var planBody = await plan.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(planBody.GetProperty("canStart").GetBoolean());
        Assert.True(planBody.GetProperty("source").GetProperty("documents").GetInt64() > 0);
        Example("POST /api/v1/manage/projects/api-b/storage/plan → 200", planBody.GetRawText());

        var unconfirmed = await admin.PostAsJsonAsync("/api/v1/manage/projects/api-b/storage/change",
            new { targetProvider = "sqlite", method = "copy", confirmed = true, confirmProjectName = "wrong" });
        Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);

        var started = await admin.PostAsJsonAsync("/api/v1/manage/projects/api-b/storage/change",
            new { targetProvider = "sqlite", method = "copy", confirmed = true, confirmProjectName = "api-b" });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var location = started.Headers.Location!.ToString();
        JsonElement job = default;
        for (var i = 0; i < 150; i++)
        {
            job = await admin.GetFromJsonAsync<JsonElement>(location);
            if (job.GetProperty("status").GetString() is "succeeded" or "failed" or "rolled-back") break;
            await Task.Delay(200);
        }
        Assert.Equal("succeeded", job.GetProperty("status").GetString());
        Assert.True(job.GetProperty("validation").GetProperty("passed").GetBoolean());
        Example("GET /api/v1/admin/storage/jobs/{id} → 200 (completed)", job.GetRawText());

        // Federated search over the API: both projects, each result with project, database and citation.
        var search = await admin.GetFromJsonAsync<JsonElement>("/api/v1/search?q=ledger%20warehouse&mode=keyword&project=api-a&project=api-b");
        Assert.Equal(["api-a", "api-b"], search.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("projectId").GetString()).Distinct().Order());
        Assert.All(search.GetProperty("results").EnumerateArray(), r => Assert.Equal("sqlite", r.GetProperty("storage").GetString()));
        Assert.Equal(2, search.GetProperty("projects").GetArrayLength());
        Example("GET /api/v1/search?q=ledger%20warehouse&mode=keyword&project=api-a&project=api-b → 200", search.GetRawText());
        var databases = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/storage/databases?projectId=api-b");
        Assert.Equal(2, databases.GetArrayLength());
    }
}
