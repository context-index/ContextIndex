// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring;
using Microsoft.Extensions.Configuration;

namespace ContextIndex.Infrastructure.Monitoring;

/// <summary>Host facts for the monitoring module: paths, provider, mode, embedding runtime and configuration validation (no secret values).</summary>
public sealed class MonitoringHostInfo(ContextIndexOptions options, DataPaths paths, EffectiveDatabase database, ContextIndexHostKind host, IConfiguration configuration)
    : IMonitoringHostInfo
{
    public string DataDirectory => paths.DataDirectory;
    public string ModelsDirectory => paths.ModelsDirectory;
    public string DatabaseProvider => database.Provider.ToString();
    public string DeploymentMode => options.DeploymentMode.ToString();
    public string HostKind => host.ToString();
    public string Version => Core.Versioning.ProductInfo.Current.Version;
    public int EmbeddingParallelism => OnnxEmbeddingProvider.DefaultParallelism;
    public string EmbeddingAcceleration => options.Embeddings.Acceleration.ToString();
    public bool OAuthEnabled => options.OAuth.Enabled;
    public bool RemoteMcpEnabled => options.RemoteMcp.Enabled;
    public bool OpenTelemetryExportConfigured => !string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

    public IReadOnlyList<ConfigurationFinding> ValidateConfiguration()
    {
        var findings = new List<ConfigurationFinding>();
        var central = options.DeploymentMode == Core.Settings.DeploymentMode.Central;
        if (central && options.AllowedSourceRoots.Count == 0)
            findings.Add(new("warning", "central.no-source-roots", "Central mode without AllowedSourceRoots: no local source folders can be registered."));
        if (central && options.AllowInsecureHttp)
            findings.Add(new("info", "central.insecure-http", "AllowInsecureHttp is enabled; make sure a TLS-terminating reverse proxy is in front of the server."));
        if (central && options.OAuth.Enabled && string.IsNullOrWhiteSpace(options.PublicBaseUrl))
            findings.Add(new("warning", "oauth.no-public-base-url", "The OAuth server is enabled in central mode without PublicBaseUrl; metadata URLs are derived from requests."));
        if (options.Oidc.Enabled && (string.IsNullOrWhiteSpace(options.Oidc.Authority) || string.IsNullOrWhiteSpace(options.Oidc.ClientId)))
            findings.Add(new("error", "oidc.incomplete", "External sign-in (OIDC) is enabled without Authority or ClientId."));
        if (options.Plugins.Enabled && options.Plugins.ApprovedSha256.Count == 0)
            findings.Add(new("info", "plugins.no-config-approvals", "Plugins are enabled; approvals come only from the database (Administration → Plugins)."));
        if (database.Provider == Configuration.DatabaseProvider.Sqlite && central)
            findings.Add(new("info", "central.sqlite", "Central mode on SQLite: PostgreSQL is recommended for concurrent users and indexing."));
        if (!options.Monitoring.Enabled)
            findings.Add(new("info", "monitoring.disabled", "Monitoring is disabled by configuration (ContextIndex:Monitoring:Enabled=false)."));
        if (options.Monitoring.Budgets.IndexingCpuLimitPercent is < 0 or > 100)
            findings.Add(new("warning", "budgets.cpu-range", "IndexingCpuLimitPercent should be between 0 (off) and 100."));
        if (!Directory.Exists(paths.ModelsDirectory))
            findings.Add(new("info", "models.missing-directory", "The models directory does not exist yet (no local embedding model downloaded)."));
        return findings;
    }
}
