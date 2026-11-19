namespace ContextIndex.Modules.Monitoring;

/// <summary>
/// Monitoring configuration (section <c>ContextIndex:Monitoring</c>). Everything stays local: data is stored in the
/// application database and nothing is sent anywhere unless an OpenTelemetry OTLP endpoint is configured
/// (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>), which then also receives the <c>ContextIndex</c> meter.
/// </summary>
public sealed class MonitoringOptions
{
    /// <summary>Master switch. False: no resource sampling, no request analytics, no alert evaluation (APIs return empty data).</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Name of this instance in metrics (default: the machine name). Useful when several central instances share a database.</summary>
    public string? InstanceName { get; set; }
    /// <summary>Maximum distinct dimension combinations per minute in request analytics; further combinations are merged into "(other)".</summary>
    public int MaxSeriesPerMinute { get; set; } = 5000;
    public ResourceBudgetOptions Budgets { get; set; } = new();
}

/// <summary>Resource budgets of background work (all optional; 0 / null = unlimited / default).</summary>
public sealed class ResourceBudgetOptions
{
    /// <summary>Parallel indexing runs (default: 1 on SQLite, 2 on PostgreSQL).</summary>
    public int? MaxConcurrentIndexingRuns { get; set; }
    /// <summary>
    /// Pause background indexing between files while the ContextIndex process uses more CPU than this (percent of all
    /// logical processors, measured by the resource monitor). 0 = off.
    /// </summary>
    public double IndexingCpuLimitPercent { get; set; }
    /// <summary>Pause background indexing between files while the process working set exceeds this many MB. 0 = off.</summary>
    public long IndexingMemoryLimitMb { get; set; }
    /// <summary>Longest pause per file when a budget is exceeded (indexing always makes progress).</summary>
    public int MaxThrottleDelayMs { get; set; } = 2000;
}

/// <summary>
/// Facts about the host composition the monitoring module cannot see itself (provided by the infrastructure layer):
/// paths, database provider, deployment mode, embedding runtime and configuration problems. Never exposes secrets.
/// </summary>
public interface IMonitoringHostInfo
{
    string DataDirectory { get; }
    string ModelsDirectory { get; }
    string DatabaseProvider { get; }
    /// <summary>Local or Central.</summary>
    string DeploymentMode { get; }
    /// <summary>Web, Cli or McpStdio.</summary>
    string HostKind { get; }
    string Version { get; }
    /// <summary>Parallel inference sessions of the local ONNX embedding provider.</summary>
    int EmbeddingParallelism { get; }
    string EmbeddingAcceleration { get; }
    bool OAuthEnabled { get; }
    bool RemoteMcpEnabled { get; }
    bool OpenTelemetryExportConfigured { get; }
    /// <summary>Configuration problems (codes and messages, never values of secrets).</summary>
    IReadOnlyList<ConfigurationFinding> ValidateConfiguration();
}

public sealed record ConfigurationFinding(string Severity, string Code, string Message);

/// <summary>A source of budget/limit information contributed by another layer (e.g. HTTP rate limits of the web host).</summary>
public interface IBudgetSource
{
    IEnumerable<BudgetItem> GetBudgets();
}

/// <summary>One configured limit: what it limits, its value, its unit and where it is configured.</summary>
public sealed record BudgetItem(string Category, string Name, string Value, string? Unit, string ConfiguredBy, string? Description = null);
