// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace ContextIndex.IntegrationTests.Mcp;

#pragma warning disable MCP9005 // Explicitly test the roots capability of protocol 2025-06-18.
internal static class CitationProtocol
{
    internal static McpClientOptions ClientWithRoots(Func<IList<Root>> list) => new()
    {
        ProtocolVersion = "2025-06-18",
        Capabilities = new() { Roots = new() { ListChanged = true } },
        Handlers = new() { RootsHandler = (_, _) => ValueTask.FromResult(new ListRootsResult { Roots = list() }) },
    };

    internal static async Task<JsonElement> ReadCitationAsync(McpClient client)
    {
        var ct = TestContext.Current.CancellationToken;
        var result = await client.CallToolAsync("get_document", new Dictionary<string, object?>
            { ["projectId"] = "shop-db", ["path"] = "schema.sql", ["startLine"] = 2, ["endLine"] = 4 }, cancellationToken: ct);
        Assert.True(result.IsError is not true, McpTestSupport.Text(result));
        var content = result.StructuredContent!.Value;
        var cite = Assert.Single(content.GetProperty("citations").EnumerateArray());
        var link = Assert.Single(result.Content.OfType<ResourceLinkBlock>());
        Assert.Equal(cite.GetProperty("resourceUri").GetString(), link.Uri);
        Assert.Equal("contextindex://project/shop-db/file/schema/schema.sql#L2-L4", link.Uri);
        var read = await client.ReadResourceAsync(link.Uri, cancellationToken: ct);
        Assert.Equal(content.GetProperty("content").GetString(), Assert.IsType<TextResourceContents>(Assert.Single(read.Contents)).Text);
        return cite;
    }

    internal static async Task CheckDiscoveryAsync(McpClient client)
    {
        var ct = TestContext.Current.CancellationToken;
        var templates = await client.ListResourceTemplatesAsync(cancellationToken: ct);
        Assert.Contains(templates, t => t.UriTemplate == "contextindex://project/{projectId}/file/{+path}");
        var prompt = await client.GetPromptAsync("cite_sources", cancellationToken: ct);
        Assert.Contains("numbered", Assert.IsType<TextContentBlock>(Assert.Single(prompt.Messages).Content).Text);
        var citation = await ReadCitationAsync(client);
        Assert.False(citation.TryGetProperty("localUri", out _));
    }
}
