// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Projects;
using ContextIndex.IntegrationTests.PostgreSql;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The privacy boundary of personal projects (client agent, ticket P1-03): a personal project is read by its owner only. The access matrix
/// covers the owner, a Reader and a Maintainer with "all projects" grants, an administrator (session, API key with the admin scope), other
/// users, API keys of the owner and of others, OAuth tokens (through the resolver), and a sweep of every GET endpoint of the HTTP API and
/// every MCP tool that must never return the personal project's content or name to anyone but its owner. Runs on SQLite and on PostgreSQL.
/// </summary>
public abstract class PersonalProjectAccessTests<TFixture>(TFixture fixture) where TFixture : PersonalProjectFixture
{
    /// <summary>What may never reach anyone but the owner: a word of the content, the project name and the file name.</summary>
    private static readonly string[] Secrets = [PersonalProjectFixture.ContentMarker, PersonalProjectFixture.NameMarker, PersonalProjectFixture.FileMarker];

    protected TFixture Fixture => fixture;

    private void SkipUnlessAvailable() => Assert.SkipUnless(fixture.Available, PostgresTestDatabase.SkipReason);

    private static async Task<HashSet<string>> ProjectIdsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/v1/projects")).EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToHashSet();

    private static async Task<string> SearchAsync(HttpClient client) =>
        await client.GetStringAsync("/api/v1/search?mode=keyword&q=" + PersonalProjectFixture.QueryWord);

