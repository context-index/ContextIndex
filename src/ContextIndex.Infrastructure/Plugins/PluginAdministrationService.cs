using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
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
    bool CanRevoke);

public sealed record PluginOverview(
    bool LoadingEnabled,
    string Directory,
    int ConfigurationApprovalCount,
    IReadOnlyList<PluginInfo> Plugins,
    IReadOnlyList<PluginApprovalInfo> Approvals,
    IReadOnlyList<string> Warnings);

/// <summary>Approve one discovered plugin. The hashes and the plugin id must match what the administrator reviewed.</summary>
public sealed record ApprovePluginRequest(string Path, string Sha256, string ManifestSha256, string ConfirmPluginId, string? Note);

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
    ILogger<PluginAdministrationService> logger)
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
        await runtime.OperationGate.WaitAsync(cancellationToken);
        try
        {
            return await BuildOverviewAsync(runtime.Scan(), cancellationToken);
        }
        finally
        {
            runtime.OperationGate.Release();
        }
    }

    public async Task<PluginActionResult> ApproveAsync(AccessScope scope, ApprovePluginRequest request, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        Validate(request);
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
            if (!string.Equals(request.ConfirmPluginId.Trim(), package.ExpectedPluginId, StringComparison.Ordinal))
                throw ValidationException.For("confirmPluginId", $"Type the plugin id '{package.ExpectedPluginId}' exactly to confirm the approval.");

            var approvals = await ApprovalsAsync(cancellationToken);
            var evaluation = runtime.Evaluate(package, approvals);
            if (evaluation.Source == PluginApprovalSource.Configuration)
                throw new InvalidOperationException("This plugin is already approved by configuration (ContextIndex:Plugins:ApprovedSha256).");
            if (evaluation.IsApproved)
                throw new InvalidOperationException("This plugin is already approved.");

            // A new approval supersedes earlier approvals of the same file (changed assembly or dependencies).
            var now = DateTimeOffset.UtcNow;
            var superseded = await db.PluginApprovals
                .Where(a => a.RevokedAt == null && (a.RelativePath == package.RelativePath || a.Sha256 == package.Sha256))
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
                (superseded.Count > 0 ? $"; superseded {superseded.Count} earlier approval(s)" : "") +
                (approval.Note is null ? "" : "; note: " + approval.Note), cancellationToken);

            // An earlier version of this file that is still loaded (from its verified bytes) lost its approval: deactivate it
            // first, which also frees its plugin and analyzer ids for the new version.
            foreach (var old in superseded.Where(o => o.Sha256 != package.Sha256 && !runtime.ConfigurationApprovals.Contains(o.Sha256)).DistinctBy(o => o.Sha256))
            {
                var deactivation = runtime.Deactivate(old.Sha256);
                if (deactivation.Outcome is PluginActivationOutcome.Deactivated or PluginActivationOutcome.DeactivationRequiresRestart)
                    await WriteAuditAsync(scope, deactivation.Outcome == PluginActivationOutcome.Deactivated ? "plugin.unloaded" : "plugin.restart-required",
                        $"{old.RelativePath} (sha256 {old.Sha256})", true, "Superseded by a new approval. " + deactivation.Message, cancellationToken);
            }

            approvals = await ApprovalsAsync(cancellationToken);
            evaluation = runtime.Evaluate(package, approvals);
            var activation = runtime.Activate(package, evaluation.ApprovedDependencyHashes);
            await AuditActivationAsync(scope, package, activation, cancellationToken);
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
                    var activation = runtime.Activate(package, evaluation.ApprovedDependencyHashes);
                    await AuditActivationAsync(scope, package, activation, cancellationToken);
                }
            }
            await WriteAuditAsync(scope, "plugin.rescanned", runtime.PluginsDirectory, true, $"{scan.Packages.Count} plugin assembly(ies) found", cancellationToken);
            return await BuildOverviewAsync(scan, cancellationToken);
        }
        finally
        {
            runtime.OperationGate.Release();
        }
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

    /// <summary>Writes plugin events recorded before the database was available (startup loads) to the audit log.</summary>
    public async Task FlushRuntimeEventsAsync(CancellationToken cancellationToken)
    {
        var events = runtime.DrainEvents();
        if (events.Count == 0) return;
        try
        {
            foreach (var e in events)
                db.AuditEvents.Add(new AuditEvent
                {
                    Timestamp = e.Timestamp, Actor = "system", Action = e.Action, Target = Limit(e.Target, 512), Success = e.Success, Details = Limit(e.Details, 2000),
                });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            foreach (var entry in db.ChangeTracker.Entries<AuditEvent>().Where(e => e.State == EntityState.Added).ToList()) entry.State = EntityState.Detached;
            runtime.RequeueEvents(events);
            throw;
        }
    }

    private async Task<PluginOverview> BuildOverviewAsync(PluginScan scan, CancellationToken cancellationToken)
    {
        var approvals = await ApprovalsAsync(cancellationToken);
        var plugins = scan.Packages.Select(p => Build(p, runtime.Evaluate(p, approvals), runtime.Describe(p.Sha256), approvals)).ToList();
        var discovered = new HashSet<string>(scan.Packages.Select(p => p.Sha256), StringComparer.Ordinal);
        // Plugins loaded from bytes that are no longer on disk (file replaced or removed after loading).
        plugins.AddRange(runtime.Describe().Where(r => !discovered.Contains(r.Sha256) && r.State is PluginRuntimeState.Active).Select(BuildOrphan));
        var approvalInfos = approvals.Select(a => ToInfo(a, discovered.Contains(a.Sha256)))
            .Concat(runtime.ConfigurationApprovals.Order(StringComparer.Ordinal).Select(hash =>
            {
                var package = scan.Packages.FirstOrDefault(p => p.Sha256 == hash);
                return new PluginApprovalInfo(null, "configuration", package?.ExpectedPluginId, package?.DisplayName, package?.Version, package?.RelativePath,
                    hash, null, [], null, null, null, package is not null || scan.Packages.Any(p => p.Dependencies.Any(d => d.Sha256 == hash)));
            }))
            .ToList();
        return new PluginOverview(runtime.Options.Enabled, runtime.PluginsDirectory, runtime.ConfigurationApprovals.Count, plugins, approvalInfos, scan.Warnings);
    }

    private PluginInfo Build(PluginPackage package, PluginApprovalEvaluation evaluation, PluginRuntimeInfo? state, IReadOnlyList<PluginApproval> approvals)
    {
        string status;
        string? detail;
        if (!runtime.Options.Enabled)
        {
            status = PluginStatuses.BlockedByConfiguration;
            detail = "Plugin loading is disabled by the deployment configuration (ContextIndex:Plugins:Enabled = false).";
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
            CanRevoke: approvals.Any(x => x.IsActive && x.Sha256 == package.Sha256));
    }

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
            logger.LogError(ex, "Could not write the audit entry {Action} for {Target}", action, target);
            throw;
        }
    }

    private static void EnsureAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator || scope.ApiKeyId is not null)
            throw new AccessDeniedException("Administrator permission is required.");
    }

    private static void Validate(ApprovePluginRequest request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(request.Path) || request.Path.Length > 1024) errors["path"] = ["The plugin path is required (at most 1024 characters)."];
        if (!Sha256Pattern().IsMatch(request.Sha256 ?? "")) errors["sha256"] = ["A SHA-256 hash has 64 hexadecimal characters."];
        if (!Sha256Pattern().IsMatch(request.ManifestSha256 ?? "")) errors["manifestSha256"] = ["A SHA-256 hash has 64 hexadecimal characters."];
        if (string.IsNullOrWhiteSpace(request.ConfirmPluginId) || request.ConfirmPluginId.Length > 200) errors["confirmPluginId"] = ["Type the plugin id to confirm the approval."];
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
        _ => "not-loaded",
    };

    private static string Limit(string value, int max) => value.Length > max ? value[..max] : value;

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Pattern();
}

/// <summary>Writes plugin events of the startup (loads, failures) to the audit log once the database is available.</summary>
public sealed class PluginAuditFlushService(IServiceScopeFactory scopeFactory, ILogger<PluginAuditFlushService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        for (var attempt = 0; attempt < 60 && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt == 0 ? 1 : 5), stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PluginAdministrationService>().FlushRuntimeEventsAsync(stoppingToken);
                return;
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
