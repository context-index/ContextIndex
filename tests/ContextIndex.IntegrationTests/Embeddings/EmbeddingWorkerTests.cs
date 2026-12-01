// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>Indexing (passage) inference must not starve web requests: it runs on dedicated low-priority threads.</summary>
public sealed class EmbeddingWorkerTests
{
    [Fact]
    public void Passage_workers_run_on_dedicated_below_normal_threads()
    {
        var seen = new ConcurrentBag<(bool Pool, ThreadPriority Priority)>();
        OnnxEmbeddingProvider.RunWorkers(4, lowPriority: true, () =>
            seen.Add((Thread.CurrentThread.IsThreadPoolThread, Thread.CurrentThread.Priority)));
        Assert.Equal(4, seen.Count);
        Assert.All(seen, s => Assert.False(s.Pool));
        if (OperatingSystem.IsWindows()) Assert.All(seen, s => Assert.Equal(ThreadPriority.BelowNormal, s.Priority));
    }

    [Fact]
    public void Query_workers_keep_normal_priority()
    {
        var seen = new ConcurrentBag<ThreadPriority>();
        OnnxEmbeddingProvider.RunWorkers(3, lowPriority: false, () => seen.Add(Thread.CurrentThread.Priority));
        Assert.Equal(3, seen.Count);
        Assert.All(seen, p => Assert.Equal(ThreadPriority.Normal, p));
    }

    [Fact]
    public void The_first_worker_failure_is_rethrown_as_itself()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            OnnxEmbeddingProvider.RunWorkers(3, lowPriority: true, () => throw new InvalidOperationException("model failed")));
        Assert.Equal("model failed", ex.Message);
    }
}
