// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Media.Screenshots;

/// <summary>
/// Keeps two runs from using one work folder (they would delete each other's captures and staging). The lock is an exclusive open of a
/// file, so the operating system releases it when the process ends, however it ends: after a crash, a blue screen or a reboot the next
/// run takes it without any clean-up of a stale lock.
/// </summary>
public sealed class RunLock : IDisposable
{
    private readonly FileStream stream;

    private RunLock(FileStream stream) => this.stream = stream;

    public static RunLock Acquire(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        try
        {
            return new RunLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose));
        }
        catch (IOException)
        {
            throw new InvalidOperationException($"another media run is using this work folder (lock file {path}); wait for it to end, or stop it first");
        }
    }

    public void Dispose() => stream.Dispose();
}
