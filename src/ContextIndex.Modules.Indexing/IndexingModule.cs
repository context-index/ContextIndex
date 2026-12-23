// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Core.Events;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Indexing.Linking;
using ContextIndex.Modules.Indexing.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.Indexing;

public static class IndexingModule
{
    /// <summary>
    /// Registers the indexing engine. <paramref name="enableBackgroundService"/> starts the queue worker, scheduler and watchers
    /// (web host); command-line tools run the pipeline in-process without scheduling.
    /// </summary>
    public static IServiceCollection AddIndexingModule(this IServiceCollection services, Action<IndexingOptions>? configure = null, bool enableBackgroundService = true)
    {
        // Legacy code pages (windows-1256, shift_jis ...) for the whole process: web pages and plugins look encodings up by name. The engine's
        // text decoder does not register them for its host.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var options = new IndexingOptions();
        configure?.Invoke(options);
        options.EnableBackgroundScheduling &= enableBackgroundService;
        services.TryAddSingleton(options);
        services.TryAddSingleton<AnalyzerRegistry>();
        services.TryAddSingleton<IIndexProgressTracker, IndexProgressTracker>();
        services.TryAddScoped<KnowledgeLinker>();
        services.TryAddScoped<EmbeddingIndexer>();
        // The built-in embedding executor (any provider); providers with device sessions add factories with a higher priority.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ContextIndex.Core.Indexing.IEmbeddingExecutorFactory, Engine.ProviderEmbeddingExecutorFactory>());
        services.TryAddSingleton<Engine.IIndexingEngineSource, Engine.EmptyIndexingEngineSource>();
        services.TryAddScoped<EmbeddingModelUsageService>();
        services.AddSingleton<IDomainEventHandler<ModelInstalled>, ModelInstalledHandler>();
        services.TryAddScoped<IndexingPipeline>();
        services.TryAddScoped<IndexStatusService>();
        services.TryAddScoped<SourcePolicyService>();
        services.TryAddSingleton<IndexingCoordinator>();
        services.TryAddSingleton<IIndexingCoordinator>(sp => sp.GetRequiredService<IndexingCoordinator>());
        services.AddSingleton<IDomainEventHandler<ProjectChanged>>(sp => sp.GetRequiredService<IndexingCoordinator>());
        services.AddSingleton<IDomainEventHandler<SettingsChanged>>(sp => sp.GetRequiredService<IndexingCoordinator>());
        services.AddSingleton<Projects.IProjectDeletionParticipant>(sp => sp.GetRequiredService<IndexingCoordinator>());
        services.AddScoped<Projects.IProjectDeletionParticipant, IndexingProjectData>();
        if (enableBackgroundService)
            services.AddHostedService(sp => sp.GetRequiredService<IndexingCoordinator>());
        return services;
    }
}
