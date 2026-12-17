// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Agent.Protocol;

/// <summary>A failed agent request: the HTTP status (null when the server was not reached), the problem's <c>code</c> and Retry-After.</summary>
public sealed class AgentApiException(string message, int exitCode, HttpStatusCode? status, string? code, TimeSpan? retryAfter, Exception? inner = null)
    : AgentException(message, exitCode, inner)
{
    public HttpStatusCode? Status { get; } = status;

    /// <summary>The machine-readable code of the problem (<see cref="ClientAgentErrorCodes"/>), if the server sent one.</summary>
    public string? Code { get; } = code;

    public TimeSpan? RetryAfter { get; } = retryAfter;

    /// <summary>Hashes the server still misses (a 409 <see cref="ClientAgentErrorCodes.MissingBlobs"/> on commit).</summary>
    public IReadOnlyList<string> Missing { get; init; } = [];

    /// <summary>Worth retrying later: not reached, timeout, 429, 502, 503, 504.</summary>
    public bool IsTransient => Status is null or HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable
        or HttpStatusCode.GatewayTimeout;
}

/// <summary>
/// The client of the sync protocol (<see cref="ClientAgentProtocol.BasePath"/>), typed with the DTOs of <c>ContextIndex.Core.ClientAgents</c>
/// and their source-generated JSON metadata (no reflection, so the trimmed executable works). Manifests and changes go as Brotli-compressed
/// NDJSON, packs as Brotli-compressed frames, large-file parts as raw bytes. The device token is sent as a Bearer token and never logged.
/// </summary>
public sealed class AgentApiClient : IDisposable
{
    private static readonly ClientAgentJsonContext Json = ClientAgentJsonContext.Default;
    private readonly HttpClient http;

