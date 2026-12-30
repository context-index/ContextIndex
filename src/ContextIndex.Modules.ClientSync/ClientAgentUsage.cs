// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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
    /// <summary>A device was enrolled through the browser approval (<c>contextindex-agent enroll</c> without a code).</summary>
    public const string EnrollBrowser = "agent.enroll.browser";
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
    /// <summary>A device was revoked from the ContextIndex Cloud dashboard (the account's owner or an admin member).</summary>
    public const string RevokedCloud = "agent.device.revoked.cloud";
    /// <summary>A device was renamed from the ContextIndex Cloud dashboard.</summary>
    public const string RenamedCloud = "agent.device.renamed.cloud";
    /// <summary>This server reported its device list to the ContextIndex Cloud (its periodic maintenance pass).</summary>
    public const string CloudDevicesReported = "agent.cloud.devices-reported";
    /// <summary>A device of this operating-system family was enrolled.</summary>
    public const string PlatformWindows = "agent.platform.windows";
    public const string PlatformMacOs = "agent.platform.macos";
    public const string PlatformLinux = "agent.platform.linux";
    /// <summary>The enroll command of a new code was copied on /account/agent.</summary>
    public const string CodeCopiedCommand = "agent.code.copied-command";
    /// <summary>An agent archive was downloaded from /account/agent (from the server's mirror, or the GitHub release asset without one).</summary>
    public const string DownloadArchive = "agent.download.archive";
    /// <summary>A device's agent ran from its background start (Scheduled Task, LaunchAgent, systemd user unit) for the first time.</summary>
    public const string AutostartInstalled = "agent.autostart.installed";
    /// <summary>A device's tray icon (<c>contextindex-agent tray</c>) showed its status, once per device.</summary>
    public const string TrayShown = "agent.tray.shown";
    /// <summary>A usage report was read (a user's own, or the users and teams by an administrator).</summary>
    public const string UsageViewed = "agent.usage.viewed";
    /// <summary><c>contextindex-agent tools setup</c> set up the company MCP server in this AI tool, once per device and tool.</summary>
    public const string AiToolClaude = "agent.ai-tool.claude";
    public const string AiToolVsCode = "agent.ai-tool.vscode";
    public const string AiToolCursor = "agent.ai-tool.cursor";
    /// <summary>The agent's Windows Installer package was downloaded from the server's mirror.</summary>
    public const string DownloadWindowsMsi = "agent.download.windows-msi";
    /// <summary>The agent's macOS installer package was downloaded from the server's mirror.</summary>
    public const string DownloadMacOsPkg = "agent.download.macos-pkg";
    /// <summary>The agent's Debian package was downloaded from the server's mirror.</summary>
    public const string DownloadLinuxDeb = "agent.download.linux-deb";
    /// <summary>The agent's RPM package was downloaded from the server's mirror.</summary>
    public const string DownloadLinuxRpm = "agent.download.linux-rpm";
    /// <summary>The settings file for the agent's installer (contextindex-agent.json) was downloaded from /account/agent.</summary>
    public const string DownloadSettingsFile = "agent.download.settings-file";
    /// <summary>An administrator fetched the agent packages of this server's version from the release.</summary>
    public const string PackagesFetched = "agent.packages.fetched";
    /// <summary>An administrator imported agent packages (offline sites).</summary>
    public const string PackagesImported = "agent.packages.imported";
    /// <summary>A browser connect request was approved on /account/agent/connect.</summary>
    public const string ConnectApproved = "agent.connect.approved";
    /// <summary>A browser connect request was denied on /account/agent/connect.</summary>
    public const string ConnectDenied = "agent.connect.denied";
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
        PolicyEnabled, PolicyDisabled, CodeCreated, EnrollCode, EnrollInstaller, EnrollBrowser, EnrollFailed, RevokedSelf, RevokedAdmin, RevokedOffboarding,
        RevokedTokenReuse, RevokedCloud, RenamedCloud, CloudDevicesReported, PlatformWindows, PlatformMacOs, PlatformLinux, CodeCopiedCommand, DownloadArchive,
        DownloadWindowsMsi, DownloadMacOsPkg, DownloadLinuxDeb,
        DownloadLinuxRpm, DownloadSettingsFile, PackagesFetched, PackagesImported, ConnectApproved, ConnectDenied, AutostartInstalled, AreaSuspended, AreaResumed,
        AreaDeleted, AreaQuotaChanged, AreaDeletionScheduled, DiagnosticsViewed, NotifiedDeviceStale, NotifiedQuotaWarning, NotifiedQuotaExceeded, NotifiedSyncFailed,
        NotifiedRevokedDeviceCalling, NotifiedTokenReuse, AiToolClaude, AiToolVsCode, AiToolCursor,
        TrayShown, UsageViewed,
    ];

    /// <summary>The meter of an AI tool the agent reports as set up, or null for a name the server does not know.</summary>
    public static string? AiTool(string? tool) => tool switch { "claude" => AiToolClaude, "vscode" => AiToolVsCode, "cursor" => AiToolCursor, _ => null };

    /// <summary>The download meter of an agent package file name (by its extension).</summary>
    public static string Download(string fileName) => fileName switch
    {
        _ when fileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) => DownloadWindowsMsi,
        _ when fileName.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase) => DownloadMacOsPkg,
        _ when fileName.EndsWith(".deb", StringComparison.OrdinalIgnoreCase) => DownloadLinuxDeb,
        _ when fileName.EndsWith(".rpm", StringComparison.OrdinalIgnoreCase) => DownloadLinuxRpm,
        _ => DownloadArchive,
    };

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
