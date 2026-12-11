// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>Lets both requests observe the absent settings row before either executes its insert.</summary>
internal sealed class NotificationInsertBarrier : DbCommandInterceptor
{
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int arrivals;

    public int Arrivals => Volatile.Read(ref this.arrivals);

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (command.CommandText.StartsWith("INSERT INTO ", StringComparison.Ordinal)
            && command.CommandText.Contains("ci_notification_user_settings", StringComparison.Ordinal))
        {
            if (Interlocked.Increment(ref this.arrivals) == 2) this.ready.TrySetResult();
            await this.ready.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }
        return result;
    }
}
