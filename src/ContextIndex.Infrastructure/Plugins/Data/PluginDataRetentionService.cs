// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins.Data;

/// <summary>
/// Removes expired plugin data store entries (their own time to live or their collection's retention) every
/// <see cref="PluginDataStoreOptions.CleanupIntervalMinutes"/>; one audit entry per plugin and run (<c>plugin.data.expired</c>).
/// </summary>
public sealed class PluginDataRetentionService(PluginDataService data, ContextIndexOptions options, ILogger<PluginDataRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken); }
        catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(options.Plugins.DataStore.CleanupInterval);
        do
        {
            try
            {
                var removed = await data.PurgeExpiredAsync(stoppingToken);
                if (removed > 0) logger.LogInformation("The plugin data retention removed {Entries} expired entries", removed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "The plugin data retention cleanup failed"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>Removes the plugin data of a deleted project, so a project re-created with the same id starts without it.</summary>
public sealed class PluginDataProjectCleanup(PluginDataService data) : IProjectDeletionParticipant
{
    public Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken) => data.OnProjectDeletedAsync(projectId, cancellationToken);
}
