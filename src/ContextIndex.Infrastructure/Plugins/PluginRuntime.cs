// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Diagnostics;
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
    /// <summary>Deactivated; its components are no longer used (its code stays in memory until ContextIndex restarts: plugin load contexts are not collectible).</summary>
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
public enum PluginActivationOutcome
{
    Activated, AlreadyActive, RestartRequired, Failed, Deactivated, DeactivationRequiresRestart, NotLoaded,
    /// <summary>Not loaded: a required permission of the manifest is pending or denied (plugin API 1.6).</summary>
    PermissionsRequired,
}

public sealed record PluginActivationResult(PluginActivationOutcome Outcome, string Message, PluginRuntimeInfo? Runtime);

/// <summary>A load context that was asked to unload but is still referenced (memory not released yet).</summary>
public sealed record PluginUnloadInfo(string Sha256, string? PluginId, string? Version, DateTimeOffset Since);

/// <summary>A placement strategy of an active plugin with the plugin's identity and host services.</summary>
public sealed record PluginPlacementContribution(string PluginId, string PluginName, string Version, IModelPlacementStrategy Strategy, IPluginHost? Host);

/// <summary>An embedding placement strategy of an active plugin with the plugin's identity and host services.</summary>
public sealed record PluginEmbeddingPlacementContribution(string PluginId, string PluginName, string Version, IEmbeddingPlacementStrategy Strategy, IPluginHost? Host);
/// <summary>The indexing-engine contributions (embedding schedulers, progress observers) of one active plugin with its host services.</summary>
public sealed record PluginIndexingContribution(string PluginId, string PluginName, string Version, IReadOnlyList<IEmbeddingWorkScheduler> Schedulers,
    IReadOnlyList<IIndexingProgressObserver> Observers, IPluginHost? Host);

/// <summary>Plugin event recorded for the audit log (startup loads are flushed once the database is ready).</summary>
public sealed record PluginRuntimeEvent(string Action, string Target, bool Success, string Details, DateTimeOffset Timestamp);

/// <summary>
/// Owns the loaded plugins. Analyzer contributions (content, corpus and fragment analyzers, diagram parsers) are published to
/// the <see cref="AnalyzerRegistry"/> as immutable snapshots and can be activated and deactivated at runtime. Source
/// connectors and embedding providers become dependency-injection services at startup; plugins contributing them are
/// activated and deactivated by a restart. No plugin code runs unless the plugin package is approved (by configuration or
/// in the database) and unchanged since the approval.
/// </summary>
public sealed partial class PluginRuntime : IPluginAnalyzerSource, IDisposable
{
    private readonly Lock sync = new();

    /// <summary>The release records of the first-party plugins from the verified catalogs (revoked, withdrawn, minimum version, verified hosts).</summary>
    public PluginReleaseRecords Releases { get; } = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<PluginRuntimeEvent> pendingEvents = new();
    private ILogger logger;
    private readonly ForwardingLogger forwardingLogger;
    private volatile PluginAnalyzerSet current = PluginAnalyzerSet.Empty;
    private volatile IReadOnlyList<PluginPlacementContribution> placements = [];
    private volatile IReadOnlyList<PluginEmbeddingPlacementContribution> embeddingPlacements = [];
    private volatile IReadOnlyList<PluginIndexingContribution> indexing = [];
    private volatile IServiceProvider? services;
    /// <summary>Load contexts that were unloaded; kept as weak references to report the ones that are still alive.</summary>
    private readonly List<PendingUnload> unloading = [];
    /// <summary>Latest license status reported by each plugin (by plugin id; survives updates of the plugin).</summary>
    private readonly ConcurrentDictionary<string, PluginLicenseStatus> licenseStatuses = new(StringComparer.Ordinal);
    /// <summary>
    /// Plugins whose latest report came before the host's services were attached (<see cref="AttachServices"/>): such a report can only say
    /// that the licence cannot be checked yet (plugins built with an older licensing package report it), so the startup pass checks them again.
    /// </summary>
    private readonly ConcurrentDictionary<string, bool> provisionalLicenseStatuses = new(StringComparer.Ordinal);
    /// <summary>The host's own verdict on the installed licence of each free plugin (<see cref="FreeLicensesEnforced"/>).</summary>
    private readonly ConcurrentDictionary<string, PluginLicenseStatus> hostLicenseStatuses = new(StringComparer.Ordinal);
    /// <summary>License-check delegates of loaded plugins (by package SHA-256); dropped when the plugin is unloaded.</summary>
    private readonly ConcurrentDictionary<string, (string PluginId, Func<CancellationToken, Task<PluginLicenseStatus>> Check)> licenseChecks = new(StringComparer.Ordinal);
    /// <summary>One licence check per plugin at a time (by plugin id).</summary>
    private readonly ConcurrentDictionary<string, SemaphoreSlim> checkGates = new(StringComparer.Ordinal);
    /// <summary>Licence checks running or scheduled per plugin id.</summary>
    private readonly ConcurrentDictionary<string, int> runningChecks = new(StringComparer.Ordinal);
    /// <summary>Cancelled when the runtime is disposed (background licence checks stop).</summary>
    private readonly CancellationTokenSource lifetime = new();

