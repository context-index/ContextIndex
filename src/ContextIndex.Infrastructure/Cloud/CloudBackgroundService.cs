// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// Web host only, and only while the release switch is on (<c>ContextIndex:Commerce:Enabled</c>): every
/// <see cref="CommerceOptions.CheckIntervalMinutes"/> (default hourly) it renews the free Personal licences that are due, fetches the linked
/// account's licences (daily, and every pass while one is in its last 7 days or in grace), checks the signed catalog (daily) and refreshes the cloud's status
/// (<see cref="CloudService.RunMaintenanceAsync"/>). Offline a pass is skipped quietly; the first contact after being offline also sends the
/// pending usage statistics when the user enabled them (<see cref="CloudConnectivity"/>).
/// </summary>
public sealed class CloudBackgroundService(IServiceScopeFactory scopes, ContextIndexOptions options, ILogger<CloudBackgroundService> logger, TimeProvider? time = null)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Commerce.Enabled) return;
        var clock = time ?? TimeProvider.System;
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Clamp(options.Commerce.CheckIntervalMinutes, 5, 1440)), clock);
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var result = await scope.ServiceProvider.GetRequiredService<CloudService>().RunMaintenanceAsync(stoppingToken);
                    if (result.FreeRenewed + result.FreeFailed > 0 || result.LicensesSynced)
                        logger.LogInformation("ContextIndex Cloud: {Renewed} free licence(s) renewed, {Failed} failed; account licences fetched: {Synced}",
                            result.FreeRenewed, result.FreeFailed, result.LicensesSynced);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "The ContextIndex Cloud licence check failed; it is retried with the next pass");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }
}
