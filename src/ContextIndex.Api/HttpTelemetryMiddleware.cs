// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Security.Claims;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// Records HTTP API, MCP endpoint and OAuth requests into the in-memory request aggregator: the endpoint's route
/// template (never the raw URL or query string), status, latency, payload sizes and the authenticated caller (user id,
/// API key id, OAuth client id, authentication method). Runs before authentication and rate limiting, so rejected
/// requests (401/403/429) are counted too. Costs a dictionary update per request; nothing touches the database here.
/// </summary>
public sealed partial class HttpTelemetryMiddleware(RequestDelegate next, RequestTelemetry telemetry)
{
    /// <summary>Claim carrying the OAuth client id of delegated access tokens (set by the OAuth token handler).</summary>
    public const string OAuthClientIdClaim = "contextindex:oauth_client";

    /// <summary>
    /// The API route groups whose reads return indexed context (documents, entities, graphs, hierarchies, structure, tables, features): a
    /// successful GET is a token analytics record of its response size (characters / 4). Searches are measured by the search itself.
    /// </summary>
    public static readonly IReadOnlySet<string> ContextRouteGroups =
        new HashSet<string>(["document", "documents", "entities", "features", "graph", "hierarchy", "structure", "tables"], StringComparer.Ordinal);

    public async Task InvokeAsync(HttpContext context)
    {
        var channel = ChannelOf(context.Request.Path);
        if (channel is null)
        {
            await next(context);
            return;
        }
        // The caller of the token analytics records this request produces (claims are read only when a call is measured, after authentication).
        using var client = channel is RequestChannels.Api or RequestChannels.McpHttp
            ? ContextIndex.Core.Extensions.TokenUsageClientContext.Begin(() => TokenClient(context.User))
            : null;
        var savings = channel == RequestChannels.Api && HttpMethods.IsGet(context.Request.Method)
            ? context.RequestServices.GetService(typeof(ContextIndex.Core.Extensions.ISavingsMeter)) as ContextIndex.Core.Extensions.ISavingsMeter
            : null;
        if (!telemetry.Enabled && savings is null)
        {
            await next(context);
            return;
        }
        var started = Stopwatch.GetTimestamp();
        var originalBody = context.Features.Get<IHttpResponseBodyFeature>();
        CountingStream? counter = null;
        StreamResponseBodyFeature? wrapper = null;
        if (originalBody is not null)
        {
            counter = new CountingStream(originalBody.Stream);
            wrapper = new StreamResponseBodyFeature(counter, originalBody);
            context.Features.Set<IHttpResponseBodyFeature>(wrapper);
        }
        var failed = false;
        var cancelled = false;
        try
        {
            await next(context);
            // Flushes what the endpoint wrote through the wrapper's pipe writer (the original body stays open for the server).
            if (wrapper is not null) await wrapper.CompleteAsync();
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            cancelled = true;
            throw;
        }
        catch
        {
            failed = true;
            throw;
        }
        finally
        {
            if (originalBody is not null) context.Features.Set(originalBody);
            if (telemetry.Enabled) Record(context, channel, started, failed, cancelled || context.RequestAborted.IsCancellationRequested, counter?.BytesWritten ?? 0);
            if (savings is not null && !failed && !cancelled && context.Response.StatusCode == StatusCodes.Status200OK)
                RecordContextRead(context, savings, started, counter?.BytesWritten ?? 0);
        }
    }

