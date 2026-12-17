// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.ClientSync;

/// <summary>Whether the signed-in user can use the client agent now.</summary>
public enum ClientAgentAvailability
{
    /// <summary>The server is not in Central mode: the client agent is not offered.</summary>
    NotOffered,
    /// <summary>The administrators have not switched the client agent on.</summary>
    Disabled,
    /// <summary>The policy is on but does not allow this user.</summary>
    NotAllowed,
    /// <summary>The user may connect computers.</summary>
    Available,
}

/// <summary>One synced folder as its owner sees it on <c>/account/agent</c> (names only the owner sees).</summary>
/// <param name="LastRunStatus">The status of the latest index run of its personal project, or null before the first run.</param>
public sealed record ClientAgentFolderInfo(Guid FolderId, string ProjectId, string ProjectName, string DisplayName, Guid DeviceId, string? DeviceName,
    string State, long Generation, long FileCount, long TotalBytes, DateTimeOffset? LastCommitAt, IndexRunStatus? LastRunStatus, DateTimeOffset? LastRunFinishedAt);

/// <summary>A personal project of the owner without a synced folder yet (created, never synced).</summary>
public sealed record ClientAgentProjectInfo(string ProjectId, string Name, DateTimeOffset CreatedAt, bool Suspended);

/// <summary>Everything <c>/account/agent</c> shows the signed-in user.</summary>
/// <param name="CodeMinutes">How long an interactive enrollment code is valid.</param>
/// <param name="InstallerCodeDays">How long an installer code (settings file) is valid.</param>
/// <param name="QuotaBytes">The user's storage quota (the policy's or the user's override).</param>
/// <param name="AreaSuspended">An administrator (or offboarding) suspended the user's area: nothing is synced until it is resumed.</param>
public sealed record ClientAgentAccountView(
    ClientAgentAvailability Availability, int CodeMinutes, int MaxDevices, long QuotaBytes, long StoredBytes, long FileCount,
    IReadOnlyList<AgentDeviceInfo> Devices, IReadOnlyList<ClientAgentFolderInfo> Folders, IReadOnlyList<ClientAgentProjectInfo> ProjectsWithoutFolders,
    int InstallerCodeDays = 7, bool AreaSuspended = false);

/// <summary>The numbers of the administration overview (metadata only).</summary>
public sealed record ClientAgentOverview(int Devices, int ActiveLast24Hours, int Users, int Folders, long StoredBytes, int FoldersWithProblems);

/// <summary>Everything <c>/admin/client-agents</c> shows: the policy, the notice, the overview, every device and every area (metadata only, plan decision Q8).</summary>
/// <param name="Offered">The server runs in Central mode (the only mode that offers the client agent).</param>
/// <param name="ShowNotice">The callout that explains the switched-off feature is shown to this administrator.</param>
/// <param name="OwnerNames">The display names of the device and area owners by user id.</param>
public sealed record ClientAgentAdminView(
    bool Offered, ClientAgentPolicy Policy, bool ShowNotice, ClientAgentOverview Overview, IReadOnlyList<AgentDeviceInfo> Devices,
    IReadOnlyList<PersonalAreaMetadata> Areas, IReadOnlyDictionary<string, string> OwnerNames);

/// <summary>
/// The client agent pages of the dashboard (<c>/account/agent</c> and <c>/admin/client-agents</c>). Pages depend on this interface (the bUnit tests
/// replace it); <see cref="ClientAgentDashboardService"/> implements it over the module's services, which audit and count every change.
/// </summary>
public interface IClientAgentDashboard
{
    /// <summary>Whether <paramref name="caller"/> may use the client agent (<paramref name="groups"/>: the identity-provider groups of the session).</summary>
    Task<ClientAgentAvailability> AvailabilityAsync(AccessScope caller, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken);

    Task<ClientAgentAccountView> GetAccountAsync(AccessScope caller, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken);

    /// <summary>A new one-time code of the caller (<c>agent.code-created</c>); the code is in the result only.</summary>
    Task<CreatedEnrollmentCode> CreateCodeAsync(AccessScope caller, string? purpose, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken);

