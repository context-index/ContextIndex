// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ContextIndex.Core.Security;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>A webhook target with its decrypted URL and secrets (never logged, never returned by the API).</summary>
public sealed record WebhookTarget(string Url, string Format, string? SecretHeaderName, string? SecretHeaderValue, string? SigningKey);

/// <summary>
/// Posts webhook requests: target checked against the SSRF guard before every request and on connect, no redirects, no HTTP proxy
/// (the guard must see the real destination), a timeout and a response size limit (64 KiB are read at most).
/// </summary>
public sealed class WebhookSender(TimeProvider time)
{
    public const int MaxResponseBytes = 64 * 1024;

    /// <param name="personal">
    /// A user's personal webhook: internal targets are never allowed, and errors carry only the status (no response body, which would let a
    /// user read answers of servers the instance can reach).
    /// </param>
    public async Task<DeliveryResult> SendAsync(WebhookTarget target, NotificationMessage message, WebhookPolicySettings policy, CancellationToken cancellationToken,
        bool personal = false)
    {
        var guard = WebhookTargetGuard.For(policy, personal);
        if (guard.CheckUrl(target.Url, out var uri) is { } invalid) return DeliveryResult.Fatal(invalid);
        if (await guard.CheckTargetAsync(uri!, cancellationToken) is { } blocked) return DeliveryResult.Fatal(blocked);

        var body = WebhookPayloads.Build(target.Format, message);
        using var handler = NetworkAddresses.CreateGuardedHandler(guard.IsAllowed, TimeSpan.FromSeconds(Math.Min(10, policy.TimeoutSeconds)), useProxy: false);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(policy.TimeoutSeconds), MaxResponseContentBufferSize = MaxResponseBytes };
        using var request = OutboundTelemetry.MarkUntraced(new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ContextIndex", Core.Versioning.ProductInfo.Current.Semantic.Core));
        request.Headers.TryAddWithoutValidation(WebhookSignature.EventHeader, message.EventType);
        request.Headers.TryAddWithoutValidation(WebhookSignature.DeliveryHeader, message.DeliveryId.ToString(CultureInfo.InvariantCulture));
        if (!string.IsNullOrEmpty(target.SigningKey))
        {
            var timestamp = time.GetUtcNow().ToUnixTimeSeconds();
            request.Headers.TryAddWithoutValidation(WebhookSignature.TimestampHeader, timestamp.ToString(CultureInfo.InvariantCulture));
            request.Headers.TryAddWithoutValidation(WebhookSignature.SignatureHeader, WebhookSignature.Sign(target.SigningKey, timestamp, body));
        }
        if (!string.IsNullOrEmpty(target.SecretHeaderName) && !string.IsNullOrEmpty(target.SecretHeaderValue))
            request.Headers.TryAddWithoutValidation(target.SecretHeaderName, target.SecretHeaderValue);

        string[] secrets = [target.Url, target.SecretHeaderValue ?? "", target.SigningKey ?? "", uri!.PathAndQuery.Length > 1 ? uri.PathAndQuery : ""];
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var excerpt = personal ? "" : await ReadExcerptAsync(response, cancellationToken);
            var status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode) return DeliveryResult.Ok;
            var error = DeliveryErrors.Sanitize($"HTTP {status} {response.ReasonPhrase} {excerpt}".TrimEnd(), secrets);
            if (status is >= 300 and < 400) return DeliveryResult.Fatal(DeliveryErrors.Sanitize($"HTTP {status}: redirects are not followed.", secrets));
            if (status is 408 or 425 or 429 or >= 500) return DeliveryResult.Transient(error, RetryAfter(response));
            return DeliveryResult.Fatal(error);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DeliveryResult.Transient($"No answer within {policy.TimeoutSeconds} s.");
        }
        catch (HttpRequestException ex)
        {
            var refused = ex.Message.StartsWith("Refusing", StringComparison.Ordinal);
            var error = DeliveryErrors.Sanitize(ex.InnerException is { } inner ? $"{ex.Message} ({inner.Message})" : ex.Message, secrets);
            return refused ? DeliveryResult.Fatal(error) : DeliveryResult.Transient(error);
        }
    }

    /// <summary>At most the first 300 characters of the first 64 KiB (error context; the rest is discarded unread).</summary>
    private static async Task<string> ReadExcerptAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[Math.Min(MaxResponseBytes, 4096)];
        var read = 0;
        while (read < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken);
            if (count == 0) break;
            read += count;
        }
        var text = Encoding.UTF8.GetString(buffer, 0, read);
        return text.Length <= 300 ? text : text[..300];
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : null);
}
