// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Cli;

/// <summary>
/// Feature usage of the CLI for the anonymous usage statistics: one count of the command's name (<c>cli:index</c>, <c>cli:search</c>, ...;
/// never its arguments), stored with the other counts of the command when it ends. Nothing is stored while usage statistics or their
/// feature usage are off, and a database that cannot take the counts (offline, older schema) never fails the command.
/// </summary>
internal static class CliFeatureUsage
{
    public static string? Command { get; set; }

    public static async Task StoreAsync(IServiceProvider services)
    {
        try
        {
            if (Command is { } command) services.GetRequiredService<FeatureUsageCounters>().Count(FeatureUsageKeys.Cli, command);
            await services.GetRequiredService<FeatureUsageStore>().FlushAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Statistics never cost a command.
        }
    }
}
