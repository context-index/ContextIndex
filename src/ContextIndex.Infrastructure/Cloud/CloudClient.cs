// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>What happened to a call of the ContextIndex Cloud.</summary>
public enum CloudOutcome
{
    /// <summary>A 2xx answer with a readable body.</summary>
    Succeeded,
    /// <summary>The cloud refused (problem details or an RFC 8628 error with a code).</summary>
    Refused,
    /// <summary>No connection (DNS, TCP, TLS, time limit): this server is offline or the cloud is down.</summary>
    Unreachable,
    /// <summary>A 2xx answer that is not what the contract says.</summary>
    InvalidAnswer,
}

/// <summary>A refusal of the cloud: the HTTP status, the machine-readable code and the whole body (for extension members).</summary>
public sealed record CloudProblem(int Status, string Code, string? Title, string? Detail, JsonElement? Body)
{
    /// <summary>A string extension member of the problem (for example <c>termsVersion</c>, <c>storeUrl</c>), or null.</summary>
    public string? Text(string member) =>
        Body is { ValueKind: JsonValueKind.Object } body && body.TryGetProperty(member, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>A boolean extension member, or null.</summary>
    public bool? Flag(string member) =>
        Body is { ValueKind: JsonValueKind.Object } body && body.TryGetProperty(member, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean() : null;

    /// <summary>An integer extension member, or null.</summary>
    public long? Number(string member) =>
        Body is { ValueKind: JsonValueKind.Object } body && body.TryGetProperty(member, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n)
            ? n : null;
}

/// <summary>The result of a cloud call (never contains the instance token or request bodies).</summary>
/// <param name="Host">The cloud's host name (messages, audit).</param>
public sealed record CloudResult<T>(CloudOutcome Outcome, T? Value, CloudProblem? Problem, int? HttpStatus, string Host, string? Error)
{
    public bool Succeeded => Outcome == CloudOutcome.Succeeded;

    /// <summary><c>ok</c>, the problem code, <c>unreachable</c> or <c>invalid-answer</c> (audit and usage statistics).</summary>
    public string Code => Outcome switch
    {
        CloudOutcome.Succeeded => "ok",
        CloudOutcome.Refused => Problem?.Code ?? "refused",
        CloudOutcome.Unreachable => "unreachable",
        _ => "invalid-answer",
    };

    /// <summary>The same failure with another value type.</summary>
    public CloudResult<TOther> As<TOther>() => new(Outcome, default, Problem, HttpStatus, Host, Error);
}

/// <summary>
/// The HTTP client of the ContextIndex Cloud contract: HTTPS only, no redirects, JSON, a time limit per request
/// (<see cref="CommerceOptions.TimeoutSeconds"/>), bounded answers, <c>User-Agent: ContextIndex/&lt;version&gt;</c> and, for version-bound
/// calls, <c>ContextIndex-Version</c>. The instance token is sent as a bearer token and never logged; logs carry the host, the path, the
/// status and the problem code only. Every answer (also a refusal) counts as "the cloud is reachable" for <see cref="CloudConnectivity"/>.
/// </summary>
public sealed class CloudClient(IHttpClientFactory httpClients, ContextIndexOptions options, CloudConnectivity connectivity, ILogger<CloudClient> logger,
    Plugins.HostBuildState? build = null)
{
    /// <summary>Named HTTP client (no automatic redirects; the client sets its own time limit).</summary>
    public const string HttpClientName = "contextindex-cloud";

    private CommerceOptions Settings => options.Commerce;

    /// <summary>The cloud's base address (HTTPS; the configured <see cref="CommerceOptions.CloudUrl"/>).</summary>
    public Uri BaseUri => new(Settings.CloudUrl.TrimEnd('/') + "/", UriKind.Absolute);

    /// <summary>The cloud's host name.</summary>
    public string Host => Uri.TryCreate(Settings.CloudUrl, UriKind.Absolute, out var uri) ? uri.Host : "the ContextIndex Cloud";

    /// <summary>The exact host version sent to the cloud (the product version without build metadata).</summary>
    public static string HostVersion
    {
        get
        {
            var version = Core.Versioning.ProductInfo.Current.Version;
            var plus = version.IndexOf('+', StringComparison.Ordinal);
            return plus > 0 ? version[..plus] : version;
        }
    }

    public Task<CloudResult<T>> GetAsync<T>(string path, string? token, CancellationToken cancellationToken, bool versioned = false) where T : class =>
        SendAsync<T>(HttpMethod.Get, path, null, token, null, versioned, cancellationToken);

    public Task<CloudResult<T>> PostAsync<T>(string path, object? body, string? token, CancellationToken cancellationToken, string? idempotencyKey = null,
        bool versioned = false) where T : class =>
        SendAsync<T>(HttpMethod.Post, path, body is null ? null : JsonContent(body), token, idempotencyKey, versioned, cancellationToken);

    /// <summary>A PUT with a JSON body (the account's store favourites).</summary>
    public Task<CloudResult<T>> PutAsync<T>(string path, object body, string? token, CancellationToken cancellationToken) where T : class =>
        SendAsync<T>(HttpMethod.Put, path, JsonContent(body), token, null, false, cancellationToken);

    /// <summary>A form post (the RFC 8628 endpoints).</summary>
    public Task<CloudResult<T>> PostFormAsync<T>(string path, IReadOnlyDictionary<string, string> form, CancellationToken cancellationToken) where T : class =>
        SendAsync<T>(HttpMethod.Post, path, new FormUrlEncodedContent(form), null, null, false, cancellationToken);

    /// <summary>A DELETE; success = any 2xx (204 has no body).</summary>
    public async Task<CloudResult<string>> DeleteAsync(string path, string? token, CancellationToken cancellationToken) =>
        await SendAsync<string>(HttpMethod.Delete, path, null, token, null, false, cancellationToken, raw: true);

    /// <summary>A GET of raw bytes (the catalog index and its signature).</summary>
    public async Task<CloudResult<byte[]>> GetBytesAsync(string path, CancellationToken cancellationToken, string? token = null)
    {
        var text = await SendAsync<string>(HttpMethod.Get, path, null, token, null, true, cancellationToken, raw: true, bytes: true);
        return new CloudResult<byte[]>(text.Outcome, text.Value is null ? null : Convert.FromBase64String(text.Value), text.Problem, text.HttpStatus, text.Host, text.Error);
    }

    private static HttpContent JsonContent(object body)
    {
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, body.GetType(), CloudProtocol.Json));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private async Task<CloudResult<T>> SendAsync<T>(HttpMethod method, string path, HttpContent? content, string? token, string? idempotencyKey, bool versioned,
        CancellationToken cancellationToken, bool raw = false, bool bytes = false) where T : class
    {
        Uri endpoint;
        try { endpoint = new Uri(BaseUri, path.TrimStart('/')); }
        catch (UriFormatException) { return new(CloudOutcome.InvalidAnswer, null, null, null, Host, "The ContextIndex Cloud address is not valid."); }
        var host = endpoint.Host;
        if (endpoint.Scheme != Uri.UriSchemeHttps)
            return new(CloudOutcome.InvalidAnswer, null, null, null, host, "The ContextIndex Cloud address is not HTTPS (ContextIndex:Commerce:CloudUrl).");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(Settings.TimeoutSeconds, 5, 120)));
        var logHost = LogText.OneLine(host);
        var logPath = LogText.OneLine(endpoint.AbsolutePath);
        try
        {
            using var message = new HttpRequestMessage(method, endpoint) { Content = content, Version = HttpVersion.Version11 };
            if (method == HttpMethod.Get && (endpoint.AbsolutePath == "/api/v1/licenses" || endpoint.AbsolutePath.StartsWith("/account/licenses/", StringComparison.Ordinal)) && build?.Attestation is { } proof)
                message.Headers.Add("ContextIndex-Build-Attestation", proof.HeaderValue());
            message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/problem+json"));
            message.Headers.UserAgent.Add(new ProductInfoHeaderValue("ContextIndex", HostVersion));
            if (versioned) message.Headers.TryAddWithoutValidation(CloudProtocol.VersionHeader, HostVersion);
            if (token is not null) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (idempotencyKey is not null) message.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
            using var response = await httpClients.CreateClient(HttpClientName).SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            var status = (int)response.StatusCode;
            var body = await ReadBoundedAsync(response, limit.Token);
            connectivity.Reached();
            if (response.IsSuccessStatusCode)
            {
                logger.LogInformation("ContextIndex Cloud {Host} {Method} {Path}: {Status}.", logHost, method.Method, logPath, status);
                if (body is null) return new(CloudOutcome.InvalidAnswer, null, null, status, host, "The answer is larger than allowed.");
                // A token for a non-tester still receives the public catalog. Only the private pair can carry test items.
                if (bytes && token is not null && response.Headers.CacheControl is not { Private: true, NoStore: true })
                    return new(CloudOutcome.InvalidAnswer, null, null, status, host, "The response is the public catalog.");
                if (raw) return new(CloudOutcome.Succeeded, (T)(object)(bytes ? Convert.ToBase64String(body) : Encoding.UTF8.GetString(body)), null, status, host, null);
                try
                {
                    var value = JsonSerializer.Deserialize<T>(body, CloudProtocol.Json);
                    return value is null
                        ? new(CloudOutcome.InvalidAnswer, null, null, status, host, "The answer is empty.")
                        : new(CloudOutcome.Succeeded, value, null, status, host, null);
                }
                catch (JsonException)
                {
                    return new(CloudOutcome.InvalidAnswer, null, null, status, host, "The answer is not valid JSON for this call.");
                }
            }
            var problem = ReadProblem(status, body);
            logger.LogWarning("ContextIndex Cloud {Host} {Method} {Path}: {Status} ({Code}).", logHost, method.Method, logPath, status, problem.Code);
            return new(CloudOutcome.Refused, null, problem, status, host, null);
        }
        catch (HttpRequestException ex)
        {
            connectivity.Failed();
            logger.LogWarning("ContextIndex Cloud {Host} {Method} {Path}: no connection ({Error}).", logHost, method.Method, logPath, ex.GetType().Name);
            return new(CloudOutcome.Unreachable, null, null, null, host, $"{ex.GetType().Name}: {Clip(ex.Message)}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            connectivity.Failed();
            logger.LogWarning("ContextIndex Cloud {Host} {Method} {Path}: no answer in time.", logHost, method.Method, logPath);
            return new(CloudOutcome.Unreachable, null, null, null, host, "No answer in time.");
        }
    }

