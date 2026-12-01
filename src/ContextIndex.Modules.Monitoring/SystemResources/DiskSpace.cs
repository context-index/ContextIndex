// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>Free space of the volume of a folder (local folder, mapped drive or UNC share).</summary>
public static partial class DiskSpace
{
    public static long? FreeBytes(string folder)
    {
        try
        {
            var existing = Directory.Exists(folder) ? folder : Path.GetPathRoot(folder) ?? folder;
            if (OperatingSystem.IsWindows())
                return GetDiskFreeSpaceEx(existing, out var available, out _, out _) ? (long)available : null;
            var drive = new DriveInfo(existing);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetDiskFreeSpaceEx(string directory, out ulong freeBytesAvailable, out ulong totalBytes, out ulong totalFreeBytes);
}
