// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>
/// The in-app installation of a release (docs-site/docs/administration/updates.mdx, "Installing an update"): what the updates page shows
/// while an administrator installs a newer version. <see cref="Idle"/> → <see cref="Downloading"/> → <see cref="Verifying"/> (checksum,
/// extraction, layout and a test start of the new programs) → <see cref="ReadyToRestart"/> → <see cref="Restarting"/>, or
/// <see cref="Failed"/> with a reason. The outcome after the restart (installed, rolled back) is in the <see cref="InstallJournal"/>.
/// </summary>
public enum InstallPhase { Idle, Downloading, Verifying, ReadyToRestart, Restarting, Failed }

/// <param name="Error">Safe English reason of a failure (no secrets; paths only for administrators).</param>
public sealed record InstallProgress(InstallPhase Phase, string? Version, string? Error, DateTimeOffset UpdatedAt)
{
    public static InstallProgress Idle(DateTimeOffset at) => new(InstallPhase.Idle, null, null, at);
}

/// <summary>How the new program files replace the running ones.</summary>
public static class InstallStrategies
{
    /// <summary>The installation folder is renamed to <c>&lt;folder&gt;.previous-&lt;version&gt;</c> and the new folder takes its name.</summary>
    public const string Swap = "swap";
    /// <summary>
    /// Linux and macOS: a symbolic link (<c>current</c>) points at the installation (the layout of the systemd unit and the launchd
    /// agent); the new version gets its own folder next to it and the link is switched atomically.
    /// </summary>
    public const string Link = "link";
}

/// <summary>How the process is started again after the files were replaced.</summary>
public static class RestartModes
{
    /// <summary>The service manager starts the process again (exit code 75: Windows recovery actions, systemd Restart=on-failure, launchd KeepAlive).</summary>
    public const string ServiceManager = "service-manager";
    /// <summary>No service manager: ContextIndex starts the new process itself with the same arguments and working directory.</summary>
    public const string Spawn = "spawn";
}

/// <summary>The service manager that runs the web host.</summary>
public enum UpdateServiceManager { None, WindowsService, Systemd, Launchd }

/// <summary>Reasons why an update cannot be installed from the application (the UI shows a localized text and the remedy).</summary>
public static class InstallBlockers
{
    public const string DisabledByConfiguration = "disabled-by-configuration";
    public const string DisabledByPolicy = "disabled-by-policy";
    public const string Container = "container";
    /// <summary>Installed by an installer package (msi, pkg, deb, rpm): its package manager upgrades it.</summary>
    public const string Package = "package-managed";
    public const string DevelopmentBuild = "development-build";
    public const string UnknownLayout = "unknown-layout";
    public const string NotWritable = "install-not-writable";
    public const string RestartNotConfigured = "restart-not-configured";
    public const string HelperUnavailable = "helper-unavailable";
    public const string ManualMigrations = "manual-migrations";
    public const string DiskSpace = "disk-space";
    public const string NoRestartHost = "no-restart-host";
}

/// <summary>Warnings that do not prevent the installation.</summary>
public static class InstallWarnings
{
    /// <summary>The service manager's restart behaviour could not be read (best effort); the documented setup restarts.</summary>
    public const string RestartUnverified = "restart-unverified";
    /// <summary>PostgreSQL with AutomaticUpgrade=Always: ContextIndex does not back up PostgreSQL before the new version upgrades it.</summary>
    public const string PostgresNoBackup = "postgres-no-backup";
    /// <summary>The program folder is writable by the service account: required for in-app installs, weaker than a read-only folder.</summary>
    public const string WritableProgramFolder = "writable-program-folder";
}

/// <param name="Code">One of <see cref="InstallBlockers"/>.</param>
/// <param name="Detail">English detail (paths, account, values) for administrators.</param>
/// <param name="Remedy">Commands an administrator can run to make the installation possible (never run by ContextIndex), or null.</param>
public sealed record InstallBlocker(string Code, string Detail, string? Remedy = null);

/// <summary>Whether this instance can install a release itself, and how.</summary>
public sealed record InstallReadiness
{
    public bool Possible => Blockers.Count == 0;
    public IReadOnlyList<InstallBlocker> Blockers { get; init; } = [];
    /// <summary>Codes of <see cref="InstallWarnings"/>.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
    /// <summary>PostgreSQL with AutomaticUpgrade=Safe: the administrator must confirm a current backup of every PostgreSQL database.</summary>
    public bool BackupConfirmationRequired { get; init; }
    /// <summary>One of <see cref="InstallStrategies"/>, null when no installation folder was recognised.</summary>
    public string? Strategy { get; init; }
    /// <summary>One of <see cref="RestartModes"/>.</summary>
    public string? RestartMode { get; init; }
    public UpdateServiceManager ServiceManager { get; init; }
    /// <summary>The installation folder (the folder with web/, cli/ and VERSION), when recognised.</summary>
    public string? InstallRoot { get; init; }
    /// <summary>The account the server runs as (what needs write access to the installation's parent folder).</summary>
    public string Account { get; init; } = "";
}

/// <summary>A set of commands for a manual upgrade (container image, archive installations), shown with a copy button.</summary>
/// <param name="Kind">One of <see cref="UpgradeCommandKinds"/> (the UI's title).</param>
public sealed record UpgradeCommand(string Kind, string Language, string Code);

public static class UpgradeCommandKinds
{
    public const string Compose = "compose";
    public const string ComposePostgres = "compose-postgres";
    public const string Docker = "docker";
    public const string LinuxSystemd = "linux-systemd";
    public const string Windows = "windows";
    public const string MacOs = "macos";
    public const string Msi = "msi";
    public const string Pkg = "pkg";
    public const string Deb = "deb";
    public const string Rpm = "rpm";
}

/// <summary>Everything the install section of the updates page shows.</summary>
/// <param name="Last">The journal of the last installation (prepared, in progress, installed, rolled back or failed), or null.</param>
public sealed record InstallStatus(InstallReadiness Readiness, InstallProgress Progress, InstallJournal? Last, IReadOnlyList<UpgradeCommand> ManualCommands);

/// <param name="Version">A release of the last update check, newer than the installed version.</param>
/// <param name="ConfirmBackup">PostgreSQL with AutomaticUpgrade=Safe: every PostgreSQL database was backed up (pg_dump); the new version may upgrade them.</param>
public sealed record InstallRequest(string Version, bool ConfirmBackup = false);
