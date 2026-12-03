// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Events;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>Registers the host side of the generic extension points (plugin API 1.3).</summary>
public static class ExtensionPointServices
{
    public static IServiceCollection AddContextIndexExtensionPoints(this IServiceCollection services, ContextIndexHostKind host)
    {
        services.AddSingleton<ExtensionStateStore>();
        services.AddSingleton<ExtensionUsageMeter>();
        services.AddSingleton<ExtensionPointHost>();
        services.AddSingleton<IExtensionPointResolver>(sp => sp.GetRequiredService<ExtensionPointHost>());
        services.AddSingleton<EmbeddingCacheGate>();
        services.AddSingleton<VectorSpaceService>();
        services.AddSingleton<IVectorExport>(sp => sp.GetRequiredService<Storage.KnowledgeStoreRouter>());
        services.AddSingleton<VectorSearchDispatcher>();
        services.AddSingleton<IVectorSearchDispatcher>(sp => sp.GetRequiredService<VectorSearchDispatcher>());
        services.AddSingleton<IDomainEventHandler<IndexRunCompleted>>(sp => sp.GetRequiredService<VectorSearchDispatcher>());
        services.AddSingleton<SearchRerankDispatcher>();
        services.AddSingleton<ISearchRerankDispatcher>(sp => sp.GetRequiredService<SearchRerankDispatcher>());
        services.AddSingleton<ExecutionProviderHost>();
        services.AddSingleton<BrandingService>();
        services.AddSingleton<IndexRunAnalytics>();
        services.AddSingleton<IDomainEventHandler<IndexRunCompleted>>(sp => sp.GetRequiredService<IndexRunAnalytics>());
        services.AddSingleton<ProjectCompositionService>();
        services.AddSingleton<IProjectCompositionExpander>(sp => sp.GetRequiredService<ProjectCompositionService>());
        services.AddSingleton<PluginCatalogService>();
        services.AddSingleton<AccelerationPackSuggestionUsage>();
        services.AddScoped<IAccelerationPackSuggestions, AccelerationPackSuggestionService>();
        services.AddSingleton<PluginCatalogImages>();
        services.AddSingleton<PluginStoreFavoritesService>();
        services.AddSingleton<FreePluginTermsStore>();
        services.AddSingleton<FeatureMapService>();
        services.AddSingleton<TokenAnalytics.TokenAnalyticsRecorder>();
        services.AddSingleton<TokenAnalytics.TokenAnalyticsService>();
        services.AddSingleton<SavingsMeter>();
        services.AddSingleton<ISavingsMeter>(sp => sp.GetRequiredService<SavingsMeter>());
        services.AddSingleton<TopBarIndicatorService>();
        services.AddSingleton<ContextIndex.Core.Extensions.ITopBarIndicators>(sp => sp.GetRequiredService<TopBarIndicatorService>());
        services.AddSingleton<UiContributionService>();
        services.AddSingleton<ContextIndex.Core.Extensions.IUiContributions>(sp => sp.GetRequiredService<UiContributionService>());
        services.AddSingleton<PluginNotificationTypeService>();
        services.AddSingleton<ContextIndex.Modules.Notifications.IPluginNotificationTypeSource>(sp => sp.GetRequiredService<PluginNotificationTypeService>());
        services.AddHttpClient(PluginCatalogService.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        // Plugin packages from the catalog (release assets redirect to their storage; the package's SHA-256 from the signed catalog is verified).
        services.AddHttpClient(PluginCatalogService.DownloadClientName, c => c.Timeout = TimeSpan.FromMinutes(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 5 });
        services.AddHostedService<ExtensionHooksService>();
        if (host == ContextIndexHostKind.Web)
        {
            services.AddHostedService<VectorSpaceBuildService>();
            services.AddSingleton<VectorSearchStartupService>();
            services.AddHostedService(sp => sp.GetRequiredService<VectorSearchStartupService>());
            services.AddHostedService<SavingsMeterService>();
            services.AddHostedService<ExtensionUsageSnapshotService>();
            services.AddHostedService<PluginNotificationTypeWatcher>();
        }
        // The token analytics records are written by every host that measures calls (the web host and the local stdio MCP server); only the
        // web host rolls them up and applies the retention.
        if (host is ContextIndexHostKind.Web or ContextIndexHostKind.McpStdio)
            services.AddHostedService(sp => new TokenAnalytics.TokenAnalyticsWriterService(sp.GetRequiredService<TokenAnalytics.TokenAnalyticsRecorder>(),
                sp.GetRequiredService<TokenAnalytics.TokenAnalyticsService>(), sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<TokenAnalytics.TokenAnalyticsWriterService>>(), maintain: host == ContextIndexHostKind.Web));
        return services;
    }
}

/// <summary>
/// Connects the extension points to the process-wide hooks of components that are created without the container (the ONNX sessions of
/// embedding models, the native llama.cpp setup, the e-mail layout) and refreshes vector search backends when their selection changes.
/// </summary>
public sealed class ExtensionHooksService(ExecutionProviderHost executionProviders, BrandingService branding, ExtensionPointHost host,
    VectorSearchDispatcher vectorSearch, IServiceProvider services) : IHostedService
{
    private Func<EmailBrandOverride?>? emailBranding;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        OnnxExecutionProviderHook.Configure = executionProviders.ConfigureEmbeddingSession;
        OnnxExecutionProviderHook.Failed = executionProviders.ReportSessionFailure;
        PluginHostPlatformProvider.Use(services);
        ChatNativeBackendHook.Selector = executionProviders.SelectChatBackend;
        ChatNativeBackendHook.DeviceProbe = executionProviders.ChatDevices;
        ChatNativeBackendHook.Failed = executionProviders.ReportChatBackendFailure;
        EmailLayout.Branding = emailBranding = () => branding.Current is { IsCustom: true } brand
            ? new EmailBrandOverride(brand.EmailSenderName ?? brand.ProductName, brand.EmailLogoPng, brand.EmailAccent)
            : null;
        host.SelectionChanged += OnSelectionChanged;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        host.SelectionChanged -= OnSelectionChanged;
        // Only clear the hooks this host set (tests run several hosts in one process). A hook left set would keep the stopped host's
        // services reachable for the rest of the process.
        if (OnnxExecutionProviderHook.Configure?.Target == executionProviders) OnnxExecutionProviderHook.Configure = null;
        if (OnnxExecutionProviderHook.Failed?.Target == executionProviders) OnnxExecutionProviderHook.Failed = null;
        if (ChatNativeBackendHook.DeviceProbe?.Target == executionProviders) ChatNativeBackendHook.DeviceProbe = null;
        if (ChatNativeBackendHook.Selector?.Target == executionProviders) ChatNativeBackendHook.Selector = null;
        if (ChatNativeBackendHook.Failed?.Target == executionProviders) ChatNativeBackendHook.Failed = null;
        PluginHostPlatformProvider.Release(services);
        if (emailBranding is not null && ReferenceEquals(EmailLayout.Branding, emailBranding)) EmailLayout.Branding = null;
        return Task.CompletedTask;
    }

    private void OnSelectionChanged(string point, string? projectId)
    {
        if (point == PluginExtensionPoints.ExecutionProviders)
        {
            // Another set of acceleration packs: their GPUs (on Linux the only GPUs embedding models can use) are detected again.
            _ = executionProviders.InvalidateAsync();
            return;
        }
        if (point != PluginExtensionPoints.VectorSearch) return;
        if (projectId is not null)
        {
            vectorSearch.Prepare(projectId);
            return;
        }
        _ = Task.Run(async () =>
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Persistence.ContextIndexDbContext>();
            foreach (var id in Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.Projects).Where(p => p.Enabled).Select(p => p.Id).ToList())
                vectorSearch.Prepare(id);
        });
    }
}
