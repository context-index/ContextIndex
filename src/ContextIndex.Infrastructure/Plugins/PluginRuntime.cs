using System.Collections.Concurrent;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Indexing.Analysis;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

public enum PluginApprovalSource { None, Configuration, Database }

/// <summary>Result of matching a scanned package against the configuration and database approvals.</summary>
public sealed record PluginApprovalEvaluation(
    PluginApprovalSource Source,
    bool ChangedSinceApproval,
    string? ChangeDetail,
    PluginApproval? DatabaseApproval,
    IReadOnlySet<string> ApprovedDependencyHashes)
{
    public bool IsApproved => Source != PluginApprovalSource.None && !ChangedSinceApproval;
}

/// <summary>Runtime state of a plugin (by the SHA-256 of its main assembly).</summary>
public enum PluginRuntimeState
{
    /// <summary>Loaded and its contributions are in use.</summary>
    Active,
    /// <summary>Approved, but contributes services that are registered at startup: takes effect after a restart.</summary>
    PendingRestart,
    /// <summary>Loading or registration failed (the host is not affected).</summary>
    Failed,
    /// <summary>Deactivated; the load context was asked to unload (memory is released when nothing references it).</summary>
    Unloaded,
}

public sealed record PluginRuntimeInfo(
    string Sha256,
    string RelativePath,
    PluginRuntimeState State,
    string? PluginId,
    string? DisplayName,
    string? Version,
    IReadOnlyList<string> Contributions,
    bool HasServiceContributions,
    bool RevokedPendingRestart,
    bool LoadedAtStartup,
    bool UnloadPending,
    string? Error,
    DateTimeOffset ChangedAt);

/// <summary>Outcome of an activation or deactivation request.</summary>
public enum PluginActivationOutcome { Activated, AlreadyActive, RestartRequired, Failed, Deactivated, DeactivationRequiresRestart, NotLoaded }

public sealed record PluginActivationResult(PluginActivationOutcome Outcome, string Message, PluginRuntimeInfo? Runtime);

/// <summary>Plugin event recorded for the audit log (startup loads are flushed once the database is ready).</summary>
public sealed record PluginRuntimeEvent(string Action, string Target, bool Success, string Details, DateTimeOffset Timestamp);

/// <summary>
/// Owns the loaded plugins. Analyzer contributions (content, corpus and fragment analyzers, diagram parsers) are published to
/// the <see cref="AnalyzerRegistry"/> as immutable snapshots and can be activated and deactivated at runtime. Source
/// connectors and embedding providers become dependency-injection services at startup; plugins contributing them are
/// activated and deactivated by a restart. No plugin code runs unless the plugin package is approved (by configuration or
/// in the database) and unchanged since the approval.
/// </summary>
public sealed class PluginRuntime : IPluginAnalyzerSource
{
    private readonly Lock sync = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<PluginRuntimeEvent> pendingEvents = new();
    private ILogger logger;
    private volatile PluginAnalyzerSet current = PluginAnalyzerSet.Empty;

    private sealed class Entry
    {
        public required string Sha256 { get; init; }
        public required string RelativePath { get; init; }
        public PluginRuntimeState State { get; set; }
        public LoadedPlugin? Loaded { get; set; }
        public WeakReference? UnloadedContext { get; set; }
        public string? PluginId { get; set; }
        public string? DisplayName { get; set; }
        public string? Version { get; set; }
        public IReadOnlyList<string> Contributions { get; set; } = [];
        public bool HasServiceContributions { get; set; }
        public bool RevokedPendingRestart { get; set; }
        public bool LoadedAtStartup { get; set; }
        public string? Error { get; set; }
        public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    public PluginRuntime(PluginOptions options, string pluginsDirectory, string nativeCacheDirectory, ILogger logger)
    {
        Options = options;
        PluginsDirectory = Path.GetFullPath(pluginsDirectory);
        NativeCacheDirectory = nativeCacheDirectory;
        this.logger = logger;
        ConfigurationApprovals = new HashSet<string>(options.ApprovedSha256.Select(h => h.Trim().ToLowerInvariant()).Where(h => h.Length > 0), StringComparer.Ordinal);
    }

