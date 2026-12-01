// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.AspNetCore.TestHost;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace ContextIndex.IntegrationTests.Mcp;

/// <summary>The web host with the shop-system corpus indexed, an archive project (to make "Orders" ambiguous) and API keys.</summary>
public sealed class McpHttpFixture : ContextIndexWebFactory, IAsyncLifetime
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EPHEMERAL_KEYS") == "1")
            builder.ConfigureTestServices(services => services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(
                new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider()));
    }

    public string AdminKey { get; private set; } = "";
    public string DocsOnlyKey { get; private set; } = "";
    public string ReaderKey { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        var adminId = await EnsureInitializedAsync();
        await ShopSystemCorpus.CreateAndIndexAsync(Services, Path.Combine(Root, "sources", "shop-system"));
        var archive = Path.Combine(Root, "sources", "archive");
        Directory.CreateDirectory(archive);
        await File.WriteAllTextAsync(Path.Combine(archive, "archive.sql"),
            "CREATE TABLE archive.Orders (\n    Id INT NOT NULL PRIMARY KEY,\n    ArchivedAt DATETIME2 NOT NULL\n);\n");
        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(AccessScope.LocalAdministrator("test"), new Project
            {
                Id = "shop-archive", Name = "shop-archive", IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "schema", Path = archive, Kind = SourceKind.Code, GitMode = GitMode.Auto }],
            });
        }
        await TestEnvironment.IndexAsync(Services, "shop-archive");
        AdminKey = await CreateApiKeyAsync(adminId);
        DocsOnlyKey = await CreateApiKeyAsync(adminId, ["shop-docs"]);
        ReaderKey = await CreateApiKeyAsync(await CreateUserAsync("mcp-reader", Roles.Reader));
    }

    /// <summary>An MCP client over Streamable HTTP against the in-memory server.</summary>
    public async Task<McpClient> ConnectAsync(string apiKey, bool bearer = false)
    {
        var headers = new Dictionary<string, string>();
        if (bearer) headers["Authorization"] = "Bearer " + apiKey;
        else headers["X-Api-Key"] = apiKey;
        return await McpTestSupport.ConnectHttpAsync(CreateClient(), headers, "contextindex-test");
    }
}

/// <summary>MCP protocol conformance of the remote endpoint <c>/mcp</c> (Streamable HTTP, stateless, API-key authenticated).</summary>
public sealed class McpHttpProtocolTests(McpHttpFixture host) : IClassFixture<McpHttpFixture>
{
    [Fact]
    public async Task Initialize_reports_server_identity_and_instructions()
    {
        await using var client = await host.ConnectAsync(host.AdminKey);
        Assert.Equal("contextindex", client.ServerInfo?.Name);
        // The HTTP MCP transport reports the product version (single source of truth: docs/VERSIONING.md).
        Assert.Equal(ContextIndex.Core.Versioning.ProductInfo.Current.Version, client.ServerInfo?.Version);
        Assert.Contains("read-only", client.ServerInstructions ?? "");
        Assert.NotNull(client.ServerCapabilities.Tools);
    }

    [Fact]
    public async Task Tools_list_returns_the_eleven_read_only_tools_with_input_schemas()
    {
        await using var client = await host.ConnectAsync(host.AdminKey);
        await McpTestSupport.AssertToolListAsync(client);
    }

    [Fact]
    public async Task Every_tool_returns_well_formed_results_with_citations()
    {
        await using var client = await host.ConnectAsync(host.AdminKey, bearer: true);
        await McpTestSupport.AssertEveryToolWorksAsync(client, expectSemantic: true);
    }

    [Fact]
    public async Task Unknown_ambiguous_and_invalid_requests_are_tool_errors()
    {
        await using var client = await host.ConnectAsync(host.AdminKey);
        await McpTestSupport.AssertErrorsAreToolResultsAsync(client);
    }

    [Fact]
    public async Task Pagination_arguments_work_and_limits_are_clamped()
    {
        await using var client = await host.ConnectAsync(host.AdminKey);
        await McpTestSupport.AssertPaginationAndLimitsAsync(client);
    }

    /// <summary>
    /// Stateless servers offer no SSE stream; Streamable HTTP requires 405 (not 404, which clients treat as an expired
    /// session — MCP Inspector 2.x then reported an empty tool list).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Get_on_the_mcp_endpoint_is_method_not_allowed(bool authenticated)
    {
        var http = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/mcp");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        request.Headers.Add("MCP-Protocol-Version", "2025-11-25");
        if (authenticated) request.Headers.Add("X-Api-Key", host.AdminKey);
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal(["POST"], response.Content.Headers.Allow);
    }

