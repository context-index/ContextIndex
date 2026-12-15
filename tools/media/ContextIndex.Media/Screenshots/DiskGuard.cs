// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Media.Screenshots;

/// <summary>The free space of the drive a path is on. Replaced in tests.</summary>
public interface IDiskSpace
{
    long FreeBytes(string path);
}

public sealed class DriveDiskSpace : IDiskSpace
{
    public long FreeBytes(string path)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // A network share or a drive the system cannot measure: no limit to enforce.
            return long.MaxValue;
        }
    }
}

/// <summary>
/// Stops a run from filling the disk. Before each generator run it checks the free space of the work drive (and the other drives the
/// run writes to); below the limit it first deletes the run's own temporary files, then waits for space, and gives up after a while so
/// the journal keeps the run resumable once the owner has made room.
/// </summary>
public sealed class DiskGuard(IDiskSpace space, IReadOnlyList<string> paths, long minimumFreeBytes, TimeSpan maximumWait, Action<string> log, Action<TimeSpan>? pause = null)
{
    public const long DefaultMinimumFreeBytes = 10L * 1024 * 1024 * 1024;
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly Action<TimeSpan> sleep = pause ?? Thread.Sleep;

    public bool HasRoom() => minimumFreeBytes <= 0 || paths.All(p => space.FreeBytes(p) >= minimumFreeBytes);

    /// <summary>True when there is room (after cleaning, or after waiting); false when the run has to stop.</summary>
    public bool EnsureRoom(Action cleanOwnTemporaryFiles)
    {
        if (HasRoom()) return true;
        log($"free disk space is below {Gigabytes(minimumFreeBytes)}: {string.Join(", ", paths.Select(p => $"{p} {Gigabytes(space.FreeBytes(p))}"))}; deleting the run's temporary files");
        cleanOwnTemporaryFiles();
        for (var waited = TimeSpan.Zero; !HasRoom(); waited += PollInterval)
        {
            if (waited >= maximumWait) return false;
            log($"waiting for free disk space ({waited.TotalMinutes:0} of {maximumWait.TotalMinutes:0} minutes)");
            sleep(PollInterval);
        }
        return true;
    }

    private static string Gigabytes(long bytes) => $"{bytes / (1024.0 * 1024 * 1024):0.0} GB";
}