    /// <summary>Switches from the startup logger to the host's logger once the service container exists.</summary>
    public PluginRuntime UseLogger(ILogger hostLogger)
    {
        logger = hostLogger;
        return this;
    }

    public PluginOptions Options { get; }
    public string PluginsDirectory { get; }
    public string NativeCacheDirectory { get; }
    /// <summary>Hashes approved by <c>ContextIndex:Plugins:ApprovedSha256</c> (read once at startup).</summary>
    public IReadOnlySet<string> ConfigurationApprovals { get; }

    /// <summary>Serializes administrative operations (approve, revoke, re-scan) across requests and circuits.</summary>
    public SemaphoreSlim OperationGate { get; } = new(1, 1);

    public PluginAnalyzerSet Current => current;

    /// <summary>Source connectors of plugins loaded at startup (registered as services).</summary>
    public List<ISourceConnector> StartupSourceConnectors { get; } = [];
    /// <summary>Embedding provider factories of plugins loaded at startup (registered as services).</summary>
    public List<IEmbeddingProviderFactory> StartupEmbeddingProviderFactories { get; } = [];

    public PluginScan Scan() => PluginPackageScanner.Scan(PluginsDirectory, logger);

    /// <summary>Matches a package against configuration and database approvals.</summary>
    public PluginApprovalEvaluation Evaluate(PluginPackage package, IReadOnlyCollection<PluginApproval> databaseApprovals)
    {
        var configuration = ConfigurationApprovals.Contains(package.Sha256);
        var active = databaseApprovals.Where(a => a.IsActive).ToList();
        var approval = active.Where(a => a.Sha256 == package.Sha256).OrderByDescending(a => a.ApprovedAt).FirstOrDefault();
        var manifestMatches = approval is not null && approval.ManifestSha256 == package.ManifestSha256;
        var dependencies = new HashSet<string>(ConfigurationApprovals, StringComparer.Ordinal);
        if (approval is not null && (manifestMatches || configuration))
            foreach (var file in approval.Dependencies) dependencies.Add(file.Sha256);
        if (configuration) return new PluginApprovalEvaluation(PluginApprovalSource.Configuration, false, null, approval, dependencies);
        if (approval is not null)
        {
            if (manifestMatches) return new PluginApprovalEvaluation(PluginApprovalSource.Database, false, null, approval, dependencies);
            return new PluginApprovalEvaluation(PluginApprovalSource.Database, true, DescribeDependencyChanges(approval, package), approval, dependencies);
        }
        var previous = active.Where(a => a.RelativePath == package.RelativePath).OrderByDescending(a => a.ApprovedAt).FirstOrDefault();
        if (previous is not null)
            return new PluginApprovalEvaluation(PluginApprovalSource.Database, true,
                $"The assembly changed since it was approved (approved SHA-256 {previous.Sha256}).", previous, dependencies);
        return new PluginApprovalEvaluation(PluginApprovalSource.None, false, null, null, dependencies);
    }

    private static string DescribeDependencyChanges(PluginApproval approval, PluginPackage package)
    {
        var approved = approval.Dependencies.ToDictionary(d => d.Path, d => d.Sha256, StringComparer.Ordinal);
        var current = package.Dependencies.ToDictionary(d => d.Path, d => d.Sha256, StringComparer.Ordinal);
        var changes = new List<string>();
        changes.AddRange(current.Where(c => !approved.ContainsKey(c.Key)).Select(c => "added " + c.Key));
        changes.AddRange(current.Where(c => approved.TryGetValue(c.Key, out var hash) && hash != c.Value).Select(c => "changed " + c.Key));
        changes.AddRange(approved.Where(a => !current.ContainsKey(a.Key)).Select(a => "removed " + a.Key));
        return "Files of the plugin package changed since the approval: " + (changes.Count == 0 ? "manifest differs" : string.Join(", ", changes.Take(10))) + ".";
    }

