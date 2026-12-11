// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace ContextIndex.IntegrationTests.Embeddings.HuggingFace;

/// <summary>A web host whose Hugging Face connections go to <see cref="FakeEmbeddingHub"/>.</summary>
public sealed class HfEmbeddingFactory : WebTestFactory
{
    public FakeEmbeddingHub Hub { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        base.ConfigureTestServices(services);
        services.AddHttpClient(HuggingFaceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Hub);
        services.Configure<HttpClientFactoryOptions>(HuggingFaceClient.HttpClientName, o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = Hub));
    }

    public HfEmbeddingDownloadService Downloads => Services.GetRequiredService<HfEmbeddingDownloadService>();

    public static string ModelId(string file) =>
        HfEmbeddingModels.ModelId(FakeEmbeddingHub.Repository, file, FakeEmbeddingHub.Commit, HfEmbeddingNames.Precision(file).Precision);

    public async Task<HfEmbeddingDownloadProgress> WaitAsync(string id, params string[] states)
    {
        for (var i = 0; i < 800; i++)
        {
            if (Downloads.Get(id) is { } progress && states.Contains(progress.State)) return progress;
            await Task.Delay(25);
        }
        throw new TimeoutException($"{id}: {Downloads.Get(id)?.State} {Downloads.Get(id)?.Error}");
    }

    internal static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
}
