// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// The meters of the client agent (feature usage of the anonymous usage statistics, names of <c>feature-usage-keys.json</c> in the category
/// <c>feature</c>). Counts only: never a user, a device, a folder or a path.
/// </summary>
public static class ClientAgentUsage
{
    /// <summary>An administrator switched the client agent on.</summary>
    public const string PolicyEnabled = "agent.policy.enabled";
    /// <summary>An administrator switched the client agent off.</summary>
    public const string PolicyDisabled = "agent.policy.disabled";
    /// <summary>An enrollment code was created (by its owner or, for a help desk, by an administrator).</summary>
    public const string CodeCreated = "agent.code.created";
    /// <summary>A device was enrolled with an interactive code.</summary>
    public const string EnrollCode = "agent.enroll.code";
    /// <summary>A device was enrolled with an installer code.</summary>
    public const string EnrollInstaller = "agent.enroll.installer";
    /// <summary>An enrollment was refused (invalid, expired or used code, owner not allowed, device limit).</summary>
    public const string EnrollFailed = "agent.enroll.failed";
    /// <summary>A device was revoked by its owner (also with the agent's own logout).</summary>
    public const string RevokedSelf = "agent.device.revoked.self";
    /// <summary>A device was revoked by an administrator.</summary>
    public const string RevokedAdmin = "agent.device.revoked.admin";
    /// <summary>A device was revoked because its owner was deleted.</summary>
    public const string RevokedOffboarding = "agent.device.revoked.offboarding";
    /// <summary>A device was revoked because a superseded device token was used after the rotation.</summary>
    public const string RevokedTokenReuse = "agent.device.revoked.token-reuse";
    /// <summary>A device of this operating-system family was enrolled.</summary>
    public const string PlatformWindows = "agent.platform.windows";
    public const string PlatformMacOs = "agent.platform.macos";
    public const string PlatformLinux = "agent.platform.linux";
    /// <summary>The enroll command of a new code was copied on /account/agent.</summary>
    public const string CodeCopiedCommand = "agent.code.copied-command";
    /// <summary>An agent archive was opened from /account/agent (the GitHub release asset in phase 1).</summary>
    public const string DownloadArchive = "agent.download.archive";
    /// <summary>A personal area was suspended (by an administrator, or because its owner was disabled).</summary>
    public const string AreaSuspended = "agent.area.suspended";
    /// <summary>A suspended personal area was resumed.</summary>
    public const string AreaResumed = "agent.area.resumed";
    /// <summary>A personal area was deleted (by an administrator, or when the offboarding retention ended).</summary>
    public const string AreaDeleted = "agent.area.deleted";
    /// <summary>An administrator set or removed a user's own storage quota.</summary>
    public const string AreaQuotaChanged = "agent.area.quota-changed";
    /// <summary>A user with a personal area was deleted: the area's deletion was scheduled after the retention period.</summary>
    public const string AreaDeletionScheduled = "agent.area.deletion-scheduled";
    /// <summary>An administrator opened the diagnostics of a device or a user.</summary>
    public const string DiagnosticsViewed = "agent.diagnostics.viewed";
    /// <summary>Notifications raised (one meter per kind).</summary>
    public const string NotifiedDeviceStale = "agent.notification.device-stale";
    public const string NotifiedQuotaWarning = "agent.notification.quota-warning";
    public const string NotifiedQuotaExceeded = "agent.notification.quota-exceeded";
    public const string NotifiedSyncFailed = "agent.notification.sync-failed";
    public const string NotifiedRevokedDeviceCalling = "agent.notification.revoked-device-calling";
    public const string NotifiedTokenReuse = "agent.notification.token-reuse";

    public static readonly IReadOnlyList<string> All =
    [
        PolicyEnabled, PolicyDisabled, CodeCreated, EnrollCode, EnrollInstaller, EnrollFailed, RevokedSelf, RevokedAdmin, RevokedOffboarding,
        RevokedTokenReuse, PlatformWindows, PlatformMacOs, PlatformLinux, CodeCopiedCommand, DownloadArchive, AreaSuspended, AreaResumed, AreaDeleted,
        AreaQuotaChanged, AreaDeletionScheduled, DiagnosticsViewed, NotifiedDeviceStale, NotifiedQuotaWarning, NotifiedQuotaExceeded, NotifiedSyncFailed,
        NotifiedRevokedDeviceCalling, NotifiedTokenReuse,
    ];

    /// <summary>The platform meter of a .NET runtime identifier (win-x64 → windows, osx-arm64 → macos, linux-x64 → linux), or null.</summary>
    public static string? Platform(string? runtimeIdentifier)
    {
        var rid = runtimeIdentifier?.Trim().ToLowerInvariant() ?? "";
        if (rid.StartsWith("win", StringComparison.Ordinal)) return PlatformWindows;
        if (rid.StartsWith("osx", StringComparison.Ordinal) || rid.StartsWith("mac", StringComparison.Ordinal)) return PlatformMacOs;
        if (rid.StartsWith("linux", StringComparison.Ordinal)) return PlatformLinux;
        return null;
    }
}
