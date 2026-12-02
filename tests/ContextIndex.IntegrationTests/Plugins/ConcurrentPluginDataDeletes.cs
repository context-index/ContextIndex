// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>Holds both deletes until each writer has read the original row and reached its provider command.</summary>
internal sealed class ConcurrentPluginDataDeletes : DbCommandInterceptor
{
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int arrived;

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (!command.CommandText.TrimStart().StartsWith("DELETE ", StringComparison.OrdinalIgnoreCase)
            || !command.CommandText.Contains("ci_plugin_data", StringComparison.Ordinal)) return result;

        if (Interlocked.Increment(ref this.arrived) == 2) this.ready.SetResult();
        await this.ready.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        return result;
    }
}