    [Fact]
    public async Task The_owner_reads_the_personal_project_but_cannot_manage_it()
    {
        SkipUnlessAvailable();
        var owner = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.OwnerId));
        Assert.Contains(fixture.PersonalId, await ProjectIdsAsync(owner));
        Assert.Contains(PersonalProjectFixture.ContentMarker, await SearchAsync(owner), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/v1/projects/{fixture.PersonalId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/v1/projects/{fixture.PersonalId}/documents")).StatusCode);

        // Owners read; they never get the generic manage rights (no server folder, link or storage change).
        var writer = fixture.CreateKeyClient(await fixture.CreateScopedKeyAsync(fixture.OwnerId, [ApiKeyScopes.Write]));
        var project = await writer.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{fixture.PersonalId}");
        var update = await writer.PutAsJsonAsync($"/api/v1/manage/projects/{fixture.PersonalId}", new
        {
            id = fixture.PersonalId, name = "renamed", indexingMode = "Manual",
            folders = new[] { new { name = "server", path = fixture.Root, kind = "Mixed", gitMode = "None" } },
        });
        Assert.True(update.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"{update.StatusCode}: {await update.Content.ReadAsStringAsync()}");
        Assert.True(project.ValueKind == JsonValueKind.Object);
    }

    [Fact]
    public async Task Nobody_else_reads_it_not_even_administrators_or_all_projects_grantees()
    {
        SkipUnlessAvailable();
        foreach (var (who, client) in await fixture.OthersAsync())
        {
            var projects = await ProjectIdsAsync(client);
            Assert.DoesNotContain(fixture.PersonalId, projects);
            Assert.Contains("company", projects);
            var search = await SearchAsync(client);
            foreach (var secret in Secrets) Assert.DoesNotContain(secret, search, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/projects/{fixture.PersonalId}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/projects/{fixture.PersonalId.ToUpperInvariant()}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/projects/{fixture.PersonalId}/documents")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/search?q={PersonalProjectFixture.QueryWord}&project={fixture.PersonalId}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/documents/{fixture.PersonalDocumentId}")).StatusCode);
            _ = who;
        }
    }

    [Fact]
    public async Task The_resolver_applies_the_boundary_to_every_credential()
    {
        SkipUnlessAvailable();
        using var scope = fixture.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>();
        ClaimsPrincipal Principal(string userId, string method, string channel, params (string Type, string Value)[] extra) =>
            new(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ContextIndexClaims.AuthMethod, method), new Claim(ContextIndexClaims.Channel, channel),
            }.Concat(extra.Select(e => new Claim(e.Type, e.Value))), "test"));
        var ct = TestContext.Current.CancellationToken;

        // The owner: every credential reads, none manages.
        foreach (var (method, channel) in new[] { ("cookie", "ui"), ("api_key", "api"), ("oauth", "mcp"), ("api_key", "mcp") })
        {
            var owner = await resolver.ResolveAsync(Principal(fixture.OwnerId, method, channel), ct);
            Assert.True(owner.CanRead(fixture.PersonalId), $"owner {method}/{channel}");
            Assert.False(owner.CanManage(fixture.PersonalId), $"owner {method}/{channel}");
        }
        // An owner's key restricted to another project does not reach the personal one.
        var restricted = await resolver.ResolveAsync(Principal(fixture.OwnerId, "api_key", "api", (ContextIndexClaims.ProjectScope, "company")), ct);
        Assert.False(restricted.CanRead(fixture.PersonalId));

        // Administrators and "all projects" grantees: hidden for every credential and every spelling of the id.
        foreach (var user in new[] { fixture.AdminId, fixture.StarReaderId, fixture.StarMaintainerId, fixture.OtherId })
        foreach (var (method, channel, extra) in new[]
                 {
                     ("cookie", "ui", Array.Empty<(string, string)>()), ("oauth", "mcp", [(ContextIndexClaims.OAuthScope, ApiKeyScopes.McpWrite)]),
                     ("api_key", "api", [(ContextIndexClaims.ApiKeyScope, ApiKeyScopes.Admin)]), ("api_key", "mcp", [(ContextIndexClaims.ApiKeyScope, ApiKeyScopes.McpWrite)]),
                 })
        {
            var other = await resolver.ResolveAsync(Principal(user, method, channel, extra), ct);
            Assert.True(other.CanRead("company"), $"{user} {method}");
            Assert.False(other.CanRead(fixture.PersonalId), $"{user} {method}");
            Assert.False(other.CanRead(fixture.PersonalId.ToUpperInvariant()), $"{user} {method}");
            Assert.False(other.CanManage(fixture.PersonalId), $"{user} {method}");
            Assert.Empty(other.FilterReadable(["company", fixture.PersonalId], [fixture.PersonalId.ToUpperInvariant()]));
            Assert.Equal(["company"], other.FilterReadable(["company", fixture.PersonalId], null));
            Assert.DoesNotContain(fixture.PersonalId, other.ExplicitReadable(["company", fixture.PersonalId]) ?? new HashSet<string>([fixture.PersonalId]));
        }

        // Notification recipients (no request principal) get the same boundary.
        var concrete = scope.ServiceProvider.GetRequiredService<AccessScopeResolver>();
        Assert.False((await concrete.ResolveUserAsync(fixture.AdminId, ct))!.CanRead(fixture.PersonalId));
        Assert.True((await concrete.ResolveUserAsync(fixture.OwnerId, ct))!.CanRead(fixture.PersonalId));
    }

    [Fact]
    public async Task Administrators_get_metadata_only_through_the_area_service()
    {
        SkipUnlessAvailable();
        using var scope = fixture.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<AccessScopeResolver>();
        var ct = TestContext.Current.CancellationToken;
        var areas = scope.ServiceProvider.GetRequiredService<PersonalAreaService>();
        var admin = (await resolver.ResolveUserAsync(fixture.AdminId, ct))!;
        var area = Assert.Single(await areas.ListAsync(admin, ct), a => a.OwnerUserId == fixture.OwnerId);
        var project = Assert.Single(area.Projects);
        Assert.Equal(fixture.PersonalId, project.ProjectId);
        Assert.NotNull(project.LastRunStatus);
        var json = JsonSerializer.Serialize(area);
        foreach (var secret in Secrets) Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
        var reader = (await resolver.ResolveUserAsync(fixture.StarReaderId, ct))!;
        await Assert.ThrowsAsync<AccessDeniedException>(() => areas.ListAsync(reader, ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => areas.GetAsync(reader, fixture.OwnerId, ct));
    }

    [Fact]
    public async Task Personal_ids_are_random_and_reserved()
    {
        SkipUnlessAvailable();
        Assert.True(PersonalProjectIds.IsWellFormed(fixture.PersonalId), fixture.PersonalId);
        Assert.DoesNotContain(PersonalProjectFixture.NameMarker, fixture.PersonalId, StringComparison.OrdinalIgnoreCase);
        var ids = Enumerable.Range(0, 2000).Select(_ => PersonalProjectIds.NewId()).ToHashSet();
        Assert.Equal(2000, ids.Count);
        Assert.All(ids, id => Assert.True(PersonalProjectIds.IsWellFormed(id) && ProjectValidation.IsValidSlug(id), id));

        using var scope = fixture.Services.CreateScope();
        var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
        // A company project cannot take an id of the personal namespace (no probing, no confusion), nor a client-sync folder.
        var reserved = await Assert.ThrowsAsync<ValidationException>(() => projects.CreateAsync(WebTestFactory.Admin, new Project { Id = "u-abcdefghjk", Name = "x" }));
        Assert.Contains(Core.Text.ServiceMessages.PersonalProjectIdReserved, reserved.Errors.SelectMany(e => e.Value));
        await Assert.ThrowsAsync<ValidationException>(() => projects.CreateAsync(WebTestFactory.Admin, new Project
        {
            Id = "sync-" + Guid.NewGuid().ToString("N")[..6], Name = "x", Folders = [new SourceFolder { Name = "src", Path = "", GitMode = GitMode.ClientSync }],
        }));
        // No grant can add a reader to a personal project.
        await Assert.ThrowsAsync<ValidationException>(() => fixture.GrantAsync(fixture.PersonalId, PrincipalType.User, fixture.OtherId, AccessLevel.Read));
    }

    [Fact]
    public async Task Even_the_local_administrator_cannot_add_folders_or_links_to_a_personal_project()
    {
        SkipUnlessAvailable();
        using var scope = fixture.Services.CreateScope();
        var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
        var current = (await projects.GetAsync(WebTestFactory.Admin, fixture.PersonalId))!;
        current.Folders.Add(new SourceFolder { Name = "server", Path = fixture.Root, Kind = SourceKind.Mixed, GitMode = GitMode.None });
        await Assert.ThrowsAsync<AccessDeniedException>(() => projects.UpdateAsync(WebTestFactory.Admin, current));
        var audit = scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents;
        Assert.Contains(audit, e => e.Action == "project.updated" && e.Target == fixture.PersonalId && !e.Success);

        // A company project cannot link to it.
        var company = (await projects.GetAsync(WebTestFactory.Admin, "company"))!;
        company.Links.Add(new ProjectLink { ProjectId = "company", LinkedProjectId = fixture.PersonalId, Kind = ProjectLinkKind.Related });
        await Assert.ThrowsAsync<ValidationException>(() => projects.UpdateAsync(WebTestFactory.Admin, company));

        // Deleting it through the generic project deletion is refused for administrators (it does not exist for them).
        using var adminScope = fixture.Services.CreateScope();
        var admin = (await adminScope.ServiceProvider.GetRequiredService<AccessScopeResolver>().ResolveUserAsync(fixture.AdminId, TestContext.Current.CancellationToken))!;
        await Assert.ThrowsAsync<NotFoundException>(() => projects.RequestDeletionAsync(admin, fixture.PersonalId));
    }

    /// <summary>
    /// The guard of the boundary: every GET endpoint of the HTTP API (route parameters and the usual query parameters set to the personal
    /// project), called by an administrator (session and API key with the admin scope) and by an "all projects" Reader, returns nothing of the
    /// personal project's content, name or files. The owner's sweep finds the content (the sweep can see a leak). Every CLI command's endpoints
    /// are among the swept ones, so the CLI in remote mode is covered too.
    /// </summary>
    [Fact]
    public async Task No_get_endpoint_returns_a_personal_project_to_anyone_but_its_owner()
    {
        SkipUnlessAvailable();
        var routes = GetRoutes(fixture);
        Assert.True(routes.Count > 150, $"Only {routes.Count} GET routes were found.");
        var cliGets = CliCatalog.All.SelectMany(c => (c.Api ?? "").Split(", ", StringSplitOptions.RemoveEmptyEntries))
            .Where(a => a.StartsWith("GET ", StringComparison.Ordinal)).Select(a => Parity.ParityGuardTests.Normalize(a[4..])).ToHashSet(StringComparer.Ordinal);
        var swept = routes.Select(r => Parity.ParityGuardTests.Normalize(r)).ToHashSet(StringComparer.Ordinal);
        var unswept = cliGets.Where(c => !swept.Contains(c) && !c.Contains("/oauth-clients", StringComparison.Ordinal)).ToList();
        Assert.True(unswept.Count == 0, "CLI endpoints outside the sweep:\n" + string.Join("\n", unswept));

        var leaks = new List<string>();
        foreach (var (who, client) in await fixture.OthersAsync(includeSession: true))
        foreach (var route in routes)
        {
            var body = await GetBodyAsync(client, Url(route, fixture.PersonalId));
            leaks.AddRange(Secrets.Where(s => body.Contains(s, StringComparison.Ordinal)).Select(s => $"{who}: GET {route} returns '{s}'"));
        }
        Assert.True(leaks.Count == 0, "Personal project content reached someone else:\n" + string.Join("\n", leaks));

        var owner = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.OwnerId));
        Assert.Contains(PersonalProjectFixture.ContentMarker, await GetBodyAsync(owner, Url("/api/v1/search", fixture.PersonalId)), StringComparison.Ordinal);
    }

    /// <summary>The same guard for every MCP tool (remote MCP with API keys of an administrator and of an "all projects" Reader).</summary>
    [Fact]
    public async Task No_mcp_tool_returns_a_personal_project_to_anyone_but_its_owner()
    {
        SkipUnlessAvailable();
        var others = (await fixture.OthersAsync()).ToList();
        var tools = await ListToolsAsync(others[0].Client);
        Assert.Contains("search_knowledge", tools);
        var arguments = new Dictionary<string, object?>
        {
            ["projectId"] = fixture.PersonalId, ["project"] = fixture.PersonalId, ["projects"] = new[] { fixture.PersonalId }, ["projectIds"] = new[] { fixture.PersonalId },
            ["query"] = PersonalProjectFixture.QueryWord, ["mode"] = "keyword", ["documentId"] = fixture.PersonalDocumentId, ["path"] = "src/readme.md",
        };
        var leaks = new List<string>();
        foreach (var (who, client) in others)
        foreach (var tool in tools)
        {
            var text = await CallToolRawAsync(client, tool, arguments);
            leaks.AddRange(Secrets.Where(s => text.Contains(s, StringComparison.Ordinal)).Select(s => $"{who}: {tool} returns '{s}'"));
        }
        Assert.True(leaks.Count == 0, "Personal project content reached someone else over MCP:\n" + string.Join("\n", leaks));

        var owner = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.OwnerId));
        Assert.Contains(PersonalProjectFixture.ContentMarker, await CallToolRawAsync(owner, "search_knowledge", arguments), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------------------- helpers

    private static List<string> GetRoutes(WebTestFactory factory) =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true
                        && e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(HttpMethods.Get) == true)
            .Select(e => e.RoutePattern.RawText!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    /// <summary>The route with its parameters filled in (ids by their constraint, everything else the personal project) and the usual filters.</summary>
    private static string Url(string route, string personalId)
    {
        var path = Regex.Replace(route, @"\{\*?(\w+)(?::([^}]+))?\}", m => m.Groups[2].Value switch
        {
            var c when c.Contains("guid", StringComparison.Ordinal) => Guid.Empty.ToString(),
            var c when c.Contains("long", StringComparison.Ordinal) || c.Contains("int", StringComparison.Ordinal) => "1",
            _ when m.Value.StartsWith("{*", StringComparison.Ordinal) => "src/readme.md",
            _ => personalId,
        });
        return path + $"?projectId={personalId}&project={personalId}&q={PersonalProjectFixture.QueryWord}&query={PersonalProjectFixture.QueryWord}&mode=keyword";
    }

    /// <summary>The body (at most 2 MB; streams are read for a few seconds).</summary>
    private static async Task<string> GetBodyAsync(HttpClient client, string url)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var buffer = new byte[2 * 1024 * 1024];
            var read = 0;
            try
            {
                int n;
                while (read < buffer.Length && (n = await stream.ReadAsync(buffer.AsMemory(read), timeout.Token)) > 0) read += n;
            }
            catch (OperationCanceledException)
            {
                // A stream (server-sent events): what arrived so far is checked.
            }
            return System.Text.Encoding.UTF8.GetString(buffer, 0, read);
        }
        catch (OperationCanceledException)
        {
            return "";
        }
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object parameters)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters }),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"MCP {method}: {(int)response.StatusCode} {body}");
        var json = body.TrimStart().StartsWith('{')
            ? body
            : string.Join("", body.Split('\n').Where(l => l.StartsWith("data:", StringComparison.Ordinal)).Select(l => l[5..].Trim()));
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private static async Task<List<string>> ListToolsAsync(HttpClient client) =>
        (await RpcAsync(client, "tools/list", new { })).GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString()!).ToList();

    private static async Task<string> CallToolRawAsync(HttpClient client, string tool, object arguments) =>
        (await RpcAsync(client, "tools/call", new { name = tool, arguments })).GetRawText();
}