    public AgentApiClient(Uri server, string? token, AgentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(server);
        Server = server;
        Token = token;
        http = new HttpClient(AgentHttp.CreateHandler(settings)) { BaseAddress = server, Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("contextindex-agent", AgentVersion.Current));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public Uri Server { get; }

    /// <summary>The device token sent with each request (replaced after a rotation).</summary>
    public string? Token { get; set; }

    /// <summary>The difference between the server's <c>Date</c> header and the local clock at the last response (positive: the server is ahead).</summary>
    public TimeSpan? ClockSkew { get; private set; }

    /// <summary>The time of the last request in milliseconds (status: reachability).</summary>
    public TimeSpan? LastLatency { get; private set; }

    // ---- Enrollment and handshake -------------------------------------------------------------------------------------------------------

    public Task<AgentEnrollResponse> EnrollAsync(AgentEnrollRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, ClientAgentProtocol.Routes.Enroll, JsonBody(request, Json.AgentEnrollRequest), Json.AgentEnrollResponse, cancellationToken,
            authenticate: false);

    /// <summary>Starts a browser connect request (no code): the answer carries the user code to approve in the browser.</summary>
    public Task<AgentConnectStartResponse> ConnectAsync(AgentConnectStartRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, ClientAgentProtocol.Routes.Connect, JsonBody(request, Json.AgentConnectStartRequest), Json.AgentConnectStartResponse,
            cancellationToken, authenticate: false);

    /// <summary>Asks whether the browser connect request was approved (the device token arrives once, with <c>approved</c>).</summary>
    public Task<AgentConnectPollResponse> PollConnectAsync(string deviceCode, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, ClientAgentProtocol.Routes.ConnectPoll, JsonBody(new AgentConnectPollRequest(deviceCode), Json.AgentConnectPollRequest),
            Json.AgentConnectPollResponse, cancellationToken, authenticate: false);

    public Task<AgentHelloResponse> HelloAsync(AgentHelloRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, ClientAgentProtocol.Routes.Hello, JsonBody(request, Json.AgentHelloRequest), Json.AgentHelloResponse, cancellationToken);

    /// <summary>Confirms a rotated token; sent with the new token (<see cref="Token"/> must already be the new one).</summary>
    public Task ConfirmTokenAsync(string tokenPrefix, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, ClientAgentProtocol.Routes.TokenConfirm, JsonBody(new AgentTokenConfirmRequest(tokenPrefix), Json.AgentTokenConfirmRequest),
            cancellationToken);

    public Task LogoutAsync(CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, ClientAgentProtocol.Routes.Logout, new StringContent("{}", Encoding.UTF8, "application/json"), cancellationToken);

    // ---- Sources ------------------------------------------------------------------------------------------------------------------------

    public Task<ClientSourceInfo> CreateSourceAsync(CreateClientSourceRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, ClientAgentProtocol.Routes.Sources, JsonBody(request, Json.CreateClientSourceRequest), Json.ClientSourceInfo, cancellationToken);

    public Task<IReadOnlyList<ClientSourceInfo>> ListSourcesAsync(CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Get, ClientAgentProtocol.Routes.Sources, null, Json.IReadOnlyListClientSourceInfo, cancellationToken);

    public Task DeleteSourceAsync(Guid sourceId, bool deleteProject, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, Route(ClientAgentProtocol.Routes.Source, ("sourceId", sourceId)) + "?deleteProject=" + (deleteProject ? "true" : "false"), null,
            cancellationToken);

    public Task<ClientSourceInfo> TakeoverAsync(Guid sourceId, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, Route(ClientAgentProtocol.Routes.SourceTakeover, ("sourceId", sourceId)), new StringContent("{}", Encoding.UTF8, "application/json"),
            Json.ClientSourceInfo, cancellationToken);

    public Task<ClientSourceStatus> GetSourceStatusAsync(Guid sourceId, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Get, Route(ClientAgentProtocol.Routes.SourceStatus, ("sourceId", sourceId)), null, Json.ClientSourceStatus, cancellationToken);

    // ---- Sessions -----------------------------------------------------------------------------------------------------------------------

    public Task<ClientSyncSessionInfo> OpenSessionAsync(Guid sourceId, OpenClientSyncSessionRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, Route(ClientAgentProtocol.Routes.Sessions, ("sourceId", sourceId)), JsonBody(request, Json.OpenClientSyncSessionRequest),
            Json.ClientSyncSessionInfo, cancellationToken);

    /// <param name="gitBases">Git-aware sync: the commits the working copy is based on (<see cref="GitBase"/>).</param>
    public Task<ClientManifestResult> PutManifestAsync(Guid sessionId, IEnumerable<ClientManifestEntry> entries, CancellationToken cancellationToken = default,
        IReadOnlyList<string>? gitBases = null) =>
        SendJsonAsync(HttpMethod.Put, Route(ClientAgentProtocol.Routes.SessionManifest, ("sessionId", sessionId)) + GitQuery(gitBases),
            Ndjson(entries, Json.ClientManifestEntry), Json.ClientManifestResult, cancellationToken);

    public Task<ClientManifestResult> PutChangesAsync(Guid sessionId, IEnumerable<ClientChangeEntry> changes, CancellationToken cancellationToken = default,
        IReadOnlyList<string>? gitBases = null) =>
        SendJsonAsync(HttpMethod.Put, Route(ClientAgentProtocol.Routes.SessionChanges, ("sessionId", sessionId)) + GitQuery(gitBases),
            Ndjson(changes, Json.ClientChangeEntry), Json.ClientManifestResult, cancellationToken);

    private static string GitQuery(IReadOnlyList<string>? gitBases) =>
        gitBases is { Count: > 0 } ? "?" + string.Join('&', gitBases.Select(c => ClientAgentProtocol.GitBaseParameter + "=" + Uri.EscapeDataString(c))) : "";

    /// <summary>The next page of missing hashes (<see cref="ClientManifestResult.NextPage"/>).</summary>
    public Task<ClientManifestResult> GetMissingAsync(Guid sessionId, string page, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Get, Route(ClientAgentProtocol.Routes.SessionMissing, ("sessionId", sessionId)) + "?page=" + Uri.EscapeDataString(page), null,
            Json.ClientManifestResult, cancellationToken);

    public Task<ClientCommitResult> CommitAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, Route(ClientAgentProtocol.Routes.SessionCommit, ("sessionId", sessionId)), new StringContent("{}", Encoding.UTF8, "application/json"),
            Json.ClientCommitResult, cancellationToken);

