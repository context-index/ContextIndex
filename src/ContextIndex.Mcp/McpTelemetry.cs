// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ContextIndex.Mcp;

/// <summary>
/// MCP tool-call filter: answers expected user errors as tool results (see <see cref="WithContextIndexToolCalls"/>) and records
/// MCP tool-call analytics: tool name, transport, outcome, latency, argument and result sizes and an estimated token count
/// of the returned text (characters / 4) into the request aggregator. Arguments and results themselves are never stored. Callers are identified by authenticated claims only (user id, API key id, OAuth
/// client id); the client's self-reported <c>clientInfo</c> name is kept only as an untrusted label (if enabled).
/// </summary>
public static class McpTelemetry
{
    /// <summary>Claim of delegated OAuth access tokens carrying the client id.</summary>
    public const string OAuthClientIdClaim = "contextindex:oauth_client";

    private static readonly HashSet<string> KnownTools = typeof(KnowledgeTools).GetMethods()
        .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name).Where(n => n is not null).Select(n => n!).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Adds the tool-call filter; <paramref name="transport"/> is <c>http</c> or <c>stdio</c>. It answers expected user errors
    /// (<see cref="McpToolUserException"/>, arguments the SDK could not bind) as tool results with <c>isError</c> and the same
    /// text the SDK would send, logged at Information without a stack trace: left to the SDK, every "not found", "no access" or
    /// "invalid input" of a client was logged at Error with the full stack trace. Unexpected exceptions pass through (the SDK
    /// logs them at Error and answers with a generic error result). It also records the call analytics (if enabled).
    /// </summary>
    public static IMcpServerBuilder WithContextIndexToolCalls(this IMcpServerBuilder builder, string transport) =>
        builder.WithCitations().WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellationToken) =>
        {
            var telemetry = context.Services?.GetService<RequestTelemetry>();
            // The caller of the token analytics records of this call (resolved only when a call is measured).
            using var client = ContextIndex.Core.Extensions.TokenUsageClientContext.Begin(() => TokenClient(context, transport));
            var started = Stopwatch.GetTimestamp();
            CallToolResult? result = null;
            var status = 200;
            var failed = false;
            var cancelled = false;
            try
            {
                result = await next(context, cancellationToken);
                failed = result.IsError == true;
                if (!failed) await CitationResults.AddAsync(context, result, transport, cancellationToken);
                return result;
            }
            catch (Exception ex) when (UserError(ex) is { } error)
            {
                failed = true;
                status = error.Status;
                var tool = context.Params?.Name ?? "";
                context.Services?.GetService<ILoggerFactory>()?.CreateLogger<KnowledgeTools>()
                    .LogInformation("MCP tool {Tool} returned an error to the client ({Status}): {Message}", tool, error.Status, error.Message);
                result = new CallToolResult
                {
                    IsError = true,
                    Content = [new TextContentBlock { Text = $"An error occurred invoking '{tool}': {error.Message}" }],
                };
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
                status = 500;
                throw;
            }
            finally
            {
                if (telemetry is { Enabled: true }) Record(telemetry, transport, context, result, started, status, failed, cancelled);
                // Savings facts and token analytics (free core metering): the text returned by the tool (search_knowledge is measured by the
                // search itself; the token usage summary returns analytics, not context).
                if (!failed && !cancelled && context.Params?.Name is { } tool && tool is not ("search_knowledge" or "get_token_usage_summary")
                    && context.Services?.GetService<ContextIndex.Core.Extensions.ISavingsMeter>() is { } savings)
                {
                    var authenticated = context.User?.Identity?.IsAuthenticated == true;
                    savings.Record(new ContextIndex.Core.Extensions.SavingsObservation("mcp", KnownTools.Contains(tool) ? tool : "plugin-tool",
                        ProjectOf(context.Params.Arguments), authenticated ? context.User!.FindFirstValue(ClaimTypes.NameIdentifier) : transport == "stdio" ? "local" : null,
                        (Measure(result).TextChars + 3) / 4, null, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds));
                }
            }
        }));

    /// <summary>
    /// The status and message of an expected error caused by the request, or null for an unexpected exception. Besides
    /// <see cref="McpToolUserException"/> these are the arguments the SDK could not bind to the tool's parameters (a missing
    /// required argument, a value of the wrong JSON type): the tools convert every other exception themselves, so an
    /// <see cref="ArgumentException"/> or <see cref="JsonException"/> reaching the filter comes from argument binding.
    /// </summary>
    internal static (int Status, string Message)? UserError(Exception exception) => exception switch
    {
        McpToolUserException user => (user.StatusCode, user.Message),
        McpException => null,
        ArgumentException or JsonException => (McpToolUserException.Invalid, "Invalid arguments: " + exception.Message),
        _ => null,
    };

    private static void Record(RequestTelemetry telemetry, string transport, RequestContext<CallToolRequestParams> context, CallToolResult? result, long started,
        int status, bool failed, bool cancelled)
    {
        var name = context.Params?.Name;
        var user = context.User;
        var authenticated = user?.Identity?.IsAuthenticated == true;
        var (textChars, responseBytes) = Measure(result);
        var operation = name is not null && KnownTools.Contains(name) ? name : "(unknown)";
        // The request's trace span (Tempo) names the tool, like the metrics do: a fixed tool name, never an argument. The span is the
        // ASP.NET Core one, also when the MCP SDK has started a child activity of its own for the call (a listener for its source).
        for (var span = Activity.Current; span is not null; span = span.Parent)
        {
            if (span.Source.Name != "Microsoft.AspNetCore") continue;
            if (span.IsAllDataRequested)
            {
                span.SetTag("mcp.method.name", "tools/call");
                span.SetTag("gen_ai.tool.name", operation);
            }
            break;
        }
        telemetry.Record(new RequestObservation
        {
            Channel = RequestChannels.Mcp,
            Transport = transport,
            Operation = operation,
            StatusCode = cancelled ? 499 : failed && status < 400 ? 500 : status,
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

    /// <summary>The token analytics caller of a tool call: the credential (API key, OAuth client) or the MCP client, with the client's name.</summary>
    internal static ContextIndex.Core.Extensions.TokenUsageClient TokenClient(RequestContext<CallToolRequestParams> context, string transport)
    {
        var user = context.User;
        var name = Label(SafeClientName(context));
        if (user?.Identity?.IsAuthenticated == true)
        {
            if (user.FindFirstValue(ContextIndexClaims.ApiKeyId) is { Length: > 0 } key)
                return new(ContextIndex.Core.Plugins.TokenClientKinds.ApiKey, key, name);
            if (user.FindFirstValue(OAuthClientIdClaim) is { Length: > 0 } oauth)
                return new(ContextIndex.Core.Plugins.TokenClientKinds.OAuth, oauth, name);
        }
        return name is not null || transport == "stdio"
            ? new(ContextIndex.Core.Plugins.TokenClientKinds.McpClient, name ?? transport, name)
            : new(user?.Identity?.IsAuthenticated == true ? ContextIndex.Core.Plugins.TokenClientKinds.Session : ContextIndex.Core.Plugins.TokenClientKinds.Anonymous);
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
