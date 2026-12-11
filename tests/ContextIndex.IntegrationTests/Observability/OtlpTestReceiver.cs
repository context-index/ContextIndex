// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Observability;

/// <summary>
/// A minimal OTLP receiver in the test process: OTLP/HTTP (protobuf) on one port and OTLP/gRPC (HTTP/2 without TLS) on another.
/// It stores the raw payloads per signal; metric, span and log names are plain UTF-8 strings in the protobuf, so tests search the
/// bytes. With <see cref="RequiredHeader"/> set, requests without that header and value are rejected (401 / gRPC UNAUTHENTICATED).
/// </summary>
public sealed class OtlpTestReceiver : IAsyncDisposable
{
    private readonly WebApplication app;
    private readonly ConcurrentQueue<(DateTimeOffset At, string Signal, string Protocol, byte[] Body)> received = new();

    public (string Name, string Value)? RequiredHeader { get; set; }
    public string HttpEndpoint { get; private set; } = "";
    public string GrpcEndpoint { get; private set; } = "";

    private OtlpTestReceiver(WebApplication app) => this.app = app;

    public static async Task<OtlpTestReceiver> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(System.Net.IPAddress.Loopback, 0, o => o.Protocols = HttpProtocols.Http1);
            k.Listen(System.Net.IPAddress.Loopback, 0, o => o.Protocols = HttpProtocols.Http2);
        });
        var app = builder.Build();
        var receiver = new OtlpTestReceiver(app);
        app.MapPost("/v1/{signal}", async (HttpContext context, string signal) =>
        {
            if (!receiver.Authorized(context)) return Results.StatusCode(401);
            receiver.received.Enqueue((DateTimeOffset.UtcNow, signal, "http", await ReadAsync(context)));
            return Results.Bytes([], "application/x-protobuf");
        });
        app.MapPost("/opentelemetry.proto.collector.{kind}.v1.{service}/Export", async (HttpContext context, string kind) =>
        {
            context.Response.ContentType = "application/grpc";
            if (!receiver.Authorized(context))
            {
                context.Response.AppendTrailer("grpc-status", "16");
                context.Response.AppendTrailer("grpc-message", "missing credentials");
                return;
            }
            var body = await ReadAsync(context);
            receiver.received.Enqueue((DateTimeOffset.UtcNow, kind == "trace" ? "traces" : kind, "grpc", body.Length > 5 ? body[5..] : []));
            await context.Response.Body.WriteAsync(new byte[5]);
            context.Response.AppendTrailer("grpc-status", "0");
        });
        await app.StartAsync();
        var addresses = app.Urls.ToList();
        // Kestrel reports both listeners as http://127.0.0.1:port; the first is HTTP/1.1, the second HTTP/2.
        receiver.HttpEndpoint = addresses[0];
        receiver.GrpcEndpoint = addresses[1];
        return receiver;
    }

    private bool Authorized(HttpContext context) =>
        RequiredHeader is not { } required || context.Request.Headers[required.Name].ToString() == required.Value;

    private static async Task<byte[]> ReadAsync(HttpContext context)
    {
        using var buffer = new MemoryStream();
        await context.Request.Body.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    public int Count(string signal, string? protocol = null) => received.Count(r => r.Signal == signal && (protocol is null || r.Protocol == protocol));

    public int CountSince(DateTimeOffset since, string? signal = null) => received.Count(r => r.At >= since && (signal is null || r.Signal == signal));

    /// <summary>True when a payload of <paramref name="signal"/> contains <paramref name="text"/> (UTF-8).</summary>
    public bool Contains(string signal, string text, string? protocol = null)
    {
        var needle = Encoding.UTF8.GetBytes(text);
        return received.Any(r => r.Signal == signal && (protocol is null || r.Protocol == protocol) && r.Body.AsSpan().IndexOf(needle) >= 0);
    }

    /// <summary>The payloads of <paramref name="signal"/> received at or after <paramref name="since"/>, in the order they arrived.</summary>
    public IReadOnlyList<byte[]> Since(DateTimeOffset since, string signal) =>
        received.Where(r => r.Signal == signal && r.At >= since).Select(r => r.Body).ToList();

    /// <summary>True when <paramref name="payload"/> contains <paramref name="text"/> (UTF-8).</summary>
    public static bool Holds(byte[] payload, string text) => payload.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

    public bool AnyContains(string text)
    {
        var needle = Encoding.UTF8.GetBytes(text);
        return received.Any(r => r.Body.AsSpan().IndexOf(needle) >= 0);
    }

    public async Task<bool> WaitForAsync(Func<bool> condition, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (condition()) return true;
            await Task.Delay(200);
        }
        return condition();
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}