    Task RevokeCodeAsync(AccessScope caller, Guid id, CancellationToken cancellationToken);

    Task RenameDeviceAsync(AccessScope caller, Guid id, string name, CancellationToken cancellationToken);

    /// <summary>Revokes a device: the caller's own, or any device for an administrator (<c>agent.device-revoked</c>).</summary>
    Task RevokeDeviceAsync(AccessScope caller, Guid id, CancellationToken cancellationToken);

    Task<ClientAgentAdminView> GetAdminAsync(AccessScope caller, bool includeRevoked, CancellationToken cancellationToken);

    /// <summary>Validates and stores the policy (<c>agent.policy-changed</c>); administrators only.</summary>
    Task<ClientAgentPolicy> SavePolicyAsync(AccessScope caller, ClientAgentPolicy policy, CancellationToken cancellationToken);

    /// <summary>Hides the notice callout for the calling administrator (<c>agent.notice-dismissed</c>).</summary>
    Task DismissNoticeAsync(AccessScope caller, CancellationToken cancellationToken);

    /// <summary>The waiting browser connect request with this user code, or null (<c>/account/agent/connect</c>).</summary>
    Task<AgentConnectRequestInfo?> FindConnectRequestAsync(AccessScope caller, string userCode, CancellationToken cancellationToken);

    /// <summary>Approves a browser connect request for the caller (<c>agent.connect-approved</c>).</summary>
    Task<AgentConnectRequestInfo> ApproveConnectAsync(AccessScope caller, string userCode, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken);

    /// <summary>Denies a browser connect request (<c>agent.connect-denied</c>).</summary>
    Task<AgentConnectRequestInfo> DenyConnectAsync(AccessScope caller, string userCode, CancellationToken cancellationToken);

    /// <summary>Suspends a user's personal area (<c>agent.area-suspended</c>); administrators only.</summary>
    Task SuspendAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken);

    /// <summary>Resumes a suspended personal area (<c>agent.area-resumed</c>); administrators only.</summary>
    Task ResumeAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken);

    /// <summary>Deletes a user's personal area with its projects and content (<c>agent.area-deleted</c>); administrators only.</summary>
    Task DeleteAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken);

    /// <summary>Sets a user's own quota, or the policy's again with null (<c>agent.area-quota-changed</c>); administrators only.</summary>
    Task SetAreaQuotaAsync(AccessScope caller, string ownerUserId, long? quotaBytes, CancellationToken cancellationToken);

    /// <summary>The diagnostics of one device (metadata only); administrators only.</summary>
    Task<ClientAgentDeviceDiagnostics> DeviceDiagnosticsAsync(AccessScope caller, Guid deviceId, CancellationToken cancellationToken);

    /// <summary>The diagnostics of one user's area and devices (metadata only); administrators only.</summary>
    Task<ClientAgentUserDiagnostics> UserDiagnosticsAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken);

    /// <summary>The caller's own usage of the last <paramref name="days"/> days.</summary>
    Task<ClientAgentOwnUsage> OwnUsageAsync(AccessScope caller, int? days, CancellationToken cancellationToken);

    /// <summary>The usage per user and per team; administrators only.</summary>
    Task<ClientAgentUsageReport> UsageReportAsync(AccessScope caller, int? days, CancellationToken cancellationToken);
}