    private sealed record PendingUnload(string Sha256, string? PluginId, string? Version, WeakReference Context, DateTimeOffset Since);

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
        /// <summary>The manifest declares the plugin free (<c>pricing.model</c> <c>free</c>): it needs no licence, even with a licence check.</summary>
        public bool Free { get; set; }
        public string? Error { get; set; }
        public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
    }

    private readonly string? officialPublisherFingerprint;
    public HostBuildState Build { get; }
    public bool IsDevelopment { get; }
    internal bool AllowsUnsigned => this.IsDevelopment && this.Build is { State: "development", Attestation: null } && !this.Options.Signing.RequireTrustedSignature;

    private bool IsOwnerSigner(PluginPackageVerificationInfo? verification) =>
        this.IsDevelopment && this.Build.State != "official" ? new PluginCompatibility(this.Options).IsFirstParty(verification) :
        verification is { State: PluginPackageVerificationInfo.Trusted or PluginPackageVerificationInfo.Untrusted } &&
        this.officialPublisherFingerprint is { } owner && owner == verification.Fingerprint;

    internal PluginPackageVerificationInfo? IdentifyPublisher(PluginPackageVerificationInfo? verification) =>
        verification is { State: PluginPackageVerificationInfo.Untrusted } && this.IsOwnerSigner(verification)
            ? verification with { State = PluginPackageVerificationInfo.Trusted, Publisher = "ContextIndex", Detail = "The package signature verifies with a ContextIndex signing key." }
            : verification;

    internal bool AcceptsSigner(PluginPackageVerificationInfo? verification) =>
        this.IsOwnerSigner(verification) || (this.AllowsUnsigned && verification?.State is null or PluginPackageVerificationInfo.Unsigned);

    public PluginRuntime(PluginOptions options, string pluginsDirectory, string nativeCacheDirectory, ILogger logger, bool isDevelopment = false)
        : this(options, pluginsDirectory, nativeCacheDirectory, logger, isDevelopment, null, PluginTrustStore.OfficialKey?.Fingerprint)
    {
    }

    internal PluginRuntime(PluginOptions options, string pluginsDirectory, string nativeCacheDirectory, ILogger logger, bool isDevelopment,
        HostBuildState? build, string? officialPublisherFingerprint)
    {
        this.officialPublisherFingerprint = officialPublisherFingerprint;
        Options = options;
        this.IsDevelopment = isDevelopment && Core.Versioning.ProductInfo.Current.IsDevelopmentBuild;
        this.Build = build ?? HostBuildState.Inspect(AppContext.BaseDirectory, this.IsDevelopment, options.BuildAttestation.VerifierKeys);
        if (this.Build.State == "modified")
            this.QueueEvent(new("plugins.host.build-unofficial", "host", false, "startup -> modified", DateTimeOffset.UtcNow));
        PluginsDirectory = Path.GetFullPath(pluginsDirectory);
        NativeCacheDirectory = nativeCacheDirectory;
        this.logger = logger;
        forwardingLogger = new ForwardingLogger(this);
        ConfigurationApprovals = new HashSet<string>(options.ApprovedSha256.Select(h => h.Trim().ToLowerInvariant()).Where(h => h.Length > 0), StringComparer.Ordinal);
        UseAudit = new PluginPermissionUseAudit(this);
    }

    /// <summary>The administrators' permission decisions the runtime applies (plugin API 1.6).</summary>
    public PluginPermissionGrantStore Grants { get; } = new();

    /// <summary>The rate-limited audit of permission uses.</summary>
    public PluginPermissionUseAudit UseAudit { get; }

    /// <summary>The host clock (tests replace it through the service container).</summary>
    public TimeProvider Clock => services?.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;

    /// <summary>The permission evaluation of a package's manifest with the current decisions.</summary>
    public PluginPermissionEvaluation EvaluatePermissions(PluginPackage package) =>
        package.Manifest is { Id: { } id, Permissions: { } declared } ? PluginPermissionEvaluator.Evaluate(declared, Grants.For(id)) : PluginPermissionEvaluation.Empty;

    /// <summary>Queues an audit event for the next flush (used before the database is available).</summary>
    internal void QueueEvent(PluginRuntimeEvent runtimeEvent) => pendingEvents.Enqueue(runtimeEvent);

    /// <summary>Switches from the startup logger to the host's logger once the service container exists.</summary>
    public PluginRuntime UseLogger(ILogger hostLogger)
    {
        logger = hostLogger;
        return this;
    }

    /// <summary>Makes the host's services (database, Data Protection) available to plugins (<see cref="IPluginHost"/>).</summary>
    public PluginRuntime AttachServices(IServiceProvider provider)
    {
        services = provider;
        return this;
    }

    /// <summary>The host's root service provider once the host has started (null while plugins are loaded at startup).</summary>
    public IServiceProvider? Services => services;

    public PluginOptions Options { get; }
    public string PluginsDirectory { get; }
    public string NativeCacheDirectory { get; }
    /// <summary>Hashes approved by <c>ContextIndex:Plugins:ApprovedSha256</c> (read once at startup).</summary>
    public IReadOnlySet<string> ConfigurationApprovals { get; }

    /// <summary>Serializes administrative operations (approve, revoke, re-scan) across requests and circuits.</summary>
    public SemaphoreSlim OperationGate { get; } = new(1, 1);

    public PluginAnalyzerSet Current => current;

    /// <summary>The placement strategies of the active plugins (published with the analyzers; no restart needed).</summary>
    public IReadOnlyList<PluginPlacementContribution> PlacementStrategies => placements;

    /// <summary>The embedding placement strategies of the active plugins (published with the analyzers; no restart needed).</summary>
    public IReadOnlyList<PluginEmbeddingPlacementContribution> EmbeddingPlacementStrategies => embeddingPlacements;
    /// <summary>The indexing-engine contributions of the active plugins (published with the analyzers; no restart needed).</summary>
    public IReadOnlyList<PluginIndexingContribution> IndexingContributions => indexing;

    /// <summary>Source connectors of plugins loaded at startup (registered as services).</summary>
    public List<ISourceConnector> StartupSourceConnectors { get; } = [];
    /// <summary>Embedding provider factories of plugins loaded at startup (registered as services).</summary>
    public List<IEmbeddingProviderFactory> StartupEmbeddingProviderFactories { get; } = [];

    /// <summary>The source connectors of the loaded versions of one plugin.</summary>
    public IReadOnlyList<ISourceConnector> SourceConnectorsOf(string pluginId)
    {
        lock (sync)
            return entries.Values.Where(e => e.PluginId == pluginId && e.Loaded is not null).SelectMany(e => e.Loaded!.SourceConnectors).ToList();
    }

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
    public void LoadAtStartup(Func<IReadOnlyList<PluginApproval>> databaseApprovals, Func<IReadOnlyList<PluginPermissionGrant>>? permissionGrants = null,
        Func<IReadOnlySet<string>>? blockedTestPackages = null, Func<IReadOnlyDictionary<string, IReadOnlyList<PluginReleaseInfo>>>? releaseRecords = null)
    {
        if (!Options.Enabled) return;
        foreach (var (source, releases) in releaseRecords?.Invoke() ?? new Dictionary<string, IReadOnlyList<PluginReleaseInfo>>()) Releases.Replace(source, releases);
        PluginScan scan;
        try { scan = Scan(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Cannot scan the plugins directory {Directory}", PluginsDirectory);
            return;
        }
        if (scan.Packages.Count == 0) return;
        var approvals = databaseApprovals();
        var blocked = blockedTestPackages?.Invoke();
        if (permissionGrants is not null && scan.Packages.Any(p => p.Manifest?.Permissions is { IsEmpty: false }))
            Grants.Replace(permissionGrants(), DateTimeOffset.UtcNow);
        foreach (var package in scan.Packages)
        {
            if (blocked?.Contains(Cloud.CloudStateStore.TestPackageKey(package.Manifest?.Id ?? package.ExpectedPluginId, package.Sha256)) == true) continue;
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
    /// <param name="replacing">
    /// Packages (SHA-256) this one replaces - an update of the same plugin. Their analyzers are swapped for the new ones in one
    /// step: indexing runs that start afterwards use the new version, runs in progress finish with the old one, and the old load
    /// context is unloaded. If the new version fails to load, the old one stays active.
    /// </param>
    public PluginActivationResult Activate(PluginPackage package, IReadOnlySet<string> approvedDependencyHashes, IReadOnlyCollection<string>? replacing = null) =>
        ActivateCore(package, approvedDependencyHashes, startup: false, replacing ?? []);

    private PluginActivationResult ActivateCore(PluginPackage package, IReadOnlySet<string> approvedDependencyHashes, bool startup, IReadOnlyCollection<string>? replacing = null)
    {
        var result = ActivateLocked(package, approvedDependencyHashes, startup, replacing);
        if (result.Outcome is PluginActivationOutcome.Activated or PluginActivationOutcome.Failed)
            ContextIndex.Core.Diagnostics.ProductMetrics.PluginLoad(result.Outcome == PluginActivationOutcome.Activated, reload: replacing is { Count: > 0 });
        // The licence check the plugin registered runs once right after the activation, in the background (at startup once the host's services
        // exist: RunUnreportedLicenseChecksAsync). A licence installed before the approval is evaluated here.
        if (result.Outcome == PluginActivationOutcome.Activated && !startup && result.Runtime?.PluginId is { } activated)
            ScheduleLicenseCheck(activated, "activation");
        return result;
    }

    private PluginActivationResult ActivateLocked(PluginPackage package, IReadOnlySet<string> approvedDependencyHashes, bool startup, IReadOnlyCollection<string>? replacing)
    {
        replacing ??= [];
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

            // Declared permissions (plugin API 1.6): no plugin code runs while a required permission is pending or denied.
            var permissions = EvaluatePermissions(package);
            if (!permissions.Loadable)
            {
                if (existing is { State: PluginRuntimeState.Failed }) entries.Remove(package.Sha256);
                var missing = permissions.Items.Where(i => !i.Optional && !i.IsGranted).Select(i => $"{i.Id} ({i.State})").ToList();
                var refusal = (permissions.Summary == PluginPermissionSummaries.Denied
                    ? "The plugin stays disabled: an administrator denied a permission it needs: "
                    : "The plugin is not loaded until an administrator decides on the permissions it needs: ") + string.Join(", ", missing.Take(10)) + ".";
                if (startup) Event("plugin.load-failed", package, false, refusal);
                logger.LogWarning("Plugin {File} was not loaded: {Reason}", package.RelativePath, refusal);
                return new PluginActivationResult(PluginActivationOutcome.PermissionsRequired, refusal, null);
            }

            LoadedPlugin loaded;
            try
            {
                var verification = PluginPackageSignatures.Verify(package, this.PluginsDirectory, _ => null);
                if (!this.AcceptsSigner(verification))
                    throw new PluginLoadException(ContextIndex.Core.Text.ServiceMessages.PluginFirstPartyRequired);
                var firstParty = new PluginCompatibility(this.Options).IsFirstParty(verification);
                if (!this.Build.Allows(package.Manifest?.Builds))
                {
                    const string reason = Core.Text.ServiceMessages.PluginBuildRefused;
                    Event("plugin.refused-unofficial-build", package, false, "installed -> inactive: " + reason);
                    var refused = Record(package, PluginRuntimeState.Failed, null, reason);
                    return new(PluginActivationOutcome.Failed, reason, Describe(refused));
                }
                // First-party plugins run while the plugin API they need is present; only the signed catalog blocks a version (revoked,
                // withdrawn, below its minimum version).
                if (firstParty && PluginCompatibility.FirstParty(package.Manifest, Releases.Find(package.Manifest?.Id)) is { Compatible: false } blocked)
                {
                    Event("plugin.compatibility.blocked", package, false, $"load: {blocked.Code}: {blocked.Message}");
                    throw new PluginLoadException(blocked.Message!);
                }
                loaded = PluginLoader.Load(package, PluginsDirectory, approvedDependencyHashes, NativeCacheDirectory, forwardingLogger,
                    TimeSpan.FromSeconds(Math.Clamp(Options.RegistrationTimeoutSeconds, 1, 600)),
                    new PluginHostServices(this, package.Manifest?.Id ?? package.ExpectedPluginId, package.Sha256, package.Manifest?.Permissions,
                        package.Manifest?.UsageMeters,
                        // Usage meters by name only for packages signed with a first-party publisher key (the version lockstep's rule), never by id.
                        firstParty, package.Manifest?.Pricing));
            }
            catch (PluginLoadException ex)
            {
                licenseChecks.TryRemove(package.Sha256, out _);
                logger.LogError(ex, "Plugin {File} failed to load", package.RelativePath);
                var failed = Record(package, PluginRuntimeState.Failed, null, ex.Message);
                if (startup) Event("plugin.load-failed", package, false, ex.Message);
                return new PluginActivationResult(PluginActivationOutcome.Failed, ex.Message, Describe(failed));
            }

            var replaced = entries.Values
                .Where(e => replacing.Contains(e.Sha256) && e.Sha256 != package.Sha256 && e.State == PluginRuntimeState.Active && e.Loaded is not null
                            && !e.HasServiceContributions && !e.RevokedPendingRestart)
                .ToList();
            var conflict = FindConflict(loaded, replaced.Select(r => r.Sha256).ToHashSet(StringComparer.Ordinal));
            if (conflict is not null)
            {
                licenseChecks.TryRemove(package.Sha256, out _);
                TrackUnload(package.Sha256, loaded.PluginId, loaded.Version, loaded.ContextReference);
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
                licenseChecks.TryRemove(package.Sha256, out _);
                TrackUnload(package.Sha256, loaded.PluginId, loaded.Version, loaded.ContextReference);
                loaded.Unload();
                return new PluginActivationResult(PluginActivationOutcome.RestartRequired, RestartMessage(entry), Describe(entry));
            }

            var active = Record(package, PluginRuntimeState.Active, loaded, null);
            active.LoadedAtStartup = startup;
            var previous = new List<LoadedPlugin>();
            foreach (var old in replaced)
            {
                previous.Add(old.Loaded!);
                old.State = PluginRuntimeState.Unloaded;
                old.UnloadedContext = old.Loaded!.ContextReference;
                old.Loaded = null;
                old.ChangedAt = DateTimeOffset.UtcNow;
                licenseChecks.TryRemove(old.Sha256, out _);
                TrackUnload(old.Sha256, old.PluginId, old.Version, old.UnloadedContext);
            }
            // One atomic publication: new runs see the new version only, runs in progress keep the catalog they captured.
            Publish();
            foreach (var old in previous) old.Unload();
            logger.LogInformation("Loaded plugin {Plugin} {Version} from {File}", active.PluginId, active.Version, package.RelativePath);
            if (startup) Event("plugin.loaded", package, true, $"{active.PluginId} {active.Version}: {string.Join(", ", active.Contributions)}" + (startup ? " (startup)" : ""));
            var message = replaced.Count == 0
                ? "The plugin is active."
                : $"The plugin was updated to version {active.Version} without a restart: new indexing runs use it, runs in progress finish with version " +
                  $"{string.Join(", ", replaced.Select(r => r.Version).Distinct())}; the code of the earlier version stays in memory until ContextIndex restarts.";
            return new PluginActivationResult(PluginActivationOutcome.Activated, message, Describe(active));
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
                    licenseChecks.TryRemove(sha256, out _);
                    TrackUnload(sha256, entry.PluginId, entry.Version, loaded.ContextReference);
                    Publish();
                    loaded.Unload();
                    logger.LogInformation("Deactivated plugin {Plugin} ({File})", entry.PluginId, entry.RelativePath);
                    return new PluginActivationResult(PluginActivationOutcome.Deactivated,
                        "The plugin was deactivated; new indexing runs no longer use it. Runs in progress finish with it; its code stays in memory until ContextIndex restarts.", Describe(entry));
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

    /// <summary>True while events wait for <see cref="DrainEvents"/> (the audit flusher checks it before it opens a scope).</summary>
    public bool HasPendingEvents => !pendingEvents.IsEmpty;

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

    private string? FindConflict(LoadedPlugin loaded, IReadOnlySet<string> replaced)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var other in entries.Values.Where(e => e.State == PluginRuntimeState.Active && !e.RevokedPendingRestart && e.Loaded is not null
                                                        && e.Sha256 != loaded.Sha256 && !replaced.Contains(e.Sha256)))
        {
            foreach (var a in other.Loaded!.ContentAnalyzers) ids.Add("content:" + a.Id);
            foreach (var a in other.Loaded.CorpusAnalyzers) ids.Add("corpus:" + a.Id);
            foreach (var a in other.Loaded.DiagramParsers) ids.Add("diagram:" + a.Id);
            foreach (var a in other.Loaded.FragmentAnalyzers) ids.Add("fragment:" + a.Id);
            foreach (var a in other.Loaded.PlacementStrategies) ids.Add("placement:" + a.Id);
            foreach (var a in other.Loaded.EmbeddingPlacementStrategies) ids.Add("embedding-placement:" + a.Id);
            foreach (var a in other.Loaded.EmbeddingSchedulers) ids.Add("scheduler:" + a.Id);
            foreach (var entry in other.Loaded.Entries)
                if (loaded.Entries.Any(e => e.Id == entry.Id))
                    return $"Plugin id '{entry.Id}' is already provided by the active plugin {other.RelativePath}. Revoke that plugin first.";
        }
        var mine = loaded.ContentAnalyzers.Select(a => "content:" + a.Id)
            .Concat(loaded.CorpusAnalyzers.Select(a => "corpus:" + a.Id))
            .Concat(loaded.DiagramParsers.Select(a => "diagram:" + a.Id))
            .Concat(loaded.FragmentAnalyzers.Select(a => "fragment:" + a.Id))
            .Concat(loaded.PlacementStrategies.Select(a => "placement:" + a.Id))
            .Concat(loaded.EmbeddingPlacementStrategies.Select(a => "embedding-placement:" + a.Id))
            .Concat(loaded.EmbeddingSchedulers.Select(a => "scheduler:" + a.Id));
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
            // The verified manifest's version first: the same version the store compares and shows as installed. The plugin's own
            // IContextIndexPlugin.Version can be stale (Dark Mode 1.0.0 reported "1.0.0" in a package released as 0.9.0-dev).
            Version = package.Manifest?.Version ?? loaded?.Version ?? package.Version,
            Contributions = loaded?.Contributions ?? [],
            HasServiceContributions = loaded?.HasServiceContributions ?? false,
            Free = package.Manifest?.Pricing?.Model == PluginPricingModels.Free,
            Error = error,
        };
        entries[package.Sha256] = entry;
        return entry;
    }

    private void Publish()
    {
        PublishExtensions();
        var contributions = entries.Values
            .Where(e => e.State == PluginRuntimeState.Active && e.Loaded is not null)
            .OrderBy(e => e.RelativePath, StringComparer.Ordinal)
            .Select(e => new PluginAnalyzerContribution(e.PluginId ?? e.RelativePath, e.Version ?? "",
                e.Loaded!.ContentAnalyzers.ToList(), e.Loaded.CorpusAnalyzers.ToList(), e.Loaded.DiagramParsers.ToList(), e.Loaded.FragmentAnalyzers.ToList()))
            .ToList();
        current = new PluginAnalyzerSet(contributions);
        placements = entries.Values
            .Where(e => e.State == PluginRuntimeState.Active && e.Loaded is not null && !e.RevokedPendingRestart)
            .OrderBy(e => e.RelativePath, StringComparer.Ordinal)
            .SelectMany(e => e.Loaded!.PlacementStrategies.Select(s => new PluginPlacementContribution(e.PluginId ?? e.RelativePath, e.DisplayName ?? e.PluginId ?? e.RelativePath,
                e.Version ?? "", s, e.Loaded.Host)))
            .ToList();
        embeddingPlacements = entries.Values
            .Where(e => e.State == PluginRuntimeState.Active && e.Loaded is not null && !e.RevokedPendingRestart)
            .OrderBy(e => e.RelativePath, StringComparer.Ordinal)
            .SelectMany(e => e.Loaded!.EmbeddingPlacementStrategies.Select(s => new PluginEmbeddingPlacementContribution(e.PluginId ?? e.RelativePath,
                e.DisplayName ?? e.PluginId ?? e.RelativePath, e.Version ?? "", s, e.Loaded.Host)))
            .ToList();
        indexing = entries.Values
            .Where(e => e.State == PluginRuntimeState.Active && e.Loaded is not null && !e.RevokedPendingRestart
                        && (e.Loaded.EmbeddingSchedulers.Count > 0 || e.Loaded.ProgressObservers.Count > 0))
            .OrderBy(e => e.RelativePath, StringComparer.Ordinal)
            .Select(e => new PluginIndexingContribution(e.PluginId ?? e.RelativePath, e.DisplayName ?? e.PluginId ?? e.RelativePath, e.Version ?? "",
                e.Loaded!.EmbeddingSchedulers.ToList(), e.Loaded.ProgressObservers.ToList(), e.Loaded.Host))
            .ToList();
    }

    private void TrackUnload(string sha256, string? pluginId, string? version, WeakReference context) =>
        unloading.Add(new PendingUnload(sha256, pluginId, version, context, DateTimeOffset.UtcNow));

    /// <summary>
    /// Load contexts that were unloaded but are still alive. Plugin load contexts are not collectible (a runtime defect corrupts memory
    /// when one is collected, see <see cref="PluginLoader.PluginLoadContext"/>), so every replaced or deactivated version stays listed until
    /// ContextIndex restarts. With <paramref name="collect"/> a few garbage collections are run first, only when a collectible context is
    /// pending: such a context stays alive while something references it (a run in progress, a thread or a static subscription of the plugin).
    /// </summary>
    public IReadOnlyList<PluginUnloadInfo> PendingUnloads(bool collect)
    {
        bool pending;
        lock (sync) pending = unloading.Count > 0;
        if (collect && pending)
        {
            for (var i = 0; i < 3; i++)
            {
                // Collections cannot release a context that is not collectible: do not stop every thread of the process for nothing.
                lock (sync) if (unloading.All(u => u.Context.Target is not System.Runtime.Loader.AssemblyLoadContext { IsCollectible: true })) break;
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        lock (sync)
        {
            unloading.RemoveAll(u => !u.Context.IsAlive);
            return unloading.Select(u => new PluginUnloadInfo(u.Sha256, u.PluginId, u.Version, u.Since)).ToList();
        }
    }

    /// <summary>Stores the license status a plugin reported.</summary>
    internal void RecordLicenseStatus(string pluginId, PluginLicenseStatus status)
    {
        licenseStatuses[pluginId] = status;
        if (services is null) provisionalLicenseStatuses[pluginId] = true;
        else provisionalLicenseStatuses.TryRemove(pluginId, out _);
    }

    /// <summary>True when the plugin's latest licence report came before the host had started (it is checked again once it has).</summary>
    public bool IsLicenseStatusProvisional(string pluginId) => provisionalLicenseStatuses.ContainsKey(pluginId);

    /// <summary>
    /// A reported <see cref="PluginLicenseStates.Invalid"/> state at least this old is checked again by the licence passes (the retries after the
    /// start, the hourly pass): it is also what a check that failed reports (the licence file or the database could not be read while the host
    /// was busy starting), and the host calls no licensed work of the plugin while it holds that state, so nothing else would check it again.
    /// The other refusals (missing, expired, wrong instance, tampering, ...) are states of the licence itself and are not repeated.
    /// </summary>
    public static readonly TimeSpan InvalidRecheckAfter = TimeSpan.FromSeconds(5);

    /// <summary>True when the licence passes check this plugin again: never reported, reported before the start, or reported invalid a while ago.</summary>
    private bool LicenseCheckDue(string pluginId, DateTimeOffset now) => ReportedLicenseStatus(pluginId) is not { } reported || IsLicenseStatusProvisional(pluginId)
        || reported.State == PluginLicenseStates.Invalid && now - reported.CheckedAt >= InvalidRecheckAfter;

    /// <summary>
    /// Free plugins need a valid licence to run (owner decision 2026-12-03): a free-plugin licence the ContextIndex Cloud issues and renews
    /// automatically, or any other valid licence of the plugin. Set from the cloud's release switch (<c>ContextIndex:Commerce:Enabled</c>):
    /// without the cloud (offline installations) no free licence can be obtained, so free plugins run without one as before.
    /// </summary>
    public bool FreeLicensesEnforced { get; set; }

    /// <summary>True when the active plugin is free and needs its free licence (<see cref="FreeLicensesEnforced"/>).</summary>
    public bool NeedsFreeLicense(string pluginId) => FreeLicensesEnforced && IsFree(pluginId);

    /// <summary>The host's verdict on the installed licence of a free plugin (null before the first evaluation).</summary>
    public PluginLicenseStatus? HostLicenseStatus(string pluginId) => hostLicenseStatuses.TryGetValue(pluginId, out var status) ? status : null;

    /// <summary>
    /// Records the host's verdict on a free plugin's licence; a change of its usability (and the first verdict) is audited as
    /// <c>plugin.free-license.state-changed</c> (old → new state, actor system).
    /// </summary>
    internal void RecordHostLicenseStatus(string pluginId, PluginLicenseStatus status)
    {
        var previous = HostLicenseStatus(pluginId);
        hostLicenseStatuses[pluginId] = status;
        if (previous is not null && previous.IsUsable == status.IsUsable && previous.State == status.State) return;
        pendingEvents.Enqueue(new PluginRuntimeEvent("plugin.free-license.state-changed", pluginId, true,
            $"free plugin licence: {previous?.State ?? "unchecked"} → {status.State}" + (status.ValidUntil is { } until ? $" (valid until {until:u})" : "") +
            (status.IsUsable ? "; the plugin works" : "; the plugin is loaded but inactive until it has a valid licence") +
            (status.Message is { Length: > 0 } message ? " - " + (message.Length > 300 ? message[..300] : message) : ""), DateTimeOffset.UtcNow));
        (services?.GetService(typeof(ContextIndex.Core.Usage.FeatureUsageCounters)) as ContextIndex.Core.Usage.FeatureUsageCounters)
            ?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "plugin-license.free." + (status.IsUsable ? "active" : "inactive"));
    }

    /// <summary>Tests only: the host's verdict on a free plugin's licence without an installed licence file.</summary>
    internal void RecordHostLicenseStatusForTests(string pluginId, PluginLicenseStatus status) => RecordHostLicenseStatus(pluginId, status);

    /// <summary>Evaluates the installed licence of a free plugin with the host's verifier (the same rules as the plugins' own licence guard).</summary>
    private async Task<PluginLicenseStatus?> EvaluateFreeLicenseAsync(string pluginId, CancellationToken cancellationToken)
    {
        if (!NeedsFreeLicense(pluginId) || services?.GetService(typeof(Microsoft.Extensions.DependencyInjection.IServiceScopeFactory))
                is not Microsoft.Extensions.DependencyInjection.IServiceScopeFactory scopes) return null;
        try
        {
            await using var scope = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateAsyncScope(scopes);
            if (scope.ServiceProvider.GetService(typeof(PluginLicenseService)) is not PluginLicenseService licenses) return null;
            var status = await licenses.EvaluateHostAsync(pluginId, cancellationToken).ConfigureAwait(false);
            RecordHostLicenseStatus(pluginId, status);
            return status;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Evaluating the licence of the free plugin {Plugin} failed", LogText.OneLine(pluginId));
            return null;
        }
    }

    internal void SetLicenseCheck(string sha256, string pluginId, Func<CancellationToken, Task<PluginLicenseStatus>> check) => licenseChecks[sha256] = (pluginId, check);

    /// <summary>
    /// Tests only: registers an active plugin without loaded code that checks its licence (a paid plugin, or a free one with a licence guard),
    /// so the licence gates (<see cref="RequiresLicense"/>, <see cref="LicenseRefusal"/>) apply to it as to a loaded plugin.
    /// </summary>
    internal void RegisterLicensedPluginForTests(string sha256, string pluginId, bool free = false)
    {
        lock (sync)
            entries[sha256] = new Entry { Sha256 = sha256, RelativePath = pluginId + "/" + pluginId + ".dll", State = PluginRuntimeState.Active, PluginId = pluginId, Free = free };
        SetLicenseCheck(sha256, pluginId, _ => Task.FromResult(ReportedLicenseStatus(pluginId) ?? new PluginLicenseStatus(PluginLicenseStates.Missing, null, Clock.GetUtcNow())));
    }

    /// <summary>Tests only: registers an active free plugin without loaded code and without a licence check (like a theme plugin).</summary>
    internal void RegisterFreePluginForTests(string sha256, string pluginId)
    {
        lock (sync)
            entries[sha256] = new Entry { Sha256 = sha256, RelativePath = pluginId + "/" + pluginId + ".dll", State = PluginRuntimeState.Active, PluginId = pluginId, Free = true };
    }

    /// <summary>The latest license status the plugin itself reported (null when it never reported one).</summary>
    public PluginLicenseStatus? ReportedLicenseStatus(string pluginId) => licenseStatuses.TryGetValue(pluginId, out var status) ? status : null;

    /// <summary>
    /// The licence status the gates use: what the plugin reported; for a free plugin that needs its free licence the usable one of the plugin's
    /// report and the host's verdict (else the host's verdict, else the plugin's report). Null when nothing was evaluated yet.
    /// </summary>
    public PluginLicenseStatus? LicenseStatus(string pluginId)
    {
        var reported = ReportedLicenseStatus(pluginId);
        if (!NeedsFreeLicense(pluginId)) return reported;
        var host = HostLicenseStatus(pluginId);
        return reported is { IsUsable: true } ? reported : host ?? reported;
    }

    /// <summary>True when the active plugin with this id declares itself free in its manifest (<c>pricing.model</c> <c>free</c>).</summary>
    public bool IsFree(string pluginId)
    {
        lock (sync)
            return entries.Values.Any(e => e.PluginId == pluginId && e.State == PluginRuntimeState.Active && e.Free);
    }

    /// <summary>
    /// True when the plugin's work depends on its licence: it registered a licence check and is not free, or it is free and needs its free
    /// licence (<see cref="FreeLicensesEnforced"/>). Without the cloud a free plugin with a licence guard is usable without a licence; its
    /// check still runs and reports its state.
    /// </summary>
    public bool RequiresLicense(string pluginId) => NeedsFreeLicense(pluginId) || HasLicenseCheck(pluginId) && !IsFree(pluginId);

    /// <summary>True while a licence check of the plugin runs (after its activation, an upload, the hourly pass).</summary>
    public bool IsCheckingLicense(string pluginId) => runningChecks.TryGetValue(pluginId, out var count) && count > 0;

    /// <summary>
    /// Why a licensed plugin may not work now (null: it may): no licence yet (with what to do), a trial that ended, another state, or a check
    /// that is still running or got no answer. Free plugins and plugins without a licence check always may.
    /// </summary>
    public string? LicenseRefusal(string pluginId)
    {
        if (!RequiresLicense(pluginId)) return null;
        var status = LicenseStatus(pluginId);
        if (status is null)
            return IsCheckingLicense(pluginId)
                ? "The plugin's licence is being checked."
                : "The plugin's licence has not been checked yet: it is checked after the start and every hour (a check that got no answer is repeated).";
        if (status.IsUsable) return null;
        if (NeedsFreeLicense(pluginId))
            return status.State switch
            {
                PluginLicenseStates.Missing => "This free plugin needs its free licence for this computer: ContextIndex requests it automatically while online, " +
                                               "or choose Get the free licence on its card under Administration → Plugins.",
                PluginLicenseStates.Expired => "The free licence of this plugin expired: ContextIndex renews it automatically while online, " +
                                               "or choose Get the free licence on its card under Administration → Plugins (every setting is kept).",
                _ => $"The free licence of this plugin is {status.State}: choose Get the free licence on its card under Administration → Plugins.",
            };
        return status.State switch
        {
            PluginLicenseStates.Missing => "The plugin needs a licence: install a licence file or start a trial on its card under Administration → Plugins.",
            PluginLicenseStates.TrialEnded => "The plugin's trial ended: install a licence to use it again (every setting is kept).",
            _ => $"The plugin's licence is {status.State}.",
        };
    }

    /// <summary>
    /// The active plugins the licence passes check now: every licensed plugin that has not reported a licence state yet, reported it before the
    /// host had started, or reported <see cref="PluginLicenseStates.Invalid"/> at least <see cref="InvalidRecheckAfter"/> ago; free plugins that
    /// need their free licence (<see cref="FreeLicensesEnforced"/>) and were not evaluated in the last 50 minutes.
    /// </summary>
    public IReadOnlyList<string> LicenseChecksDue()
    {
        var now = Clock.GetUtcNow();
        lock (sync)
            return licenseChecks.Where(c => entries.TryGetValue(c.Key, out var e) && e.State == PluginRuntimeState.Active).Select(c => c.Value.PluginId)
                .Distinct(StringComparer.Ordinal).Where(id => LicenseCheckDue(id, now))
                // Free plugins that need their free licence: evaluated at the start and again every pass (an expiry happens offline too).
                .Concat(FreeLicensesEnforced
                    ? entries.Values.Where(e => e.State == PluginRuntimeState.Active && e.Free && e.PluginId is not null).Select(e => e.PluginId!)
                        .Where(id => HostLicenseStatus(id) is not { } host || now - host.CheckedAt >= TimeSpan.FromMinutes(50))
                    : [])
                .Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Runs the licence check of every plugin of <see cref="LicenseChecksDue"/> (startup, once the host's services exist, and its retries;
    /// the hourly licence pass). Returns the number of checks run.
    /// </summary>
    public async Task<int> RunUnreportedLicenseChecksAsync(string trigger, CancellationToken cancellationToken)
    {
        var ids = LicenseChecksDue();
        // Every plugin of the pass counts as being checked until its own check has run.
        foreach (var id in ids) runningChecks.AddOrUpdate(id, 1, (_, c) => c + 1);
        try
        {
            foreach (var id in ids)
            {
                try
                {
                    if (!cancellationToken.IsCancellationRequested) await CheckAndRecordAsync(id, trigger, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    runningChecks.AddOrUpdate(id, 0, (_, c) => Math.Max(0, c - 1));
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        return ids.Count;
    }

    private void ScheduleLicenseCheck(string pluginId, string trigger)
    {
        if (!HasLicenseCheck(pluginId) && !NeedsFreeLicense(pluginId)) return;
        var token = lifetime.Token;
        runningChecks.AddOrUpdate(pluginId, 1, (_, c) => c + 1);
        _ = Task.Run(async () =>
        {
            try { await CheckAndRecordAsync(pluginId, trigger, token).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "The licence check of plugin {Plugin} after its activation failed", pluginId); }
            finally { runningChecks.AddOrUpdate(pluginId, 0, (_, c) => Math.Max(0, c - 1)); }
        }, CancellationToken.None);
    }

    /// <summary>Runs the check and records an audit event (actor system) and a usage meter with the outcome.</summary>
    private async Task CheckAndRecordAsync(string pluginId, string trigger, CancellationToken cancellationToken)
    {
        var status = await RunLicenseCheckAsync(pluginId, cancellationToken).ConfigureAwait(false);
        var free = IsFree(pluginId);
        var enforced = NeedsFreeLicense(pluginId);
        var outcome = status is null ? "no-answer" : free && !enforced ? "free" : status.IsUsable ? (status.Trial ? "trial" : free ? "free-licensed" : "usable")
            : status.State == PluginLicenseStates.Missing ? (free ? "free-missing" : "missing") : "refused";
        pendingEvents.Enqueue(new PluginRuntimeEvent("plugin.license.checked", pluginId, status is not null,
            $"licence check after {trigger}: {(status is null ? "no answer within 10 seconds" : status.State + (status.Trial ? " (trial)" : ""))}" +
            (free ? enforced ? "; free plugin, it needs its free licence" : "; free plugin, no licence required without the ContextIndex Cloud" : ""), DateTimeOffset.UtcNow));
        (services?.GetService(typeof(ContextIndex.Core.Usage.FeatureUsageCounters)) as ContextIndex.Core.Usage.FeatureUsageCounters)
            ?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "plugin-license.activation-check." + outcome);
    }

    /// <summary>True when an active plugin with this id registered a license check (it is a licensed plugin).</summary>
    public bool HasLicenseCheck(string pluginId)
    {
        lock (sync)
            return licenseChecks.Any(c => c.Value.PluginId == pluginId && entries.TryGetValue(c.Key, out var e) && e.State == PluginRuntimeState.Active);
    }

    /// <summary>
    /// Asks the active plugin with this id to re-evaluate its license (after an upload or removal); at most 10 seconds. Returns the
    /// status, or null when the plugin has no license check or did not answer in time.
    /// </summary>
    public async Task<PluginLicenseStatus?> RunLicenseCheckAsync(string pluginId, CancellationToken cancellationToken)
    {
        Func<CancellationToken, Task<PluginLicenseStatus>>? check;
        lock (sync)
            check = licenseChecks.Where(c => c.Value.PluginId == pluginId && entries.TryGetValue(c.Key, out var e) && e.State == PluginRuntimeState.Active)
                .Select(c => c.Value.Check).FirstOrDefault();
        if (check is null) return await EvaluateFreeLicenseAsync(pluginId, cancellationToken).ConfigureAwait(false);
        // Checks of one plugin run one after another: the result of the latest trigger (an upload after the activation) is the one recorded.
        var gate = checkGates.GetOrAdd(pluginId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        runningChecks.AddOrUpdate(pluginId, 1, (_, c) => c + 1);
        try
        {
            var reported = await RunCheckAsync(pluginId, check, cancellationToken).ConfigureAwait(false);
            // A free plugin with its own licence guard: the host's verdict counts too (either usable one lets it work).
            var host = await EvaluateFreeLicenseAsync(pluginId, cancellationToken).ConfigureAwait(false);
            return reported is { IsUsable: true } || host is null ? reported : host;
        }
        finally
        {
            runningChecks.AddOrUpdate(pluginId, 0, (_, c) => Math.Max(0, c - 1));
            gate.Release();
        }
    }

    private async Task<PluginLicenseStatus?> RunCheckAsync(string pluginId, Func<CancellationToken, Task<PluginLicenseStatus>> check, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var task = Task.Run(() => check(timeout.Token), CancellationToken.None);
            var completed = await Task.WhenAny(task, Task.Delay(Timeout.InfiniteTimeSpan, timeout.Token)).ConfigureAwait(false);
            if (completed != task)
            {
                _ = task.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
                return null;
            }
            var status = PluginHostServices.Sanitize(await task.ConfigureAwait(false));
            RecordLicenseStatus(pluginId, status);
            return status;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The license check of plugin {Plugin} failed", LogText.OneLine(pluginId));
            return null;
        }
    }

    private void Event(string action, PluginPackage package, bool success, string details) =>
        pendingEvents.Enqueue(new PluginRuntimeEvent(action, $"{package.RelativePath} (sha256 {package.Sha256})", success, details, DateTimeOffset.UtcNow));

    private static string RestartMessage(Entry entry) =>
        $"The plugin contributes {string.Join(", ", entry.Contributions.Where(c => c.StartsWith("source-connector:", StringComparison.Ordinal) || c.StartsWith("embedding-provider:", StringComparison.Ordinal)))}, " +
        "which are registered when ContextIndex starts. Restart ContextIndex to activate it.";

    /// <summary>
    /// Disposed with the host's container: the runtime lets go of the host. The load contexts of loaded plugins stay loaded (their code may
    /// still be referenced) and keep their logger, which then no longer leads to this runtime, its services and the stopped host (each host
    /// of the integration tests stayed reachable through them).
    /// </summary>
    public void Dispose()
    {
        try { lifetime.Cancel(); }
        catch (ObjectDisposedException) { }
        forwardingLogger.Detach();
        services = null;
        logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    }

    /// <summary>Load contexts log lazily (dependency resolution): always forward to the current logger (none once the runtime is disposed).</summary>
    private sealed class ForwardingLogger(PluginRuntime runtime) : ILogger
    {
        private volatile PluginRuntime? runtime = runtime;

        private ILogger Current => runtime?.logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public void Detach() => runtime = null;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => Current.BeginScope(state);
        public bool IsEnabled(LogLevel logLevel) => Current.IsEnabled(logLevel);
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Current.Log(logLevel, eventId, state, exception, formatter);
    }

    private static PluginRuntimeInfo Describe(Entry e) => new(
        e.Sha256, e.RelativePath, e.State, e.PluginId, e.DisplayName, e.Version, e.Contributions, e.HasServiceContributions,
        e.RevokedPendingRestart, e.LoadedAtStartup, e.State == PluginRuntimeState.Unloaded && e.UnloadedContext?.IsAlive == true, e.Error, e.ChangedAt);
}
