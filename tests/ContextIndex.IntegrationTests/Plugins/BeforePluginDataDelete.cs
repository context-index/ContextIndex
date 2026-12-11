// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>Replays a competing change after selection, immediately before the first provider DELETE.</summary>
internal sealed class BeforePluginDataDelete(string sql) : DbCommandInterceptor
{
    private int executed;

    private async Task BeforeDeleteAsync(DbCommand command, CancellationToken ct)
    {
        if (!command.CommandText.TrimStart().StartsWith("DELETE ", StringComparison.OrdinalIgnoreCase)
            || !command.CommandText.Contains("ci_plugin_data", StringComparison.Ordinal)
            || Interlocked.Exchange(ref this.executed, 1) != 0) return;

        await using var change = command.Connection!.CreateCommand();
        change.Transaction = command.Transaction;
        change.CommandText = sql;
        await change.ExecuteNonQueryAsync(ct);
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await this.BeforeDeleteAsync(command, cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await this.BeforeDeleteAsync(command, cancellationToken);
        return result;
    }
}
