// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Model management around the catalog: license acceptance before downloading, deleting installed models, embedding progress
/// per profile and the automatic indexing runs after a model download.
/// </summary>
public sealed class EmbeddingModelManagementTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ModelDownloadService Downloads(TestEnvironment env) => new(
        env.Services.GetRequiredService<IHttpClientFactory>(), env.Services.GetRequiredService<IDataPaths>(),
        env.Services.GetRequiredService<IEmbeddingService>(), new ContextIndexOptions { Models = new ModelOptions { DownloadBaseUrl = "http://127.0.0.1:9" } },
        NullLogger<ModelDownloadService>.Instance);

    [Fact]
    public async Task Models_with_license_terms_are_not_downloaded_without_acceptance()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var downloads = Downloads(env);
        var gemma = ModelCatalog.Find(ModelCatalog.EmbeddingGemmaId)!;
        var error = Assert.Throws<ModelLicenseNotAcceptedException>(() => downloads.StartDownload(gemma.Id));
        Assert.Contains("Gemma Terms of Use", error.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ModelLicenseNotAcceptedException>(() => downloads.DownloadAsync(gemma, Ct));
        Assert.False(downloads.GetState(gemma.Id).Downloading);
        // Apache/MIT models need no acceptance (the download itself fails: the mirror is unreachable).
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => downloads.DownloadAsync(ModelCatalog.Find(ModelCatalog.Qwen3EmbeddingId)!, Ct));
    }

    private sealed class CapturedNotifications : ContextIndex.Core.Notifications.INotificationPublisher
    {
        public List<ContextIndex.Core.Notifications.NotificationEvent> Events { get; } = [];

        public Task PublishAsync(ContextIndex.Core.Notifications.NotificationEvent notification, CancellationToken cancellationToken = default)
        {
            lock (Events) Events.Add(notification);
            return Task.CompletedTask;
        }
    }

    /// <summary>Regression: the notification of a failed embedding model download linked to the chat models (/admin/ai-models).</summary>
    [Fact]
    public async Task A_failed_download_notifies_with_a_link_to_the_embedding_models()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var capture = new CapturedNotifications();
        var downloads = new ModelDownloadService(
            env.Services.GetRequiredService<IHttpClientFactory>(), env.Services.GetRequiredService<IDataPaths>(),
            env.Services.GetRequiredService<IEmbeddingService>(), new ContextIndexOptions { Models = new ModelOptions { DownloadBaseUrl = "http://127.0.0.1:9" } },
            NullLogger<ModelDownloadService>.Instance, notifications: new ContextIndex.Core.Notifications.AiModelNotifications(capture));
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => downloads.DownloadAsync(ModelCatalog.Find(ModelCatalog.Qwen3EmbeddingId)!, Ct));
        var failed = Assert.Single(capture.Events);
        Assert.Equal(ContextIndex.Core.Notifications.NotificationEventTypes.AiModelDownloadFailed, failed.Type);
        Assert.Equal("/admin/models", failed.Link);
    }

    [Fact]
    public async Task Installed_models_can_be_deleted()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var downloads = Downloads(env);
        var model = ModelCatalog.Find(ModelCatalog.ArcticEmbedId)!;
        var directory = Path.Combine(env.Services.GetRequiredService<IDataPaths>().ModelsDirectory, ModelCatalog.SafeDirectoryName(model.Id));
        Directory.CreateDirectory(directory);
        foreach (var file in model.Files) await File.WriteAllTextAsync(Path.Combine(directory, file.LocalName), "x", Ct);
        Assert.True(downloads.GetState(model.Id).Installed);
        Assert.True(downloads.Delete(model.Id));
        Assert.False(Directory.Exists(directory));
        Assert.False(downloads.GetState(model.Id).Installed);
        Assert.False(downloads.Delete(model.Id));
        Assert.Throws<ArgumentException>(() => downloads.Delete("no-such-model"));
    }

    /// <summary>Two projects on the default ONNX profile (model not installed: every chunk is pending), one in manual mode.</summary>
    private static async Task<TestEnvironment> ProjectsWithPendingEmbeddingsAsync()
    {
        var env = await TestEnvironment.CreateAsync(fakeEmbeddings: false);
        await env.CreateProjectAsync("auto", ("src", env.CopyExamples("shop-system"), SourceKind.Code));
        await env.CreateProjectAsync("manual", ("docs", env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IProjectsDb>();
            (await db.Projects.SingleAsync(p => p.Id == "auto")).IndexingMode = IndexingMode.Interval;
            return await db.SaveChangesAsync();
        });
        foreach (var project in new[] { "auto", "manual" })
        {
            var run = await env.IndexAsync(project);
            Assert.Equal(IndexRunStatus.Succeeded, run.Status);
            Assert.True(run.EmbeddingsPending > 0);
        }
        return env;
    }

    [Fact]
    public async Task Usage_reports_projects_chunks_and_pending_embeddings_per_profile()
    {
        await using var env = await ProjectsWithPendingEmbeddingsAsync();
        await env.WithScopeAsync(async sp =>
        {
            var usage = sp.GetRequiredService<EmbeddingModelUsageService>();
            var all = await usage.GetUsageAsync(Ct);
            var defaults = Assert.Single(all);
            Assert.True(defaults.Profile.IsDefault);
            Assert.Equal(["auto", "manual"], defaults.ProjectIds.Order(StringComparer.Ordinal));
            Assert.True(defaults.Chunks > 0);
            Assert.Equal(defaults.Chunks, defaults.Pending);
            Assert.Equal(0, defaults.Embedded);

            // Preview of a new profile: no project selects it unless it becomes the default.
            var candidate = ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.EmbeddingGemmaId)!, "embeddinggemma-300m", "Gemma");
            Assert.Empty((await usage.PreviewAsync(candidate, asDefault: false, Ct)).ProjectIds);
            var asDefault = await usage.PreviewAsync(candidate, asDefault: true, Ct);
            Assert.Equal(2, asDefault.ProjectIds.Count);
            Assert.Equal(defaults.Chunks, asDefault.Pending);
            Assert.Single(await usage.UsageOfModelAsync("onnx", ModelCatalog.DefaultModelId, Ct));
            Assert.Empty(await usage.UsageOfModelAsync("onnx", ModelCatalog.Qwen3EmbeddingId, Ct));
            return 0;
        });
    }

    [Fact]
    public async Task A_model_download_queues_indexing_runs_for_projects_with_pending_embeddings()
    {
        await using var env = await ProjectsWithPendingEmbeddingsAsync();
        var handler = new ModelInstalledHandler(env.Services.GetRequiredService<IServiceScopeFactory>(), new IndexingOptions { EnableBackgroundScheduling = true },
            NullLogger<ModelInstalledHandler>.Instance);

        // Another model: nothing to do.
        await handler.HandleAsync(new ModelInstalled(ModelCatalog.Qwen3EmbeddingId), Ct);
        Assert.Empty(await QueuedAsync(env));

        // The default model: the project in interval mode is queued, the manual one is left alone.
        await handler.HandleAsync(new ModelInstalled(ModelCatalog.DefaultModelId), Ct);
        var queued = await QueuedAsync(env);
        var run = Assert.Single(queued);
        Assert.Equal(("auto", "model-download"), (run.ProjectId, run.RequestedBy));
    }

    [Fact]
    public async Task Automatic_indexing_after_downloads_can_be_disabled()
    {
        await using var env = await ProjectsWithPendingEmbeddingsAsync();
        await env.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<ISettingsStore>();
            var settings = (await store.GetAsync(Ct)).Clone();
            Assert.True(settings.AutoIndexAfterModelDownload);
            settings.AutoIndexAfterModelDownload = false;
            await store.SaveAsync(settings, "test", Ct);
            return 0;
        });
        var handler = new ModelInstalledHandler(env.Services.GetRequiredService<IServiceScopeFactory>(), new IndexingOptions { EnableBackgroundScheduling = true },
            NullLogger<ModelInstalledHandler>.Instance);
        await handler.HandleAsync(new ModelInstalled(ModelCatalog.DefaultModelId), Ct);
        Assert.Empty(await QueuedAsync(env));

        // Hosts without the indexing queue (command-line tool) never queue runs.
        var cli = new ModelInstalledHandler(env.Services.GetRequiredService<IServiceScopeFactory>(), new IndexingOptions { EnableBackgroundScheduling = false },
            NullLogger<ModelInstalledHandler>.Instance);
        await cli.HandleAsync(new ModelInstalled(ModelCatalog.DefaultModelId), Ct);
        Assert.Empty(await QueuedAsync(env));
    }

    private static Task<List<IndexRun>> QueuedAsync(TestEnvironment env) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().Where(r => r.Status == IndexRunStatus.Queued).ToListAsync(Ct));
}