    /// <summary>
    /// Loads every approved, unchanged plugin at startup. Plugins contributing services stay loaded and their connectors and
    /// embedding providers are registered by the caller. Failures are recorded and never stop the host.
    /// </summary>
    public void LoadAtStartup(Func<IReadOnlyList<PluginApproval>> databaseApprovals)
    {
        if (!Options.Enabled) return;
        PluginScan scan;
        try { scan = Scan(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Cannot scan the plugins directory {Directory}", PluginsDirectory);
            return;
        }
        if (scan.Packages.Count == 0) return;
        var approvals = databaseApprovals();
        foreach (var package in scan.Packages)
        {
            var evaluation = Evaluate(package, approvals);
            if (!evaluation.IsApproved)
            {
                if (evaluation.ChangedSinceApproval)
                    logger.LogWarning("Plugin {File} (sha256 {Hash}) changed since its approval and was not loaded: {Detail}", package.RelativePath, package.Sha256, evaluation.ChangeDetail);
                else
                    logger.LogWarning("Plugin {File} (sha256 {Hash}) is not approved and was not loaded", package.RelativePath, package.Sha256);
                continue;
            }
            var result = ActivateCore(package, evaluation.ApprovedDependencyHashes, startup: true);
            if (result.Outcome == PluginActivationOutcome.Activated && entries.TryGetValue(package.Sha256, out var entry) && entry.Loaded is { } loaded)
            {
                StartupSourceConnectors.AddRange(loaded.SourceConnectors);
                StartupEmbeddingProviderFactories.AddRange(loaded.EmbeddingProviderFactories);
            }
        }
    }

    /// <summary>
    /// Activates an approved package at runtime. Analyzer-only plugins are loaded and published immediately; plugins that
    /// contribute services are loaded to discover their contributions, unloaded again and marked "restart required".
    /// </summary>
    public PluginActivationResult Activate(PluginPackage package, IReadOnlySet<string> approvedDependencyHashes) =>
        ActivateCore(package, approvedDependencyHashes, startup: false);

    private PluginActivationResult ActivateCore(PluginPackage package, IReadOnlySet<string> approvedDependencyHashes, bool startup)
    {
        lock (sync)
        {
            if (entries.TryGetValue(package.Sha256, out var existing))
            {
                switch (existing.State)
                {
                    case PluginRuntimeState.Active:
                        existing.RevokedPendingRestart = false;
                        return new PluginActivationResult(PluginActivationOutcome.AlreadyActive, "The plugin is already active.", Describe(existing));
                    case PluginRuntimeState.PendingRestart:
                        return new PluginActivationResult(PluginActivationOutcome.RestartRequired, RestartMessage(existing), Describe(existing));
                }
            }

            LoadedPlugin loaded;
            try
            {
                loaded = PluginLoader.Load(package, PluginsDirectory, approvedDependencyHashes, NativeCacheDirectory, new ForwardingLogger(this),
                    TimeSpan.FromSeconds(Math.Clamp(Options.RegistrationTimeoutSeconds, 1, 600)));
            }
            catch (PluginLoadException ex)
            {
                logger.LogError(ex, "Plugin {File} failed to load", package.RelativePath);
                var failed = Record(package, PluginRuntimeState.Failed, null, ex.Message);
                if (startup) Event("plugin.load-failed", package, false, ex.Message);
                return new PluginActivationResult(PluginActivationOutcome.Failed, ex.Message, Describe(failed));
            }

            var conflict = FindConflict(loaded);
            if (conflict is not null)
            {
                loaded.Unload();
                var failed = Record(package, PluginRuntimeState.Failed, null, conflict);
                if (startup) Event("plugin.load-failed", package, false, conflict);
                return new PluginActivationResult(PluginActivationOutcome.Failed, conflict, Describe(failed));
            }

            if (loaded.HasServiceContributions && !startup)
            {
                // Connectors and embedding providers are services of the running host: they take effect after a restart.
                var entry = Record(package, PluginRuntimeState.PendingRestart, loaded, null);
                entry.Loaded = null;
                entry.UnloadedContext = loaded.ContextReference;
                loaded.Unload();
                return new PluginActivationResult(PluginActivationOutcome.RestartRequired, RestartMessage(entry), Describe(entry));
            }

            var active = Record(package, PluginRuntimeState.Active, loaded, null);
            active.LoadedAtStartup = startup;
            Publish();
            logger.LogInformation("Loaded plugin {Plugin} {Version} from {File}", active.PluginId, active.Version, package.RelativePath);
            if (startup) Event("plugin.loaded", package, true, $"{active.PluginId} {active.Version}: {string.Join(", ", active.Contributions)}" + (startup ? " (startup)" : ""));
            return new PluginActivationResult(PluginActivationOutcome.Activated, "The plugin is active.", Describe(active));
        }
    }

    /// <summary>
    /// Deactivates a plugin after its approval was revoked: analyzer-only plugins are removed from the catalog immediately
    /// (runs in progress finish with the analyzers they started with) and their load context is unloaded; plugins that
    /// contribute services stay active until the next restart.
    /// </summary>
    public PluginActivationResult Deactivate(string sha256)
    {
        lock (sync)
        {
            if (!entries.TryGetValue(sha256, out var entry))
                return new PluginActivationResult(PluginActivationOutcome.NotLoaded, "The plugin was not loaded.", null);
            switch (entry.State)
            {
                case PluginRuntimeState.Active when entry.HasServiceContributions:
                    entry.RevokedPendingRestart = true;
                    entry.ChangedAt = DateTimeOffset.UtcNow;
                    return new PluginActivationResult(PluginActivationOutcome.DeactivationRequiresRestart,
                        "The plugin contributes source connectors or embedding providers; it stays active until ContextIndex is restarted.", Describe(entry));
                case PluginRuntimeState.Active:
                    var loaded = entry.Loaded!;
                    entry.State = PluginRuntimeState.Unloaded;
                    entry.Loaded = null;
                    entry.UnloadedContext = loaded.ContextReference;
                    entry.ChangedAt = DateTimeOffset.UtcNow;
                    Publish();
                    loaded.Unload();
                    logger.LogInformation("Deactivated plugin {Plugin} ({File})", entry.PluginId, entry.RelativePath);
                    return new PluginActivationResult(PluginActivationOutcome.Deactivated,
                        "The plugin was deactivated; new indexing runs no longer use it and its assemblies are unloaded once runs in progress have finished.", Describe(entry));
                default:
                    entries.Remove(sha256);
                    return new PluginActivationResult(PluginActivationOutcome.NotLoaded, "The plugin was not loaded.", Describe(entry));
            }
        }
    }

    public IReadOnlyList<PluginRuntimeInfo> Describe()
    {
        lock (sync) return entries.Values.Select(Describe).OrderBy(e => e.RelativePath, StringComparer.Ordinal).ToList();
    }

    public PluginRuntimeInfo? Describe(string sha256)
    {
        lock (sync) return entries.TryGetValue(sha256, out var entry) ? Describe(entry) : null;
    }

    /// <summary>Plugin events not yet written to the audit log (startup loads happen before the database is available).</summary>
    public IReadOnlyList<PluginRuntimeEvent> DrainEvents()
    {
        var list = new List<PluginRuntimeEvent>();
        while (pendingEvents.TryDequeue(out var e)) list.Add(e);
        return list;
    }

    /// <summary>Re-queues events that could not be written yet.</summary>
    public void RequeueEvents(IEnumerable<PluginRuntimeEvent> events)
    {
        foreach (var e in events) pendingEvents.Enqueue(e);
    }

    private string? FindConflict(LoadedPlugin loaded)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var other in entries.Values.Where(e => e.State == PluginRuntimeState.Active && !e.RevokedPendingRestart && e.Loaded is not null && e.Sha256 != loaded.Sha256))
        {
            foreach (var a in other.Loaded!.ContentAnalyzers) ids.Add("content:" + a.Id);
            foreach (var a in other.Loaded.CorpusAnalyzers) ids.Add("corpus:" + a.Id);
            foreach (var a in other.Loaded.DiagramParsers) ids.Add("diagram:" + a.Id);
            foreach (var a in other.Loaded.FragmentAnalyzers) ids.Add("fragment:" + a.Id);
            foreach (var entry in other.Loaded.Entries)
                if (loaded.Entries.Any(e => e.Id == entry.Id))
                    return $"Plugin id '{entry.Id}' is already provided by the active plugin {other.RelativePath}. Revoke that plugin first.";
        }
        var mine = loaded.ContentAnalyzers.Select(a => "content:" + a.Id)
            .Concat(loaded.CorpusAnalyzers.Select(a => "corpus:" + a.Id))
            .Concat(loaded.DiagramParsers.Select(a => "diagram:" + a.Id))
            .Concat(loaded.FragmentAnalyzers.Select(a => "fragment:" + a.Id));
        var clash = mine.FirstOrDefault(ids.Contains);
        return clash is null ? null : $"Analyzer '{clash}' is already provided by another active plugin. Revoke that plugin first.";
    }

