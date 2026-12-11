// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Web.Api;

/// <summary>Preserve direct JSON-RPC retrieval calls made before this endpoint offered initialized sessions.</summary>
internal static class McpSessionlessRequests
{
    internal static async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (request.Path.Value?.TrimEnd('/') != "/mcp" || !HttpMethods.IsPost(request.Method) ||
            request.Headers.ContainsKey("Mcp-Session-Id") || request.Headers.ContainsKey("Mcp-Protocol-Version") ||
            !request.HasJsonContentType() || context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        var original = request.Body;
        var length = request.ContentLength;
        using var updated = await UpgradeAsync(request, context.RequestAborted);
        if (updated is null)
        {
            await next(context);
            return;
        }
        request.Body = updated;
        request.ContentLength = updated.Length;
        try { await next(context); }
        finally { request.Body = original; request.ContentLength = length; }
    }

    private static async Task<MemoryStream?> UpgradeAsync(HttpRequest request, CancellationToken ct)
    {
        // Rewind legacy envelopes for the SDK, including malformed requests. Keep the transport's request-size limit.
        request.EnableBuffering(bufferThreshold: int.MaxValue);
        try
        {
            if (await JsonNode.ParseAsync(request.Body, cancellationToken: ct) is not JsonObject envelope || envelope["method"] is not JsonValue method ||
                !method.TryGetValue<string>(out var name) || name is not ("tools/list" or "tools/call" or "ping")) return null;
            if (envelope["params"] is not (null or JsonObject)) return null;
            var args = (JsonObject)(envelope["params"] ??= new JsonObject());
            if (args["_meta"] is not (null or JsonObject)) return null;
            var meta = (JsonObject)(args["_meta"] ??= new JsonObject());
            meta["io.modelcontextprotocol/protocolVersion"] = "2026-07-28";
            meta["io.modelcontextprotocol/clientCapabilities"] = new JsonObject();
            request.Headers["Mcp-Protocol-Version"] = "2026-07-28";
            request.Headers["Mcp-Method"] = name;
            if (args["name"] is JsonValue value && value.TryGetValue<string>(out var tool)) request.Headers["Mcp-Name"] = tool;
            return new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(envelope));
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { return null; } // The SDK provides the protocol error.
        finally { request.Body.Position = 0; }
    }
}
