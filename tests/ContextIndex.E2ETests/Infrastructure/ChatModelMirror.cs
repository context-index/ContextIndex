// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// A loopback server with the Hugging Face path layout (<c>/{org}/{repo}/resolve/{revision}/{file}</c>) for chat model downloads in browser
/// tests: it serves local files (or bytes), throttled so that progress is observable. Used as <c>ContextIndex:Chat:DownloadBaseUrl</c>.
/// </summary>
public sealed class ChatModelMirror : IAsyncDisposable
{
    private readonly WebApplication app;

    private ChatModelMirror(WebApplication app, string baseUrl)
    {
        this.app = app;
        BaseUrl = baseUrl;
    }

    public string BaseUrl { get; }

    /// <param name="files">URL path (<c>/org/repo/resolve/revision/file</c>) → local file.</param>
    public static async Task<ChatModelMirror> StartAsync(IReadOnlyDictionary<string, string> files, long bytesPerSecond)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        app.MapGet("/{**path}", async (HttpContext http, string path) =>
        {
            if (!files.TryGetValue("/" + path, out var file) || !File.Exists(file)) return Results.NotFound();
            http.Response.ContentType = "application/octet-stream";
            http.Response.ContentLength = new FileInfo(file).Length;
            await using var source = File.OpenRead(file);
            var buffer = new byte[256 * 1024];
            var delay = bytesPerSecond <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(buffer.Length / (double)bytesPerSecond);
            int read;
            while ((read = await source.ReadAsync(buffer, http.RequestAborted)) > 0)
            {
                await http.Response.Body.WriteAsync(buffer.AsMemory(0, read), http.RequestAborted);
                if (delay > TimeSpan.Zero) await Task.Delay(delay, http.RequestAborted);
            }
            return Results.Empty;
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new ChatModelMirror(app, address.TrimEnd('/'));
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}