    /// <summary>
    /// Session termination: a stateless server issues no Mcp-Session-Id, so DELETE gets the answer the specification allows for
    /// servers that do not let clients terminate sessions - 405 - with Allow: POST (GET used to advertise DELETE) and a problem body.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_on_the_mcp_endpoint_is_method_not_allowed(bool authenticated)
    {
        var http = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/mcp");
        request.Headers.Add("Mcp-Session-Id", "no-such-session");
        request.Headers.Add("MCP-Protocol-Version", "2025-11-25");
        if (authenticated) request.Headers.Add("X-Api-Key", host.AdminKey);
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal(["POST"], response.Content.Headers.Allow);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;
        Assert.Equal(405, problem.GetProperty("status").GetInt32());
        Assert.Contains("no session to terminate", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unauthenticated_and_invalid_credentials_get_401()
    {
        var http = host.CreateClient();
        var body = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}""";
        HttpRequestMessage Request(string? key)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            if (key is not null) request.Headers.Add("X-Api-Key", key);
            return request;
        }
        var anonymous = await http.SendAsync(Request(null), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Contains(anonymous.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
        var invalid = await http.SendAsync(Request("cix_notavalidkeynotavalidkeynotavalid"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Contains(invalid.Headers.WwwAuthenticate, h => h.Scheme == "Bearer" && h.Parameter!.Contains("invalid, expired or revoked", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Request(host.AdminKey), TestContext.Current.CancellationToken)).StatusCode);

        // The SDK client surfaces the 401 as a failed connection.
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await using var client = await host.ConnectAsync("cix_notavalidkeynotavalidkeynotavalid");
        });
    }

    [Fact]
    public async Task Search_across_selected_projects_names_the_originating_project_and_database_of_every_result()
    {
        await using var client = await host.ConnectAsync(host.AdminKey);
        var search = await McpTestSupport.CallOkAsync(client, "search_knowledge",
            new() { ["query"] = "orders", ["projectIds"] = new[] { "shop-db", "shop-backend" }, ["mode"] = "keyword", ["pageSize"] = 20 });
        var results = search.GetProperty("results").EnumerateArray().ToList();
        Assert.NotEmpty(results);
        Assert.Equal(["shop-backend", "shop-db"], results.Select(r => r.GetProperty("projectId").GetString()).Distinct().Order().ToArray());
        foreach (var result in results)
        {
            McpTestSupport.AssertCitation(result);
            Assert.False(string.IsNullOrEmpty(result.GetProperty("source").GetString()));
            Assert.False(string.IsNullOrEmpty(result.GetProperty("projectName").GetString()));
            Assert.Equal("sqlite", result.GetProperty("storage").GetString());
            Assert.StartsWith(result.GetProperty("projectId").GetString() + "/", result.GetProperty("citation").GetString());
        }
        var projects = search.GetProperty("projects").EnumerateArray().ToList();
        Assert.Equal(["shop-backend", "shop-db"], projects.Select(p => p.GetProperty("id").GetString()).Order().ToArray());
        Assert.All(projects, p => Assert.Equal("searched", p.GetProperty("status").GetString()));
        Assert.Equal(0, search.GetProperty("failedProjects").GetArrayLength());
        Assert.False(search.GetProperty("partial").GetBoolean());
    }

    [Fact]
    public async Task Project_scoped_keys_only_see_their_projects()
    {
        await using var client = await host.ConnectAsync(host.DocsOnlyKey);
        var list = await McpTestSupport.CallOkAsync(client, "get_project_information", new());
        Assert.Equal(["shop-docs"], list.EnumerateArray().Select(p => p.GetProperty("id").GetString()).ToArray());
        var search = await McpTestSupport.CallOkAsync(client, "search_knowledge", new() { ["query"] = "orders", ["pageSize"] = 50 });
        Assert.All(search.GetProperty("results").EnumerateArray(), r => Assert.Equal("shop-docs", r.GetProperty("projectId").GetString()));
        var denied = await McpTestSupport.CallErrorAsync(client, "search_knowledge", new() { ["query"] = "orders", ["projectIds"] = new[] { "shop-db" } });
        Assert.Contains("not found", denied);
        await McpTestSupport.CallErrorAsync(client, "get_document", new() { ["projectId"] = "shop-db", ["path"] = "schema.sql" });
    }

    // Enable once the access-scope fix lands: AccessScopeResolver currently builds non-admin scopes with
    // ReadableProjects = null ("all projects"), so a Reader without grants can read every project over MCP.
    [Fact]
    public async Task Readers_without_grants_see_nothing()
    {
        await using var client = await host.ConnectAsync(host.ReaderKey);
        var list = await McpTestSupport.CallOkAsync(client, "get_project_information", new());
        Assert.Equal(0, list.GetArrayLength());
        var search = await McpTestSupport.CallOkAsync(client, "search_knowledge", new() { ["query"] = "orders" });
        Assert.Equal(0, search.GetProperty("results").GetArrayLength());
        await McpTestSupport.CallErrorAsync(client, "get_table_details", new() { ["table"] = "sales.Orders" });
    }
}
