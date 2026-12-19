// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.IO.Compression;
using System.Security.Claims;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// The content part of the client agent protocol under <c>/api/agent/v1</c> (plan section 3; not in the OpenAPI document, specified in the
/// developer guide "Client agent protocol"): sync sessions, manifests and changes, missing hashes, packs, resumable uploads, commit, abort,
/// the folder status and the takeover by another device. Only device principals are accepted (device token, auth method <c>device</c>).
/// Bodies may be Brotli-compressed (<c>Content-Encoding: br</c>); every body is capped before and while it is read (413), decompression too.
/// </summary>
public static class ClientSyncEndpoints
{

    /// <summary>The largest compressed manifest or changes body (the decompressed size is capped by the policy's file count).</summary>
    public const long MaxManifestRequestBytes = 512L * 1024 * 1024;

    /// <summary>Bytes per manifest line the decompression cap allows on average (a path of up to 1024 UTF-8 bytes, JSON-escaped, and the rest).</summary>
    public const long ManifestLineAllowance = 2048;

    /// <summary>Slack over the announced pack size (frame headers, Brotli of incompressible data).</summary>
    public const long PackSlackBytes = 1024 * 1024;

    public static IEndpointRouteBuilder MapClientSyncApi(this IEndpointRouteBuilder app)
    {
        // Device principals only (the device token handler), the device's owner allowed now (AgentDeviceFilter), the per-device rate limit.
        var agent = app.MapGroup(ClientAgentProtocol.BasePath).ExcludeFromDescription()
            .RequireAuthorization(Policies.AgentDevice).RequireRateLimiting(ClientAgentEndpoints.RateLimitPolicy)
            .AddEndpointFilter<ClientAgentProblemFilter>().AddEndpointFilter<ClientSyncProblemFilter>().AddEndpointFilter<AgentDeviceFilter>();

        agent.MapPost(ClientAgentProtocol.Routes.Sessions, async (HttpContext http, ClientSyncService sync, Guid sourceId, OpenClientSyncSessionRequest request) =>
                Results.Ok(await sync.OpenSessionAsync(Caller(http), sourceId, request, http.RequestAborted)))
            .Audited("agent.sync-started");
        agent.MapPut(ClientAgentProtocol.Routes.SessionManifest, async (HttpContext http, ClientSyncService sync, ClientAgentPolicyService policies,
                ClientSyncUploadGate gate, Guid sessionId) =>
            {
                using var slot = gate.Enter();
                await using var body = await ReadBodyAsync(http.Request, MaxManifestRequestBytes, await ManifestCapAsync(policies, http.RequestAborted), http.RequestAborted);
                return Results.Ok(await sync.PutManifestAsync(Caller(http), sessionId, ClientManifestFormat.ReadManifest(body, long.MaxValue), http.RequestAborted,
                    GitBases(http)));
            })
            .WithMetadata(new RequestSizeLimitAttribute(MaxManifestRequestBytes));
        agent.MapPut(ClientAgentProtocol.Routes.SessionChanges, async (HttpContext http, ClientSyncService sync, ClientAgentPolicyService policies,
                ClientSyncUploadGate gate, Guid sessionId) =>
            {
                using var slot = gate.Enter();
                await using var body = await ReadBodyAsync(http.Request, MaxManifestRequestBytes, await ManifestCapAsync(policies, http.RequestAborted), http.RequestAborted);
                return Results.Ok(await sync.PutChangesAsync(Caller(http), sessionId, ClientManifestFormat.ReadChanges(body, long.MaxValue), http.RequestAborted,
                    GitBases(http)));
            })
            .WithMetadata(new RequestSizeLimitAttribute(MaxManifestRequestBytes));
        agent.MapGet(ClientAgentProtocol.Routes.SessionMissing, async (HttpContext http, ClientSyncService sync, Guid sessionId, string? page) =>
            Results.Ok(await sync.GetMissingAsync(Caller(http), sessionId, page, http.RequestAborted)));
        agent.MapPost(ClientAgentProtocol.Routes.SessionCommit, async (HttpContext http, ClientSyncService sync, Guid sessionId) =>
                Results.Ok(await sync.CommitAsync(Caller(http), sessionId, http.RequestAborted)))
            .Audited("agent.sync-committed");
        agent.MapDelete(ClientAgentProtocol.Routes.Session, async (HttpContext http, ClientSyncService sync, Guid sessionId) =>
            {
                await sync.AbortAsync(Caller(http), sessionId, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.sync-aborted");

        agent.MapPost(ClientAgentProtocol.Routes.Packs, async (HttpContext http, ClientSyncService sync) =>
            {
                const long limit = ClientAgentProtocol.Defaults.MaxPackBytes + PackSlackBytes;
                await using var body = await ReadBodyAsync(http.Request, limit, limit, http.RequestAborted);
                return Results.Ok(await sync.WritePackAsync(Caller(http), body, http.RequestAborted));
            })
            .WithMetadata(new RequestSizeLimitAttribute(ClientAgentProtocol.Defaults.MaxPackBytes + PackSlackBytes));
        agent.MapPost(ClientAgentProtocol.Routes.Uploads, async (HttpContext http, ClientSyncService sync, StartClientUploadRequest request) =>
            Results.Ok(await sync.StartUploadAsync(Caller(http), request, http.RequestAborted)));
        agent.MapGet(ClientAgentProtocol.Routes.Upload, async (HttpContext http, ClientSyncService sync, Guid uploadId) =>
            Results.Ok(await sync.GetUploadAsync(Caller(http), uploadId, http.RequestAborted)));
        agent.MapPut(ClientAgentProtocol.Routes.UploadPart, async (HttpContext http, ClientSyncService sync, Guid uploadId, int partNumber) =>
            {
                if (http.Request.ContentLength is > ClientAgentProtocol.Defaults.PartBytes)
                    throw new ClientSyncException(413, ClientAgentErrorCodes.TooLarge, "The part is larger than the part size.");
                await sync.PutPartAsync(Caller(http), uploadId, partNumber, http.Request.Body, http.RequestAborted);
                return Results.NoContent();
            })
            .WithMetadata(new RequestSizeLimitAttribute(ClientAgentProtocol.Defaults.PartBytes));
        agent.MapPost(ClientAgentProtocol.Routes.UploadComplete, async (HttpContext http, ClientSyncService sync, Guid uploadId) =>
        {
            await sync.CompleteUploadAsync(Caller(http), uploadId, http.RequestAborted);
            return Results.NoContent();
        });

        // Synced folders: a local folder of the device becomes a folder of a personal project (new or existing); removing it keeps the server copy
        // unless the agent asks to delete it (deleteProject=true: the folder's index and content, and the project when it was its last folder).
        agent.MapPost(ClientAgentProtocol.Routes.Sources, async (HttpContext http, ClientSourceService sources, CreateClientSourceRequest request) =>
            {
                var (source, created) = await sources.CreateAsync(Caller(http), Actor(http), request, http.RequestAborted);
                return created ? Results.Created(ClientAgentProtocol.BasePath + "/sources/" + source.SourceId.ToString("D"), source) : Results.Ok(source);
            })
            .Audited("agent.source-added");
        agent.MapGet(ClientAgentProtocol.Routes.Sources, async (HttpContext http, ClientSourceService sources) =>
            Results.Ok(await sources.ListAsync(Caller(http), http.RequestAborted)));
        agent.MapDelete(ClientAgentProtocol.Routes.Source, async (HttpContext http, ClientSourceService sources, Guid sourceId, bool? deleteProject) =>
            {
                await sources.RemoveAsync(Caller(http), Actor(http), sourceId, deleteProject == true, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.source-removed");

        agent.MapPost(ClientAgentProtocol.Routes.SourceTakeover, async (HttpContext http, ClientSyncService sync, Guid sourceId) =>
                Results.Ok(await sync.TakeoverAsync(Caller(http), sourceId, http.RequestAborted)))
            .Audited("agent.source-taken-over");
        agent.MapGet(ClientAgentProtocol.Routes.SourceStatus, async (HttpContext http, ClientSyncService sync, Guid sourceId) =>
            Results.Ok(await sync.StatusAsync(Caller(http), sourceId, http.RequestAborted)));
        return app;
    }

    /// <summary>The commits a git-aware agent names (<see cref="ClientAgentProtocol.GitBaseParameter"/>); the service checks them.</summary>
    private static string[] GitBases(HttpContext http) =>
        [.. http.Request.Query[ClientAgentProtocol.GitBaseParameter].OfType<string>().Take(ClientAgentProtocol.MaxGitBases)];

    /// <summary>The device and its owner from the device principal.</summary>
    public static ClientSyncCaller Caller(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        var owner = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(owner) || !Guid.TryParse(http.User.FindFirstValue(ContextIndexClaims.DeviceId), out var device))
            throw new ClientSyncException(401, ClientAgentErrorCodes.DeviceRevoked, "A device token is required.");
        return new ClientSyncCaller(device, owner);
    }

    /// <summary>
    /// The owner as the actor of what the agent changes on the owner's behalf (personal projects it creates or deletes): the device principal
    /// itself reads nothing (its access scope is empty), and the audit records the agent channel and the device credential.
    /// </summary>
    public static AccessScope Actor(HttpContext http)
    {
        var caller = Caller(http);
        var name = http.User.Identity?.Name;
        return new AccessScope { IsAuthenticated = true, UserId = caller.OwnerUserId, DisplayName = string.IsNullOrEmpty(name) ? caller.OwnerUserId : name };
    }

    private static async Task<long> ManifestCapAsync(ClientAgentPolicyService policies, CancellationToken cancellationToken)
    {
        var policy = await policies.GetAsync(cancellationToken);
        return Math.Max(1024 * 1024, policy.MaxFilesPerSource * ManifestLineAllowance);
    }

    /// <summary>
    /// Reads a request body into memory: refused (413) before reading when its announced length is above <paramref name="maxRequestBytes"/>,
    /// and while reading when it or its decompressed content (<c>Content-Encoding: br</c>) grows beyond the caps.
    /// </summary>
    public static async Task<MemoryStream> ReadBodyAsync(HttpRequest request, long maxRequestBytes, long maxContentBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ContentLength is { } announced && announced > maxRequestBytes)
            throw new ClientSyncException(413, ClientAgentErrorCodes.TooLarge, "The request is larger than the server accepts.");
        Stream body = new ClientManifestFormat.CappedStream(request.Body, maxRequestBytes);
        var encoding = request.Headers.ContentEncoding.ToString().Trim();
        if (string.Equals(encoding, "br", StringComparison.OrdinalIgnoreCase)) body = new BrotliStream(body, CompressionMode.Decompress);
        else if (encoding.Length > 0 && !string.Equals(encoding, "identity", StringComparison.OrdinalIgnoreCase))
            throw new ClientSyncException(415, "invalid-body", "Only Brotli (Content-Encoding: br) or uncompressed bodies are accepted.");
        var buffer = new MemoryStream();
        try
        {
            await using (body)
                await new ClientManifestFormat.CappedStream(body, maxContentBytes).CopyToAsync(buffer, cancellationToken);
        }
        catch (InvalidDataException)
        {
            await buffer.DisposeAsync();
            throw new ClientSyncException(400, "invalid-body", "The body is not valid Brotli data.");
        }
        catch
        {
            await buffer.DisposeAsync();
            throw;
        }
        buffer.Position = 0;
        return buffer;
    }
}

/// <summary>Turns <see cref="ClientSyncException"/> into a problem response with the protocol's <c>code</c> (and <c>Retry-After</c>, <c>missing</c>).</summary>
public sealed class ClientSyncProblemFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (ClientSyncException ex)
        {
            if (ex.RetryAfter is { } wait)
                context.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            var extensions = new Dictionary<string, object?> { ["code"] = ex.Code };
            if (ex.Missing is { Count: > 0 } missing) extensions["missing"] = missing;
            return Results.Problem(ex.Message, statusCode: ex.Status, title: ex.Status switch
            {
                StatusCodes.Status400BadRequest => "Invalid request",
                StatusCodes.Status401Unauthorized => "Unauthorized",
                StatusCodes.Status403Forbidden => "Forbidden",
                StatusCodes.Status404NotFound => "Not found",
                StatusCodes.Status409Conflict => "Conflict",
                StatusCodes.Status413PayloadTooLarge => "Too large",
                StatusCodes.Status429TooManyRequests => "Too many requests",
                StatusCodes.Status503ServiceUnavailable => "Busy",
                StatusCodes.Status507InsufficientStorage => "Insufficient storage",
                _ => "Refused",
            }, extensions: extensions);
        }
    }
}