/// <summary>A server with a company project and one personal project with indexed content, and the users of the access matrix.</summary>
public abstract class PersonalProjectFixture : WebTestFactory, IAsyncLifetime
{
    /// <summary>A word of the personal project's content that is searched for (requests echo it, so it is not a leak marker).</summary>
    public const string QueryWord = "xylophonetoken";
    /// <summary>Another word of the same sentence: only the content (a snippet, a chunk, a document) contains it.</summary>
    public const string ContentMarker = "vermilionsecret";
    public const string NameMarker = "pinkflamingo";
    public const string FileMarker = "privateplan";

    public string AdminId { get; private set; } = "";
    public string OwnerId { get; private set; } = "";
    public string OtherId { get; private set; } = "";
    public string StarReaderId { get; private set; } = "";
    public string StarMaintainerId { get; private set; } = "";
    public string PersonalId { get; private set; } = "";
    public long PersonalDocumentId { get; private set; }

    /// <summary>False when the fixture's database is not available (PostgreSQL without a test server).</summary>
    public virtual bool Available => true;

    public virtual async ValueTask InitializeAsync()
    {
        if (!Available) return;
        AdminId = await EnsureAdminAsync();
        await CreateIndexedProjectAsync("company", new Dictionary<string, string> { ["guide.md"] = "# Company guide\n\nThe " + QueryWord + " is also known here.\n" });
        OwnerId = await CreateUserAsync("owner", Roles.Reader);
        OtherId = await CreateUserAsync("other", Roles.Reader);
        StarReaderId = await CreateUserAsync("star-reader", Roles.Reader);
        StarMaintainerId = await CreateUserAsync("star-maintainer", Roles.Maintainer);
        await GrantAsync("company", PrincipalType.User, OtherId, AccessLevel.Read);
        await GrantAsync(ProjectPermission.AllProjects, PrincipalType.User, StarReaderId, AccessLevel.Read);
        await GrantAsync(ProjectPermission.AllProjects, PrincipalType.User, StarMaintainerId, AccessLevel.Manage);
        await GrantAsync("company", PrincipalType.User, OwnerId, AccessLevel.Read);

        // The personal project as the client agent creates it; its synced folder is simulated by a plain folder (the client-sync connector
        // comes with the indexing ticket), written past the guards like the client agent module will.
        var folder = Path.Combine(Root, "sources", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, FileMarker + ".md"),
            "# Notes\n\nThe " + QueryWord + " plan guards the " + ContentMarker + " of the team.\n");
        using (var scope = Services.CreateScope())
        {
            var project = await scope.ServiceProvider.GetRequiredService<PersonalProjectService>().CreateAsync(Admin, OwnerId, NameMarker + " notes");
            PersonalId = project.Id;
            var db = scope.ServiceProvider.GetRequiredService<IProjectsDb>();
            db.SourceFolders.Add(new SourceFolder { Id = Guid.NewGuid(), ProjectId = PersonalId, Name = "src", Path = folder, Kind = SourceKind.Mixed, GitMode = GitMode.None });
            await db.SaveChangesAsync();
        }
        var run = await IndexAsync(PersonalId);
        Assert.True(run.Status is Core.Indexing.IndexRunStatus.Succeeded or Core.Indexing.IndexRunStatus.CompletedWithErrors, $"{run.Status} {run.Error}");

