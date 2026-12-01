// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Storage;

namespace ContextIndex.IntegrationTests.Modules;

/// <summary>Pauses vector lookups until the test has observed two independent searches inside the service.</summary>
internal sealed class ConcurrentVectorSearchProbe : IVectorSearchDispatcher
{
    private int entered;

    public bool Enabled { get; set; }
    public TaskCompletionSource BothEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<IReadOnlyList<ChunkScore>?> TrySearchAsync(VectorSearchRequest request, CancellationToken cancellationToken)
    {
        if (this.Enabled)
        {
            if (Interlocked.Increment(ref this.entered) == 2)
                this.BothEntered.TrySetResult();
            await this.Release.Task.WaitAsync(cancellationToken);
        }
        // All requests continue to the built-in vector search over the real test database.
        return null;
    }
}