    private Entry Record(PluginPackage package, PluginRuntimeState state, LoadedPlugin? loaded, string? error)
    {
        var entry = new Entry
        {
            Sha256 = package.Sha256,
            RelativePath = package.RelativePath,
            State = state,
            Loaded = loaded,
            PluginId = loaded?.PluginId ?? package.ExpectedPluginId,
            DisplayName = loaded?.Entries.FirstOrDefault()?.DisplayName ?? package.DisplayName,
            Version = loaded?.Version ?? package.Version,
            Contributions = loaded?.Contributions ?? [],
            HasServiceContributions = loaded?.HasServiceContributions ?? false,
            Error = error,
        };
        entries[package.Sha256] = entry;
        return entry;
    }

    private void Publish()
    {
        var contributions = entries.Values
            .Where(e => e.State == PluginRuntimeState.Active && e.Loaded is not null)
            .OrderBy(e => e.RelativePath, StringComparer.Ordinal)
            .Select(e => new PluginAnalyzerContribution(e.PluginId ?? e.RelativePath, e.Version ?? "",
                e.Loaded!.ContentAnalyzers.ToList(), e.Loaded.CorpusAnalyzers.ToList(), e.Loaded.DiagramParsers.ToList(), e.Loaded.FragmentAnalyzers.ToList()))
            .ToList();
        current = new PluginAnalyzerSet(contributions);
    }

