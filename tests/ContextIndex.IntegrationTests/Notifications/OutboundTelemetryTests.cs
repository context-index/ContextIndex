// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Diagnostics;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.AspNetCore.Http;

namespace ContextIndex.IntegrationTests.Notifications;

/// <summary>
/// Telegram Bot API calls (the bot token is part of the URL path) and webhook posts (URLs with tokens) are excluded from the OpenTelemetry
/// HttpClient traces: the requests carry the marker that the instrumentation's filter (<see cref="OutboundTelemetry.IsTraced"/>) rejects.
/// </summary>
public sealed class OutboundTelemetryTests
{
    /// <summary>Records the outgoing requests the HttpClient diagnostics announce (what the OpenTelemetry instrumentation sees).</summary>
    private sealed class RequestRecorder : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly List<IDisposable> subscriptions = [];
        public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

        public RequestRecorder() => subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "HttpHandlerDiagnosticListener") lock (subscriptions) subscriptions.Add(listener.Subscribe(this));
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key != "System.Net.Http.HttpRequestOut.Start" || value.Value is null) return;
            if (value.Value.GetType().GetProperty("Request")?.GetValue(value.Value) is HttpRequestMessage request) Requests.Enqueue(request);
        }

        public void OnCompleted() { }
        public void OnError(Exception error) { }

        public void Dispose()
        {
            lock (subscriptions) foreach (var subscription in subscriptions) subscription.Dispose();
        }
    }

    [Fact]
    public async Task Telegram_and_webhook_requests_are_never_traced()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var server = await LocalHttpServer.StartAsync(async context =>
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"ok\":true,\"result\":{\"username\":\"ci_bot\"}}", ct);
        });
        using var recorder = new RequestRecorder();
        using var telegram = new TelegramClient(new NotificationOptions { TelegramApiBaseUrl = server.BaseUrl });
        var (username, _) = await telegram.GetMeAsync("123456:SECRET-BOT-TOKEN", ct);
        Assert.Equal("ci_bot", username);
        var policy = new WebhookPolicySettings { AllowInternalTargets = true, AllowHttp = true };
        var message = new NotificationMessage { EventType = NotificationEventTypes.CpuHigh, TypeName = "CPU", Severity = NotificationSeverity.Info, SeverityName = "Info", Title = "t" };
        Assert.True((await new WebhookSender(TimeProvider.System).SendAsync(new WebhookTarget(server.BaseUrl + "/hook?token=WEBHOOK-SECRET", WebhookFormats.Generic, null, null, null),
            message, policy, ct)).Success);

        var ours = recorder.Requests.Where(r => r.RequestUri?.Port == server.Port).ToList();
        Assert.Contains(ours, r => r.RequestUri!.AbsolutePath.Contains("SECRET-BOT-TOKEN", StringComparison.Ordinal));
        Assert.Contains(ours, r => r.RequestUri!.Query.Contains("WEBHOOK-SECRET", StringComparison.Ordinal));
        Assert.All(ours, r => Assert.False(OutboundTelemetry.IsTraced(r)));
        Assert.True(OutboundTelemetry.IsTraced(new HttpRequestMessage(HttpMethod.Get, "https://example.com/")));
    }
}
