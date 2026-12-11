// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>
/// The first and last thing a freshly installed version does, before any configuration or service exists: count its start, and put the
/// previous version back when it cannot start (<see cref="InAppUpdateService"/>). Everything it needs is in the
/// <see cref="InstallMarker"/> in its own folder.
/// </summary>
public static class InAppUpdateBoot
{
    /// <summary>
    /// Counts this start of a new version. Returns the exit code when the version must not start again (it failed
    /// <see cref="InstallMarker.MaxAttempts"/> times; the previous version was put back), else null.
    /// </summary>
    public static int? OnProcessStart(string baseDirectory, string version, UpdateServiceManager manager, IUpdateProcessRunner runner, bool windows)
    {
        try
        {
            if (Pending(baseDirectory, version, windows) is not var (root, marker)) return null;
            var counted = marker with { Attempts = marker.Attempts + 1 };
            InstallMarker.Write(root, counted);
            if (counted.Attempts <= counted.MaxAttempts) return null;
            return RollBack(root, counted, $"The new version did not become ready in {counted.MaxAttempts} starts.", manager, runner, windows);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ContextIndex: the update marker could not be updated: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// The new version failed before it served a request (an exception while building or starting the host): puts the previous version back.
    /// Returns the exit code, or null when there is no installation to roll back (the caller rethrows).
    /// </summary>
    public static int? OnStartFailed(string baseDirectory, string version, Exception error, UpdateServiceManager manager, IUpdateProcessRunner runner, bool windows)
    {
        try
        {
            return Pending(baseDirectory, version, windows) is var (root, marker)
                ? RollBack(root, marker, "The new version failed to start: " + error.Message, manager, runner, windows) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ContextIndex: the update could not be rolled back: " + ex.Message);
            return null;
        }
    }

    /// <summary>This start installs <paramref name="version"/> and the administrator confirmed the PostgreSQL backups for it.</summary>
    public static bool PostgresBackupConfirmed(string baseDirectory, string version, bool windows) =>
        Pending(baseDirectory, version, windows) is { Marker.PostgresBackupConfirmed: true };

    private static (string Root, InstallMarker Marker)? Pending(string baseDirectory, string version, bool windows) =>
        InstallationLayout.Detect(baseDirectory, windows) is { } layout && InstallMarker.Read(layout.Root) is { } marker && marker.ToVersion == version
            ? (layout.Root, marker) : null;

    /// <summary>Puts the previous version back and returns the exit code that starts it (null: not rolled back, the start fails as it is).</summary>
    internal static int? RollBack(string root, InstallMarker marker, string reason, UpdateServiceManager manager, IUpdateProcessRunner runner, bool windows)
    {
        if (marker.DatabaseUpgraded && marker.DatabaseBackup is null)
        {
            // PostgreSQL upgraded without a backup ContextIndex made: the previous version would refuse the database. Keep this version.
            Patch(marker, InstallStates.Failed, reason + " The database was already upgraded and ContextIndex has no backup of it (PostgreSQL), so the previous " +
                                               "version was not put back: fix the cause and start again, or restore your pg_dump backup and install the previous version by hand.");
            InstallMarker.Write(root, marker with { MaxAttempts = int.MaxValue });
            Console.Error.WriteLine("ContextIndex: " + reason + " The upgraded PostgreSQL database prevents an automatic rollback.");
            return null;
        }
        Console.Error.WriteLine($"ContextIndex: {reason} Putting ContextIndex {marker.FromVersion} back.");
        if (windows)
        {
            if (marker.WindowsHelper is not { } script || marker.WindowsHelperParameters is not { } parameters || !File.Exists(script))
            {
                Patch(marker, InstallStates.Failed, reason + " The rollback helper is missing; put the previous version back by hand.");
                return null;
            }
            Patch(marker, InstallStates.RolledBack, reason);
            runner.Start(WindowsUpdateHelper.StartInfo(script, parameters, WindowsUpdateHelper.ModeRollback, Environment.ProcessId));
            return manager == UpdateServiceManager.None ? 0 : Hosting.ServiceDefinition.RestartExitCode;
        }
        try
        {
            var failed = InstallationLayout.FailedRootFor(root, marker.ToVersion);
            InstallationSwitch.Rollback(marker.Strategy, marker.Strategy == InstallStrategies.Link ? root : marker.InstallRoot, marker.PreviousRoot, failed, marker.LinkPath);
            InstallMarker.Delete(marker.Strategy == InstallStrategies.Link ? root : failed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Patch(marker, InstallStates.Failed, reason + " Putting the previous version back failed: " + ex.Message);
            InstallMarker.Write(root, marker with { MaxAttempts = int.MaxValue });
            return null;
        }
        Patch(marker, InstallStates.RolledBack, reason);
        if (manager != UpdateServiceManager.None) return Hosting.ServiceDefinition.RestartExitCode;
        var start = marker.Strategy == InstallStrategies.Link ? marker.LinkPath ?? marker.PreviousRoot : marker.InstallRoot;
        using var _ = Process.Start(InstallationSwitch.StartInfo(start, marker.Arguments, marker.WorkingDirectory, windows: false));
        return 0;
    }

    private static void Patch(InstallMarker marker, string state, string reason) =>
        InstallJournalStore.Patch(marker.JournalPath, new Dictionary<string, JsonNode?>
        {
            ["state"] = state, ["error"] = reason, ["completedAt"] = DateTimeOffset.UtcNow.ToString("O"),
        });
}
