// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Security;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>A message the bot received (verification codes).</summary>
public sealed record TelegramUpdate(long UpdateId, string ChatId, string? Text);

/// <summary>
/// Minimal Telegram Bot API client over HTTPS (sendMessage, getMe, getUpdates). The bot token is part of the request URL, so this
/// client never uses IHttpClientFactory (whose logging handlers would log the URL) and sanitizes every error. The official API is
/// reached only on public addresses; <see cref="NotificationOptions.TelegramApiBaseUrl"/> (a self-hosted Bot API server, tests) is
/// trusted as configured.
/// </summary>
public sealed class TelegramClient : IDisposable
{
    public const string OfficialBaseUrl = "https://api.telegram.org";
    private readonly HttpClient http;
    private readonly string baseUrl;

    public TelegramClient(NotificationOptions options)
    {
        baseUrl = string.IsNullOrWhiteSpace(options.TelegramApiBaseUrl) ? OfficialBaseUrl : options.TelegramApiBaseUrl.TrimEnd('/');
        var handler = baseUrl == OfficialBaseUrl
            ? NetworkAddresses.CreateGuardedHandler(NetworkAddresses.IsPublic, TimeSpan.FromSeconds(10))
            : new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) };
        http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 1024 * 1024 };
    }

    public async Task<DeliveryResult> SendMessageAsync(string token, string chatId, string text, CancellationToken cancellationToken)
    {
        var payload = new Dictionary<string, object>
        {
            ["chat_id"] = chatId, ["text"] = text, ["parse_mode"] = "MarkdownV2",
            ["link_preview_options"] = new Dictionary<string, object> { ["is_disabled"] = true },
        };
        var (status, result, error, retryAfter) = await CallAsync(token, "sendMessage", payload, cancellationToken);
        if (result is not null) return DeliveryResult.Ok;
        // 400 (chat not found, bad text), 401 (token revoked), 403 (bot blocked by the user): retrying does not help.
        if (status is 429 or >= 500 or 0) return DeliveryResult.Transient(error, retryAfter);
        return DeliveryResult.Fatal(error);
    }

    /// <summary>The bot's user name (getMe), or the sanitized error.</summary>
    public async Task<(string? Username, string? Error)> GetMeAsync(string token, CancellationToken cancellationToken)
    {
        var (_, result, error, _) = await CallAsync(token, "getMe", null, cancellationToken);
        if (result is not { } me) return (null, error);
        return (me.TryGetProperty("username", out var name) ? name.GetString() : null, null);
    }

    /// <summary>Messages received since <paramref name="offset"/> (never waits; fails with 409 while the bot has a webhook).</summary>
    public async Task<(IReadOnlyList<TelegramUpdate> Updates, string? Error)> GetUpdatesAsync(string token, long offset, CancellationToken cancellationToken)
    {
        var payload = new Dictionary<string, object> { ["offset"] = offset, ["timeout"] = 0, ["limit"] = 100, ["allowed_updates"] = new[] { "message" } };
        var (_, result, error, _) = await CallAsync(token, "getUpdates", payload, cancellationToken);
        if (result is not { ValueKind: JsonValueKind.Array } updates) return ([], error);
        var list = new List<TelegramUpdate>();
        foreach (var update in updates.EnumerateArray())
        {
            if (!update.TryGetProperty("update_id", out var id)) continue;
            if (update.TryGetProperty("message", out var message) && message.TryGetProperty("chat", out var chat) && chat.TryGetProperty("id", out var chatId))
                list.Add(new TelegramUpdate(id.GetInt64(), chatId.GetRawText(), message.TryGetProperty("text", out var text) ? text.GetString() : null));
            else list.Add(new TelegramUpdate(id.GetInt64(), "", null));
        }
        return (list, null);
    }

    private async Task<(int Status, JsonElement? Result, string Error, TimeSpan? RetryAfter)> CallAsync(string token, string method, object? payload,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = OutboundTelemetry.MarkUntraced(new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/bot{token}/{method}"));
            if (payload is not null) request.Content = JsonContent.Create(payload);
            using var response = await http.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;
            ApiResponse? body = null;
            try { body = await response.Content.ReadFromJsonAsync<ApiResponse>(cancellationToken); }
            catch (JsonException) { }
            if (response.IsSuccessStatusCode && body is { Ok: true }) return (status, body.Result, "", null);
            var retryAfter = body?.Parameters?.RetryAfter is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;
            var description = body?.Description ?? response.ReasonPhrase ?? "error";
            return (status, null, DeliveryErrors.Sanitize($"Telegram {status}: {description}", token), retryAfter);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (0, null, "Telegram did not answer in time.", null);
        }
        catch (HttpRequestException ex)
        {
            return (0, null, DeliveryErrors.Sanitize("Telegram is not reachable: " + ex.Message, token), null);
        }
    }

    public void Dispose() => http.Dispose();

    private sealed class ApiResponse
    {
        [JsonPropertyName("ok")] public bool Ok { get; set; }
        [JsonPropertyName("result")] public JsonElement? Result { get; set; }
        [JsonPropertyName("description")] public string? Description { get; set; }
        [JsonPropertyName("parameters")] public ApiParameters? Parameters { get; set; }
    }

    private sealed class ApiParameters
    {
        [JsonPropertyName("retry_after")] public int? RetryAfter { get; set; }
    }
}