        using (var scope = Services.CreateScope())
        {
            // An administrator-only notification about the project, and an audit entry naming one of its files.
            var monitoring = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
            monitoring.Notifications.Add(new MonitoringNotification
            {
                Key = "test:" + PersonalId, Kind = "storage.large_sqlite", Severity = "warning", Title = "Large database of " + NameMarker,
                Message = "The project " + NameMarker + " is large.", ProjectId = PersonalId,
            });
            await monitoring.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
            {
                Actor = "owner", ActorId = OwnerId, Action = "attachment.opened", Target = $"{PersonalId}/src/{FileMarker}.md", Details = NameMarker,
            }, CancellationToken.None);
        }
        var ownerClient = CreateKeyClient(await CreateKeyAsync(OwnerId));
        var documents = await ownerClient.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{PersonalId}/documents");
        PersonalDocumentId = documents.EnumerateArray().First().GetProperty("documentId").GetInt64();
    }

    /// <summary>Everyone who must not read the personal project, each with a client.</summary>
    public async Task<IReadOnlyList<(string Who, HttpClient Client)>> OthersAsync(bool includeSession = false)
    {
        var list = new List<(string, HttpClient)>
        {
            ("administrator (admin key)", CreateKeyClient(await CreateScopedKeyAsync(AdminId, [ApiKeyScopes.Admin]))),
            ("administrator (read key)", CreateKeyClient(await CreateKeyAsync(AdminId))),
            ("reader with *", CreateKeyClient(await CreateKeyAsync(StarReaderId))),
            ("maintainer with * manage (write key)", CreateKeyClient(await CreateScopedKeyAsync(StarMaintainerId, [ApiKeyScopes.Write]))),
            ("other reader", CreateKeyClient(await CreateKeyAsync(OtherId))),
            ("owner's key for the company project", CreateKeyClient(await CreateKeyAsync(OwnerId, ["company"]))),
        };
        if (includeSession) list.Insert(0, ("administrator (session)", await LoginAsync("admin", AdminPassword)));
        return list;
    }

}

