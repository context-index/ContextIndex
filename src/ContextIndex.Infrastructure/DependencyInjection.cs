using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Connectors;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Events;
using ContextIndex.Infrastructure.Git;
using ContextIndex.Infrastructure.Maintenance;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Settings;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.Infrastructure;

public enum ContextIndexHostKind
{
    /// <summary>Web host: UI, API, remote MCP, background indexing.</summary>
    Web,
    /// <summary>Command-line tool: in-process indexing, administration.</summary>
    Cli,
    /// <summary>Local stdio MCP server: read-only retrieval.</summary>
    McpStdio,
}

/// <summary>Information about the composed system, for hosts (startup logs, admin UI).</summary>
public sealed record ContextIndexComposition(ContextIndexOptions Options, DataPaths Paths, EffectiveDatabase Database, PluginLoader Plugins,
    IReadOnlyList<IDatabaseProviderModule> Providers);

public static class DependencyInjection
{
    public static ContextIndexComposition AddContextIndex(
        this IServiceCollection services,
        IConfiguration configuration,
        IReadOnlyList<IDatabaseProviderModule> providers,
        ContextIndexHostKind host,
        ILogger? startupLogger = null)
    {
        var section = configuration.GetSection(ContextIndexOptions.SectionName);
        var options = section.Get<ContextIndexOptions>() ?? new ContextIndexOptions();
        var providerConfigured = section.GetSection("Database:Provider").Value is not null;
        var paths = new DataPaths(options.DataDirectory);
        var database = DatabaseBootstrap.Resolve(options, providerConfigured, paths, providers);
        var module = DatabaseBootstrap.Module(providers, database.Provider);
        var plugins = new PluginLoader(options.Plugins, paths.PluginsDirectory, startupLogger ?? NullLogger.Instance).Load();

        services.AddSingleton(options);
        services.AddSingleton(options.Plugins);
        services.AddSingleton(paths);
        services.AddSingleton<IDataPaths>(paths);
        services.AddSingleton(database);
        services.AddSingleton(plugins);
        services.AddSingleton<IPluginOriginProvider>(plugins);
        services.AddSingleton(providers);

        // Persistence
        services.AddDbContext<ContextIndexDbContext>(builder =>
        {
            module.ConfigureDbContext(builder, database.ConnectionString);
            builder.UseOpenIddict();
            builder.ReplaceService<IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        });
        services.AddScoped<IProjectsDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        services.AddScoped<IIndexingDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        services.AddScoped<IIdentityDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        services.AddScoped<IReportsDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        module.AddKnowledgeStore(services, database.ConnectionString);
        services.AddSingleton<DatabaseInitializer>();

        // Shared services
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddScoped<IEmbeddingProfileStore, EmbeddingProfileStore>();
        services.AddSingleton<DomainEventPublisher>();
        services.AddSingleton<IDomainEventPublisher>(sp => sp.GetRequiredService<DomainEventPublisher>());
        // Embedding endpoints are loopback-only unless explicitly allowed per profile: never follow redirects (a redirect
        // could leave the validated host).
        services.AddHttpClient("embeddings", c => c.Timeout = TimeSpan.FromMinutes(2))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHttpClient("models", c => c.Timeout = TimeSpan.FromMinutes(60));

        // Git and source connectors (built-in + approved plugins)
        services.AddSingleton<GitClient>();
        services.AddSingleton<GitRepositoryProbe>();
        services.AddSingleton<GitWorkingTreeStatus>();
        services.AddSingleton<IGitInspector, GitInspector>();
        services.AddSingleton<ISourceConnector, GitWorkingTreeConnector>();
        services.AddSingleton<ISourceConnector, GitRefConnector>();
        services.AddSingleton<ISourceConnector, FileSystemConnector>();
        foreach (var connector in plugins.SourceConnectors) services.AddSingleton(connector);

        // Embeddings
        services.AddSingleton<IEmbeddingProviderFactory, OnnxEmbeddingProviderFactory>();
        services.AddSingleton<IEmbeddingProviderFactory, OllamaEmbeddingProviderFactory>();
        services.AddSingleton<IEmbeddingProviderFactory, OpenAiCompatibleEmbeddingProviderFactory>();
        foreach (var factory in plugins.EmbeddingProviderFactories) services.AddSingleton(factory);
        services.AddSingleton<EmbeddingService>();
        services.AddSingleton<IEmbeddingService>(sp => sp.GetRequiredService<EmbeddingService>());
        services.AddSingleton<ModelDownloadService>();

        // Plugin analyzers (built-in analyzers are registered by the host through AddBuiltInAnalyzers()).
        foreach (var analyzer in plugins.ContentAnalyzers) services.AddSingleton(analyzer);
        foreach (var analyzer in plugins.CorpusAnalyzers) services.AddSingleton(analyzer);
        foreach (var parser in plugins.DiagramParsers) services.AddSingleton(parser);
        foreach (var analyzer in plugins.FragmentAnalyzers) services.AddSingleton(analyzer);

        // Modules
        services.AddSingleton(new SourcePathPolicy(new SourcePathPolicyOptions
        {
            DeploymentMode = options.DeploymentMode,
            AllowedSourceRoots = options.AllowedSourceRoots,
            DeniedPaths = [paths.DataDirectory],
            AllowedRemoteHosts = options.Git.AllowedRemoteHosts,
        }));
        services.AddSingleton(options.Git);
        services.TryAddScoped<ProjectService>();
        services.AddIndexingModule(o =>
        {
            o.MaxConcurrentRuns = database.Provider == DatabaseProvider.PostgreSql ? 2 : 1;
        }, enableBackgroundService: host == ContextIndexHostKind.Web);
        services.AddKnowledgeModule();
        services.AddIdentityModule();
        services.AddReportsModule();
        services.AddSingleton<UsageRecorder>();
        services.AddSingleton<IUsageRecorder>(sp => sp.GetRequiredService<UsageRecorder>());
        services.AddHostedService<UsageFlushService>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<MaintenanceService>();
        services.TryAddScoped<IAuditLog, AuditLog>();
        return new ContextIndexComposition(options, paths, database, plugins, providers);
    }
}
