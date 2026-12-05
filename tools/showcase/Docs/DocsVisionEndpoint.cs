// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using ContextIndex.Modules.Chat;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// A documentation stand-in for an OpenAI-compatible model endpoint on this machine (loopback), so the chat model picker can show a model
/// that reads images: its <c>/v1/models</c> lists one example model, <see cref="ModelName"/>, whose metadata declares image input
/// (<c>input_modalities</c>); it never answers a question. The chat uses it (the endpoint enabled, the model activated) only around the
/// capture of <c>chat/picker-vision</c>. Reading the metadata, listing the model and marking it in the picker is the product's real code.
/// </summary>
public sealed class DocsVisionEndpoint : IAsyncDisposable
{
    public const string ModelName = "Example-Vision-4B";
    public const string ModelRef = "openai:" + ModelName;

    private const string Models = $$"""
        {"object":"list","data":[{"id":"{{ModelName}}","object":"model","owned_by":"example","input_modalities":["text","image"]}]}
        """;

    private readonly WebApplication app;

    private DocsVisionEndpoint(WebApplication app, string url)
    {
        this.app = app;
        Url = url;
    }

    /// <summary>The endpoint's address (http://127.0.0.1:port).</summary>
    public string Url { get; }

    public static async Task<DocsVisionEndpoint> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        app.Run(async context =>
        {
            if (context.Request.Path != "/v1/models")
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(Models);
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new DocsVisionEndpoint(app, address.TrimEnd('/'));
    }

    /// <summary>The chat settings with the stand-in in use: the OpenAI-compatible endpoint pointed at it and its model activated.</summary>
    public ChatSettings Offer(ChatSettings settings)
    {
        // Never in place of an endpoint the installation uses.
        if (settings.OpenAiCompatible.Enabled)
            throw new InvalidOperationException("The installation uses an OpenAI-compatible endpoint of its own; the stand-in would replace it.");
        return settings with
        {
            OpenAiCompatible = settings.OpenAiCompatible with { Enabled = true, Endpoint = Url, Models = [ModelName] },
            ActiveModels = [.. settings.ActiveModels, ModelRef],
        };
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}