public sealed class SqlitePersonalProjectFixture : PersonalProjectFixture;

/// <summary>The same server on a PostgreSQL management database (skipped without <c>CONTEXTINDEX_TEST_POSTGRES</c>).</summary>
public sealed class PostgresPersonalProjectFixture : PersonalProjectFixture
{
    private string? connectionString;
    private string? database;

    public override bool Available => PostgresTestDatabase.IsConfigured;

    protected override IReadOnlyDictionary<string, string?> Settings => connectionString is null
        ? new Dictionary<string, string?>()
        : new Dictionary<string, string?> { ["ContextIndex:Database:Provider"] = "PostgreSql", ["ContextIndex:Database:ConnectionString"] = connectionString };

    public override async ValueTask InitializeAsync()
    {
        if (!Available) return;
        var server = PostgresTestDatabase.ServerConnectionString!;
        database = "ci_personal_" + Guid.NewGuid().ToString("N")[..10];
        await PostgresTestServer.CreateDatabaseAsync(server, database);
        connectionString = new Npgsql.NpgsqlConnectionStringBuilder(server) { Database = database }.ToString();
        await base.InitializeAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (database is not null) await PostgresTestServer.DropDatabaseAsync(PostgresTestDatabase.ServerConnectionString!, database);
    }
}

public sealed class SqlitePersonalProjectAccessTests(SqlitePersonalProjectFixture fixture)
    : PersonalProjectAccessTests<SqlitePersonalProjectFixture>(fixture), IClassFixture<SqlitePersonalProjectFixture>;

public sealed class PostgresPersonalProjectAccessTests(PostgresPersonalProjectFixture fixture)
    : PersonalProjectAccessTests<PostgresPersonalProjectFixture>(fixture), IClassFixture<PostgresPersonalProjectFixture>;