    public Task AbortSessionAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, Route(ClientAgentProtocol.Routes.Session, ("sessionId", sessionId)), null, cancellationToken);

    // ---- Blobs --------------------------------------------------------------------------------------------------------------------------

    /// <summary>Uploads a pack: <paramref name="frames"/> are the uncompressed frames (<see cref="PackFrame"/>); sent Brotli-compressed.</summary>
    public Task<ClientPackResult> UploadPackAsync(ReadOnlyMemory<byte> frames, CancellationToken cancellationToken = default)
    {
        var content = new ByteArrayContent(Compress(frames.Span, CompressionLevel.Fastest));
        content.Headers.ContentType = new MediaTypeHeaderValue(ClientAgentProtocol.PackContentType);
        content.Headers.ContentEncoding.Add("br");
        return SendJsonAsync(HttpMethod.Post, ClientAgentProtocol.Routes.Packs, content, Json.ClientPackResult, cancellationToken);
    }

    public Task<ClientUploadInfo> StartUploadAsync(StartClientUploadRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Post, ClientAgentProtocol.Routes.Uploads, JsonBody(request, Json.StartClientUploadRequest), Json.ClientUploadInfo, cancellationToken);

    public Task<ClientUploadInfo> GetUploadAsync(Guid uploadId, CancellationToken cancellationToken = default) =>
        SendJsonAsync(HttpMethod.Get, Route(ClientAgentProtocol.Routes.Upload, ("uploadId", uploadId)), null, Json.ClientUploadInfo, cancellationToken);

    /// <summary>Uploads part <paramref name="partNumber"/> (0-based: bytes from <c>partNumber × partBytes</c>).</summary>
    public Task PutPartAsync(Guid uploadId, int partNumber, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
    {
        var content = new ReadOnlyMemoryContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return SendAsync(HttpMethod.Put, Route(ClientAgentProtocol.Routes.UploadPart, ("uploadId", uploadId), ("partNumber", partNumber)), content, cancellationToken);
    }

    public Task CompleteUploadAsync(Guid uploadId, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, Route(ClientAgentProtocol.Routes.UploadComplete, ("uploadId", uploadId)), new StringContent("{}", Encoding.UTF8, "application/json"),
            cancellationToken);

    // ---- Plumbing -----------------------------------------------------------------------------------------------------------------------

    /// <summary>The path of a route below the base path with its parameters filled in.</summary>
    public static string Route(string route, params (string Name, object Value)[] parameters)
    {
        var path = route;
        foreach (var (name, value) in parameters)
            path = path.Replace("{" + name + "}", Uri.EscapeDataString(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!), StringComparison.Ordinal);
        return ClientAgentProtocol.BasePath.TrimStart('/') + path;
    }

    private static HttpContent JsonBody<T>(T value, JsonTypeInfo<T> type) =>
        new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value, type)) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };

    private static HttpContent Ndjson<T>(IEnumerable<T> lines, JsonTypeInfo<T> type)
    {
        using var raw = new MemoryStream();
        foreach (var line in lines)
        {
            JsonSerializer.Serialize(raw, line, type);
            raw.WriteByte((byte)'\n');
        }
        var content = new ByteArrayContent(Compress(raw.GetBuffer().AsSpan(0, (int)raw.Length), CompressionLevel.Optimal));
        content.Headers.ContentType = new MediaTypeHeaderValue(ClientAgentProtocol.NdjsonContentType);
        content.Headers.ContentEncoding.Add("br");
        return content;
    }

    internal static byte[] Compress(ReadOnlySpan<byte> bytes, CompressionLevel level)
    {
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, level, leaveOpen: true)) brotli.Write(bytes);
        return output.ToArray();
    }

    private async Task<T> SendJsonAsync<T>(HttpMethod method, string path, HttpContent? content, JsonTypeInfo<T> type, CancellationToken cancellationToken,
        bool authenticate = true)
    {
        using var response = await SendRawAsync(method, path, content, authenticate, cancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        try
        {
            return JsonSerializer.Deserialize(bytes, type) ?? throw new JsonException("empty body");
        }
        catch (JsonException ex)
        {
            throw new AgentApiException($"The server's answer to {method} {path} is not what this agent expects ({ex.Message}). Is the agent version supported?",
                AgentExitCodes.Failed, response.StatusCode, null, null, ex);
        }
    }

    private async Task SendAsync(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(method, path, content, authenticate: true, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, HttpContent? content, bool authenticate, CancellationToken cancellationToken)
    {
        // Routes are relative to the protocol base path, which is relative to the server address (it may have a path of its own).
        if (path.StartsWith('/')) path = ClientAgentProtocol.BasePath.TrimStart('/') + path;
        using var request = new HttpRequestMessage(method, path) { Content = content };
        if (authenticate)
        {
            if (string.IsNullOrEmpty(Token)) throw new AgentException("This computer is not enrolled: run 'contextindex-agent enroll <server> --code <code>'.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        }
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new AgentApiException($"Cannot reach the server {Server}: {ex.Message}", AgentExitCodes.Unreachable, null, null, null, ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AgentApiException($"The server {Server} did not answer in time.", AgentExitCodes.Unreachable, null, null, null, ex);
        }
        LastLatency = System.Diagnostics.Stopwatch.GetElapsedTime(started);
        if (response.Headers.Date is { } date) ClockSkew = date - DateTimeOffset.UtcNow;
        if (response.IsSuccessStatusCode) return response;
        using (response)
        {
            throw await DescribeAsync(response, cancellationToken);
        }
    }

    private static async Task<AgentApiException> DescribeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        string? detail = null;
        string? code = null;
        var missing = new List<string>();
        try
        {
            if (text.Length > 0 && JsonNode.Parse(text) is JsonObject problem)
            {
                detail = Value(problem, "detail") ?? Value(problem, "title");
                code = Value(problem, "code");
                if (problem["missing"] is JsonArray list)
                    missing.AddRange(list.Select(i => i?.GetValueKind() == JsonValueKind.String ? i.GetValue<string>() : null).OfType<string>()
                        .Where(ClientAgentProtocol.IsContentHash));
            }
        }
        catch (JsonException)
        {
            detail = null;
        }
        detail ??= response.ReasonPhrase ?? response.StatusCode.ToString();
        var retryAfter = response.Headers.RetryAfter is { } ra
            ? ra.Delta ?? (ra.Date is { } at ? at - DateTimeOffset.UtcNow : null)
            : null;
        var status = (int)response.StatusCode;
        var (message, exitCode) = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => ("The server refused this device (401): it was revoked, its token is unknown or expired, or its owner is disabled. " +
                                            "Enroll again with a new code.", AgentExitCodes.Forbidden),
            HttpStatusCode.Forbidden => ($"Forbidden (403): {detail}", AgentExitCodes.Forbidden),
            HttpStatusCode.TooManyRequests => ($"Too many requests (429): {detail}", AgentExitCodes.Unreachable),
            HttpStatusCode.InsufficientStorage => ($"The server has no room (507): {detail}", AgentExitCodes.Failed),
            >= HttpStatusCode.InternalServerError => ($"The server failed ({status}): {detail}", AgentExitCodes.Unreachable),
            _ => ($"{detail} ({status}{(code is null ? "" : ", " + code)})", AgentExitCodes.Failed),
        };
        return new AgentApiException(message, exitCode, response.StatusCode, code, retryAfter) { Missing = missing };
    }

    private static string? Value(JsonObject node, string name) =>
        node[name] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    public void Dispose() => http.Dispose();
}

/// <summary>The agent's version (the product version of the build, without the commit).</summary>
public static class AgentVersion
{
    public static string Current { get; } = Core.Versioning.ProductInfo.Current.Version.Split('+')[0];
}