    /// <summary>Problem details (<c>code</c>) or an RFC 8628 error (<c>error</c>); the HTTP status when neither is readable.</summary>
    internal static CloudProblem ReadProblem(int status, byte[]? body)
    {
        JsonElement? element = null;
        string? code = null, title = null, detail = null;
        if (body is { Length: > 0 })
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement.Clone();
                if (root.ValueKind == JsonValueKind.Object)
                {
                    element = root;
                    code = Member(root, "code") ?? Member(root, "error");
                    title = Member(root, "title");
                    detail = Member(root, "detail") ?? Member(root, "error_description");
                }
            }
            catch (JsonException) { }
        }
        code ??= status switch
        {
            401 => CloudErrors.Unauthorized,
            403 => "forbidden",
            404 => CloudErrors.NotFound,
            429 => CloudErrors.RateLimited,
            >= 500 => "internal-error",
            _ => "http-" + status,
        };
        return new CloudProblem(status, Clip(code, 100)!, Clip(title), Clip(detail), element);

        static string? Member(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static async Task<byte[]?> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > CloudProtocol.MaxAnswerBytes) return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > CloudProtocol.MaxAnswerBytes) return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static string? Clip(string? text, int max = 300)
    {
        if (text is null) return null;
        var clean = new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > max ? clean[..max] : clean;
    }
}

