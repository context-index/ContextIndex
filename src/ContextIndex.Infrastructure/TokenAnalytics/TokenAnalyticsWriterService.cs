// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.TokenAnalytics;

/// <summary>
/// Writes the queued token analytics records in batches off the request path (about once a second while calls arrive, and at shutdown),
/// keeps the recorder's on/off switch in step with the setting, hands the reader to the <c>savings-report</c> plugins and - in the web host -
/// runs the daily rollup and retention.
/// </summary>
public sealed class TokenAnalyticsWriterService(TokenAnalyticsRecorder recorder, TokenAnalyticsService service, IServiceScopeFactory scopes,
    ILogger<TokenAnalyticsWriterService> logger, bool maintain) : BackgroundService
{
    /// <summary>How long records are collected before a batch is written.</summary>
    public static readonly TimeSpan BatchDelay = TimeSpan.FromSeconds(1);

    /// <summary>How often the setting is re-read and the plugins are checked without traffic.</summary>
    public static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastMaintenance = DateTimeOffset.MinValue;
        var lastIdle = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (DateTimeOffset.UtcNow - lastIdle >= IdleInterval)
                {
                    lastIdle = DateTimeOffset.UtcNow;
                    using (var scope = scopes.CreateScope())
                        recorder.Enabled = (await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(stoppingToken)).TokenAnalyticsEnabled;
                    service.AttachReaders();
                }
                if (maintain && DateTimeOffset.UtcNow - lastMaintenance > TimeSpan.FromHours(6))
                {
                    lastMaintenance = DateTimeOffset.UtcNow;
                    await service.MaintainAsync(stoppingToken);
                }
                using (var idle = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
                {
                    idle.CancelAfter(IdleInterval);
                    try { await recorder.WaitToReadAsync(idle.Token); }
                    catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { continue; }
                }
                await Task.Delay(BatchDelay, stoppingToken);
                await recorder.FlushAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "The token analytics writer failed; it retries shortly");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try { await recorder.FlushAsync(cancellationToken); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Writing the token analytics records at shutdown failed"); }
    }
}
