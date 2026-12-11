// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// A loopback HTTP server with the Hugging Face path layout (<c>/{org}/{repo}/resolve/{revision}/{file}</c>) serving
/// local model files, throttled so that download progress is observable.
/// </summary>
public sealed class ModelMirror : IAsyncDisposable
{
    private readonly WebApplication app;

    private ModelMirror(WebApplication app, string baseUrl)
    {
        this.app = app;
        BaseUrl = baseUrl;
    }

    public string BaseUrl { get; }
    public int Requests { get; private set; }

    /// <param name="modelDirectory">Folder with the catalog model's local files (model.onnx, tokenizer.json).</param>
    /// <param name="bytesPerSecond">Approximate transfer rate.</param>
    public static async Task<ModelMirror> StartAsync(string modelDirectory, long bytesPerSecond)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        ModelMirror? mirror = null;
        var model = ModelCatalog.Models[0];
        var repositoryPath = new Uri(model.Repository).AbsolutePath;
        app.MapGet(repositoryPath + "/resolve/{revision}/{**file}", async (HttpContext http, string revision, string file) =>
        {
            mirror!.Requests++;
            var entry = model.Files.FirstOrDefault(f => f.RemotePath == file);
            if (revision != model.Revision || entry is null) return Results.NotFound();
            var path = Path.Combine(modelDirectory, entry.LocalName);
            http.Response.ContentType = "application/octet-stream";
            http.Response.ContentLength = new FileInfo(path).Length;
            await using var source = File.OpenRead(path);
            var buffer = new byte[256 * 1024];
            var delay = TimeSpan.FromSeconds(buffer.Length / (double)bytesPerSecond);
            int read;
            while ((read = await source.ReadAsync(buffer, http.RequestAborted)) > 0)
            {
                await http.Response.Body.WriteAsync(buffer.AsMemory(0, read), http.RequestAborted);
                await Task.Delay(delay, http.RequestAborted);
            }
            return Results.Empty;
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        mirror = new ModelMirror(app, address.TrimEnd('/'));
        return mirror;
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}