/// <summary>
/// Whether the cloud was reachable, and the moment connectivity returns: the first answer after failed calls, or the first answer after
/// <see cref="OfflineGap"/> without contact (a restart keeps the last contact time through <see cref="Seed"/>). Then <see cref="Reconnected"/>
/// fires once (at most every <see cref="Debounce"/>): the usage statistics are sent immediately if the user enabled them (contract §12).
/// </summary>
public sealed class CloudConnectivity(TimeProvider? time = null)
{
    /// <summary>Contact after this long without any counts as a reconnect.</summary>
    public static readonly TimeSpan OfflineGap = TimeSpan.FromHours(24);
    public static readonly TimeSpan Debounce = TimeSpan.FromHours(1);

    private readonly Lock gate = new();
    private DateTimeOffset? lastContact;
    private DateTimeOffset? lastReconnect;
    private int failures;

    private DateTimeOffset Now => (time ?? TimeProvider.System).GetUtcNow();

    /// <summary>Raised (synchronously, by the caller of the request) when connectivity returned; the argument says why.</summary>
    public event Action<string>? Reconnected;

    /// <summary>The last answer of the cloud in this process (or seeded from the stored state).</summary>
    public DateTimeOffset? LastContact { get { lock (gate) return lastContact; } }

    /// <summary>Failed calls since the last answer.</summary>
    public int Failures { get { lock (gate) return failures; } }

    /// <summary>Takes the stored last contact time (after a restart) unless this process already had contact.</summary>
    public void Seed(DateTimeOffset? storedLastContact)
    {
        lock (gate)
        {
            if (storedLastContact is { } stored && (lastContact is null || stored > lastContact)) lastContact = stored;
        }
    }

    public void Failed()
    {
        lock (gate) failures++;
    }

    public void Reached()
    {
        string? reason = null;
        var now = Now;
        lock (gate)
        {
            if (failures > 0) reason = $"after {failures} failed call(s)";
            else if (lastContact is { } last && now - last >= OfflineGap) reason = $"after {(int)(now - last).TotalHours} hour(s) without contact";
            failures = 0;
            lastContact = now;
            if (reason is not null && lastReconnect is { } previous && now - previous < Debounce) reason = null;
            if (reason is not null) lastReconnect = now;
        }
        if (reason is not null) Reconnected?.Invoke(reason);
    }
}
