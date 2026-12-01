// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Settings;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// Cross-process, per-project indexing lease: an exclusively opened lock file in the data directory
/// (<c>locks/index-&lt;project&gt;.lock</c>). The web host's coordinator and the CLI <c>index</c> command both take it, so
/// two processes never index the same project at the same time. The operating system releases the lock when the
/// process ends, so a crashed process never leaves a stale lease.
/// </summary>
public sealed class ProjectIndexLease : IDisposable
{
    private readonly FileStream stream;

    private ProjectIndexLease(FileStream stream) => this.stream = stream;

    public static string LockDirectory(IDataPaths paths) => Path.Combine(paths.DataDirectory, "locks");

    /// <summary>Returns the lease, or null when another process (or run) holds it.</summary>
    public static ProjectIndexLease? TryAcquire(IDataPaths paths, string projectId)
    {
        var directory = LockDirectory(paths);
        Directory.CreateDirectory(directory);
        // Project ids are slugs; hash anyway so the file name never depends on user input.
        var name = "index-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(projectId)))[..24] + ".lock";
        try
        {
            var stream = new FileStream(Path.Combine(directory, name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
            stream.SetLength(0);
            var owner = Encoding.UTF8.GetBytes($"{Environment.ProcessId} {projectId} {DateTimeOffset.UtcNow:O}\n");
            stream.Write(owner);
            stream.Flush();
            return new ProjectIndexLease(stream);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Dispose() => stream.Dispose();
}
