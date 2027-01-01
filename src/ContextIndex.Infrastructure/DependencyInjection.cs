// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Connectors;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Events;
using ContextIndex.Infrastructure.Git;
using ContextIndex.Infrastructure.Maintenance;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Settings;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Infrastructure.Monitoring;
using ContextIndex.Infrastructure.Notifications;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ContextIndex.Infrastructure.Extensions;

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
public sealed record ContextIndexComposition(ContextIndexOptions Options, DataPaths Paths, EffectiveDatabase Database, PluginRuntime Plugins,
    IReadOnlyList<IDatabaseProviderModule> Providers);

public static class DependencyInjection
{
    public static ContextIndexComposition AddContextIndex(
        this IServiceCollection services,
        IConfiguration configuration,
        IReadOnlyList<IDatabaseProviderModule> providers,
        ContextIndexHostKind host,
        ILogger? startupLogger = null, string? environmentName = null)
    {
        var section = configuration.GetSection(ContextIndexOptions.SectionName);
        var options = section.Get<ContextIndexOptions>() ?? new ContextIndexOptions();
        var developmentHost = string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase) && Core.Versioning.ProductInfo.Current.IsDevelopmentBuild;
        var target = configuration["DevelopmentCloud"];
        if (target is null && developmentHost && Uri.TryCreate(options.Commerce.CloudUrl, UriKind.Absolute, out var cloudUrl) &&
            cloudUrl.IdnHost == "account.contextindex.ch")
            target = "off";
        if (target is not null)
        {
            if (!developmentHost)
                throw new InvalidOperationException("DevelopmentCloud requires a development host and a development build.");
            Cloud.DevelopmentCloud.Apply(options.Commerce, configuration, target);
        }
        var providerConfigured = section.GetSection("Database:Provider").Value is not null;
        var paths = new DataPaths(options.DataDirectory);
        var database = DatabaseBootstrap.Resolve(options, providerConfigured, paths, providers);
        var module = DatabaseBootstrap.Module(providers, database.Provider);
        // Approved plugins are loaded before services are registered: source connectors and embedding providers of plugins
        // become services. Analyzer plugins can also be (de)activated later at runtime (Administration → Plugins).
        var plugins = new PluginRuntime(options.Plugins, options.Plugins.ResolveDirectory(paths), Path.Combine(paths.DataDirectory, "plugin-native"),
            startupLogger ?? NullLogger.Instance, string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase))
        {
            // Free plugins need their free licence while the ContextIndex Cloud is on (owner decision 2026-12-03).
            FreeLicensesEnforced = options.Commerce.Enabled,
        };
        plugins.LoadAtStartup(() => PluginApprovalBootstrap.ReadApprovals(module, database, paths, startupLogger ?? NullLogger.Instance),
            () => PluginApprovalBootstrap.ReadPermissionGrants(module, database, paths, startupLogger ?? NullLogger.Instance),
            () => PluginApprovalBootstrap.BlockedTestPackages(module, database, paths, startupLogger ?? NullLogger.Instance, options.Commerce),
            () => PluginApprovalBootstrap.ReadReleaseRecords(module, database, paths, startupLogger ?? NullLogger.Instance, options.Plugins));

        services.AddSingleton(plugins.Build);
        services.AddSingleton(options);
        services.AddSingleton(options.Plugins);
        services.AddSingleton(paths);
        services.AddSingleton<IDataPaths>(paths);
        services.AddSingleton(database);
        // Plugins reach the host's database and Data Protection through IPluginHost once the container exists.
        services.AddSingleton(sp => plugins.UseLogger(sp.GetRequiredService<ILoggerFactory>().CreateLogger<PluginRuntime>()).AttachServices(sp));
        services.AddSingleton<IPluginAnalyzerSource>(sp => sp.GetRequiredService<PluginRuntime>());
        // Placement strategies of model-placement plugins for the chat model runtime (with the plugins' license context).
        services.AddSingleton<ContextIndex.Modules.Chat.Runtime.IModelPlacementStrategySource, PluginPlacementStrategySource>();
        // Embedding schedulers and progress observers of indexing-engine plugins (parallel indexing; licence-gated per call).
        services.AddSingleton<ContextIndex.Modules.Indexing.Engine.IIndexingEngineSource, PluginIndexingEngineSource>();
        services.AddSingleton<InstanceIdentity>();
        services.AddScoped<PluginTrustStore>();
        services.AddScoped<PluginLicenseService>();
        services.AddSingleton<InstallationKey>();
        services.AddScoped<LocalLicenseAccountProvider>();
        services.AddScoped<ILicenseAccountProvider, Cloud.CloudLicenseAccountProvider>();
        services.AddSingleton<ILicenseMachine, LocalLicenseMachine>();
        services.AddSingleton<LicenseServiceClient>();
        // The license service client sets its own time limit per attempt; HTTPS redirects are not followed (contract: LicenseServiceProtocol).
        HttpMessageHandler CloudHandler()
        {
            if (target != "local") return new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
            if (configuration.GetValue<int?>("DevelopmentCloudRelayPort") is int port)
            {
                if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
                return new Cloud.LocalCloudRelayHandler(port, new HttpClientHandler { AllowAutoRedirect = false });
            }
            using var cert = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(
                File.ReadAllText(Path.Combine(Cloud.DevelopmentCloud.KeyDirectory, "cloud-local", "localhost-cert.pem")));
            var pin = cert.RawData;
            return new HttpClientHandler
            {
                AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (request, peer, _, errors) =>
                    request.RequestUri?.GetLeftPart(UriPartial.Authority) == Cloud.DevelopmentCloud.LocalUrl
                        ? peer is not null && peer.RawData.AsSpan().SequenceEqual(pin) &&
                            DateTime.UtcNow >= peer.NotBefore.ToUniversalTime() && DateTime.UtcNow <= peer.NotAfter.ToUniversalTime()
                        : errors == System.Net.Security.SslPolicyErrors.None,
            };
        }
        services.AddHttpClient(LicenseServiceClient.HttpClientName, c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(CloudHandler);
        // The ContextIndex Cloud client (release switch ContextIndex:Commerce:Enabled): linking, signed catalog, free licences,
        // trials, automatic licence install and renewal. The first contact after being offline sends the pending usage statistics (if enabled).
        services.AddSingleton<Cloud.CloudStateStore>();
        services.AddSingleton(sp =>
        {
            var connectivity = new Cloud.CloudConnectivity(sp.GetService<TimeProvider>());
            connectivity.Reconnected += reason =>
            {
                sp.GetService<ContextIndex.Core.Usage.FeatureUsageCounters>()?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "commerce.reconnected");
                if (sp.GetService<UsageStatistics.UsageStatisticsService>() is { } statistics)
                    _ = Task.Run(() => statistics.SendOnReconnectAsync("ContextIndex Cloud reachable again " + reason, CancellationToken.None));
            };
            return connectivity;
        });
        services.AddSingleton<Cloud.CloudClient>();
        services.AddHttpClient(Cloud.CloudClient.HttpClientName, c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(CloudHandler);
        services.AddScoped<Cloud.CloudService>();
        services.AddScoped<Cloud.ICloudOverviewReader>(sp => sp.GetRequiredService<Cloud.CloudService>());
        services.AddScoped<Cloud.ICloudFreeLicenseReader>(sp => sp.GetRequiredService<Cloud.CloudService>());
        services.AddScoped<Cloud.ICloudTermsReader>(sp => sp.GetRequiredService<Cloud.CloudService>());
        services.AddScoped<Cloud.ICloudFreeLicenseDeclarations>(sp => sp.GetRequiredService<Cloud.CloudService>());
        services.AddScoped<Plugins.IFreePluginLicenseRequester>(sp => sp.GetRequiredService<Cloud.CloudService>());
        services.AddScoped<Extensions.IPluginFavoritesCloud>(sp => sp.GetRequiredService<Cloud.CloudService>());
        services.AddScoped<Cloud.IPluginOffers, Cloud.CloudPluginOffers>();
        // Part downloads of the cloud's download manager: presigned storage links (HTTPS, no redirects); the manager sets its own time limits.
        services.AddSingleton<Cloud.CloudDownloadManager>();
        services.AddHttpClient(Cloud.CloudDownloadManager.HttpClientName, c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        // Version lockstep of first-party plugins: compatibility verdicts and the matching packages of this exact version from the cloud store
        // (downloaded by the download manager above: one session, HTTP Range parts checked with their SHA-256 and against the signed catalog).
        services.AddSingleton<PluginCompatibility>();
        services.AddScoped<Cloud.CloudPackageDownloads>();
        services.AddScoped<PluginHostVersionService>();
        if (host == ContextIndexHostKind.Web && options.Commerce.Enabled) services.AddHostedService<Cloud.CloudBackgroundService>();
        // The notification type plugin.new (ContextIndex Cloud) is listed in the settings only with the release switch on.
        // The notification types of plugins (extension point notification-types) are listed and delivered while their plugin is usable.
        services.AddSingleton(sp => new ContextIndex.Modules.Notifications.NotificationTypeAvailability(options.Commerce.Enabled)
        {
            Plugins = sp.GetService<ContextIndex.Modules.Notifications.IPluginNotificationTypeSource>(),
        });
        services.AddSingleton<PluginLicenseMonitor>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService(sp => sp.GetRequiredService<PluginLicenseMonitor>());
        // The licence checks of the plugins loaded at startup run once the services exist (plugins that call the extension points: web and stdio MCP).
        if (host is ContextIndexHostKind.Web or ContextIndexHostKind.McpStdio) services.AddHostedService<PluginLicenseStartupChecks>();
        services.AddScoped<PluginPackageInstaller>();
        services.AddScoped<PluginAdministrationService>();
        // The plugin data store (plugin API 1.6): entries per plugin and project, quota, retention cleanup, export and delete.
        services.AddSingleton<Plugins.Data.PluginDataService>();
        services.AddScoped<ContextIndex.Modules.Projects.IProjectDeletionParticipant, Plugins.Data.PluginDataProjectCleanup>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<Plugins.Data.PluginDataRetentionService>();
        services.AddScoped<PluginCredentialService>();
        // Generic extension points of plugin API 1.3: selections, licence gate and the core defaults.
        services.AddContextIndexExtensionPoints(host);
        if (host == ContextIndexHostKind.Web) services.AddHostedService<PluginAuditFlushService>();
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
        // Knowledge storage: the shared knowledge tables of the management database (slot 0) plus one database per project,
        // opened lazily and reached through the router (the only IKnowledgeIndexReader/Writer the modules see).
        module.AddKnowledgeStore(services, database.ConnectionString);
        foreach (var provider in providers) provider.AddProviderServices(services);
        services.AddSingleton<ConnectorSecretProtector>();
        services.AddSingleton<StorageCatalog>();
        services.AddSingleton<IProjectStorageDirectory>(sp => sp.GetRequiredService<StorageCatalog>());
        services.AddSingleton<ProjectDatabaseLocator>();
        services.AddSingleton<KnowledgeStorePool>();
        services.AddSingleton<KeyDigestCache>(_ => new KeyDigestCache());
        services.TryAddSingleton<KnowledgeWriteMeter>();
        // The search index of ContextIndex Engine (off by default). Only the server copies later changes into it.
        services.AddSingleton(sp => new Storage.EngineIndex.EngineIndexes(sp.GetRequiredService<KnowledgeStorePool>(), sp.GetRequiredService<ContextIndexOptions>(),
            sp.GetRequiredService<ILogger<Storage.EngineIndex.EngineIndexes>>(), catchUp: host == ContextIndexHostKind.Web));
        services.AddScoped<Storage.EngineIndex.EngineIndexService>();
        if (host == ContextIndexHostKind.Web)
            services.AddSingleton<ContextIndex.Core.Events.IDomainEventHandler<ContextIndex.Core.Events.IndexRunCompleted>, Storage.EngineIndex.EngineIndexRunHandler>();
        services.AddSingleton<KnowledgeStoreRouter>();
        services.AddSingleton<IKnowledgeIndexWriter>(sp => sp.GetRequiredService<KnowledgeStoreRouter>());
        services.AddSingleton<IKnowledgeIndexReader>(sp => sp.GetRequiredService<KnowledgeStoreRouter>());
        services.AddSingleton<IKnowledgeSchemaInitializer>(sp => sp.GetRequiredService<KnowledgeStoreRouter>());
        services.AddSingleton<IVectorIndexMaintenance>(sp => sp.GetRequiredService<KnowledgeStoreRouter>());
        services.AddScoped<DatabaseConnectorService>();
        services.AddScoped<DatabaseConnectionsService>();
        services.AddScoped<ProjectStorageSettings>();
        services.AddScoped<ProjectStorageProvisioner>();
        services.AddScoped<IProjectStorageProvisioner>(sp => sp.GetRequiredService<ProjectStorageProvisioner>());
        services.AddScoped<StorageJobService>();
        services.AddScoped<ProjectStorageCleanupService>();
        // Project deletions run in the background of the process (never on a request's token); the web host resumes interrupted ones at
        // startup and checks for leftover project databases.
        services.TryAddSingleton<ProjectDeletionQueue>();
        services.TryAddSingleton<IProjectDeletionQueue>(sp => sp.GetRequiredService<ProjectDeletionQueue>());
        if (host == ContextIndexHostKind.Web) services.AddHostedService<StorageSelfCheckService>();
        services.AddScoped<ProjectStorageStatusService>();
        services.AddScoped<ManagementDatabaseService>();
        services.AddScoped<FirstRunDatabaseSetup>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<FirstRunConnectorImport>();
        services.AddSingleton<DatabaseConnectorHealthMonitor>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService(sp => sp.GetRequiredService<DatabaseConnectorHealthMonitor>());
        services.AddSingleton<LargeSqliteProjectMonitor>();
        services.AddSingleton<ContextIndex.Core.Events.IDomainEventHandler<ContextIndex.Core.Events.IndexRunCompleted>>(sp => sp.GetRequiredService<LargeSqliteProjectMonitor>());
        services.AddSingleton<StorageJobRunner>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService(sp => sp.GetRequiredService<StorageJobRunner>());
        services.AddSingleton<InstallationBackupService>();
        services.AddSingleton<SchemaMigrator>();
        services.AddSingleton<DatabaseInitializer>();
        // Knowledge schema upgrades: only the web host (per AutomaticUpgrade) - CLI commands and the stdio MCP server only check versions;
        // "contextindex migrate" passes its own policy.
        var upgrades = options.Database.Migrations.AutomaticUpgrade;
        services.AddSingleton(new KnowledgeSchemaPolicy(
            AllowUpgrade: host == ContextIndexHostKind.Web && upgrades != AutomaticUpgradeMode.Never,
            AllowUpgradeWithoutBackup: host == ContextIndexHostKind.Web && (upgrades == AutomaticUpgradeMode.Always
                // The first start of a version installed from the application, after the administrator confirmed the PostgreSQL backups.
                || upgrades == AutomaticUpgradeMode.Safe && Updates.Install.InAppUpdateBoot.PostgresBackupConfirmed(AppContext.BaseDirectory,
                    Core.Versioning.ProductInfo.Current.Version, OperatingSystem.IsWindows()))));

        // Shared services
        services.AddSingleton<ISettingsStore, SettingsStore>();
        // NPU support of local embedding models: decided from the execution providers of this process's ONNX Runtime (never guessed).
        Resources.EmbeddingNpuSupport.Register();
        services.AddScoped<IEmbeddingProfileStore, EmbeddingProfileStore>();
        services.AddSingleton<DomainEventPublisher>();
        // The command-line tool also signals project and settings changes to a running web host on the same data directory.
        if (host == ContextIndexHostKind.Cli)
            services.AddSingleton<IDomainEventPublisher>(sp => new SignallingDomainEventPublisher(sp.GetRequiredService<DomainEventPublisher>(), paths));
        else services.AddSingleton<IDomainEventPublisher>(sp => sp.GetRequiredService<DomainEventPublisher>());
        if (host == ContextIndexHostKind.Web) services.AddHostedService<ExternalChangeSignalWatcher>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<InfrastructureApiKeyOptionAudit>();
        // Embedding endpoints are loopback-only unless explicitly allowed per profile: never follow redirects (a redirect
        // could leave the validated host).
        services.AddHttpClient("embeddings", c => c.Timeout = TimeSpan.FromMinutes(2))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        // Embedding model downloads: redirects are followed by ModelDownloadService itself (each hop checked against the host allow-list
        // and the public-address rule), never automatically.
        services.AddHttpClient("models", c => c.Timeout = TimeSpan.FromMinutes(60))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(30) });
        // Update check and release downloads: HTTPS, manual redirects, no connections to non-public addresses (OutboundHttp).
        services.AddSingleton(options.Updates);
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(Updates.GitHubReleaseClient.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(60))
            .ConfigurePrimaryHttpMessageHandler(Updates.OutboundHttp.CreateHandler);
        services.AddSingleton<Updates.GitHubReleaseClient>();
        services.AddSingleton<Updates.UpdateService>();
        services.AddSingleton<Updates.UpdateDownloadService>();
        // The server's mirror of the client agent packages (fetched from the release or imported by an administrator).
        services.AddSingleton<ClientAgents.ClientAgentPackageService>();
        // In-app installation of a verified release (Updates/Install): the web host registers IInAppUpdateHost (stop and restart).
        services.AddSingleton<Updates.Install.IUpdateProcessRunner, Updates.Install.UpdateProcessRunner>();
        services.AddSingleton<Updates.Install.IInstallEnvironmentProbe>(sp => new Updates.Install.InstallEnvironmentProbe(sp.GetRequiredService<Updates.UpdateOptions>(),
            sp.GetRequiredService<ContextIndexOptions>(), sp.GetRequiredService<EffectiveDatabase>(), sp.GetRequiredService<Updates.Install.IUpdateProcessRunner>(),
            sp.GetService<Updates.Install.IInAppUpdateHost>()));
        services.AddSingleton<Updates.Install.InAppUpdateService>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<Updates.UpdateCheckBackgroundService>();
        // Anonymous usage statistics: collected from the stored telemetry, sent once a day by the web host to the receiver (HTTPS to public
        // addresses only, no redirects; nothing is sent while no receiver is configured).
        services.AddHttpClient(UsageStatistics.UsageReceiverClient.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(Updates.OutboundHttp.CreateHandler);
        services.AddSingleton<UsageStatistics.UsageReceiverClient>();
        services.AddSingleton<UsageStatistics.UsageStatisticsService>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<UsageStatistics.UsageStatisticsBackgroundService>();
        // Feature usage counts (report schema 2): in memory per process, stored every five minutes by the web host and the stdio MCP server
        // (CLI commands store theirs when they end); kept apart from the OpenTelemetry metrics.
        services.AddSingleton<ContextIndex.Core.Usage.FeatureUsageCounters>();
        services.AddSingleton<Plugins.PluginUsageSharing>();
        services.AddSingleton<UsageStatistics.FeatureUsageStore>();
        // The plugin usage channel (plugin API 1.6): plugins' own meters become feature usage counts (declared names only; a plugin whose
        // "Share this plugin's usage statistics" switch is off counts nothing).
        services.AddSingleton(sp => new Plugins.PluginUsageChannel(sp.GetRequiredService<ContextIndex.Core.Usage.FeatureUsageCounters>(),
            sp.GetService<TimeProvider>(), sp.GetService<Microsoft.Extensions.Logging.ILogger<Plugins.PluginUsageChannel>>(),
            sp.GetRequiredService<Plugins.PluginUsageSharing>()));
        services.AddScoped<Plugins.PluginUsageSharingService>();
        if (host is ContextIndexHostKind.Web or ContextIndexHostKind.McpStdio) services.AddHostedService<UsageStatistics.FeatureUsageFlushService>();
        services.AddSingleton<ContextIndex.Core.Events.IDomainEventHandler<ContextIndex.Core.Events.IndexRunCompleted>, UsageStatistics.FeatureUsageIndexRunCounter>();
        // Which release notes each user has seen (the in-app "What's new"; no network).
        services.AddScoped<ReleaseNotes.IReleaseNotesSeenStore, ReleaseNotes.ReleaseNotesSeenStore>();

        // Git and source connectors (built-in + approved plugins)
        services.AddSingleton<GitClient>();
        services.AddSingleton<GitRepositoryProbe>();
        services.AddSingleton<GitWorkingTreeStatus>();
        services.AddSingleton<IGitInspector, GitInspector>();
        services.AddSingleton<ContextIndex.Infrastructure.Git.IndexedRepositoryStore>();
        services.AddSingleton<ISourceConnector, GitWorkingTreeConnector>();
        services.AddSingleton<ISourceConnector, GitRefConnector>();
        services.AddSingleton<ISourceConnector, FileSystemConnector>();
        foreach (var connector in plugins.StartupSourceConnectors) services.AddSingleton(connector);

        // Embeddings
        services.AddSingleton<EmbeddingHardwareStore>();
        services.TryAddSingleton<IEmbeddingGpuDetector, SystemEmbeddingGpuDetector>();
        services.AddSingleton<EmbeddingHardwareProbe>();
        services.AddSingleton<IEmbeddingDevicePlanner, EmbeddingDevicePlanner>();
        // Vector spaces: the consistency probes, the device of every space, the fallback marks and the placement plugins (embedding-placement).
        services.AddSingleton<EmbeddingVectorSpaceStore>();
        // The identity probes are measured with: this machine (hashed), its operating system and the GPU drivers of the last hardware detection.
        services.TryAddSingleton<IEmbeddingDeviceIdentities>(sp => new SystemEmbeddingDeviceIdentities(() => sp.GetRequiredService<EmbeddingHardwareProbe>().Last));
        services.AddSingleton(sp => new EmbeddingVectorGuard(sp.GetRequiredService<EmbeddingVectorSpaceStore>(), () => sp.GetRequiredService<EmbeddingHardwareStore>().Current,
            sp.GetService<TimeProvider>(), sp.GetRequiredService<IEmbeddingDeviceIdentities>()));
        services.AddSingleton(sp => new EmbeddingVectorMarks(sp.GetRequiredService<IDataPaths>()));
        services.AddSingleton<IEmbeddingPlacementStrategySource, PluginEmbeddingPlacementStrategySource>();
        services.AddSingleton<EmbeddingPlacementHost>();
        services.AddSingleton<EmbeddingVectorSpaceService>();
        if (host is ContextIndexHostKind.Web) services.AddHostedService(sp => sp.GetRequiredService<EmbeddingVectorSpaceService>());
        services.AddScoped<EmbeddingHardwareService>();
        services.AddScoped<IEmbeddingHardwareService>(sp => sp.GetRequiredService<EmbeddingHardwareService>());
        services.TryAddSingleton<IVulkanDriverInstructions>(SystemVulkanDriverInstructions.Instance);
        services.AddScoped<DirectMlRedistributableService>();
        // Embedding device pools (several devices at once for an indexing-engine plugin's device-pool scheduler): the selection and measurements.
        services.AddSingleton<EmbeddingDevicePoolStore>();
        services.AddSingleton<ContextIndex.Modules.Indexing.Engine.IEmbeddingDevicePoolSettings>(sp => sp.GetRequiredService<EmbeddingDevicePoolStore>());
        services.AddScoped<EmbeddingDevicePoolService>();
        // NPU support of local embedding models (Npu/): the execution providers (Windows ML catalog, configured libraries, CoreML's Neural
        // Engine) registered with this process's ONNX Runtime, and the models prepared for the NPU. Web host only: the preparation runs in a
        // worker process started from it, and the NPU evaluator falls back to the built-in providers elsewhere.
        if (host == ContextIndexHostKind.Web) Npu.NpuServices.AddNpuSupport(services, options);
        // The DirectML redistributable (Windows 10): HTTPS to the NuGet feed, registration pages may be compressed, 200 MB package.
        services.AddHttpClient(DirectMlRedistributableService.HttpClientName, c => c.Timeout = TimeSpan.FromMinutes(30))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(30), MaxAutomaticRedirections = 5,
            });
        services.AddSingleton<EmbeddingSpeedRecorder>();
        services.AddScoped<EmbeddingSpeedService>();
        if (host is ContextIndexHostKind.Web or ContextIndexHostKind.Cli) services.AddHostedService<EmbeddingSpeedFlushService>();
        services.AddSingleton<IEmbeddingProviderFactory, OnnxEmbeddingProviderFactory>();
        services.AddSingleton<IEmbeddingProviderFactory, OllamaEmbeddingProviderFactory>();
        services.AddSingleton<IEmbeddingProviderFactory, OpenAiCompatibleEmbeddingProviderFactory>();
        foreach (var factory in plugins.StartupEmbeddingProviderFactories) services.AddSingleton(factory);
        services.TryAddSingleton<EmbeddingActivity>();
        services.AddSingleton<EmbeddingService>();
        // Loaded local models are unloaded after their idle time (ContextIndex:Embeddings:IdleUnloadMinutes or the Hardware tab), and the idle ones
        // on a GPU make room for chat models (ContextIndex:Embeddings:ShareGpuWithChat).
        services.AddSingleton<EmbeddingIdleUnloader>();
        if (host is ContextIndexHostKind.Web or ContextIndexHostKind.McpStdio) services.AddHostedService<EmbeddingIdleUnloadService>();
        services.AddSingleton<ContextIndex.Modules.Chat.Runtime.IGpuMemoryNeighbor, EmbeddingGpuNeighbor>();
        services.AddSingleton<IEmbeddingService>(sp => sp.GetRequiredService<EmbeddingService>());
        services.AddSingleton<ModelDownloadService>();
        // The live model cards (in-memory sources only; one shared snapshot per moment).
        services.TryAddSingleton<LiveUsage.ModelLiveUsageService>();
        // A model whose installation was cut off by the end of the process is put back before anything loads it (also with the previous installer).
        EngineModelInstaller.Recover(paths.ModelsDirectory);
        // Embedding models installed from Hugging Face: their manifests make them resolvable like catalog models (profiles, provider, estimates).
        HfEmbeddingModels.Load(paths.ModelsDirectory);
        services.AddSingleton<HfEmbeddingClient>();
        services.AddSingleton<HfEmbeddingDownloadService>();
        services.AddScoped<ProjectEmbeddingService>();
        services.AddScoped<Portability.ProjectPortabilityService>();
        services.AddScoped<EmbeddingProfileAdministration>();

        // Modules
        VectorCacheSettings.IdleEviction = TimeSpan.FromMinutes(Math.Max(0, options.Storage.VectorCacheIdleMinutes));
        var sourcePathPolicy = new SourcePathPolicy(new SourcePathPolicyOptions
        {
            DeploymentMode = options.DeploymentMode,
            AllowedSourceRoots = options.AllowedSourceRoots,
            DeniedPaths = [paths.DataDirectory],
            ProtectedPaths = ProtectedInstallationPaths(options, database, configuration),
            ProtectedSubtrees = [AppContext.BaseDirectory],
            AllowedRemoteHosts = options.Git.AllowedRemoteHosts,
            HostFolders = options.HostFolders.Where(f => !string.IsNullOrWhiteSpace(f.HostPath) && !string.IsNullOrWhiteSpace(f.ContainerPath))
                .Select(f => new HostFolder(f.HostPath.Trim(), f.ContainerPath.Trim(), f.PollForChanges)).ToList(),
        });
        services.AddSingleton(sourcePathPolicy);
        services.AddSingleton(new SourceFolderBrowser(sourcePathPolicy));
        services.AddSingleton(options.Git);
        services.TryAddSingleton<WorktreeMixingGuard>();
        services.TryAddScoped<ProjectService>();
        services.AddIndexingModule(o =>
        {
            o.EngineDispatcher = options.Embeddings.EngineDispatcher;
            o.EnginePipeline = options.Indexing.EnginePipeline;
            // Watch mode on folders mounted from a Windows host: their changes are found by checking the files (no change notifications).
            if (sourcePathPolicy.Options.HostFolders.Any(f => f.PollForChanges)) o.PollForChanges = sourcePathPolicy.NeedsPolling;
            o.MaxConcurrentRuns = options.Monitoring.Budgets.MaxConcurrentIndexingRuns is > 0 and var configured
                ? Math.Min(configured, 16)
                // Projects have their own databases (SQLite files or PostgreSQL databases), so different projects index in parallel;
                // the shared SQLite tables still serialize their writes in-process.
                : IndexingOptions.DefaultMaxConcurrentRuns;
        }, enableBackgroundService: host == ContextIndexHostKind.Web);
        services.AddKnowledgeModule();
        // Download links of attachments (signed with the data protection key ring; an ephemeral key where the process has none).
        services.AddSingleton<ContextIndex.Modules.Knowledge.Attachments.IAttachmentLinkProtector>(sp =>
            new Attachments.DataProtectionAttachmentLinkProtector(sp.GetService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>()));
        // The web host and the stdio MCP server (started by a coding agent at the beginning of a session) prepare the first search in the
        // background after they started (ContextIndex:Search:WarmUp): read-only, it loads the databases, the model and the vectors.
        if (host is ContextIndexHostKind.Web or ContextIndexHostKind.McpStdio)
        {
            services.AddSingleton<Search.SearchWarmupService>();
            services.AddHostedService(sp => sp.GetRequiredService<Search.SearchWarmupService>());
        }
        services.AddIdentityModule();
        // Authenticator keys and SMS provider secrets are encrypted with the installation's Data Protection key ring (same in every host).
        services.AddSingleton<ContextIndex.Modules.Identity.SignIn.ISignInSecretProtector, Identity.SignInSecretProtector>();
        // The first-run setup token (hash and expiry in the data directory), shared by the web host and the command-line tool.
        services.AddSingleton<ISetupTokenStore>(sp => new Setup.SetupTokenFile(paths, options, sp.GetService<TimeProvider>()));
        services.AddReportsModule();
        services.AddSingleton<UsageRecorder>();
        // Usage events also count the features behind them (searches by mode, explorers, impact analysis, MCP tools) for the usage statistics.
        services.AddSingleton<IUsageRecorder>(sp => new UsageStatistics.FeatureCountingUsageRecorder(sp.GetRequiredService<UsageRecorder>(),
            sp.GetRequiredService<ContextIndex.Core.Usage.FeatureUsageCounters>()));
        services.AddHostedService<UsageFlushService>();
        // Monitoring: request analytics in every host (stdio MCP tool calls included), resource sampling and alerts in the web host.
        var instance = string.IsNullOrWhiteSpace(options.Monitoring.InstanceName) ? Environment.MachineName : options.Monitoring.InstanceName.Trim();
        if (host == ContextIndexHostKind.McpStdio) instance += "/stdio-" + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        services.AddMonitoringModule(options.Monitoring, instance, backgroundServices: host == ContextIndexHostKind.Web);
        services.AddSingleton<IMonitoringHostInfo>(_ => new MonitoringHostInfo(options, paths, database, host, configuration));
        services.AddScoped<IMonitoringDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        // Observability (docs/OBSERVABILITY.md): OpenTelemetry export and the local log store, configured in the dashboard.
        services.AddSingleton(ObservabilityConfigurationReader.Read(configuration, paths));
        services.AddSingleton<ContextIndex.Modules.Monitoring.Observability.IObservabilitySecretProtector, ObservabilitySecretProtector>();
        services.AddSingleton<ContextIndex.Modules.Monitoring.Observability.ObservabilitySettingsStore>();
        services.AddScoped<ContextIndex.Modules.Monitoring.Analytics.IRetentionVolumeSource, ContextIndex.Infrastructure.Monitoring.ChatRetentionVolumeSource>();
        services.AddScoped<ContextIndex.Modules.Monitoring.Diagnostics.IDiagnosticsContributor, ContextIndex.Infrastructure.Monitoring.RuntimeDiagnosticsContributor>();
        // Notifications (docs/NOTIFICATIONS.md): e-mail, Telegram, webhooks and the in-app channel through a durable outbox. Delivered by the web
        // host only; the CLI and the stdio MCP server publish into a no-op publisher.
        services.AddNotificationsModule(options.Notifications, options.PublicBaseUrl, dispatcher: host == ContextIndexHostKind.Web,
            instanceName: string.IsNullOrWhiteSpace(options.Monitoring.InstanceName) ? Environment.MachineName : options.Monitoring.InstanceName.Trim());
        services.AddScoped<INotificationsDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        services.AddSingleton<INotificationSecretProtector, NotificationSecretProtector>();
        services.AddScoped<IInAppNotificationSink, InAppNotificationSink>();
        services.AddSingleton<UpdateNotifications>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<ServiceLifecycleNotifier>();
        // The client agent's content store and sync protocol (per-user content-addressed store; cleaned up by the daily maintenance).
        services.AddClientSyncStore(options.ClientAgents);
        // Git-aware sync: unchanged files of a working copy come from the bare mirror of a company project the owner can read.
        services.AddScoped<IClientGitBase, ClientGitBase>();
        // Client agent (free core feature, off until an administrator enables its policy; offered in Central mode only). The web host tells the
        // administrators once that it exists.
        services.AddClientSyncModule(central: options.DeploymentMode == DeploymentMode.Central, backgroundServices: host == ContextIndexHostKind.Web);
        services.AddScoped<IClientSyncDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        services.AddScoped<IAgentUserDirectory, ClientAgents.ClientAgentUserDirectory>();
        // AI chat (optional; enabled by default, an administrator can switch it off). Nothing here loads a model or a native library: the local GGUF
        // runtime is registered by the web host (ContextIndex.Infrastructure.LlamaCpp) and loads llama.cpp only for the first generation.
        services.AddChatModule(options.Chat);
        services.AddScoped<IChatDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        // Images and files attached to chat questions (extension point chat-attachments): files below the data directory, per conversation.
        services.AddSingleton(sp => new ContextIndex.Modules.Chat.Attachments.ChatAttachmentStore(
            string.IsNullOrWhiteSpace(options.Chat.AttachmentsDirectory)
                ? Path.Combine(sp.GetRequiredService<DataPaths>().DataDirectory, "chat-attachments")
                : Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.Chat.AttachmentsDirectory)),
            sp.GetRequiredService<ILogger<ContextIndex.Modules.Chat.Attachments.ChatAttachmentStore>>()));
        services.AddSingleton<ContextIndex.Modules.Chat.Attachments.IChatAttachmentTextExtractor, Chat.ChatAttachmentTextExtractor>();
        services.AddScoped<ContextIndex.Modules.Chat.Attachments.ChatAttachmentService>();
        services.AddSingleton<ChatSettingsStore>();
        services.AddSingleton<IChatSettingsStore>(sp => sp.GetRequiredService<ChatSettingsStore>());
        services.AddSingleton<IChatSecretStore, ChatSecretStore>();
        services.AddSingleton<ChatModelStore>();
        services.AddSingleton<IChatModelStore>(sp => sp.GetRequiredService<ChatModelStore>());
        // Hugging Face API and downloads: HTTPS, manual redirects, no connections to non-public addresses (OutboundHttp).
        services.AddHttpClient(HuggingFaceClient.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(60))
            .ConfigurePrimaryHttpMessageHandler(Updates.OutboundHttp.CreateHandler);
        // An operator-configured mirror (may be internal); redirects are followed manually and must stay on the mirror host.
        services.AddHttpClient(ChatModelDownloadService.MirrorHttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(15) });
        // Ollama / OpenAI-compatible endpoints: never follow redirects (they could leave the checked host).
        services.AddHttpClient(EndpointChatBackend.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) });
        // Plain HTTP to endpoints on other machines (only after its own consent): every address the host resolves to must be in the private
        // network, the connection is pinned to the checked address (no DNS rebinding), no proxy, no redirects.
        services.AddHttpClient(EndpointChatBackend.PrivateNetworkHttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => ContextIndex.Core.Security.NetworkAddresses.CreatePrivateNetworkHandler(TimeSpan.FromSeconds(10)));
        services.AddSingleton<HuggingFaceClient>();
        services.AddSingleton<ChatModelDownloadService>();
        services.AddSingleton<ChatAdministrationService>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<ChatRuntimeMaintenanceService>();
        // The model runtime's events: written in batches by the web host (the events page flushes the waiting ones before it reads).
        services.AddSingleton<ModelEventFlushService>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService(sp => sp.GetRequiredService<ModelEventFlushService>());
        services.AddSingleton<IChatBackend, OllamaChatBackend>();
        services.AddSingleton<IChatBackend, OpenAiCompatibleChatBackend>();
        // Web search (off until an administrator enables it with consent): the SearXNG instance is chosen by the administrator (never follows
        // redirects); result pages are fetched from the public internet only (OutboundHttp: no loopback/private/link-local after DNS resolution),
        // connecting directly: through an HTTP proxy the address guard would only see the proxy, not the page's server.
        services.AddHttpClient(Chat.Web.SearxngSearchProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) });
        services.AddHttpClient(Chat.Web.WebPageFetcher.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(60))
            .ConfigurePrimaryHttpMessageHandler(() => Updates.OutboundHttp.CreateDirectHandler(Updates.OutboundHttp.IsPublic));
        services.TryAddSingleton<ContextIndex.Modules.Chat.Web.IWebPageFetcher>(sp => new Chat.Web.WebPageFetcher(sp.GetRequiredService<IHttpClientFactory>()));
        services.AddSingleton<ContextIndex.Modules.Chat.Web.IWebSearchProvider, Chat.Web.SearxngSearchProvider>();
        // "contextindex searxng install" (CLI) downloads the pinned source over this client (public internet only, same SSRF posture as
        // the update checker); the web host then supervises the installed instance as a child process (no second OS service).
        services.AddHttpClient(Chat.Web.Searxng.SearxngInstaller.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => Updates.OutboundHttp.CreateDirectHandler(Updates.OutboundHttp.IsPublic));
        services.AddTransient(sp => new Chat.Web.Searxng.SearxngInstaller(sp.GetRequiredService<IHttpClientFactory>().CreateClient(Chat.Web.Searxng.SearxngInstaller.HttpClientName)));
        if (host == ContextIndexHostKind.Web) services.AddHostedService<Chat.Web.Searxng.SearxngProcessSupervisor>();
        // The same with ContextIndex Engine (default, WebSearchSettings.UseEngine); the registrations above are the previous code, kept for one release.
        services.TryAddSingleton<ContextIndex.Modules.Chat.Web.IWebSearchEngine>(_ => new Chat.Web.EngineWebSearch());
        services.TryAddSingleton<ContextIndex.Modules.Chat.Web.WebSearchService>();
        if (host == ContextIndexHostKind.Web) services.AddHostedService<MaintenanceService>();
        // Security-relevant audit events also raise notifications (lockouts, API keys, administrative changes).
        services.TryAddScoped<AuditLog>();
        services.TryAddScoped<Auditing.AuditLogQuery>();
        services.Replace(ServiceDescriptor.Scoped<IAuditLog, NotifyingAuditLog>());
        return new ContextIndexComposition(options, paths, database, plugins, providers);
    }

    /// <summary>
    /// Locations of the installation besides the data directory that are never indexed (with their parents): the backup directory, the
    /// certificate files (Data Protection, OAuth, Kestrel) and the directory of a SQLite management database stored elsewhere.
    /// </summary>
    internal static List<string> ProtectedInstallationPaths(ContextIndexOptions options, EffectiveDatabase database, IConfiguration configuration)
    {
        var list = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { list.Add(Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()))); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        Add(options.Database.Migrations.BackupDirectory);
        Add(options.DataProtection.CertificatePath);
        Add(options.OAuth.SigningCertificatePath);
        Add(options.OAuth.EncryptionCertificatePath);
        Add(configuration["Kestrel:Certificates:Default:Path"]);
        if (database.Provider == DatabaseProvider.Sqlite) Add(SqliteDirectory(database.ConnectionString));
        return list;
    }

    private static string? SqliteDirectory(string connectionString)
    {
        try
        {
            var builder = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = connectionString };
            foreach (var key in new[] { "Data Source", "DataSource", "Filename" })
            {
                if (builder.TryGetValue(key, out var value) && value is string file && !string.IsNullOrWhiteSpace(file)
                    && !file.Equals(":memory:", StringComparison.OrdinalIgnoreCase) && !file.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                    return Path.GetDirectoryName(Path.GetFullPath(file));
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
        return null;
    }
}
