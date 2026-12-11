// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Indexing.Pipeline;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// Keeps a live indexing run running while its progress is captured: on a fast machine a full rebuild finished before every variant
/// showed it (indexing/now). The pipeline waits on its throttle before each changed file; after <see cref="HoldAfter"/> the gate lets
/// that many files through and then holds the run until <see cref="Release"/>. Without a hold it never waits. Only the documentation
/// host registers it.
/// </summary>
internal sealed class LiveIndexingGate : IIndexingThrottle
{
    private readonly object sync = new();
    private TaskCompletionSource? hold;
    private int remaining = -1;

    /// <summary>Lets <paramref name="files"/> more files through, then holds every indexing run until <see cref="Release"/>.</summary>
    public void HoldAfter(int files)
    {
        lock (sync)
        {
            hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
            remaining = files;
        }
    }

    /// <summary>Lets the held runs continue; the gate stops waiting.</summary>
    public void Release()
    {
        lock (sync)
        {
            hold?.TrySetResult();
            hold = null;
            remaining = -1;
        }
    }

    public ValueTask WaitAsync(CancellationToken cancellationToken)
    {
        Task? wait = null;
        lock (sync)
        {
            if (hold is not null && remaining-- <= 0) wait = hold.Task;
        }
        return wait is null ? ValueTask.CompletedTask : new(wait.WaitAsync(cancellationToken));
    }
}
