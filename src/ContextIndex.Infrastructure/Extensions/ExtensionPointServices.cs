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
        services.AddSingleton<ExecutionProviderHost>();
        services.AddSingleton<BrandingService>();
        services.AddSingleton<IndexRunAnalytics>();
        services.AddSingleton<IDomainEventHandler<IndexRunCompleted>>(sp => sp.GetRequiredService<IndexRunAnalytics>());
        services.AddSingleton<ProjectCompositionService>();
        services.AddSingleton<IProjectCompositionExpander>(sp => sp.GetRequiredService<ProjectCompositionService>());
        services.AddSingleton<PluginCatalogService>();
        services.AddSingleton<FeatureMapService>();
        services.AddSingleton<SavingsMeter>();
        services.AddSingleton<ISavingsMeter>(sp => sp.GetRequiredService<SavingsMeter>());
        services.AddSingleton<TopBarIndicatorService>();
        services.AddSingleton<ContextIndex.Core.Extensions.ITopBarIndicators>(sp => sp.GetRequiredService<TopBarIndicatorService>());
        services.AddHttpClient(PluginCatalogService.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHostedService<ExtensionHooksService>();
        if (host == ContextIndexHostKind.Web)
        {
            services.AddHostedService<VectorSpaceBuildService>();
            services.AddHostedService<SavingsMeterService>();
            services.AddHostedService<ExtensionUsageSnapshotService>();
        }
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
    public Task StartAsync(CancellationToken cancellationToken)
    {
        OnnxExecutionProviderHook.Configure = executionProviders.ConfigureEmbeddingSession;
        ChatNativeBackendHook.Selector = executionProviders.SelectChatBackend;
        EmailLayout.Branding = () => branding.Current is { IsCustom: true } brand
            ? new EmailBrandOverride(brand.EmailSenderName ?? brand.ProductName, brand.EmailLogoPng, brand.EmailAccent)
            : null;
        host.SelectionChanged += OnSelectionChanged;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        host.SelectionChanged -= OnSelectionChanged;
        // Only clear the hooks this host set (tests run several hosts in one process).
        if (OnnxExecutionProviderHook.Configure?.Target == executionProviders) OnnxExecutionProviderHook.Configure = null;
        if (ChatNativeBackendHook.Selector?.Target == executionProviders) ChatNativeBackendHook.Selector = null;
        return Task.CompletedTask;
    }

    private void OnSelectionChanged(string point, string? projectId)
    {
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
