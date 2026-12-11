// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Versioning;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>One declared permission of a plugin with the administrator's decision (no credential values, ever).</summary>
/// <param name="Id"><c>network:&lt;host&gt;</c>, <c>credential:&lt;name&gt;</c> or <c>capability:&lt;name&gt;</c>.</param>
/// <param name="Kind">network, credential or capability.</param>
/// <param name="Name">Host pattern, credential name or capability name.</param>
/// <param name="DisplayName">The credential's label from the manifest.</param>
/// <param name="Purpose">Why the plugin needs it (from the manifest).</param>
/// <param name="Optional">The plugin works without it (limited).</param>
/// <param name="State">granted, denied or pending.</param>
/// <param name="Scope">Network host: the scheme:port pairs the manifest asks for (<c>https:443</c>); endpoint: the schemes (and ports) the address may use.</param>
/// <param name="DecidedBy">Who made the stored decision.</param>
/// <param name="DecidedAt">When.</param>
/// <param name="CredentialSet">Credentials: whether a value is stored.</param>
/// <param name="CredentialUpdatedBy">Credentials: who entered the stored value.</param>
/// <param name="CredentialUpdatedAt">Credentials: when.</param>
/// <param name="Endpoint">Network: the administrator enters the address (an endpoint, id <c>network:@&lt;name&gt;</c>), no fixed host.</param>
/// <param name="Address">A granted endpoint: the address the administrator entered (also the stored one while it is pending again).</param>
/// <param name="ExampleAddress">An endpoint's example address from the manifest.</param>
public sealed record PluginPermissionInfo(
    string Id,
    string Kind,
    string Name,
    string? DisplayName,
    string? Purpose,
    bool Optional,
    string State,
    string Scope,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    bool? CredentialSet = null,
    string? CredentialUpdatedBy = null,
    DateTimeOffset? CredentialUpdatedAt = null,
    bool Endpoint = false,
    string? Address = null,
    string? ExampleAddress = null);

/// <summary>The permissions of one plugin (all its installed versions; the newest version's declaration of each permission applies).</summary>
/// <param name="Summary">none, granted, limited, pending or denied (<see cref="PluginPermissionSummaries"/>).</param>
/// <param name="Active">A version of the plugin is running.</param>
public sealed record PluginPermissionsInfo(string PluginId, string? DisplayName, string? Version, string Summary, bool Active, IReadOnlyList<PluginPermissionInfo> Permissions);

/// <summary>A decision on one declared permission.</summary>
/// <param name="Address">
/// Granting a network endpoint (<c>network:@&lt;name&gt;</c>): its address (<c>http://qdrant.internal:6333</c>); may be left out when the
/// endpoint is already granted with an address that stays.
/// </param>
public sealed record PluginPermissionDecision(string Id, bool Granted, string? Address = null);

/// <summary>Grant or deny declared permissions of a plugin.</summary>
public sealed record DecidePluginPermissionsRequest(IReadOnlyList<PluginPermissionDecision>? Decisions);

/// <summary>The outcome of a permission change: the plugin's permissions and what happened to the running plugin.</summary>
/// <param name="Outcome">unchanged, activated, deactivated, restart-required, permissions-required or failed.</param>
public sealed record PluginPermissionsResult(PluginPermissionsInfo Plugin, string Outcome, string? Message);