    /// <summary>A successful read of indexed context through the API: a token analytics record (response size / 4, an estimate).</summary>
    private static void RecordContextRead(HttpContext context, ContextIndex.Core.Extensions.ISavingsMeter savings, long started, long responseBytes)
    {
        if ((context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText is not { } template) return;
        var operation = "GET /" + template.TrimStart('/');
        if (!ContextRouteGroups.Contains(ContextIndex.Infrastructure.UsageStatistics.UsageClasses.RouteGroup(operation))) return;
        var user = context.User;
        var authenticated = user.Identity?.IsAuthenticated == true;
        savings.Record(new ContextIndex.Core.Extensions.SavingsObservation("api", operation, authenticated ? ProjectOf(context) : null,
            authenticated ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null, (responseBytes + 3) / 4, null,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds));
    }

    /// <summary>The token analytics caller of an API or MCP request: the API key, the OAuth client or the browser session.</summary>
    internal static ContextIndex.Core.Extensions.TokenUsageClient TokenClient(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true) return new(ContextIndex.Core.Plugins.TokenClientKinds.Anonymous);
        if (user.FindFirstValue(ContextIndexClaims.ApiKeyId) is { Length: > 0 } key) return new(ContextIndex.Core.Plugins.TokenClientKinds.ApiKey, key);
        if (user.FindFirstValue(OAuthClientIdClaim) is { Length: > 0 } oauth) return new(ContextIndex.Core.Plugins.TokenClientKinds.OAuth, oauth);
        return new(ContextIndex.Core.Plugins.TokenClientKinds.Session);
    }

    private void Record(HttpContext context, string channel, long started, bool failed, bool cancelled, long responseBytes)
    {
        var endpoint = context.GetEndpoint() as RouteEndpoint;
        var template = endpoint?.RoutePattern.RawText;
        var operation = template is null ? "(unmatched)" : context.Request.Method + " /" + template.TrimStart('/');
        var user = context.User;
        var authenticated = user.Identity?.IsAuthenticated == true;
        var status = failed && context.Response.StatusCode < 500 ? 500 : context.Response.StatusCode;
        if (cancelled && !context.Response.HasStarted) status = 499;
        telemetry.Record(new RequestObservation
        {
            Channel = channel,
            Transport = "http",
            Operation = operation,
            StatusCode = status,
            DurationMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            ProjectId = endpoint is null || !authenticated ? null : ProjectOf(context),
            UserId = authenticated ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null,
            UserName = authenticated && ContextIndex.Core.Diagnostics.TelemetryLabels.IncludeUserNames ? user.Identity?.Name : null,
            ApiKeyId = authenticated ? user.FindFirstValue(ContextIndexClaims.ApiKeyId) : null,
            ClientId = authenticated ? user.FindFirstValue(OAuthClientIdClaim) : null,
            AuthMethod = authenticated ? user.FindFirstValue(ContextIndexClaims.AuthMethod) ?? "other" : null,
            RequestBytes = context.Request.ContentLength ?? 0,
            ResponseBytes = responseBytes,
            Failed = failed || status >= 500,
            Cancelled = cancelled,
        });
    }

    internal static string? ChannelOf(PathString path) =>
        path.StartsWithSegments("/api") ? RequestChannels.Api
        : path.StartsWithSegments("/mcp") ? RequestChannels.McpHttp
        : path.StartsWithSegments("/connect") ? RequestChannels.OAuth
        : null;

    /// <summary>The project of a request: route value <c>projectId</c> or query <c>projectId</c> (only well-formed ids; bounded cardinality).</summary>
    private static string? ProjectOf(HttpContext context)
    {
        var value = context.Request.RouteValues.TryGetValue("projectId", out var route) ? route as string : context.Request.Query["projectId"].ToString();
        return value is { Length: > 0 and <= 63 } && ProjectId().IsMatch(value) ? value.ToLowerInvariant() : null;
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]*$")]
    private static partial Regex ProjectId();

    /// <summary>Write-through stream that counts response bytes (supports streaming responses such as MCP over SSE).</summary>
    private sealed class CountingStream(Stream inner) : Stream
    {
        private long written;
        public long BytesWritten => Interlocked.Read(ref written);
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            Interlocked.Add(ref written, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            Interlocked.Add(ref written, buffer.Length);
        }

        public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            await inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken);
            Interlocked.Add(ref written, count);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken);
            Interlocked.Add(ref written, buffer.Length);
        }
    }
}