/// <summary>The administrators who dismissed the notice callout (settings key <see cref="ClientAgentNoticeCallout.StateKey"/>).</summary>
public sealed record ClientAgentNoticeDismissals
{
    /// <summary>User id → when the administrator dismissed it.</summary>
    public Dictionary<string, DateTimeOffset> DismissedBy { get; init; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The callout on the client agent administration page (owner decision Q2: off by default, with a notice): it explains the feature and links
/// to its policy and its documentation while the feature is offered (Central mode) and switched off. Each administrator dismisses it for
/// themselves; dismissing is audited as <see cref="DismissedAction"/>. It complements the one-time notification of <see cref="ClientAgentNotice"/>.
/// </summary>
public static class ClientAgentNoticeCallout
{
    public const string StateKey = "client-agents.callout";
    public const string DismissedAction = "agent.notice-dismissed";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static async Task<ClientAgentNoticeDismissals> ReadAsync(IClientSyncDb db, CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == StateKey, cancellationToken);
        if (row is null) return new ClientAgentNoticeDismissals();
        try
        {
            var state = JsonSerializer.Deserialize<ClientAgentNoticeDismissals>(row.Value, Json);
            return new ClientAgentNoticeDismissals { DismissedBy = new Dictionary<string, DateTimeOffset>(state?.DismissedBy ?? [], StringComparer.Ordinal) };
        }
        catch (JsonException)
        {
            return new ClientAgentNoticeDismissals();
        }
    }

    /// <summary>True when the callout is shown to <paramref name="userId"/>: offered, switched off and not dismissed by this administrator.</summary>
    public static bool IsShown(bool offered, ClientAgentPolicy policy, ClientAgentNoticeDismissals dismissals, string? userId) =>
        offered && !policy.Enabled && (userId is null || !dismissals.DismissedBy.ContainsKey(userId));

    internal static async Task<bool> DismissAsync(IClientSyncDb db, string userId, DateTimeOffset now, string actor, CancellationToken cancellationToken)
    {
        var state = await ReadAsync(db, cancellationToken);
        if (state.DismissedBy.ContainsKey(userId)) return false;
        state.DismissedBy[userId] = now;
        var json = JsonSerializer.Serialize(state, Json);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == StateKey, cancellationToken);
        if (row is null) db.Settings.Add(new SettingEntry { Key = StateKey, Value = json, UpdatedAt = now, UpdatedBy = actor });
        else
        {
            row.Value = json;
            row.UpdatedAt = now;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}

/// <summary>
/// <see cref="IClientAgentDashboard"/> over the module's services: devices and codes through <see cref="AgentDeviceService"/> (audited and counted
/// there), the policy through <see cref="ClientAgentPolicyService"/>, areas through <see cref="PersonalAreaService"/> (metadata only). The owner's
/// folders and personal projects are read for the owner only; another user's never appear here.
/// </summary>
public sealed class ClientAgentDashboardService(
    IClientSyncDb db,
    IProjectsDb projects,
    IIndexingDb indexing,
    AgentDeviceService devices,
    ClientAgentPolicyService policies,
    ClientAgentDeployment deployment,
    IAgentUserDirectory users,
    PersonalAreaService areas,
    IAuditLog audit,
    TimeProvider time,
    IServiceProvider services,
    AgentConnectService? connect = null) : IClientAgentDashboard
{
    private AgentConnectService Connect => connect ?? throw new InvalidOperationException("The browser connect is not registered.");

    public Task<AgentConnectRequestInfo?> FindConnectRequestAsync(AccessScope caller, string userCode, CancellationToken cancellationToken) =>
        Connect.FindPendingAsync(caller, userCode, cancellationToken);

    public Task<AgentConnectRequestInfo> ApproveConnectAsync(AccessScope caller, string userCode, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken) =>
        Connect.ApproveAsync(caller, userCode, groups, cancellationToken);

    public Task<AgentConnectRequestInfo> DenyConnectAsync(AccessScope caller, string userCode, CancellationToken cancellationToken) =>
        Connect.DenyAsync(caller, userCode, cancellationToken);

    private PersonalAreaAdministration Administration => services.GetRequiredService<PersonalAreaAdministration>();

    private ClientAgentDiagnosticsService Diagnostics => services.GetRequiredService<ClientAgentDiagnosticsService>();

    public Task SuspendAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken) =>
        Administration.SuspendAsync(caller, ownerUserId, cancellationToken);

    public Task ResumeAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken) =>
        Administration.ResumeAsync(caller, ownerUserId, cancellationToken);

