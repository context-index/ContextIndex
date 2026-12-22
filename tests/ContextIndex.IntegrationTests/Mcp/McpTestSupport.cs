// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace ContextIndex.IntegrationTests.Mcp;

/// <summary>Shared expectations for the MCP tool surface (both transports).</summary>
internal static class McpTestSupport
{
    internal static void ConfigureTestKeys(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EPHEMERAL_KEYS") == "1")
            builder.ConfigureTestServices(services => services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(
                new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider()));
    }

    public static readonly string[] ExpectedTools =
    [
        "get_build_state", "search_knowledge", "get_document", "get_json_value", "get_document_hierarchy", "get_table_details", "find_entities", "get_entity_relationships",
        "trace_dependencies", "analyze_impact", "get_impact_diagram", "get_project_information", "get_indexing_status",
        "get_architecture_map", "get_file_dependencies", "get_cross_project_map", "get_project_structure", "list_plugin_data", "export_plugin_data", "get_token_usage_summary",
        "list_ui_contributions", "search_documentation",
    ];

    /// <summary>Required arguments per tool (from the JSON input schema).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> RequiredArguments = new Dictionary<string, string[]>
    {
        ["get_build_state"] = [],
        ["search_knowledge"] = ["query"],
        ["get_document"] = [],
        ["get_json_value"] = [],
        ["get_document_hierarchy"] = ["projectId"],
        ["get_table_details"] = ["table"],
        ["find_entities"] = ["name"],
        ["get_entity_relationships"] = ["entity"],
        ["trace_dependencies"] = ["entity"],
        ["analyze_impact"] = ["entity"],
        ["get_impact_diagram"] = ["entity"],
        ["get_project_information"] = [],
        ["get_indexing_status"] = [],
        ["get_architecture_map"] = [],
        ["get_file_dependencies"] = ["projectId", "path"],
        ["get_cross_project_map"] = [],
        ["get_project_structure"] = [],
        ["list_plugin_data"] = [],
        ["export_plugin_data"] = ["pluginId"],
        ["get_token_usage_summary"] = [],
        ["list_ui_contributions"] = [],
        ["search_documentation"] = ["query"],
    };

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// An MCP client over Streamable HTTP against the in-memory test server (<paramref name="http"/> from the web application factory).
    /// <para>
    /// The SDK first probes with <c>server/discover</c> under its own 5-second timeout and falls back to <c>initialize</c> when the probe
    /// is cancelled. Under the load of the full test run the first request of a fresh host sometimes took longer than that. Over a real
    /// socket the cancelled probe throws <see cref="OperationCanceledException"/> and the client falls back, but the in-memory test server
    /// answers an aborted request with status 499, which the SDK reports as a failed connection ("HTTP 499 during connect"). The probe is
    /// therefore bounded only by the handshake timeout (60 seconds) here; the server itself answers correctly, only later.
    /// </para>
    /// </summary>
    public static Task<McpClient> ConnectHttpAsync(HttpClient http, IDictionary<string, string> headers, string name, McpClientOptions? options = null)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(http.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = headers,
            Name = name,
        }, http, ownsHttpClient: true);
        return McpClient.CreateAsync(transport, options ?? new McpClientOptions { DiscoverProbeTimeout = Timeout.InfiniteTimeSpan }, cancellationToken: Ct);
    }

    /// <summary>tools/list: all tools are present, annotated read-only/non-destructive/idempotent/closed-world and have object schemas.</summary>
    public static async Task AssertToolListAsync(McpClient client)
    {
        var tools = await client.ListToolsAsync(cancellationToken: Ct);
        Assert.Equal(ExpectedTools.Order(StringComparer.Ordinal), tools.Select(t => t.Name).Order(StringComparer.Ordinal));
        foreach (var tool in tools.Select(t => t.ProtocolTool))
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Description), tool.Name);
            var annotations = tool.Annotations;
            Assert.NotNull(annotations);
            Assert.True(annotations.ReadOnlyHint, tool.Name);
            Assert.False(annotations.DestructiveHint, tool.Name);
            Assert.True(annotations.IdempotentHint, tool.Name);
            Assert.False(annotations.OpenWorldHint, tool.Name);

            var schema = tool.InputSchema;
            Assert.Equal("object", schema.GetProperty("type").GetString());
            var properties = schema.GetProperty("properties");
            var required = schema.TryGetProperty("required", out var r) ? r.EnumerateArray().Select(e => e.GetString()!).ToArray() : [];
            Assert.Equal(RequiredArguments[tool.Name].Order(StringComparer.Ordinal), required.Order(StringComparer.Ordinal));
            foreach (var name in required) Assert.True(properties.TryGetProperty(name, out _), $"{tool.Name}: {name}");
            // The cancellation token is not part of the protocol surface.
            Assert.False(properties.TryGetProperty("cancellationToken", out _), tool.Name);
        }
        var search = tools.Single(t => t.Name == "search_knowledge").ProtocolTool.InputSchema.GetProperty("properties");
        foreach (var name in new[] { "projectIds", "mode", "page", "pageSize", "documentKinds", "branch", "pathPrefix", "includeLinkedProjects", "approvedOnly", "committedOnly" })
            Assert.True(search.TryGetProperty(name, out _), "search_knowledge." + name);
        Assert.Equal("integer", search.GetProperty("pageSize").GetProperty("type").GetString());
        // Graph, entity and table tools accept the evidence filters (and, except find_entities, minimumCertainty).
        foreach (var tool in new[] { "get_table_details", "find_entities", "get_entity_relationships", "trace_dependencies", "analyze_impact", "get_impact_diagram",
                     "get_architecture_map", "get_file_dependencies", "get_cross_project_map" })
        {
            var properties = tools.Single(t => t.Name == tool).ProtocolTool.InputSchema.GetProperty("properties");
            foreach (var name in new[] { "branch", "approvedOnly", "committedOnly" })
                Assert.True(properties.TryGetProperty(name, out _), tool + "." + name);
            if (tool != "find_entities") Assert.True(properties.TryGetProperty("minimumCertainty", out _), tool + ".minimumCertainty");
        }
    }

    public static async Task<JsonElement> CallOkAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(tool, arguments, cancellationToken: Ct);
        if (result.IsError is not true && tool is "get_document" or "search_knowledge" or "get_table_details" or "find_entities"
            or "get_document_hierarchy" or "get_entity_relationships" or "trace_dependencies" or "analyze_impact" or "get_project_structure"
            or "get_impact_diagram" or "get_json_value" or "get_architecture_map" or "get_file_dependencies" or "get_cross_project_map")
        {
            var citations = result.StructuredContent!.Value.GetProperty("citations").EnumerateArray().ToList();
            if (tool is "get_document" or "get_table_details") Assert.NotEmpty(citations);
            Assert.Equal(citations.Take(20).Select(c => c.GetProperty("resourceUri").GetString()), result.Content.OfType<ResourceLinkBlock>().Select(b => b.Uri));
            Assert.Equal(citations.Count, citations.Select(c => c.GetProperty("resourceUri").GetString()).Distinct().Count());
        }
        var text = Text(result);
        Assert.True(result.IsError is not true, $"{tool} failed: {text}");
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // Plain-text tools (Mermaid) return a JSON string or raw text.
            return JsonSerializer.SerializeToElement(text);
        }
    }

    public static async Task<string> CallErrorAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(tool, arguments, cancellationToken: Ct);
        Assert.True(result.IsError, $"{tool} unexpectedly succeeded: {Text(result)}");
        return Text(result);
    }

    public static string Text(CallToolResult result) =>
        string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text));

    /// <summary>A location citation: project, path and a valid 1-based line range.</summary>
    public static void AssertCitation(JsonElement location, string? projectProperty = "projectId")
    {
        if (projectProperty is not null) Assert.False(string.IsNullOrEmpty(location.GetProperty(projectProperty).GetString()));
        Assert.False(string.IsNullOrEmpty(location.GetProperty("path").GetString()));
        var start = location.GetProperty("startLine").GetInt32();
        Assert.True(start >= 1, location.ToString());
        if (location.TryGetProperty("endLine", out var end)) Assert.True(end.GetInt32() >= start, location.ToString());
    }

    /// <summary>Calls every tool with valid arguments against the indexed shop-system corpus and checks result shapes and citations.</summary>
    public static async Task AssertEveryToolWorksAsync(McpClient client, bool expectSemantic)
    {
        await CitationProtocol.CheckDiscoveryAsync(client);
        // search_documentation: the embedded documentation of this build, with page links; nothing of the indexed corpus.
        var documentation = await CallOkAsync(client, "search_documentation", new() { ["query"] = "add a project", ["limit"] = 3 });
        var sections = documentation.GetProperty("results").EnumerateArray().ToList();
        Assert.InRange(sections.Count, 1, 3);
        Assert.All(sections, s => Assert.StartsWith("https://docs.contextindex.ch/docs/", s.GetProperty("url").GetString(), StringComparison.Ordinal));
        var uncovered = await CallOkAsync(client, "search_documentation", new() { ["query"] = "zzqxv" });
        Assert.Empty(uncovered.GetProperty("results").EnumerateArray());
        Assert.Contains("does not cover", uncovered.GetProperty("note").GetString(), StringComparison.Ordinal);

        // search_knowledge
        var search = await CallOkAsync(client, "search_knowledge", new() { ["query"] = "orders", ["pageSize"] = 5 });
        Assert.Equal("orders", search.GetProperty("query").GetString());
        Assert.Equal(expectSemantic ? "hybrid" : "keyword", search.GetProperty("modeUsed").GetString());
        var results = search.GetProperty("results").EnumerateArray().ToList();
        Assert.NotEmpty(results);
        Assert.True(results.Count <= 5);
        foreach (var r in results)
        {
            AssertCitation(r);
            Assert.True(r.GetProperty("documentId").GetInt64() > 0);
            Assert.False(string.IsNullOrEmpty(r.GetProperty("excerpt").GetString()));
            Assert.True(r.GetProperty("excerptStartLine").GetInt32() >= 1);
        }
        var first = results[0];

        // get_document by id and by project + path
        var byId = await CallOkAsync(client, "get_document", new() { ["documentId"] = first.GetProperty("documentId").GetInt64(), ["includeOutline"] = true });
        Assert.Equal(first.GetProperty("path").GetString(), byId.GetProperty("document").GetProperty("path").GetString());
        Assert.Equal(1, byId.GetProperty("startLine").GetInt32());
        Assert.False(string.IsNullOrEmpty(byId.GetProperty("content").GetString()));
        var byPath = await CallOkAsync(client, "get_document", new() { ["projectId"] = "shop-db", ["path"] = "schema.sql", ["startLine"] = 2, ["endLine"] = 4 });
        Assert.Equal(2, byPath.GetProperty("startLine").GetInt32());
        Assert.Equal(4, byPath.GetProperty("endLine").GetInt32());
        Assert.StartsWith("CREATE TABLE sales.Customers", byPath.GetProperty("content").GetString());

        // get_json_value: a document that is not JSON answers with found = false and the reason (a result, not a tool error).
        var json = await CallOkAsync(client, "get_json_value", new() { ["projectId"] = "shop-db", ["path"] = "schema.sql", ["pointer"] = "/tables/0" });
        Assert.Equal("schema.sql", json.GetProperty("document").GetProperty("path").GetString());
        Assert.False(json.GetProperty("value").GetProperty("found").GetBoolean());
        Assert.Contains("invalid", json.GetProperty("value").GetProperty("error").GetString(), StringComparison.OrdinalIgnoreCase);

        // get_document_hierarchy
        var hierarchy = await CallOkAsync(client, "get_document_hierarchy", new() { ["projectId"] = "shop-docs" });
        Assert.Equal("shop-docs", hierarchy.GetProperty("projectId").GetString());
        var root = hierarchy.GetProperty("roots").EnumerateArray().First();
        Assert.Equal("1.1", root.GetProperty("numbering").GetString());
        Assert.Contains(root.GetProperty("children").EnumerateArray(), c => c.GetProperty("numbering").GetString() == "1.1.1");

        // get_table_details
        var table = await CallOkAsync(client, "get_table_details", new() { ["table"] = "sales.Orders" });
        Assert.Equal("table:sales.orders", table.GetProperty("table").GetProperty("key").GetString());
        AssertCitation(table.GetProperty("table").GetProperty("primaryLocation"));
        Assert.Contains(table.GetProperty("columns").EnumerateArray(), c => c.GetProperty("name").GetString()!.Equals("CustomerId", StringComparison.OrdinalIgnoreCase));
        Assert.All(table.GetProperty("referencedBy").EnumerateArray(), r => AssertCitation(r.GetProperty("evidence")));

        // find_entities
        var entities = await CallOkAsync(client, "find_entities", new() { ["name"] = "Orders", ["kinds"] = new[] { "table" } });
        var found = entities.GetProperty("entities").EnumerateArray().ToList();
        Assert.Contains(found, e => e.GetProperty("key").GetString() == "table:sales.orders");
        Assert.All(found, e => AssertCitation(e.GetProperty("primaryLocation")));

        // get_entity_relationships
        var relations = await CallOkAsync(client, "get_entity_relationships", new() { ["entity"] = "table:sales.orders" });
        var incoming = relations.GetProperty("incoming").EnumerateArray().ToList();
        Assert.Contains(incoming, r => r.GetProperty("otherKey").GetString() == "table:sales.orderlines" && r.GetProperty("certainty").GetString() == "verified");
        Assert.All(incoming, r => AssertCitation(r.GetProperty("evidence")));
        Assert.DoesNotContain(incoming.Concat(relations.GetProperty("outgoing").EnumerateArray()), r => r.GetProperty("certainty").GetString() == "inferred");

        // trace_dependencies
        var trace = await CallOkAsync(client, "trace_dependencies", new() { ["entity"] = "table:sales.orders", ["direction"] = "upstream", ["depth"] = 2 });
        Assert.Equal("table:sales.orders", trace.GetProperty("root").GetProperty("key").GetString());
        Assert.NotEmpty(trace.GetProperty("edges").EnumerateArray());
        Assert.All(trace.GetProperty("edges").EnumerateArray(), e => AssertCitation(e.GetProperty("evidence")));
        Assert.True(trace.TryGetProperty("completeness", out _));

        // analyze_impact
        var impact = await CallOkAsync(client, "analyze_impact", new() { ["entity"] = "table:sales.orders", ["includeDiagram"] = true });
        Assert.Equal("table:sales.orders", impact.GetProperty("target").GetProperty("key").GetString());
        var items = impact.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("items").EnumerateArray()).ToList();
        Assert.Contains(items, i => i.GetProperty("entity").GetProperty("key").GetString() == "table:sales.orderlines");
        Assert.All(items, i => Assert.False(string.IsNullOrEmpty(i.GetProperty("explanation").GetString())));
        Assert.Contains("flowchart", impact.GetProperty("mermaid").GetString());
        Assert.False(string.IsNullOrEmpty(impact.GetProperty("disclaimer").GetString()));

        // get_impact_diagram
        var diagram = await CallOkAsync(client, "get_impact_diagram", new() { ["entity"] = "table:sales.orders" });
        Assert.Contains("flowchart", diagram.ValueKind == JsonValueKind.String ? diagram.GetString() : diagram.ToString());

        // get_project_information
        var list = await CallOkAsync(client, "get_project_information", new());
        var projects = list.EnumerateArray().Select(p => p.GetProperty("id").GetString()).ToList();
        Assert.All(ShopSystemCorpus.Projects, p => Assert.Contains(p, projects));
        var info = await CallOkAsync(client, "get_project_information", new() { ["projectId"] = "shop-docs" });
        Assert.Equal("shop-docs", info.GetProperty("id").GetString());
        Assert.True(info.GetProperty("documents").GetInt64() >= 1);
        Assert.Contains("shop-db", info.GetProperty("linkedProjects").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("get_project_structure", info.GetProperty("subProjects").GetProperty("hint").GetString());

        // get_project_structure: the example corpus has no build manifests; the folder tree and source folders are still described.
        var structure = await CallOkAsync(client, "get_project_structure", new() { ["projectId"] = "shop-backend" });
        var backend = Assert.Single(structure.GetProperty("projects").EnumerateArray());
        Assert.Equal("shop-backend", backend.GetProperty("projectId").GetString());
        Assert.Equal(0, backend.GetProperty("subProjectCount").GetInt32());
        Assert.Equal("src", Assert.Single(backend.GetProperty("sourceFolders").EnumerateArray()).GetProperty("name").GetString());
        Assert.Contains(backend.GetProperty("folderTree").EnumerateArray(), f => f.GetProperty("path").GetString() == "src");
        Assert.NotEmpty(backend.GetProperty("notes").EnumerateArray());

        // get_indexing_status
        var status = await CallOkAsync(client, "get_indexing_status", new() { ["projectId"] = "shop-db" });
        Assert.Equal(JsonValueKind.Object, status.ValueKind);
        // Read-only indexing status: up-to-date flag, persisted progress of the last run, vector index states (none on SQLite).
        var shopDb = status.GetProperty("projects").EnumerateArray().Single();
        Assert.Contains(shopDb.GetProperty("upToDate").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        Assert.Equal(JsonValueKind.Array, shopDb.GetProperty("vectorIndexes").ValueKind);
        Assert.True(shopDb.GetProperty("lastRun").TryGetProperty("phase", out _));
        Assert.True(shopDb.GetProperty("lastRun").GetProperty("filesProcessed").GetInt32() > 0);

        // get_architecture_map: components with roles, grouped by module; edges carry evidence.
        var architecture = await CallOkAsync(client, "get_architecture_map", new() { ["projectIds"] = new[] { "shop-backend", "shop-db" } });
        Assert.Equal("architecture", architecture.GetProperty("view").GetString());
        var archNodes = architecture.GetProperty("nodes").EnumerateArray().ToList();
        Assert.Contains(archNodes, n => n.GetProperty("label").GetString() == "OrdersController" && n.GetProperty("role").GetString() == "api");
        Assert.Contains(archNodes, n => n.TryGetProperty("key", out var k) && k.GetString() == "table:sales.orders");
        Assert.All(architecture.GetProperty("edges").EnumerateArray().SelectMany(e => e.GetProperty("evidence").EnumerateArray()), e => AssertCitation(e.GetProperty("location")));

        // get_file_dependencies: the backend file maps to the shared table of the database project.
        var file = await CallOkAsync(client, "get_file_dependencies", new() { ["projectId"] = "shop-backend", ["path"] = "src/Orders.cs" });
        Assert.EndsWith("Orders.cs", file.GetProperty("focusId").GetString());
        Assert.Contains(file.GetProperty("edges").EnumerateArray(), e => e.GetProperty("kind").GetString() == "maps_to");

        // get_cross_project_map: project nodes with their database, declared links and resolved relations.
        var cross = await CallOkAsync(client, "get_cross_project_map", new());
        var projectNodes = cross.GetProperty("nodes").EnumerateArray().Where(n => n.GetProperty("category").GetString() == "project").ToList();
        Assert.All(ShopSystemCorpus.Projects, p => Assert.Contains(projectNodes, n => n.GetProperty("projectId").GetString() == p));
        Assert.Contains(cross.GetProperty("edges").EnumerateArray(), e => e.GetProperty("declared").GetBoolean());
        Assert.Contains(cross.GetProperty("edges").EnumerateArray(), e => !e.GetProperty("declared").GetBoolean() && e.GetProperty("crossProject").GetBoolean());
    }

    /// <summary>Errors are tool results with isError (unknown, ambiguous, invalid arguments), never protocol failures.</summary>
    public static async Task AssertErrorsAreToolResultsAsync(McpClient client)
    {
        var unknown = await CallErrorAsync(client, "get_entity_relationships", new() { ["entity"] = "table:does.not_exist" });
        Assert.Contains("No indexed entity", unknown);
        var ambiguous = await CallErrorAsync(client, "analyze_impact", new() { ["entity"] = "Orders" });
        Assert.Contains("Candidates", ambiguous);
        Assert.Contains("table:sales.orders", ambiguous);
        Assert.Contains("table:archive.orders", ambiguous);
        var badMode = await CallErrorAsync(client, "search_knowledge", new() { ["query"] = "orders", ["mode"] = "fuzzy" });
        Assert.Contains("Mode", badMode);
        var badDirection = await CallErrorAsync(client, "trace_dependencies", new() { ["entity"] = "table:sales.orders", ["direction"] = "sideways" });
        Assert.Contains("direction", badDirection);
        var unknownProject = await CallErrorAsync(client, "get_document_hierarchy", new() { ["projectId"] = "no-such-project" });
        Assert.Contains("not found", unknownProject);
        await CallErrorAsync(client, "search_knowledge", new() { ["query"] = "" });
    }

    /// <summary>Pagination arguments and limit clamping.</summary>
    public static async Task AssertPaginationAndLimitsAsync(McpClient client)
    {
        var page1 = await CallOkAsync(client, "search_knowledge", new() { ["query"] = "orders", ["mode"] = "keyword", ["pageSize"] = 1, ["page"] = 1 });
        var page2 = await CallOkAsync(client, "search_knowledge", new() { ["query"] = "orders", ["mode"] = "keyword", ["pageSize"] = 1, ["page"] = 2 });
        Assert.Equal(1, page1.GetProperty("pageSize").GetInt32());
        Assert.True(page1.GetProperty("hasMore").GetBoolean());
        Assert.Equal(2, page2.GetProperty("page").GetInt32());
        var total = page1.GetProperty("totalResults").GetInt32();
        Assert.Equal(total, page2.GetProperty("totalResults").GetInt32());
        Assert.NotEqual(page1.GetProperty("results")[0].GetProperty("documentId").GetInt64(), page2.GetProperty("results")[0].GetProperty("documentId").GetInt64());
        // Deterministic: the same page twice is identical.
        var again = await CallOkAsync(client, "search_knowledge", new() { ["query"] = "orders", ["mode"] = "keyword", ["pageSize"] = 1, ["page"] = 1 });
        Assert.Equal(page1.GetProperty("results")[0].GetProperty("chunkId").GetInt64(), again.GetProperty("results")[0].GetProperty("chunkId").GetInt64());

        var clamped = await CallOkAsync(client, "search_knowledge", new() { ["query"] = "orders", ["pageSize"] = 500 });
        Assert.Equal(50, clamped.GetProperty("pageSize").GetInt32());
        var tooDeep = await CallErrorAsync(client, "search_knowledge", new() { ["query"] = "orders", ["page"] = 100_000, ["pageSize"] = 50 });
        Assert.Contains("Pagination", tooDeep);

        var entities1 = await CallOkAsync(client, "find_entities", new() { ["name"] = "order", ["pageSize"] = 2, ["page"] = 1 });
        var entities2 = await CallOkAsync(client, "find_entities", new() { ["name"] = "order", ["pageSize"] = 2, ["page"] = 2 });
        Assert.Equal(2, entities1.GetProperty("entities").GetArrayLength());
        Assert.True(entities1.GetProperty("hasMore").GetBoolean());
        var keys1 = entities1.GetProperty("entities").EnumerateArray().Select(e => e.GetProperty("key").GetString()).ToList();
        var keys2 = entities2.GetProperty("entities").EnumerateArray().Select(e => e.GetProperty("key").GetString()).ToList();
        Assert.Empty(keys1.Intersect(keys2));

        var document = await CallOkAsync(client, "get_document", new() { ["projectId"] = "shop-db", ["path"] = "schema.sql", ["maxLines"] = 3 });
        Assert.Equal(3, document.GetProperty("endLine").GetInt32());
        Assert.True(document.GetProperty("truncated").GetBoolean());
        Assert.Equal(4, document.GetProperty("nextStartLine").GetInt32());
        var huge = await CallOkAsync(client, "get_document", new() { ["projectId"] = "shop-db", ["path"] = "schema.sql", ["maxLines"] = 1_000_000 });
        Assert.Equal(huge.GetProperty("totalLines").GetInt32(), huge.GetProperty("endLine").GetInt32());

        var deep = await CallOkAsync(client, "trace_dependencies", new() { ["entity"] = "table:sales.orders", ["depth"] = 1000, ["maxNodes"] = 1_000_000 });
        Assert.Equal(8, deep.GetProperty("depth").GetInt32()); // GraphMaxDepth default
        var small = await CallOkAsync(client, "trace_dependencies", new() { ["entity"] = "table:sales.orders", ["direction"] = "both", ["maxNodes"] = 1 });
        Assert.True(small.GetProperty("nodes").GetArrayLength() <= 2, small.GetProperty("nodes").ToString());
        Assert.True(small.GetProperty("completeness").GetProperty("truncated").GetBoolean());

        var hierarchy = await CallOkAsync(client, "get_document_hierarchy", new() { ["projectId"] = "shop-docs", ["maxNodes"] = 1 });
        Assert.Equal(1, hierarchy.GetProperty("returnedNodes").GetInt32());
        Assert.True(hierarchy.GetProperty("truncated").GetBoolean());
    }
}
