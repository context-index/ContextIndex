// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Plugins;
using System.Text.RegularExpressions;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>Plugin status values reported by the API and shown in the UI.</summary>
public static class PluginStatuses
{
    /// <summary>Plugin loading is switched off by the deployment (<c>ContextIndex:Plugins:Enabled = false</c>).</summary>
    public const string BlockedByConfiguration = "blocked-by-configuration";
    public const string NotApproved = "not-approved";
    /// <summary>A file of the package differs from the approved one: review and approve again.</summary>
    public const string Changed = "changed";
    /// <summary>Approved but not loaded (use re-scan to activate it).</summary>
    public const string Approved = "approved";
    public const string Active = "active";
    public const string Failed = "failed";
    /// <summary>The change (activation or deactivation) takes effect after a restart.</summary>
    public const string RequiresRestart = "requires-restart";
    /// <summary>A new version of an active plugin is installed: the active version keeps running until the new one is approved.</summary>
    public const string UpdateAvailable = "update-available";
    /// <summary>Approved, but a permission the plugin needs is not decided yet (plugin API 1.6): it is not loaded.</summary>
    public const string PermissionsPending = "permissions-pending";
    /// <summary>Approved, but an administrator denied a permission the plugin needs: it stays disabled.</summary>
    public const string PermissionsDenied = "permissions-denied";
}

public sealed record PluginDependencyInfo(string Path, string Sha256, long SizeBytes, bool Approved);

public sealed record PluginApprovalInfo(
    Guid? Id,
    string Source,
    string? PluginId,
    string? DisplayName,
    string? Version,
    string? Path,
    string Sha256,
    string? ManifestSha256,
    IReadOnlyList<PluginFile> Dependencies,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    string? Note,
    bool MatchesDiscoveredFile);

public sealed record PluginInfo(
    string Path,
    string Sha256,
    long SizeBytes,
    string ManifestSha256,
    string Status,
    string? StatusDetail,
    string ExpectedPluginId,
    string? PluginId,
    string? DisplayName,
    string? Version,
    string? AssemblyName,
    string? ApprovalSource,
    PluginApprovalInfo? Approval,
    IReadOnlyList<PluginDependencyInfo> Dependencies,
    IReadOnlyList<string> Contributions,
    bool ContributesServices,
    bool FileOnDisk,
    bool UnloadPending,
    bool CanApprove,
    bool CanRevoke,
    string? Folder = null,
    bool CanUninstall = false,
    PluginPackageVerificationInfo? Verification = null,
    PluginLicenseInfo? License = null,
    string? ActiveVersion = null,
    string? Publisher = null,
    string? PermissionSummary = null,
    IReadOnlyList<PluginPermissionInfo>? Permissions = null,
    PluginCompatibilityInfo? Compatibility = null,
    PluginPricing? Pricing = null,
    IReadOnlyList<string>? Capabilities = null)
{
    public bool IsTest { get; init; }
    public string Builds { get; init; } = "official";
    public DateTimeOffset? InstalledAt { get; init; }

    /// <summary>
    /// "Share this plugin's usage statistics": the plugin follows the global usage statistics settings (the default); false: it is excluded from the
    /// report (<c>PUT /api/v1/admin/usage-statistics/plugins/{pluginId}</c>).
    /// </summary>
    public bool SharesUsageStatistics { get; init; } = true;

    /// <summary>Usage statistics and their feature usage are on: a plugin that shares its usage statistics is part of the next report.</summary>
    public bool UsageStatisticsActive { get; init; } = true;
    private PluginLifecycle? lifecycle;
    public PluginLifecycle Lifecycle
    {
        get => this.lifecycle ?? PluginLifecycle.Describe(this, []);
        init => this.lifecycle = value;
    }

    /// <summary>The manifest declares the plugin free (<c>pricing.model</c> <c>free</c>).</summary>
    public bool Free => Pricing?.Model == PluginPricingModels.Free;

    /// <summary>
    /// A free plugin needs its free licence to run (<see cref="PluginRuntime.FreeLicensesEnforced"/>: while the ContextIndex Cloud is on);
    /// without it a free plugin needs no licence.
    /// </summary>
    public bool FreeLicenseRequired { get; init; }
}

public sealed record PluginOverview(
    bool LoadingEnabled,
    string Directory,
    int ConfigurationApprovalCount,
    IReadOnlyList<PluginInfo> Plugins,
    IReadOnlyList<PluginApprovalInfo> Approvals,
    IReadOnlyList<string> Warnings,
    string? InstanceId = null,
    PluginPackagePolicy? PackagePolicy = null,
    IReadOnlyList<PluginUnloadInfo>? PendingUnloads = null);

/// <summary>Approve one discovered plugin. The hashes and the plugin id must match what the administrator reviewed.</summary>
/// <param name="Permissions">
/// Decisions on the permissions the manifest declares (plugin API 1.6). Every permission that is still pending must be decided; earlier
/// decisions of the same plugin carry over and can be changed here. A denied required permission keeps the plugin disabled.
/// </param>
public sealed record ApprovePluginRequest(string Path, string Sha256, string ManifestSha256, string? ConfirmPluginId = null, string? Note = null,
    IReadOnlyList<PluginPermissionDecision>? Permissions = null, bool Reviewed = false);

public sealed record PluginActionResult(string Outcome, string Message, PluginInfo? Plugin, bool ReindexRecommended);

public sealed record PluginReindexRequest(bool FullRebuild = false);

public sealed record PluginReindexResult(int Queued, IReadOnlyList<string> ProjectIds, bool FullRebuild);