    public Task DeleteAreaAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken) =>
        Administration.DeleteAsync(caller, ownerUserId, cancellationToken);

    public Task SetAreaQuotaAsync(AccessScope caller, string ownerUserId, long? quotaBytes, CancellationToken cancellationToken) =>
        Administration.SetQuotaAsync(caller, ownerUserId, quotaBytes, cancellationToken);

    public Task<ClientAgentDeviceDiagnostics> DeviceDiagnosticsAsync(AccessScope caller, Guid deviceId, CancellationToken cancellationToken) =>
        Diagnostics.ForDeviceAsync(caller, deviceId, cancellationToken);

    public Task<ClientAgentUserDiagnostics> UserDiagnosticsAsync(AccessScope caller, string ownerUserId, CancellationToken cancellationToken) =>
        Diagnostics.ForUserAsync(caller, ownerUserId, cancellationToken);

    private ClientAgentUsageReportService Usage => services.GetRequiredService<ClientAgentUsageReportService>();

    public Task<ClientAgentOwnUsage> OwnUsageAsync(AccessScope caller, int? days, CancellationToken cancellationToken) =>
        Usage.ForCallerAsync(caller, days, cancellationToken);

    public Task<ClientAgentUsageReport> UsageReportAsync(AccessScope caller, int? days, CancellationToken cancellationToken) =>
        Usage.ForAllAsync(caller, days, cancellationToken);

    public async Task<ClientAgentAvailability> AvailabilityAsync(AccessScope caller, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken)
    {
        if (!deployment.Central) return ClientAgentAvailability.NotOffered;
        var policy = await policies.GetAsync(cancellationToken);
        if (!policy.Enabled) return ClientAgentAvailability.Disabled;
        if (!caller.IsAuthenticated || caller.UserId is null) return ClientAgentAvailability.NotAllowed;
        var user = await users.FindAsync(caller.UserId, cancellationToken);
        // groups null: not known here (the global search over the API); a policy with groups then admits the user, as the code creation checks them.
        return user is { IsActive: true } && ClientAgentAccess.IsAllowed(policy, user, groups) ? ClientAgentAvailability.Available : ClientAgentAvailability.NotAllowed;
    }

    public async Task<ClientAgentAccountView> GetAccountAsync(AccessScope caller, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken)
    {
        if (!caller.IsAuthenticated || caller.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        var owner = caller.UserId;
        var availability = await AvailabilityAsync(caller, groups, cancellationToken);
        var policy = await policies.GetAsync(cancellationToken);
        // Devices and folders stay visible while the feature is off or the user no longer allowed: the user can still revoke a device.
        var ownDevices = await devices.ListDevicesAsync(caller, false, true, null, cancellationToken);
        var deviceNames = ownDevices.ToDictionary(d => d.Id, d => d.Name);
        var owned = await db.PersonalProjects.AsNoTracking().Where(p => p.OwnerUserId == owner).ToListAsync(cancellationToken);
        var ids = owned.Select(p => p.ProjectId).ToList();
        var names = ids.Count == 0 ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await projects.Projects.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, StringComparer.Ordinal, cancellationToken);
        var sources = await db.ClientSources.AsNoTracking().Where(s => s.OwnerUserId == owner).ToListAsync(cancellationToken);
        var runs = ids.Count == 0 ? [] : await indexing.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId))
            .Select(r => new { r.ProjectId, r.Status, r.QueuedAt, r.FinishedAt }).ToListAsync(cancellationToken);
        var latest = runs.GroupBy(r => r.ProjectId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.MaxBy(r => r.QueuedAt)!, StringComparer.Ordinal);
        var folders = sources.OrderBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).Select(s =>
        {
            latest.TryGetValue(s.ProjectId, out var run);
            return new ClientAgentFolderInfo(s.FolderId, s.ProjectId, names.GetValueOrDefault(s.ProjectId) ?? s.ProjectId, s.DisplayName, s.DeviceId,
                deviceNames.GetValueOrDefault(s.DeviceId), s.State, s.Generation, s.FileCount, s.TotalBytes, s.LastCommitAt, run?.Status, run?.FinishedAt);
        }).ToList();
        var withFolders = sources.Select(s => s.ProjectId).ToHashSet(StringComparer.Ordinal);
        var bare = owned.Where(p => !withFolders.Contains(p.ProjectId)).OrderBy(p => p.CreatedAt)
            .Select(p => new ClientAgentProjectInfo(p.ProjectId, names.GetValueOrDefault(p.ProjectId) ?? p.ProjectId, p.CreatedAt, p.SuspendedAt is not null)).ToList();
        var storage = await db.ClientStorage.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerUserId == owner, cancellationToken);
        return new ClientAgentAccountView(availability, policy.EnrollmentCodeMinutes, policy.MaxDevicesPerUser, storage?.QuotaOverrideBytes ?? policy.QuotaBytesPerUser,
            storage?.StoredBytes ?? 0, sources.Sum(s => s.FileCount), ownDevices, folders, bare, policy.InstallerCodeDays, storage?.SuspendedAt is not null);
    }

    public Task<CreatedEnrollmentCode> CreateCodeAsync(AccessScope caller, string? purpose, IReadOnlyCollection<string>? groups, CancellationToken cancellationToken) =>
        devices.CreateCodeAsync(caller, null, purpose, groups ?? [], cancellationToken);

    public Task RevokeCodeAsync(AccessScope caller, Guid id, CancellationToken cancellationToken) => devices.RevokeCodeAsync(caller, id, cancellationToken);

    public Task RenameDeviceAsync(AccessScope caller, Guid id, string name, CancellationToken cancellationToken) =>
        devices.RenameDeviceAsync(caller, id, name, cancellationToken);

    public Task RevokeDeviceAsync(AccessScope caller, Guid id, CancellationToken cancellationToken) => devices.RevokeDeviceAsync(caller, id, cancellationToken);

    public async Task<ClientAgentAdminView> GetAdminAsync(AccessScope caller, bool includeRevoked, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        var policy = await policies.GetAsync(cancellationToken);
        var dismissals = await ClientAgentNoticeCallout.ReadAsync(db, cancellationToken);
        var all = await devices.ListDevicesAsync(caller, true, true, null, cancellationToken);
        var areaList = await areas.ListAsync(caller, cancellationToken);
        var now = time.GetUtcNow();
        var active = all.Where(d => d.RevokedAt is null).ToList();
        var problems = new HashSet<string>([ClientSourceStates.QuotaExceeded, ClientSourceStates.ResyncRequired, ClientSourceStates.Suspended], StringComparer.Ordinal);
        var problemFolders = await db.ClientSources.AsNoTracking().CountAsync(s => problems.Contains(s.State), cancellationToken);
        var overview = new ClientAgentOverview(active.Count, active.Count(d => now - d.LastSeenAt <= TimeSpan.FromHours(24)),
            active.Select(d => d.OwnerUserId).Concat(areaList.Select(a => a.OwnerUserId)).Distinct(StringComparer.Ordinal).Count(),
            areaList.Sum(a => a.SourceCount), areaList.Sum(a => a.StoredBytes), problemFolders);
        var owners = all.Select(d => d.OwnerUserId).Concat(areaList.Select(a => a.OwnerUserId)).Distinct(StringComparer.Ordinal).ToList();
        var ownerNames = await users.NamesAsync(owners, cancellationToken);
        return new ClientAgentAdminView(deployment.Central, policy, ClientAgentNoticeCallout.IsShown(deployment.Central, policy, dismissals, caller.UserId), overview,
            includeRevoked ? all : active, areaList, ownerNames);
    }

    public async Task<ClientAgentPolicy> SavePolicyAsync(AccessScope caller, ClientAgentPolicy policy, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        return await policies.SaveAsync(policy, caller.DisplayName, caller.UserId, cancellationToken);
    }

    public async Task DismissNoticeAsync(AccessScope caller, CancellationToken cancellationToken)
    {
        EnsureAdministrator(caller);
        var userId = caller.UserId ?? caller.DisplayName;
        if (!await ClientAgentNoticeCallout.DismissAsync(db, userId, time.GetUtcNow(), caller.DisplayName, cancellationToken)) return;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = caller.DisplayName, ActorId = caller.UserId, Action = ClientAgentNoticeCallout.DismissedAction, Target = ClientAgentPolicyService.SettingsKey,
            Details = "The client agent notice was dismissed on the client agent administration page",
        }, cancellationToken);
    }

    private static void EnsureAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }
}

