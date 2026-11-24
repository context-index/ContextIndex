using System.Diagnostics;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ContextIndex.Mcp;

/// <summary>
/// MCP tool-call analytics: a call-tool filter records tool name, transport, outcome, latency, argument and result
/// sizes and an estimated token count of the returned text (characters / 4) into the request aggregator. Arguments and
/// results themselves are never stored. Callers are identified by authenticated claims only (user id, API key id, OAuth
/// client id); the client's self-reported <c>clientInfo</c> name is kept only as an untrusted label (if enabled).
/// </summary>
public static class McpTelemetry
{
    /// <summary>Claim of delegated OAuth access tokens carrying the client id.</summary>
    public const string OAuthClientIdClaim = "contextindex:oauth_client";

    private static readonly HashSet<string> KnownTools = typeof(KnowledgeTools).GetMethods()
        .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name).Where(n => n is not null).Select(n => n!).ToHashSet(StringComparer.Ordinal);

    /// <summary>Adds the analytics filter; <paramref name="transport"/> is <c>http</c> or <c>stdio</c>.</summary>
    public static IMcpServerBuilder WithContextIndexTelemetry(this IMcpServerBuilder builder, string transport) =>
        builder.WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellationToken) =>
        {
            var telemetry = context.Services?.GetService<RequestTelemetry>();
            if (telemetry is null || !telemetry.Enabled) return await next(context, cancellationToken);
            var started = Stopwatch.GetTimestamp();
            CallToolResult? result = null;
            var failed = false;
            var cancelled = false;
            try
            {
                result = await next(context, cancellationToken);
                failed = result.IsError == true;
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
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
                Record(telemetry, transport, context, result, started, failed, cancelled);
            }
        }));

    private static void Record(RequestTelemetry telemetry, string transport, RequestContext<CallToolRequestParams> context, CallToolResult? result, long started,
        bool failed, bool cancelled)
    {
        var name = context.Params?.Name;
        var user = context.User;
        var authenticated = user?.Identity?.IsAuthenticated == true;
        var (textChars, responseBytes) = Measure(result);
        telemetry.Record(new RequestObservation
        {
            Channel = RequestChannels.Mcp,
            Transport = transport,
            Operation = name is not null && KnownTools.Contains(name) ? name : "(unknown)",
            StatusCode = cancelled ? 499 : failed ? 500 : 200,
            DurationMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            ProjectId = ProjectOf(context.Params?.Arguments),
            UserId = authenticated ? user!.FindFirstValue(ClaimTypes.NameIdentifier) : transport == "stdio" ? "local" : null,
            UserName = authenticated && ContextIndex.Core.Diagnostics.TelemetryLabels.IncludeUserNames ? user!.Identity?.Name : null,
            ApiKeyId = authenticated ? user!.FindFirstValue(ContextIndexClaims.ApiKeyId) : null,
            ClientId = authenticated ? user!.FindFirstValue(OAuthClientIdClaim) : null,
            ClientLabel = telemetry.StoreClientLabels ? Label(SafeClientName(context)) : null,
            AuthMethod = authenticated ? user!.FindFirstValue(ContextIndexClaims.AuthMethod) ?? "other" : transport == "stdio" ? "local" : null,
            RequestBytes = ArgumentBytes(context.Params?.Arguments),
            ResponseBytes = responseBytes,
            EstimatedTokens = (textChars + 3) / 4,
            Failed = failed,
            Cancelled = cancelled,
        });
    }

    private static string? SafeClientName(RequestContext<CallToolRequestParams> context)
    {
        try { return context.Server?.ClientInfo?.Name; }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>Characters of returned text (token estimate) and approximate response size in bytes.</summary>
    internal static (long TextChars, long Bytes) Measure(CallToolResult? result)
    {
        if (result is null) return (0, 0);
        long chars = 0, bytes = 0;
        foreach (var block in result.Content)
        {
            if (block is TextContentBlock text)
            {
                chars += text.Text.Length;
                bytes += Encoding.UTF8.GetByteCount(text.Text);
            }
        }
        object? structured = result.StructuredContent;
        if (structured is JsonElement element && element.ValueKind != JsonValueKind.Undefined) bytes += element.GetRawText().Length;
        return (chars, bytes);
    }

    private static long ArgumentBytes(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null) return 0;
        long total = 2;
        foreach (var (key, value) in arguments) total += key.Length + 4 + (value.ValueKind == JsonValueKind.Undefined ? 0 : value.GetRawText().Length);
        return total;
    }

    /// <summary>The single project a call is about (<c>projectId</c>, or <c>projectIds</c> with one element); well-formed ids only.</summary>
    internal static string? ProjectOf(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null) return null;
        string? value = null;
        if (arguments.TryGetValue("projectId", out var single) && single.ValueKind == JsonValueKind.String) value = single.GetString();
        else if (arguments.TryGetValue("projectIds", out var many) && many.ValueKind == JsonValueKind.Array && many.GetArrayLength() == 1
                 && many[0].ValueKind == JsonValueKind.String) value = many[0].GetString();
        return value is { Length: > 0 and <= 63 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? value.ToLowerInvariant() : null;
    }

    /// <summary>Printable ASCII only, at most 64 characters (the label is reported by the client and untrusted).</summary>
    internal static string? Label(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var cleaned = new string(name.Where(c => c is >= ' ' and <= '~').Take(64).ToArray()).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