    private void Event(string action, PluginPackage package, bool success, string details) =>
        pendingEvents.Enqueue(new PluginRuntimeEvent(action, $"{package.RelativePath} (sha256 {package.Sha256})", success, details, DateTimeOffset.UtcNow));

    private static string RestartMessage(Entry entry) =>
        $"The plugin contributes {string.Join(", ", entry.Contributions.Where(c => c.StartsWith("source-connector:", StringComparison.Ordinal) || c.StartsWith("embedding-provider:", StringComparison.Ordinal)))}, " +
        "which are registered when ContextIndex starts. Restart ContextIndex to activate it.";

    /// <summary>Load contexts log lazily (dependency resolution): always forward to the current logger.</summary>
    private sealed class ForwardingLogger(PluginRuntime runtime) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => runtime.logger.BeginScope(state);
        public bool IsEnabled(LogLevel logLevel) => runtime.logger.IsEnabled(logLevel);
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            runtime.logger.Log(logLevel, eventId, state, exception, formatter);
    }

    private static PluginRuntimeInfo Describe(Entry e) => new(
        e.Sha256, e.RelativePath, e.State, e.PluginId, e.DisplayName, e.Version, e.Contributions, e.HasServiceContributions,
        e.RevokedPendingRestart, e.LoadedAtStartup, e.State == PluginRuntimeState.Unloaded && e.UnloadedContext?.IsAlive == true, e.Error, e.ChangedAt);
}