public sealed partial class PluginAdministrationService
{
    /// <summary>The permissions of every installed plugin that declares any (administrators; also API keys with the admin scope and MCP).</summary>
    public async Task<IReadOnlyList<PluginPermissionsInfo>> ListPermissionsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministratorRead(scope);
        var scan = runtime.Scan();
        await runtime.Grants.ReloadAsync(db, DateTimeOffset.UtcNow, cancellationToken);
        var ids = scan.Packages.Select(ManifestOf).OfType<PluginManifest>().Where(m => m.Permissions is { IsEmpty: false }).Select(m => m.Id!)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var list = new List<PluginPermissionsInfo>(ids.Count);
        foreach (var id in ids) list.Add(await DescribePermissionsAsync(scan, id, cancellationToken));
        return list;
    }

    /// <summary>The permissions of one plugin (404 when no installed version declares any).</summary>
    public async Task<PluginPermissionsInfo> GetPermissionsAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministratorRead(scope);
        var scan = runtime.Scan();
        await runtime.Grants.ReloadAsync(db, DateTimeOffset.UtcNow, cancellationToken);
        if (Declarations(scan, pluginId) is null) throw new NotFoundException($"No installed plugin '{pluginId}' declares permissions.");
        return await DescribePermissionsAsync(scan, pluginId, cancellationToken);
    }

    /// <summary>
    /// Grants or denies declared permissions. Every change is audited (old → new). A plugin whose required permissions are now all granted is
    /// activated (when approved); one that lost a required permission is deactivated (plugins contributing services: after a restart). Optional
    /// permissions apply immediately to the running plugin.
    /// </summary>
    public async Task<PluginPermissionsResult> DecidePermissionsAsync(AccessScope scope, string pluginId, DecidePluginPermissionsRequest request, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        using var notify = runtime.NotifyWhenDone(PluginChangeReasons.Permissions, pluginId);
        if (request.Decisions is not { Count: > 0 } decisions) throw ValidationException.For("decisions", "Give at least one decision (permission id and granted).");
        await runtime.OperationGate.WaitAsync(cancellationToken);
        try
        {
            var scan = runtime.Scan();
            var declarations = Declarations(scan, pluginId) ?? throw new NotFoundException($"No installed plugin '{pluginId}' declares permissions.");
            await runtime.Grants.ReloadAsync(db, DateTimeOffset.UtcNow, cancellationToken);
            var plan = await PlanDecisionsAsync(pluginId, declarations, decisions, cancellationToken);
            var changed = await ApplyDecisionsAsync(scope, pluginId, NewestVersion(scan, pluginId), plan, "", cancellationToken);
            var (outcome, message) = changed ? await ReconcileAsync(scope, scan, pluginId, cancellationToken) : ("unchanged", (string?)null);
            return new PluginPermissionsResult(await DescribePermissionsAsync(scan, pluginId, cancellationToken), outcome, message);
        }
        finally
        {
            runtime.OperationGate.Release();
        }
    }

    /// <summary>A validated decision that changes the stored state (<see cref="Scope"/>: scheme:port pairs, or an endpoint's address).</summary>
    private sealed record PlannedDecision(string Id, bool Granted, string Scope, bool Optional, string OldState, string ScopeText, bool Endpoint);

    /// <summary>
    /// Validates the decisions against the declarations (unknown or repeated ids, endpoint addresses) without storing anything, so that the
    /// approval is refused as a whole when one decision is wrong. Returns the decisions that change something.
    /// </summary>
    private async Task<IReadOnlyList<PlannedDecision>> PlanDecisionsAsync(string pluginId, PluginPermissionDeclarations declarations,
        IReadOnlyList<PluginPermissionDecision> decisions, CancellationToken cancellationToken)
    {
        var declared = PluginPermissionRules.Enumerate(declarations).ToDictionary(d => d.Id, StringComparer.Ordinal);
        var unknown = decisions.Select(d => d.Id ?? "").Where(id => !declared.ContainsKey(id)).ToList();
        if (unknown.Count > 0)
            throw ValidationException.For("permissions", $"The plugin '{pluginId}' does not declare {string.Join(", ", unknown.Take(5))}.");
        if (decisions.GroupBy(d => d.Id, StringComparer.Ordinal).Any(g => g.Count() > 1))
            throw ValidationException.For("permissions", "Decide each permission once.");
        var endpoints = declarations.Network.Where(n => n.Endpoint is not null).ToDictionary(n => PluginPermissionRules.EndpointId(n.Endpoint!), StringComparer.Ordinal);
        if (decisions.FirstOrDefault(d => d.Address is not null && !endpoints.ContainsKey(d.Id)) is { } stray)
            throw ValidationException.For("address", $"Only network endpoints (network:@<name>) take an address, not {stray.Id}.");
        var before = PluginPermissionEvaluator.Evaluate(declarations, runtime.Grants.For(pluginId)).Items.ToDictionary(i => i.Id, i => i.State, StringComparer.Ordinal);
        var rows = await db.PluginPermissionGrants.AsNoTracking().Where(g => g.PluginId == pluginId).ToListAsync(cancellationToken);
        var plan = new List<PlannedDecision>();
        foreach (var decision in decisions)
        {
            var (id, _, _, optional, requestedScope) = declared[decision.Id];
            var row = rows.FirstOrDefault(r => r.PermissionId == id);
            var newState = decision.Granted ? PluginPermissionStates.Granted : PluginPermissionStates.Denied;
            var isEndpoint = endpoints.TryGetValue(id, out var endpoint);
            var oldAddress = isEndpoint && row is { Granted: true, Scope.Length: > 0 } ? row.Scope : null;
            if (isEndpoint && decision.Granted)
            {
                // An endpoint is granted for the address the administrator enters (or keeps the one it has).
                var entered = string.IsNullOrWhiteSpace(decision.Address) ? oldAddress : decision.Address;
                if (entered is null)
                    throw ValidationException.For("address", $"Enter the address of {id} ({endpoint!.DisplayName ?? endpoint.Endpoint}) to grant it.");
                requestedScope = PluginPermissionRules.NormalizeEndpointAddress(endpoint!, entered, out var problem)
                                 ?? throw ValidationException.For("address", $"{id}: {problem}");
            }
            if (row is not null && before[id] == newState && row.Scope == requestedScope) continue;
            var scopeText = isEndpoint
                ? decision.Granted ? (oldAddress is not null && oldAddress != requestedScope ? $"; address {oldAddress} → {requestedScope}" : $"; address {requestedScope}") : ""
                : requestedScope is { Length: > 0 } pairs ? $"; for {pairs}" : "";
            plan.Add(new PlannedDecision(id, decision.Granted, requestedScope, optional, before[id], scopeText, isEndpoint));
        }
        return plan;
    }

    /// <summary>Stores planned decisions and audits every change (old → new); returns whether anything changed.</summary>
    private async Task<bool> ApplyDecisionsAsync(AccessScope scope, string pluginId, string? version, IReadOnlyList<PlannedDecision> plan, string context,
        CancellationToken cancellationToken)
    {
        if (plan.Count == 0) return false;
        var rows = await db.PluginPermissionGrants.Where(g => g.PluginId == pluginId).ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        foreach (var decision in plan)
        {
            var row = rows.FirstOrDefault(r => r.PermissionId == decision.Id);
            if (row is null) db.PluginPermissionGrants.Add(row = new PluginPermissionGrant { PluginId = pluginId, PermissionId = decision.Id });
            row.Granted = decision.Granted;
            row.Scope = decision.Scope;
            row.PluginVersion = version;
            row.DecidedBy = scope.DisplayName;
            row.DecidedById = scope.UserId;
            row.DecidedAt = now;
        }
        await db.SaveChangesAsync(cancellationToken);
        await runtime.Grants.ReloadAsync(db, now, cancellationToken);
        foreach (var decision in plan)
        {
            var state = decision.Granted ? PluginPermissionStates.Granted : PluginPermissionStates.Denied;
            PluginPermissionUsage.Count(runtime.Services, decision.Granted ? "plugin-permission.decided.granted" : "plugin-permission.decided.denied");
            if (decision.Endpoint && decision.Granted) PluginPermissionUsage.Count(runtime.Services, "plugin-permission.endpoint-address.set");
            await WriteAuditAsync(scope, decision.Granted ? "plugin.permission.granted" : "plugin.permission.denied", $"{pluginId} {decision.Id}", true,
                $"{decision.OldState} → {state}{decision.ScopeText}; {(decision.Optional ? "optional" : "required")}{(version is null ? "" : "; version " + version)}{context}",
                cancellationToken);
        }
        return true;
    }

    /// <summary>Activates the approved versions of the plugin that may run now and deactivates the running ones that may not.</summary>
    private async Task<(string Outcome, string? Message)> ReconcileAsync(AccessScope scope, PluginScan scan, string pluginId, CancellationToken cancellationToken)
    {
        if (!runtime.Options.Enabled) return ("unchanged", null);
        var approvals = await ApprovalsAsync(cancellationToken);
        (string, string?) result = ("unchanged", null);
        foreach (var package in scan.Packages.Where(p => ManifestOf(p)?.Id == pluginId))
        {
            var permissions = runtime.EvaluatePermissions(package);
            var state = runtime.Describe(package.Sha256);
            if (!permissions.Loadable && state is { State: PluginRuntimeState.Active, RevokedPendingRestart: false })
            {
                var deactivation = runtime.Deactivate(package.Sha256);
                await WriteAuditAsync(scope, deactivation.Outcome == PluginActivationOutcome.Deactivated ? "plugin.unloaded" : "plugin.restart-required", package, true,
                    "A permission the plugin needs is no longer granted. " + deactivation.Message, cancellationToken);
                result = (Outcome(deactivation.Outcome), deactivation.Message);
                continue;
            }
            var evaluation = runtime.Evaluate(package, approvals);
            if (!permissions.Loadable || !evaluation.IsApproved || state is { State: PluginRuntimeState.Active or PluginRuntimeState.PendingRestart }) continue;
            var activation = runtime.Activate(package, evaluation.ApprovedDependencyHashes);
            await AuditActivationAsync(scope, package, activation, cancellationToken);
            result = (Outcome(activation.Outcome), activation.Message);
        }
        return result;
    }

    private async Task<PluginPermissionsInfo> DescribePermissionsAsync(PluginScan scan, string pluginId, CancellationToken cancellationToken)
    {
        var declarations = Declarations(scan, pluginId) ?? new PluginPermissionDeclarations();
        var evaluation = PluginPermissionEvaluator.Evaluate(declarations, runtime.Grants.For(pluginId));
        var rows = await db.PluginPermissionGrants.AsNoTracking().Where(g => g.PluginId == pluginId).ToListAsync(cancellationToken);
        var credentials = await db.PluginCredentials.AsNoTracking().Where(c => c.PluginId == pluginId)
            .Select(c => new { c.Name, c.UpdatedBy, c.UpdatedAt }).ToListAsync(cancellationToken);
        var newest = scan.Packages.Where(p => ManifestOf(p)?.Id == pluginId).OrderByDescending(VersionOf).FirstOrDefault();
        return new PluginPermissionsInfo(pluginId, newest?.Manifest?.Name ?? newest?.DisplayName, newest?.Manifest?.Version, evaluation.Summary,
            runtime.Describe().Any(r => r.PluginId == pluginId && r.State == PluginRuntimeState.Active && !r.RevokedPendingRestart),
            ToInfos(declarations, evaluation, rows, credentials.ToDictionary(c => c.Name, c => (c.UpdatedBy, c.UpdatedAt), StringComparer.Ordinal)));
    }

    /// <summary>The permission details of one package (for its card and the approval dialog).</summary>
    private IReadOnlyList<PluginPermissionInfo>? PackagePermissions(PluginPackage package, IReadOnlyList<PluginPermissionGrant> rows,
        IReadOnlyDictionary<string, (string UpdatedBy, DateTimeOffset UpdatedAt)> credentials)
    {
        if (ManifestOf(package) is not { Permissions: { IsEmpty: false } declarations } manifest) return null;
        var evaluation = PluginPermissionEvaluator.Evaluate(declarations, runtime.Grants.For(manifest.Id!));
        return ToInfos(declarations, evaluation, rows.Where(r => r.PluginId == manifest.Id).ToList(), credentials);
    }

    private static List<PluginPermissionInfo> ToInfos(PluginPermissionDeclarations declarations, PluginPermissionEvaluation evaluation,
        IReadOnlyList<PluginPermissionGrant> rows, IReadOnlyDictionary<string, (string UpdatedBy, DateTimeOffset UpdatedAt)> credentials)
    {
        var list = new List<PluginPermissionInfo>();
        foreach (var item in evaluation.Items)
        {
            var row = rows.FirstOrDefault(r => r.PermissionId == item.Id);
            string? display = null, purpose = null, scope = "";
            bool? set = null;
            string? setBy = null, address = null, example = null;
            DateTimeOffset? setAt = null;
            var endpoint = false;
            switch (item.Kind)
            {
                case PluginPermissionKinds.Network:
                    var network = declarations.Network.First(n => PluginPermissionRules.IdOf(n) == item.Id);
                    purpose = network.Purpose;
                    if (network.Endpoint is not null)
                    {
                        endpoint = true;
                        display = network.DisplayName;
                        example = network.ExampleAddress;
                        address = item.Address ?? (row is { Granted: true, Scope.Length: > 0 } ? row.Scope : null);
                        scope = string.Join(",", network.Schemes.Count == 0 ? ["https"] : network.Schemes) +
                                (network.Ports.Count > 0 ? "; ports " + string.Join(",", network.Ports) : "");
                    }
                    else scope = PluginPermissionRules.Scope(network);
                    break;
                case PluginPermissionKinds.Credential:
                    var credential = declarations.Credentials.First(c => c.Name == item.Name);
                    display = credential.DisplayName;
                    purpose = credential.Purpose;
                    set = credentials.TryGetValue(item.Name, out var stored);
                    if (set == true) (setBy, setAt) = stored;
                    break;
                default:
                    purpose = declarations.Capabilities.First(c => c.Name == item.Name).Purpose;
                    break;
            }
            list.Add(new PluginPermissionInfo(item.Id, item.Kind, item.Name, display, purpose, item.Optional, item.State, scope, row?.DecidedBy, row?.DecidedAt, set, setBy, setAt,
                endpoint, address, example));
        }
        return list;
    }

    /// <summary>
    /// The declarations of a plugin over its installed versions: each permission as the newest version declares it (so an update that asks
    /// for more shows as pending), null when no version declares any.
    /// </summary>
    internal static PluginPermissionDeclarations? Declarations(PluginScan scan, string pluginId)
    {
        var manifests = scan.Packages.Where(p => ManifestOf(p)?.Id == pluginId).OrderByDescending(VersionOf).Select(p => p.Manifest!).ToList();
        if (manifests.All(m => m.Permissions is not { IsEmpty: false })) return null;
        var all = manifests.Select(m => m.Permissions).OfType<PluginPermissionDeclarations>().ToList();
        return new PluginPermissionDeclarations
        {
            Network = all.SelectMany(p => p.Network).Where(n => PluginPermissionRules.IdOf(n) is not null).DistinctBy(PluginPermissionRules.IdOf).ToList(),
            Credentials = all.SelectMany(p => p.Credentials).Where(c => c.Name is not null).DistinctBy(c => c.Name).ToList(),
            Capabilities = all.SelectMany(p => p.Capabilities).Where(c => c.Name is not null).DistinctBy(c => c.Name).ToList(),
        };
    }

    private static string? NewestVersion(PluginScan scan, string pluginId) =>
        scan.Packages.Where(p => ManifestOf(p)?.Id == pluginId).OrderByDescending(VersionOf).FirstOrDefault()?.Manifest?.Version;

    /// <summary>A valid manifest with an id (permissions of invalid manifests are never offered for a decision).</summary>
    private static PluginManifest? ManifestOf(PluginPackage package) => package.Manifest is { Id: not null } manifest && package.ManifestErrors.Count == 0 ? manifest : null;

    private static SemanticVersion VersionOf(PluginPackage package) =>
        SemanticVersion.TryParse(package.Manifest?.Version, out var version) ? version : SemanticVersion.Parse("0.0.0");
}
