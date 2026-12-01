// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Payments.Core.Domain;
using Microsoft.Extensions.Logging;

namespace Payments.Core.Webhooks;

/// <summary>
/// Delivers outbox events to merchant webhook endpoints. Each payload is signed with HMAC-SHA256 (header <c>Payments-Signature</c>);
/// failed deliveries are retried with exponential backoff for up to 3 days, then the endpoint is disabled and the merchant notified.
/// </summary>
public sealed class WebhookDispatcher(HttpClient http, IWebhookDeliveryRepository deliveries, TimeProvider clock, ILogger<WebhookDispatcher> logger)
{
    private static readonly TimeSpan[] Backoff =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(8), TimeSpan.FromHours(24)];

    public async Task DeliverAsync(WebhookEndpoint endpoint, OutboxEvent outboxEvent, int attempt, CancellationToken cancellationToken)
    {
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Url)
        {
            Content = new StringContent(outboxEvent.PayloadJson, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Payments-Signature", $"t={timestamp},v1={Sign(endpoint.SigningSecretHash, timestamp, outboxEvent.PayloadJson)}");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PaymentsWebhooks", "2.0"));

        var response = await http.SendAsync(request, cancellationToken);
        var next = response.IsSuccessStatusCode || attempt >= Backoff.Length ? (DateTimeOffset?)null : clock.GetUtcNow() + Backoff[attempt];
        await deliveries.RecordAsync(endpoint.Id, outboxEvent.Type, attempt, (int)response.StatusCode, next, cancellationToken);
        if (!response.IsSuccessStatusCode)
            logger.LogWarning("Webhook {Event} to endpoint {Endpoint} failed with {Status} (attempt {Attempt})", outboxEvent.Type, endpoint.Id, (int)response.StatusCode, attempt);
    }

    private static string Sign(string secret, long timestamp, string payload)
    {
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}"));
        return Convert.ToHexStringLower(mac);
    }
}
