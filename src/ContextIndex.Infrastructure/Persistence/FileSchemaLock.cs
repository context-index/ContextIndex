// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>
/// Cross-process exclusive lock on a file (FileShare.None: a sharing lock on Windows, flock on Unix). The lock file is never
/// deleted (deleting it would let a second process lock a new file while a first one still holds the old one). The operating
/// system releases the lock when the owning process exits, also after a crash.
/// </summary>
public static class FileSchemaLock
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> InProcess = new(StringComparer.Ordinal);

    public static async Task<IAsyncDisposable> AcquireAsync(string lockFile, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(lockFile))!);
        var deadline = DateTime.UtcNow + timeout;
        var delay = TimeSpan.FromMilliseconds(50);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var stream = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
                try
                {
                    // Informational only: who holds the lock (visible to operators looking at a stuck upgrade).
                    stream.SetLength(0);
                    var owner = System.Text.Encoding.UTF8.GetBytes($"pid {Environment.ProcessId} on {Environment.MachineName} since {DateTimeOffset.UtcNow:O}\n");
                    await stream.WriteAsync(owner, cancellationToken);
                    await stream.FlushAsync(cancellationToken);
                }
                catch (IOException)
                {
                    // Writing the note is optional.
                }
                return new Releaser(stream);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(delay, cancellationToken);
                delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 1000));
            }
            catch (IOException ex)
            {
                throw new TimeoutException($"Another ContextIndex process is changing the database schema (lock file {lockFile}); gave up after {timeout.TotalSeconds:0} s.", ex);
            }
        }
    }

    /// <summary>For databases without a file (in-memory SQLite): serializes within this process only.</summary>
    public static async Task<IAsyncDisposable> AcquireInProcessAsync(string key, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var gate = InProcess.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(timeout, cancellationToken))
            throw new TimeoutException($"The database schema is being changed by another operation; gave up after {timeout.TotalSeconds:0} s.");
        return new GateReleaser(gate);
    }

    private sealed class Releaser(FileStream stream) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => stream.DisposeAsync();
    }

    private sealed class GateReleaser(SemaphoreSlim gate) : IAsyncDisposable
    {
        private int released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref released, 1) == 0) gate.Release();
            return ValueTask.CompletedTask;
        }
    }
}
