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

    public async Task InvokeAsync(HttpContext context)
    {
        var channel = ChannelOf(context.Request.Path);
        if (channel is null || !telemetry.Enabled)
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
            Record(context, channel, started, failed, cancelled || context.RequestAborted.IsCancellationRequested, counter?.BytesWritten ?? 0);
        }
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