/// <summary>
/// The agent archives of a release on GitHub (plan decision Q13: phase 1 links to the release assets; a server mirror follows in P2). The asset
/// names are those of <c>scripts/release/build-agent-artifact.sh</c>: <c>contextindex-agent-&lt;version&gt;-&lt;rid&gt;.zip</c> on Windows, <c>.tar.gz</c>
/// elsewhere, with <c>SHA256SUMS.txt</c> next to them. The release builds the platforms of <see cref="Platforms"/> (the matrix of the archives job in
/// <c>.github/workflows/release.yml</c> and <c>scripts/release/check-checksums.py</c>); a link to an asset the release does not have would be a 404.
/// </summary>
public static class ClientAgentDownloads
{
    public const string DefaultRepository = "context-index/ContextIndex";

    /// <summary>One archive: the operating-system family (windows, macos, linux), the runtime identifier and its link.</summary>
    public sealed record Archive(string Os, string RuntimeIdentifier, string FileName, string Url);

    /// <summary>
    /// The platforms the release builds the agent for, the usual one of each family first (the page offers it for the browser's operating
    /// system; a browser does not reliably tell the processor, so Windows on ARM and Intel Macs pick theirs from the list).
    /// </summary>
    public static readonly IReadOnlyList<(string Os, string Rid)> Platforms =
    [
        ("windows", "win-x64"), ("windows", "win-arm64"), ("macos", "osx-arm64"), ("macos", "osx-x64"), ("linux", "linux-x64"), ("linux", "linux-arm64"),
    ];

