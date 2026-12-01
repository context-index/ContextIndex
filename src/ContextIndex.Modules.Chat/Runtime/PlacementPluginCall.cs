// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>
/// A synchronous call into a placement plugin (instance router, status rows) under <see cref="ModelPlacementApi.CallTimeout"/>.
/// </summary>
/// <remarks>
/// The plugin code runs on the thread pool, so a plugin that hangs cannot hold up the caller. The time limit is the plugin's and counts
/// from the moment its code starts: on a busy host (many requests, few cores) the call can wait longer than the whole limit for a free
/// thread, and a plugin that answers in a millisecond would otherwise be ignored. That wait is bounded separately by
/// <see cref="StartLimit"/>.
/// </remarks>
internal sealed class PlacementPluginCall<T>
{
    /// <summary>How long a call may wait for a thread to run it before the host gives up on it.</summary>
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(2);

    private readonly long queuedAt = Stopwatch.GetTimestamp();
    private readonly Task<T> task;
    private long startedAt;

    private PlacementPluginCall(Func<T> call) =>
        task = Task.Run(() =>
        {
            Volatile.Write(ref startedAt, Stopwatch.GetTimestamp());
            return call();
        });

    /// <summary>Runs the call and blocks until it answers (true), or until it ran or waited too long (false). Exceptions of the plugin are thrown.</summary>
    public static bool TryRun(Func<T> call, out T? result)
    {
        var running = new PlacementPluginCall<T>(call);
        for (var wait = running.NextWait(); wait > TimeSpan.Zero; wait = running.NextWait())
        {
            if (running.task.Wait(wait))
            {
                result = running.task.Result;
                return true;
            }
        }
        result = default;
        return false;
    }

    /// <summary>Runs the call and waits until it answers, or until it ran or waited too long (<c>Answered</c> false). Exceptions of the plugin are thrown.</summary>
    public static async Task<(bool Answered, T? Result)> TryRunAsync(Func<T> call)
    {
        var running = new PlacementPluginCall<T>(call);
        for (var wait = running.NextWait(); wait > TimeSpan.Zero; wait = running.NextWait())
        {
            if (await Task.WhenAny(running.task, Task.Delay(wait)).ConfigureAwait(false) == running.task)
                return (true, await running.task.ConfigureAwait(false));
        }
        return (false, default);
    }

    /// <summary>How much longer to wait: the rest of the plugin's time once it runs, a slice of <see cref="StartLimit"/> before (zero: give up).</summary>
    private TimeSpan NextWait()
    {
        if (task.IsCompleted) return TimeSpan.FromMilliseconds(1);
        var started = Volatile.Read(ref startedAt);
        if (started != 0) return ModelPlacementApi.CallTimeout - Stopwatch.GetElapsedTime(started);
        var left = StartLimit - Stopwatch.GetElapsedTime(queuedAt);
        return left < ModelPlacementApi.CallTimeout ? left : ModelPlacementApi.CallTimeout;
    }
}
