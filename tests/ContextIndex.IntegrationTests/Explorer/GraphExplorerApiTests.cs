// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;

namespace ContextIndex.IntegrationTests.Explorer;

/// <summary>The graph explorer over HTTP: API keys, per-project authorization, validation errors and the Mermaid export.</summary>
public sealed class GraphExplorerApiTests(GraphExplorerApiTests.Fixture fixture) : IClassFixture<GraphExplorerApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string ReaderId { get; private set; } = "";
        public string AdminKey { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            var admin = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string>
            {
                ["schema.sql"] = "CREATE TABLE dbo.AlphaOrders (Id int NOT NULL PRIMARY KEY, CustomerId int NOT NULL REFERENCES dbo.AlphaCustomers(Id));\n" +
                                 "CREATE TABLE dbo.AlphaCustomers (Id int NOT NULL PRIMARY KEY);\n",
                ["Orders.cs"] = "namespace Alpha;\npublic class OrderService { private readonly OrderRepository repository = new(); public void Close() => repository.Save(); }\n" +
                                "public class OrderRepository { public void Save() { } }\n",
                ["guide.md"] = "# Alpha guide\n\nThe order service stores orders in the AlphaOrders table.\n",
            });
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string>
            {
                ["schema.sql"] = "CREATE TABLE dbo.BetaSalaries (Id int NOT NULL PRIMARY KEY);\n",
            });
            ReaderId = await CreateUserAsync("graphreader", Roles.Reader);
            await GrantAsync("alpha", PrincipalType.User, ReaderId, AccessLevel.Read);
            AdminKey = await CreateKeyAsync(admin);
        }
    }

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Views_are_served_to_api_keys_with_project_qualified_nodes_and_evidence()
    {
        var client = fixture.CreateKeyClient(fixture.AdminKey);
        var knowledge = await GetJsonAsync(client, "/api/v1/graph/explorer/knowledge?focus=table:dbo.alphaorders&project=alpha");
        Assert.Equal("knowledge", knowledge.GetProperty("view").GetString());
        Assert.Equal("e:alpha|table:dbo.alphaorders", knowledge.GetProperty("focusId").GetString());
        var edges = knowledge.GetProperty("edges").EnumerateArray().ToList();
        Assert.Contains(edges, e => e.GetProperty("kind").GetString() == "foreign_key" && e.GetProperty("verified").GetBoolean());
        Assert.All(edges, e => Assert.NotEmpty(e.GetProperty("evidence").EnumerateArray()));
        Assert.True(knowledge.GetProperty("completeness").TryGetProperty("truncated", out _));

        var files = await GetJsonAsync(client, "/api/v1/graph/explorer/files?project=alpha");
        Assert.Contains(files.GetProperty("nodes").EnumerateArray(), n => n.GetProperty("category").GetString() == "file" && n.GetProperty("label").GetString() == "Orders.cs");
        var architecture = await GetJsonAsync(client, "/api/v1/graph/explorer/architecture?project=alpha&minimumCertainty=inferred");
        Assert.Contains(architecture.GetProperty("nodes").EnumerateArray(), n => n.TryGetProperty("role", out var r) && r.GetString() == "service");
        var cross = await GetJsonAsync(client, "/api/v1/graph/explorer/cross-project");
        Assert.Equal(2, cross.GetProperty("nodes").GetArrayLength());

        var mermaid = await client.GetAsync("/api/v1/graph/explorer/knowledge/mermaid?focus=table:dbo.alphaorders", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, mermaid.StatusCode);
        Assert.Equal("text/plain", mermaid.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("flowchart LR", await mermaid.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_project_is_authorized_and_invalid_requests_are_problems()
    {
        var reader = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.ReaderId));
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/graph/explorer/files?project=alpha", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync("/api/v1/graph/explorer/files?project=beta", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync("/api/v1/graph/explorer/architecture?project=alpha&project=beta", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync("/api/v1/graph/explorer/knowledge?focus=table:dbo.betasalaries", TestContext.Current.CancellationToken)).StatusCode);
        var cross = await GetJsonAsync(reader, "/api/v1/graph/explorer/cross-project");
        Assert.Equal(["p:alpha"], cross.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("id").GetString()));

        var admin = fixture.CreateKeyClient(fixture.AdminKey);
        foreach (var url in new[]
                 {
                     "/api/v1/graph/explorer/knowledge", "/api/v1/graph/explorer/knowledge?focus=x&direction=sideways",
                     "/api/v1/graph/explorer/knowledge?focus=x&minimumCertainty=maybe", "/api/v1/graph/explorer/files",
                     "/api/v1/graph/explorer/nonsense/mermaid",
                 })
        {
            var response = await admin.GetAsync(url, TestContext.Current.CancellationToken);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{url}: {(int)response.StatusCode}");
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
        var anonymous = fixture.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/graph/explorer/cross-project", TestContext.Current.CancellationToken)).StatusCode);
    }
}