    /// <summary>The checksum file of every release (<c>scripts/release/checksums.sh</c>).</summary>
    public const string ChecksumsFileName = "SHA256SUMS.txt";

    /// <summary>The archives of <paramref name="version"/> (development builds link to the latest release, whose version they cannot know).</summary>
    public static IReadOnlyList<Archive> For(string version, string? repository, bool developmentBuild)
    {
        var repo = string.IsNullOrWhiteSpace(repository) ? DefaultRepository : repository.Trim();
        return Platforms.Select(p =>
        {
            var extension = p.Os == "windows" ? "zip" : "tar.gz";
            var file = developmentBuild ? $"contextindex-agent-<version>-{p.Rid}.{extension}" : $"contextindex-agent-{version}-{p.Rid}.{extension}";
            var url = developmentBuild ? ReleasePage(version, repo, true) : $"https://github.com/{repo}/releases/download/v{version}/{file}";
            return new Archive(p.Os, p.Rid, file, url);
        }).ToList();
    }

    /// <summary>The release page that lists the archives and <c>SHA256SUMS.txt</c>.</summary>
    public static string ReleasePage(string version, string? repository, bool developmentBuild)
    {
        var repo = string.IsNullOrWhiteSpace(repository) ? DefaultRepository : repository.Trim();
        return developmentBuild ? $"https://github.com/{repo}/releases/latest" : $"https://github.com/{repo}/releases/tag/v{version}";
    }

    /// <summary>The checksum file of the release.</summary>
    public static string Checksums(string version, string? repository, bool developmentBuild)
    {
        var repo = string.IsNullOrWhiteSpace(repository) ? DefaultRepository : repository.Trim();
        return developmentBuild ? ReleasePage(version, repo, true) : $"https://github.com/{repo}/releases/download/v{version}/{ChecksumsFileName}";
    }

    /// <summary>The operating-system family of a browser platform string (navigator.userAgentData.platform or navigator.platform), or null.</summary>
    public static string? OsFromBrowser(string? platform)
    {
        var p = platform?.Trim().ToLowerInvariant() ?? "";
        if (p.StartsWith("win", StringComparison.Ordinal)) return "windows";
        if (p.StartsWith("mac", StringComparison.Ordinal) || p.Contains("darwin", StringComparison.Ordinal)) return "macos";
        if (p.Contains("linux", StringComparison.Ordinal) || p.Contains("x11", StringComparison.Ordinal)) return "linux";
        return null;
    }
}
