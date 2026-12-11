// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ContextIndex.Cli.Framework;

/// <summary>
/// Remote mode: the HTTP API of a running ContextIndex server. The API key comes from CONTEXTINDEX_API_KEY or a file (<c>--api-key-file</c>),
/// never from the command line, so it does not end up in the shell history or the process list. Errors become one <c>error:</c> line with
/// the problem details of the server and an exit code (401/403: 4, unreachable: 3, everything else: 2).
/// </summary>
public sealed class RemoteApi : IDisposable
{
    public const string ServerVariable = "CONTEXTINDEX_SERVER";
    public const string ApiKeyVariable = "CONTEXTINDEX_API_KEY";

    private readonly HttpClient http;

    private RemoteApi(HttpClient http) => this.http = http;

    /// <summary>The base address of the server.</summary>
    public Uri BaseAddress => http.BaseAddress!;

    /// <summary>Test hook: a handler instead of the network (the integration tests point it at an in-memory test server).</summary>
    public static Func<HttpMessageHandler>? HandlerFactory { get; set; }

    /// <summary>The header that tells the server which CLI command made the request (feature usage; sent with the first request only).</summary>
    public const string CommandHeader = "X-ContextIndex-Cli";

    private string? usageKey;

    public static RemoteApi Create(string server, string? apiKeyFile, string? usageKey = null)
    {
        if (!Uri.TryCreate(server.TrimEnd('/') + "/", UriKind.Absolute, out var baseAddress) || baseAddress.Scheme is not ("http" or "https"))
            throw new CliException($"--server must be an http or https address, not '{server}'.");
        var key = ReadKey(apiKeyFile);
        var handler = HandlerFactory?.Invoke() ?? new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(15) };
        var http = new HttpClient(handler) { BaseAddress = baseAddress, Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("contextindex-cli", Core.Versioning.ProductInfo.Current.Version.Split('+')[0]));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return new RemoteApi(http) { usageKey = usageKey };
    }

    private static string ReadKey(string? file)
    {
        string? key;
        if (file is not null)
        {
            try { key = File.ReadAllText(file).Trim(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new CliException($"The API key file '{file}' cannot be read: {ex.Message}");
            }
        }
        else key = Environment.GetEnvironmentVariable(ApiKeyVariable)?.Trim();
        if (string.IsNullOrEmpty(key))
            throw new CliException($"Remote mode needs an API key: set {ApiKeyVariable} or pass --api-key-file <file>. Create one under API access in the web UI " +
                                   "or on the server with 'contextindex api-keys create --user <name> --scope write' (admin for administration).");
        if (!key.StartsWith("cix_", StringComparison.Ordinal)) throw new CliException("The API key must start with cix_.");
        return key;
    }

    public Task<JsonNode?> GetAsync(string path, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Get, path, null, cancellationToken);

    public Task<JsonNode?> PostAsync(string path, JsonNode? body = null, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, path, body ?? new JsonObject(), cancellationToken);

    public Task<JsonNode?> PutAsync(string path, JsonNode? body, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Put, path, body, cancellationToken);

    public Task<JsonNode?> PatchAsync(string path, JsonNode? body, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Patch, path, body, cancellationToken);

    public Task<JsonNode?> DeleteAsync(string path, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, path, null, cancellationToken);

    /// <summary>Sends a request; the JSON answer (null for 204 or an empty body).</summary>
    public async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken = default)
    {
        using var response = await SendRawAsync(method, path, body is null ? null : new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (text.Length == 0) return null;
        try { return JsonNode.Parse(text); }
        catch (JsonException) { return JsonValue.Create(text); }
    }

    /// <summary>Sends a request and returns the successful response (the caller reads and disposes it); failures throw <see cref="CliException"/>.</summary>
    public async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(method, path.TrimStart('/')) { Content = content };
        // The command (never its arguments) for the server's feature usage, once per command run.
        if (Interlocked.Exchange(ref usageKey, null) is { } key) request.Headers.TryAddWithoutValidation(CommandHeader, key);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new CliException($"Cannot reach the server {BaseAddress}: {ex.Message}", CliExitCodes.Unreachable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CliException($"The server {BaseAddress} did not answer in time.", CliExitCodes.Unreachable);
        }
        if (response.IsSuccessStatusCode) return response;
        using (response)
        {
            var problem = await DescribeAsync(response, cancellationToken);
            throw response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new CliException("The server refused the API key (401): it is unknown, expired or revoked, or its owner is disabled.",
                    CliExitCodes.Forbidden),
                HttpStatusCode.Forbidden => new CliException($"Forbidden (403): {problem} An API key needs the write scope for management and the admin scope " +
                                                             "for administration (contextindex api-keys create --scope ...).", CliExitCodes.Forbidden),
                HttpStatusCode.TooManyRequests => new CliException($"Too many requests (429): {problem}", CliExitCodes.Unreachable),
                >= HttpStatusCode.InternalServerError => new CliException($"The server failed ({(int)response.StatusCode}): {problem}", CliExitCodes.Unreachable),
                _ => new CliException($"{problem} ({(int)response.StatusCode})"),
            };
        }
    }

    /// <summary>The detail of a problem response with the fields of its validation errors, else the status text.</summary>
    private static async Task<string> DescribeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            if (JsonNode.Parse(text) is JsonObject problem)
            {
                var detail = problem["detail"]?.GetValue<string>() ?? problem["title"]?.GetValue<string>() ?? response.ReasonPhrase ?? "";
                if (problem["errors"] is JsonObject errors)
                {
                    var fields = errors.Select(e => $"{e.Key}: {string.Join(" ", e.Value?.AsArray().Select(v => v?.GetValue<string>()) ?? [])}").ToList();
                    if (fields.Count > 0 && !fields.Any(f => f.EndsWith(detail, StringComparison.Ordinal))) detail = (detail + " " + string.Join("; ", fields)).Trim();
                    else if (fields.Count > 0) detail = string.Join("; ", fields);
                }
                return detail;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        return string.IsNullOrWhiteSpace(text) || text.Length > 300 ? response.ReasonPhrase ?? response.StatusCode.ToString() : text.Trim();
    }

    /// <summary>A path with query parameters (null values are left out; values are escaped; arrays repeat the name).</summary>
    public static string Query(string path, params (string Name, object? Value)[] parameters)
    {
        var parts = new List<string>();
        foreach (var (name, value) in parameters)
        {
            switch (value)
            {
                case null: continue;
                case string text when text.Length == 0: continue;
                case IEnumerable<string> list:
                    parts.AddRange(list.Select(v => name + "=" + Uri.EscapeDataString(v)));
                    break;
                case bool flag:
                    parts.Add(name + "=" + (flag ? "true" : "false"));
                    break;
                case DateTimeOffset time:
                    parts.Add(name + "=" + Uri.EscapeDataString(time.ToString("O", System.Globalization.CultureInfo.InvariantCulture)));
                    break;
                default:
                    parts.Add(name + "=" + Uri.EscapeDataString(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""));
                    break;
            }
        }
        return parts.Count == 0 ? path : path + (path.Contains('?') ? "&" : "?") + string.Join("&", parts);
    }

    /// <summary>A path segment (escaped).</summary>
    public static string Segment(string value) => Uri.EscapeDataString(value);

    public void Dispose() => http.Dispose();
}