/// <summary>
/// Administration of plugin approvals (database), activation and re-indexing. Every operation requires an administrator
/// (API keys are rejected), is serialized, and writes audit entries. Approving re-reads and hashes the plugin files and only
/// proceeds when the hashes still equal what the administrator reviewed; the bytes that were hashed are the bytes loaded.
/// </summary>
public sealed partial class PluginAdministrationService(
    ContextIndexDbContext db,
    PluginRuntime runtime,
    IAuditLog audit,
    IIndexingCoordinator coordinator,
    PluginTrustStore trust,
    PluginLicenseService licenses,
    InstanceIdentity identity,
    ILogger<PluginAdministrationService> logger,
    ExtensionPointHost extensionPoints,
    IUiContributions ui,
    PluginCatalogService catalog,
    ContextIndex.Infrastructure.Cloud.CloudStateStore cloudState,
    ContextIndex.Infrastructure.Configuration.ContextIndexOptions options,
    FeatureUsageCounters? usage = null)
{
    public const int MaxNoteLength = 1000;
    public const string ReindexHint =
        "Files the plugin analyzes are re-analyzed by the next indexing run of each project (incremental runs detect the changed analyzer set); " +
        "folders must include the plugin's file extensions.";

    public async Task<PluginOverview> GetOverviewAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        try { await FlushRuntimeEventsAsync(cancellationToken); }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            logger.LogWarning(ex, "Plugin audit events could not be written");
        }
        PluginOverview overview;
        await runtime.OperationGate.WaitAsync(cancellationToken);
        try
        {
            overview = await BuildOverviewAsync(runtime.Scan(), cancellationToken);
        }
        finally
        {
            runtime.OperationGate.Release();
        }
        return await WithLifecycleAsync(scope, overview, cancellationToken);
    }

    public async Task<PluginActionResult> ApproveAsync(AccessScope scope, ApprovePluginRequest request, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        Validate(request);
        using var notify = runtime.NotifyWhenDone(PluginChangeReasons.Approved, request.ConfirmPluginId);
        if (!runtime.Options.Enabled)
            throw new InvalidOperationException("Plugin loading is disabled (ContextIndex:Plugins:Enabled = false). Enable it in the deployment configuration first.");
        await runtime.OperationGate.WaitAsync(cancellationToken);
        try
        {
            var scan = runtime.Scan();
            var package = scan.Packages.FirstOrDefault(p => string.Equals(p.RelativePath, request.Path, StringComparison.Ordinal))
                          ?? throw new NotFoundException("No plugin assembly with this path was found in the plugins directory.");
            if (!string.Equals(package.Sha256, request.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"The plugin assembly changed since it was displayed (SHA-256 is now {package.Sha256}). Review it again before approving.");
            if (!string.Equals(package.ManifestSha256, request.ManifestSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The plugin's dependency files changed since they were displayed. Review them again before approving.");
            if (request.ConfirmPluginId is { } typed && !string.Equals(typed.Trim(), package.ExpectedPluginId, StringComparison.Ordinal))
                throw ValidationException.For("confirmPluginId", $"Type the plugin id '{package.ExpectedPluginId}' exactly to confirm the approval.");

            var id = package.Manifest?.Id ?? package.ExpectedPluginId;
            if (await cloudState.TestPackageAsync(db, id, package.Sha256, cancellationToken) is { } artifact &&
                await cloudState.CurrentPackageAsync(id, artifact, cancellationToken) is null)
                throw ValidationException.For("pluginId", ContextIndex.Core.Text.ServiceMessages.CloudDownloadUnknown);
            var approvals = await ApprovalsAsync(cancellationToken);
            var evaluation = runtime.Evaluate(package, approvals);
            if (evaluation.Source == PluginApprovalSource.Configuration)
                throw new InvalidOperationException("This plugin is already approved by configuration (ContextIndex:Plugins:ApprovedSha256).");
            if (evaluation.IsApproved)
                throw new InvalidOperationException("This plugin is already approved.");
            var verification = await VerifyAsync(package, await trust.LookupAsync(cancellationToken));
            if (!runtime.AcceptsSigner(verification))
                throw ValidationException.For("package", ContextIndex.Core.Text.ServiceMessages.PluginFirstPartyRequired);
            if (request.Reviewed && !new PluginCompatibility(runtime.Options).IsFirstParty(verification))
                throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["confirmPluginId"] = ["Type the plugin id to confirm the approval."] });
            // Declared permissions (plugin API 1.6): the administrator decides every pending one together with the files.
            var declaredPermissions = ManifestOf(package)?.Permissions is { IsEmpty: false } declared ? declared : null;
            var decisions = request.Permissions ?? [];
            if (declaredPermissions is null && decisions.Count > 0)
                throw ValidationException.For("permissions", "The plugin declares no permissions.");
            IReadOnlyList<PlannedDecision> permissionPlan = [];
            if (declaredPermissions is not null)
            {
                await runtime.Grants.ReloadAsync(db, DateTimeOffset.UtcNow, cancellationToken);
                var undecided = PluginPermissionEvaluator.Evaluate(declaredPermissions, runtime.Grants.For(package.Manifest!.Id!)).Items
                    .Where(i => i.State == PluginPermissionStates.Pending && decisions.All(d => d.Id != i.Id)).Select(i => i.Id).ToList();
                if (undecided.Count > 0)
                    throw ValidationException.For("permissions", $"Grant or deny every permission the plugin asks for: {string.Join(", ", undecided.Take(10))}.");
                // Validated before anything is stored: a wrong decision refuses the whole approval.
                permissionPlan = await PlanDecisionsAsync(package.Manifest.Id!, declaredPermissions, decisions, cancellationToken);
            }

            // A new approval supersedes earlier approvals of the same file (changed assembly or dependencies) and of earlier versions
            // of the same plugin (an update).
            var now = DateTimeOffset.UtcNow;
            var pluginId = package.Manifest?.Id ?? package.ExpectedPluginId;
            var superseded = await db.PluginApprovals
                .Where(a => a.RevokedAt == null && (a.RelativePath == package.RelativePath || a.Sha256 == package.Sha256 || a.PluginId == pluginId))
                .ToListAsync(cancellationToken);
            foreach (var old in superseded)
            {
                old.RevokedAt = now;
                old.RevokedBy = scope.DisplayName + " (superseded)";
            }
            var approval = new PluginApproval
            {
                PluginId = package.ExpectedPluginId,
                DisplayName = package.DisplayName,
                Version = package.Version,
                AssemblyName = package.Metadata?.AssemblyName,
                RelativePath = package.RelativePath,
                Sha256 = package.Sha256,
                ManifestSha256 = package.ManifestSha256,
                Dependencies = package.Dependencies,
                SizeBytes = package.SizeBytes,
                ApprovedBy = scope.DisplayName,
                ApprovedById = scope.UserId,
                ApprovedAt = now,
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            };
            db.PluginApprovals.Add(approval);
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync(scope, "plugin.approved", package, true,
                $"{approval.PluginId} {approval.Version}; manifest {approval.ManifestSha256}; {package.Dependencies.Count} dependency file(s)" +
                (request.Reviewed ? "; confirmation: reviewed" : "; confirmation: typed-id") +
                (verification is null ? "" : $"; publisher {verification.State}" + (verification.Publisher is null ? "" : $" '{verification.Publisher}'") +
                    (verification.Fingerprint is null ? "" : $" ({verification.Fingerprint})")) +
                (superseded.Count > 0 ? $"; superseded {superseded.Count} earlier approval(s)" : "") +
                (approval.Note is null ? "" : "; note: " + approval.Note), cancellationToken);
            await ApplyDecisionsAsync(scope, package.Manifest?.Id ?? package.ExpectedPluginId, package.Manifest?.Version, permissionPlan, "; with the approval", cancellationToken);

            // Earlier versions that are still loaded lost their approval. Analyzer plugins are replaced atomically by the new version
            // (runs in progress finish with the old one); plugins contributing services are deactivated (they stay until a restart).
            var oldHashes = superseded.Where(o => o.Sha256 != package.Sha256 && !runtime.ConfigurationApprovals.Contains(o.Sha256)).Select(o => o.Sha256)
                .Concat(runtime.Describe().Where(r => r.PluginId == pluginId && r.Sha256 != package.Sha256 && !runtime.ConfigurationApprovals.Contains(r.Sha256)).Select(r => r.Sha256))
                .ToHashSet(StringComparer.Ordinal);
            var replacing = new List<string>();
            foreach (var oldHash in oldHashes)
            {
                var state = runtime.Describe(oldHash);
                if (state is { State: PluginRuntimeState.Active, HasServiceContributions: false, RevokedPendingRestart: false })
                {
                    replacing.Add(oldHash);
                    continue;
                }
                var deactivation = runtime.Deactivate(oldHash);
                if (deactivation.Outcome is PluginActivationOutcome.Deactivated or PluginActivationOutcome.DeactivationRequiresRestart)
                    await WriteAuditAsync(scope, deactivation.Outcome == PluginActivationOutcome.Deactivated ? "plugin.unloaded" : "plugin.restart-required",
                        $"{state?.RelativePath} (sha256 {oldHash})", true, "Superseded by a new approval. " + deactivation.Message, cancellationToken);
            }

            approvals = await ApprovalsAsync(cancellationToken);
            evaluation = runtime.Evaluate(package, approvals);
            var activation = runtime.Activate(package, evaluation.ApprovedDependencyHashes, replacing);
            await AuditActivationAsync(scope, package, activation, cancellationToken);
            if (activation.Outcome is PluginActivationOutcome.Failed or PluginActivationOutcome.PermissionsRequired && replacing.Count > 0)
            {
                // A failed update (or one whose permissions were denied) leaves the running version in place: restore its approval and
                // withdraw the new one.
                var restore = superseded.Where(o => replacing.Contains(o.Sha256)).ToList();
                foreach (var old in restore)
                {
                    old.RevokedAt = null;
                    old.RevokedBy = null;
                }
                var created = await db.PluginApprovals.FirstAsync(a => a.Id == approval.Id, cancellationToken);
                created.RevokedAt = DateTimeOffset.UtcNow;
                created.RevokedBy = scope.DisplayName + " (activation failed)";
                await db.SaveChangesAsync(cancellationToken);
                await WriteAuditAsync(scope, "plugin.update-rolled-back", package, false,
                    $"The new version could not be activated; version(s) {string.Join(", ", replacing.Select(h => runtime.Describe(h)?.Version).Distinct())} stay active. {activation.Message}",
                    cancellationToken);
                approvals = await ApprovalsAsync(cancellationToken);
                evaluation = runtime.Evaluate(package, approvals);
            }
            else
            {
                foreach (var oldHash in replacing)
                    await WriteAuditAsync(scope, "plugin.unloaded", $"{runtime.Describe(oldHash)?.RelativePath} (sha256 {oldHash})", true,
                        $"Replaced by version {activation.Runtime?.Version} without a restart.", cancellationToken);
            }
            var info = Build(package, evaluation, runtime.Describe(package.Sha256), approvals);
            return new PluginActionResult(Outcome(activation.Outcome), activation.Message, info,
                activation.Outcome is PluginActivationOutcome.Activated or PluginActivationOutcome.AlreadyActive);
        }
        finally
        {
            runtime.OperationGate.Release();
        }
    }

    public async Task<PluginActionResult> RevokeAsync(AccessScope scope, string sha256, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        if (!Sha256Pattern().IsMatch(sha256 ?? "")) throw ValidationException.For("sha256", "A SHA-256 hash has 64 hexadecimal characters.");
        var hash = sha256!.ToLowerInvariant();
        using var notify = runtime.NotifyWhenDone(PluginChangeReasons.Revoked);
        await runtime.OperationGate.WaitAsync(cancellationToken);
        try
        {
            var active = await db.PluginApprovals.Where(a => a.RevokedAt == null && a.Sha256 == hash).ToListAsync(cancellationToken);
            if (active.Count == 0)
            {
                if (runtime.ConfigurationApprovals.Contains(hash))
                    throw new InvalidOperationException("This plugin is approved by configuration (ContextIndex:Plugins:ApprovedSha256) and cannot be revoked here. " +
                                                        "Remove the hash from the configuration and restart ContextIndex.");
                throw new NotFoundException("There is no active approval for this SHA-256.");
            }
            var now = DateTimeOffset.UtcNow;
            foreach (var approval in active)
            {
                approval.RevokedAt = now;
                approval.RevokedBy = scope.DisplayName;
            }
            await db.SaveChangesAsync(cancellationToken);
            var first = active[0];
            var target = $"{first.RelativePath} (sha256 {hash})";
            await WriteAuditAsync(scope, "plugin.revoked", target, true, $"{first.PluginId} {first.Version}", cancellationToken);

            var scan = runtime.Scan();
            var package = scan.Packages.FirstOrDefault(p => p.Sha256 == hash);
            PluginActionResult result;
            if (runtime.ConfigurationApprovals.Contains(hash))
            {
                result = new PluginActionResult("still-approved-by-configuration",
                    "The database approval was revoked, but the plugin is still approved by configuration and stays active.", null, false);
            }
            else
            {
                var deactivation = runtime.Deactivate(hash);
                if (deactivation.Outcome is PluginActivationOutcome.Deactivated)
                    await WriteAuditAsync(scope, "plugin.unloaded", target, true, deactivation.Message, cancellationToken);
                else if (deactivation.Outcome is PluginActivationOutcome.DeactivationRequiresRestart)
                    await WriteAuditAsync(scope, "plugin.restart-required", target, true, deactivation.Message, cancellationToken);
                result = new PluginActionResult(Outcome(deactivation.Outcome), deactivation.Message, null,
                    deactivation.Outcome == PluginActivationOutcome.Deactivated);
            }
            var approvals = await ApprovalsAsync(cancellationToken);
            var info = package is not null
                ? Build(package, runtime.Evaluate(package, approvals), runtime.Describe(hash), approvals)
                : runtime.Describe(hash) is { } loaded ? BuildOrphan(loaded) : null;
            return result with { Plugin = info };
        }
        finally
        {
            runtime.OperationGate.Release();
        }
    }

    /// <summary>
    /// Re-scans the plugins directory and reconciles the runtime with the approvals: approved plugins that are not loaded
    /// (new files, earlier failures, approvals made on another server) are activated, and loaded plugins whose approval no
    /// longer exists are deactivated.
    /// </summary>
    public async Task<PluginOverview> RescanAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        using var notify = runtime.NotifyWhenDone(PluginChangeReasons.Rescanned);
        PluginOverview overview;
        await runtime.OperationGate.WaitAsync(cancellationToken);
        try
        {
            var scan = runtime.Scan();
            if (runtime.Options.Enabled)
            {
                var approvals = await ApprovalsAsync(cancellationToken);
                var approvedHashes = new HashSet<string>(runtime.ConfigurationApprovals, StringComparer.Ordinal);
                foreach (var approval in approvals) approvedHashes.Add(approval.Sha256);
                foreach (var loaded in runtime.Describe().Where(r => r.State == PluginRuntimeState.Active && !r.RevokedPendingRestart && !approvedHashes.Contains(r.Sha256)))
                {
                    var deactivation = runtime.Deactivate(loaded.Sha256);
                    await WriteAuditAsync(scope, deactivation.Outcome == PluginActivationOutcome.Deactivated ? "plugin.unloaded" : "plugin.restart-required",
                        $"{loaded.RelativePath} (sha256 {loaded.Sha256})", true, "Approval no longer exists. " + deactivation.Message, cancellationToken);
                }
                foreach (var package in scan.Packages)
                {
                    var evaluation = runtime.Evaluate(package, approvals);
                    var state = runtime.Describe(package.Sha256);
                    if (!evaluation.IsApproved || state is { State: PluginRuntimeState.Active or PluginRuntimeState.PendingRestart }) continue;
                    var id = package.Manifest?.Id ?? package.ExpectedPluginId;
                    if (await cloudState.TestPackageAsync(db, id, package.Sha256, cancellationToken) is { } artifact &&
                        await cloudState.CurrentPackageAsync(id, artifact, cancellationToken) is null) continue;
                    var activation = runtime.Activate(package, evaluation.ApprovedDependencyHashes);
                    await AuditActivationAsync(scope, package, activation, cancellationToken);
                }
            }
            await WriteAuditAsync(scope, "plugin.rescanned", runtime.PluginsDirectory, true, $"{scan.Packages.Count} plugin assembly(ies) found", cancellationToken);
            overview = await BuildOverviewAsync(scan, cancellationToken);
        }
        finally
        {
            runtime.OperationGate.Release();
        }
        return await WithLifecycleAsync(scope, overview, cancellationToken);
    }

    /// <summary>Queues an indexing run for every project so that files of newly supported (or no longer supported) types are re-analyzed.</summary>
    public async Task<PluginReindexResult> ReindexAllAsync(AccessScope scope, bool fullRebuild, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        var projects = await db.Projects.AsNoTracking().OrderBy(p => p.Id).Select(p => p.Id).ToListAsync(cancellationToken);
        foreach (var project in projects)
            await coordinator.EnqueueAsync(project, IndexTrigger.ConfigurationChange, fullRebuild, scope.DisplayName, cancellationToken);
        await WriteAuditAsync(scope, "plugin.reindex-requested", "all projects", true,
            $"{projects.Count} project(s), {(fullRebuild ? "full rebuild" : "incremental")}", cancellationToken);
        return new PluginReindexResult(projects.Count, projects, fullRebuild);
    }

    /// <summary>
    /// Writes the plugin events the runtime queued (startup loads, the licence checks after an activation or at startup) to the audit log,
    /// through <see cref="IAuditLog"/>: stored and mirrored to the structured log ("AUDIT plugin.license.checked ..."), like every other event.
    /// Events not written yet are queued again when the database fails.
    /// </summary>
    public async Task FlushRuntimeEventsAsync(CancellationToken cancellationToken)
    {
        var events = runtime.DrainEvents();
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            try
            {
                await audit.WriteAsync(new AuditEvent
                {
                    Timestamp = e.Timestamp, Actor = "system", Channel = AuditChannels.System, Action = e.Action, Target = Limit(e.Target, 512), Success = e.Success,
                    Details = Limit(AuditChanges.MaskDetails(e.Details) ?? "", 2000),
                }, cancellationToken);
            }
            catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException or OperationCanceledException)
            {
                foreach (var entry in db.ChangeTracker.Entries<AuditEvent>().Where(a => a.State == EntityState.Added).ToList()) entry.State = EntityState.Detached;
                runtime.RequeueEvents(events.Skip(i).ToList());
                throw;
            }
        }
    }

    public async Task<PluginLifecycle> GetLifecycleAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        var overview = await GetOverviewAsync(scope, cancellationToken);
        var plugin = overview.Plugins.FirstOrDefault(p => (p.PluginId ?? p.ExpectedPluginId) == pluginId)
            ?? throw new NotFoundException($"Plugin '{pluginId}' was not found.");
        usage?.Count(FeatureUsageKeys.Feature, "plugins.lifecycle.viewed");
        return plugin.Lifecycle;
    }

    private async Task<PluginOverview> VisibleInstalledAsync(PluginOverview overview, CancellationToken cancellationToken)
    {
        var restricted = await cloudState.TestPackagesAsync(db, cancellationToken);
        if (restricted.Count == 0) return overview;
        var visible = new List<PluginInfo>();
        foreach (var plugin in overview.Plugins)
        {
            var id = plugin.PluginId ?? plugin.ExpectedPluginId;
            var artifact = restricted.GetValueOrDefault(Cloud.CloudStateStore.TestPackageKey(id, plugin.Sha256));
            if (artifact is null) visible.Add(plugin);
            else if (await cloudState.CurrentPackageAsync(id, artifact, cancellationToken) is { } current)
                visible.Add(plugin with { IsTest = current.IsTest });
        }
        var hiddenPaths = overview.Plugins.ExceptBy(visible.Select(p => p.Path), p => p.Path).Select(p => p.Path).ToHashSet(StringComparer.Ordinal);
        return overview with
        {
            Plugins = visible, Approvals = overview.Approvals.Where(a => a.Path is null || !hiddenPaths.Contains(a.Path)).ToList(),
        };
    }

    private async Task<PluginOverview> WithLifecycleAsync(AccessScope scope, PluginOverview overview, CancellationToken cancellationToken)
    {
        overview = await VisibleInstalledAsync(overview, cancellationToken);
        if (overview.Plugins.Count == 0) return overview;
        var statistics = await UsageStatisticsService.ReadSettingsAsync(db, cancellationToken);
        overview = overview with { Plugins = overview.Plugins.Select(plugin => plugin with
        {
            SharesUsageStatistics = !statistics.ExcludedPlugins.Contains(plugin.PluginId ?? plugin.ExpectedPluginId, StringComparer.Ordinal),
            UsageStatisticsActive = statistics.Enabled && statistics.FeatureUsage,
        }).ToList() };
        var points = await extensionPoints.DescribeAsync(scope, cancellationToken);
        var items = await ui.ListAsync(scope, all: true, cancellationToken);
        var catalogItems = await catalog.ListAsync(scope, cancellationToken);
        var offers = catalogItems.Where(item => item.Installable).Select(item => (item.Entry.Id, item.Entry.Version)).ToList();
        if (options.Commerce.Enabled)
        {
            var cloud = await cloudState.ReadCatalogAsync(db, cancellationToken);
            if (cloud.HostVersion == ContextIndex.Infrastructure.Cloud.CloudClient.HostVersion)
            {
                var signedIds = offers.Select(item => item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                offers.AddRange(cloud.Plugins.Where(item => item.Id is not null && item.Version is not null
                    && item.State != "retired" && !signedIds.Contains(item.Id)
                    && ContextIndex.Infrastructure.Cloud.CloudService.CompatibilityOf(item).Compatible)
                    .Select(item => (item.Id!, item.Version!)));
            }
        }
        var versions = offers.ToLookup(item => item.Id, item => item.Version, StringComparer.OrdinalIgnoreCase);
        var contributions = points.SelectMany(point => point.Contributions.Select(c =>
        {
            var selected = point.Selected.Contains(c.Key);
            var inUse = point.Effective.Contains(c.Key) || c.Usable && point.ProjectSelections.Values.Any(keys => keys.Contains(c.Key));
            var children = items.Where(item => item.PluginId == c.PluginId && item.Point == point.Name &&
                (item.Key == c.Key || item.Key.StartsWith(c.Key + "/", StringComparison.Ordinal))).ToList();
            return (c.PluginId, Contribution: new PluginLifecycleContribution(point.Name, c.Key, c.DisplayName, selected, inUse, children));
        })).ToLookup(row => row.PluginId, row => row.Contribution, StringComparer.Ordinal);
        return overview with { Plugins = overview.Plugins.Select(plugin =>
        {
            var id = plugin.PluginId ?? plugin.ExpectedPluginId;
            var update = SemanticVersion.TryParse(plugin.Version, out var installed)
                ? versions[id].Where(v => SemanticVersion.TryParse(v, out var newer) && newer.CompareTo(installed) > 0)
                    .OrderByDescending(v => SemanticVersion.Parse(v)).FirstOrDefault()
                : null;
            return plugin with { Lifecycle = PluginLifecycle.Describe(plugin, contributions[id].ToList(), update) };
        }).ToList() };
    }

    private async Task<PluginOverview> BuildOverviewAsync(PluginScan scan, CancellationToken cancellationToken)
    {
        var approvals = await ApprovalsAsync(cancellationToken);
        await runtime.Grants.ReloadAsync(db, DateTimeOffset.UtcNow, cancellationToken);
        var lookup = await trust.LookupAsync(cancellationToken);
        var pluginIds = scan.Packages.Select(p => p.Manifest?.Id ?? p.ExpectedPluginId).Concat(runtime.Describe().Select(r => r.PluginId).OfType<string>());
        var licenseInfos = await licenses.GetAllAsync(pluginIds, cancellationToken);
        var plugins = new List<PluginInfo>();
        var compatibility = new PluginCompatibility(runtime.Options);
        foreach (var package in scan.Packages)
        {
            var info = Build(package, runtime.Evaluate(package, approvals), runtime.Describe(package.Sha256), approvals);
            var id = package.Manifest?.Id ?? package.ExpectedPluginId;
            var verification = await VerifyAsync(package, lookup);
            plugins.Add(info with
            {
                InstalledAt = File.GetCreationTimeUtc(package.FullPath),
                Verification = verification,
                CanApprove = info.CanApprove && runtime.AcceptsSigner(verification),
                // First-party plugins: tested with this ContextIndex, compatible but untested (after an update), or blocked by the signed catalog.
                Compatibility = compatibility.IsFirstParty(verification) ? PluginCompatibility.FirstParty(package.Manifest, runtime.Releases.Find(id)) : null,
                License = licenseInfos.GetValueOrDefault(id),
                Folder = Folder(package),
                CanUninstall = Folder(package) is { } folder && scan.Packages.Where(p => Folder(p) == folder).All(p => (p.Manifest?.Id ?? p.ExpectedPluginId) == id),
            });
        }
        var discovered = new HashSet<string>(scan.Packages.Select(p => p.Sha256), StringComparer.Ordinal);
        var updating = plugins.Where(p => p.Status == PluginStatuses.UpdateAvailable).Select(p => p.PluginId ?? p.ExpectedPluginId).ToHashSet(StringComparer.Ordinal);
        // Plugins loaded from bytes that are no longer on disk (file replaced or removed after loading); an installed update shows the
        // running version on its own card instead.
        plugins.AddRange(runtime.Describe().Where(r => !discovered.Contains(r.Sha256) && r.State is PluginRuntimeState.Active && !updating.Contains(r.PluginId ?? ""))
            .Select(r => BuildOrphan(r) with { License = r.PluginId is null ? null : licenseInfos.GetValueOrDefault(r.PluginId) }));
        var approvalInfos = approvals.Select(a => ToInfo(a, discovered.Contains(a.Sha256)))
            .Concat(runtime.ConfigurationApprovals.Order(StringComparer.Ordinal).Select(hash =>
            {
                var package = scan.Packages.FirstOrDefault(p => p.Sha256 == hash);
                return new PluginApprovalInfo(null, "configuration", package?.ExpectedPluginId, package?.DisplayName, package?.Version, package?.RelativePath,
                    hash, null, [], null, null, null, package is not null || scan.Packages.Any(p => p.Dependencies.Any(d => d.Sha256 == hash)));
            }))
            .ToList();
        string? instanceId = null;
        try { instanceId = await identity.GetAsync(cancellationToken); }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            logger.LogWarning(ex, "The installation id could not be read");
        }
        return new PluginOverview(runtime.Options.Enabled, runtime.PluginsDirectory, runtime.ConfigurationApprovals.Count, await WithPermissionsAsync(plugins, scan, cancellationToken), approvalInfos,
            scan.Warnings.Concat(trust.ConfigurationWarnings()).ToList(), instanceId, await trust.GetPolicyAsync(cancellationToken),
            runtime.PendingUnloads(collect: true));
    }

    /// <summary>The package folder below the plugins directory (null for assemblies directly in it).</summary>
    private static string? Folder(PluginPackage package) =>
        package.RelativePath.IndexOf('/', StringComparison.Ordinal) is var slash and > 0 ? package.RelativePath[..slash] : null;

    /// <summary>
    /// Publisher signature of a package folder with a manifest: the <c>signature</c> file must cover exactly the files of the folder.
    /// Null for legacy packages without a manifest.
    /// </summary>
    private Task<PluginPackageVerificationInfo?> VerifyAsync(PluginPackage package, Func<string, ContextIndex.Plugins.Signing.TrustedPublisherKey?> lookup) =>
        Task.FromResult(runtime.IdentifyPublisher(PluginPackageSignatures.Verify(package, runtime.PluginsDirectory, lookup)));

    private PluginInfo Build(PluginPackage package, PluginApprovalEvaluation evaluation, PluginRuntimeInfo? state, IReadOnlyList<PluginApproval> approvals)
    {
        string status;
        string? detail;
        if (!runtime.Options.Enabled)
        {
            status = PluginStatuses.BlockedByConfiguration;
            detail = "Plugin loading is disabled by the deployment configuration (ContextIndex:Plugins:Enabled = false).";
        }
        else if (!evaluation.IsApproved && RunningOtherVersion(package) is { } running)
        {
            status = PluginStatuses.UpdateAvailable;
            detail = $"Version {package.Manifest?.Version ?? package.Version} is installed but not approved yet. Version {running.Version} stays active until you approve the update; " +
                     (running.HasServiceContributions ? "the update takes effect after a restart." : "approving switches to the new version without a restart.");
        }
        else if (evaluation.ChangedSinceApproval)
        {
            status = PluginStatuses.Changed;
            detail = evaluation.ChangeDetail + (state is { State: PluginRuntimeState.Active }
                ? " The version loaded before the change (verified bytes) stays active until it is revoked or ContextIndex restarts; review the plugin and approve it again."
                : " The plugin is not loaded; review it and approve it again.");
        }
        else if (!evaluation.IsApproved)
        {
            (status, detail) = state switch
            {
                { State: PluginRuntimeState.Active, RevokedPendingRestart: true } =>
                    (PluginStatuses.RequiresRestart, "The approval was revoked. The plugin contributes services and stays active until ContextIndex is restarted."),
                _ => (PluginStatuses.NotApproved, (string?)null),
            };
        }
        else if (runtime.EvaluatePermissions(package) is { Loadable: false } permissions && state is not { State: PluginRuntimeState.Active })
        {
            var missing = string.Join(", ", permissions.Items.Where(i => !i.Optional && !i.IsGranted).Select(i => i.Id).Take(10));
            (status, detail) = permissions.Summary == PluginPermissionSummaries.Denied
                ? (PluginStatuses.PermissionsDenied, $"Approved, but a permission the plugin needs was denied ({missing}): it stays disabled until you grant it.")
                : (PluginStatuses.PermissionsPending, $"Approved, but the plugin is not loaded until you decide on the permissions it asks for ({missing}).");
        }
        else
        {
            (status, detail) = state switch
            {
                null or { State: PluginRuntimeState.Unloaded } => (PluginStatuses.Approved, "Approved but not loaded. Use Re-scan to activate it."),
                { State: PluginRuntimeState.Active, RevokedPendingRestart: true } =>
                    (PluginStatuses.RequiresRestart, "The approval was revoked. The plugin contributes services and stays active until ContextIndex is restarted."),
                { State: PluginRuntimeState.Active } => (PluginStatuses.Active, state.LoadedAtStartup ? "Loaded at startup." : "Activated without a restart."),
                { State: PluginRuntimeState.PendingRestart } =>
                    (PluginStatuses.RequiresRestart, "Approved. The plugin contributes source connectors or embedding providers, which are registered at startup: restart ContextIndex to activate it."),
                { State: PluginRuntimeState.Failed } => (PluginStatuses.Failed, state.Error),
                _ => (PluginStatuses.Approved, null),
            };
        }
        var databaseApproval = evaluation.DatabaseApproval is { } a && a.Sha256 == package.Sha256 && a.IsActive ? a : null;
        return new PluginInfo(
            package.RelativePath, package.Sha256, package.SizeBytes, package.ManifestSha256, status, detail,
            package.ExpectedPluginId, state?.PluginId, state?.DisplayName ?? package.DisplayName, state?.Version ?? package.Version, package.Metadata?.AssemblyName,
            evaluation.IsApproved ? (evaluation.Source == PluginApprovalSource.Configuration ? "configuration" : "database") : null,
            databaseApproval is null ? null : ToInfo(databaseApproval, true),
            package.Dependencies.Select(d => new PluginDependencyInfo(d.Path, d.Sha256, d.SizeBytes, evaluation.IsApproved && evaluation.ApprovedDependencyHashes.Contains(d.Sha256))).ToList(),
            state?.Contributions ?? [],
            state?.HasServiceContributions ?? false,
            FileOnDisk: true,
            UnloadPending: state?.UnloadPending ?? false,
            CanApprove: runtime.Options.Enabled && !evaluation.IsApproved,
            CanRevoke: approvals.Any(x => x.IsActive && x.Sha256 == package.Sha256),
            ActiveVersion: RunningOtherVersion(package)?.Version ?? (state is { State: PluginRuntimeState.Active } ? state.Version : null),
            Publisher: package.Manifest?.Publisher?.Name,
            PermissionSummary: ManifestOf(package) is null ? null : runtime.EvaluatePermissions(package).Summary,
            Pricing: package.Manifest?.Pricing,
            Capabilities: package.Manifest?.Capabilities) { Builds = package.Manifest?.Builds ?? "official", FreeLicenseRequired = runtime.FreeLicensesEnforced };
    }

    /// <summary>The permission details of the packages (declarations, decisions, whether credentials are set; never their values).</summary>
    private async Task<IReadOnlyList<PluginInfo>> WithPermissionsAsync(IReadOnlyList<PluginInfo> plugins, PluginScan scan, CancellationToken cancellationToken)
    {
        if (!scan.Packages.Any(p => ManifestOf(p)?.Permissions is { IsEmpty: false })) return plugins;
        var rows = await db.PluginPermissionGrants.AsNoTracking().ToListAsync(cancellationToken);
        var credentials = await db.PluginCredentials.AsNoTracking().Select(c => new { c.PluginId, c.Name, c.UpdatedBy, c.UpdatedAt }).ToListAsync(cancellationToken);
        return plugins.Select(info =>
        {
            var package = scan.Packages.FirstOrDefault(p => p.Sha256 == info.Sha256 && p.RelativePath == info.Path);
            if (package is null || ManifestOf(package) is not { } manifest) return info;
            var stored = credentials.Where(c => c.PluginId == manifest.Id).ToDictionary(c => c.Name, c => (c.UpdatedBy, c.UpdatedAt), StringComparer.Ordinal);
            return info with { Permissions = PackagePermissions(package, rows, stored) };
        }).ToList();
    }

    /// <summary>
    /// Another version of the same plugin (by manifest id) that is running while this package - a newer installed version with a
    /// manifest - is not approved yet. Packages without a manifest (copied by hand) are reported as "changed" instead.
    /// </summary>
    private PluginRuntimeInfo? RunningOtherVersion(PluginPackage package) => package.Manifest?.Id is { } id
        ? runtime.Describe().FirstOrDefault(r => r.State == PluginRuntimeState.Active && !r.RevokedPendingRestart && r.PluginId == id && r.Sha256 != package.Sha256
                                                 && !string.Equals(r.Version, package.Manifest.Version, StringComparison.Ordinal))
        : null;

    private static PluginInfo BuildOrphan(PluginRuntimeInfo state) => new(
        state.RelativePath, state.Sha256, 0, "", state.RevokedPendingRestart ? PluginStatuses.RequiresRestart : PluginStatuses.Active,
        "The file on disk was replaced or removed after the plugin was loaded. The loaded version stays active until it is revoked or ContextIndex restarts.",
        state.PluginId ?? "", state.PluginId, state.DisplayName, state.Version, null, null, null, [], state.Contributions, state.HasServiceContributions,
        FileOnDisk: false, UnloadPending: false, CanApprove: false, CanRevoke: true);

    private static PluginApprovalInfo ToInfo(PluginApproval a, bool matches) => new(
        a.Id, "database", a.PluginId, a.DisplayName, a.Version, a.RelativePath, a.Sha256, a.ManifestSha256, a.Dependencies, a.ApprovedBy, a.ApprovedAt, a.Note, matches);

    private async Task<IReadOnlyList<PluginApproval>> ApprovalsAsync(CancellationToken cancellationToken) =>
        (await db.PluginApprovals.AsNoTracking().Where(a => a.RevokedAt == null).ToListAsync(cancellationToken))
        .OrderByDescending(a => a.ApprovedAt).ToList();

    private async Task AuditActivationAsync(AccessScope scope, PluginPackage package, PluginActivationResult activation, CancellationToken cancellationToken)
    {
        var details = activation.Runtime is { } r ? $"{r.PluginId} {r.Version}: {string.Join(", ", r.Contributions)}. {activation.Message}" : activation.Message;
        switch (activation.Outcome)
        {
            case PluginActivationOutcome.Activated:
                await WriteAuditAsync(scope, "plugin.loaded", package, true, details, cancellationToken);
                break;
            case PluginActivationOutcome.Failed:
                await WriteAuditAsync(scope, "plugin.load-failed", package, false, details, cancellationToken);
                break;
            case PluginActivationOutcome.RestartRequired:
                await WriteAuditAsync(scope, "plugin.restart-required", package, true, details, cancellationToken);
                break;
        }
    }

    private Task WriteAuditAsync(AccessScope scope, string action, PluginPackage package, bool success, string details, CancellationToken cancellationToken) =>
        WriteAuditAsync(scope, action, $"{package.RelativePath} (sha256 {package.Sha256})", success, details, cancellationToken);

    private async Task WriteAuditAsync(AccessScope scope, string action, string target, bool success, string details, CancellationToken cancellationToken)
    {
        try
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = Limit(target, 512), Success = success, Details = Limit(details, 2000),
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
        {
            logger.LogError(ex, "Could not write the audit entry {Action} for {Target}", action, LogText.OneLine(target));
            throw;
        }
    }

    private static void EnsureAdministrator(AccessScope scope) => PluginAccess.EnsureAdministrator(scope);

    private static void Validate(ApprovePluginRequest request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(request.Path) || request.Path.Length > 1024) errors["path"] = ["The plugin path is required (at most 1024 characters)."];
        if (!Sha256Pattern().IsMatch(request.Sha256 ?? "")) errors["sha256"] = ["A SHA-256 hash has 64 hexadecimal characters."];
        if (!Sha256Pattern().IsMatch(request.ManifestSha256 ?? "")) errors["manifestSha256"] = ["A SHA-256 hash has 64 hexadecimal characters."];
        if ((!request.Reviewed && string.IsNullOrWhiteSpace(request.ConfirmPluginId)) || request.ConfirmPluginId is { Length: > 200 }) errors["confirmPluginId"] = ["Type the plugin id to confirm the approval."];
        if (request.Note is { Length: > MaxNoteLength }) errors["note"] = [$"The note can have at most {MaxNoteLength} characters."];
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private static string Outcome(PluginActivationOutcome outcome) => outcome switch
    {
        PluginActivationOutcome.Activated => "activated",
        PluginActivationOutcome.AlreadyActive => "already-active",
        PluginActivationOutcome.RestartRequired => "restart-required",
        PluginActivationOutcome.Failed => "failed",
        PluginActivationOutcome.Deactivated => "deactivated",
        PluginActivationOutcome.DeactivationRequiresRestart => "restart-required",
        PluginActivationOutcome.PermissionsRequired => "permissions-required",
        _ => "not-loaded",
    };

    private static string Limit(string value, int max) => value.Length > max ? value[..max] : value;

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Pattern();
}

/// <summary>
/// Writes the plugin events the runtime queues (startup loads and failures, the licence checks after an activation and at startup, which run
/// in the background and may finish later) to the audit log: once the database is available, then every few seconds while the host runs (a
/// drain of an empty queue costs nothing). Before, it wrote once after the start, so a startup licence check that finished later stayed queued
/// until an administrator opened the plugins page, and never showed in the log.
/// </summary>
public sealed class PluginAuditFlushService(IServiceScopeFactory scopeFactory, ILogger<PluginAuditFlushService> logger, PluginRuntime? runtime = null) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        for (var attempt = 0; !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await Task.Delay(attempt == 0 ? TimeSpan.FromSeconds(1) : Interval, stoppingToken);
                if (attempt > 0 && runtime is { HasPendingEvents: false }) continue;
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PluginAdministrationService>().FlushRuntimeEventsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
            {
                // The database may not be migrated yet; try again shortly.
                logger.LogDebug(ex, "Plugin audit events could not be written yet");
            }
        }
    }
}
