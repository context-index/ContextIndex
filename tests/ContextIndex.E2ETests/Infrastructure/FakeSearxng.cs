// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// A loopback stand-in for a SearXNG instance (<c>/search?q=…&amp;format=json</c>) that records the queries it receives. Its results point to
/// public documentation URLs that are never fetched in tests (the production fetcher would need internet access), so answers use the snippets.
/// </summary>
public sealed class FakeSearxng : IAsyncDisposable
{
    private readonly WebApplication app;

    private FakeSearxng(WebApplication app, string baseUrl)
    {
        this.app = app;
        BaseUrl = baseUrl;
    }

    public string BaseUrl { get; }
    public ConcurrentQueue<string> Queries { get; } = new();
    /// <summary>Answer like a public instance with the JSON format disabled (HTTP 403).</summary>
    public bool JsonDisabled { get; set; }

    public static async Task<FakeSearxng> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        FakeSearxng? server = null;
        app.MapGet("/search", async (HttpContext http) =>
        {
            server!.Queries.Enqueue(http.Request.Query["q"].ToString());
            if (server.JsonDisabled)
            {
                http.Response.StatusCode = 403;
                return;
            }
            http.Response.ContentType = "application/json";
            await http.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                results = new[]
                {
                    // Plain HTTP results are never fetched unless allowed: the snippet is used.
                    new { url = "http://learn.example.test/dotnet/async", title = "Asynchronous programming", content = "Async methods return Task and are awaited with await." },
                },
            }));
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        server = new FakeSearxng(app, address.TrimEnd('/'));
        return server;
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}
