// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>
/// Energy saving of the shared model runtime: every 30 seconds idle models are unloaded after their idle timeout or inside a schedule's window
/// (<see cref="ChatModelRuntime.RunMaintenanceAsync"/>). Does nothing while the chat is off; never loads anything.
/// </summary>
public sealed class ChatRuntimeMaintenanceService(ChatModelRuntime runtime, IChatSettingsStore settings, ContextIndexOptions options, TimeProvider time,
    ILogger<ChatRuntimeMaintenanceService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Chat.Allowed) return;
        using var timer = new PeriodicTimer(Interval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    var current = await settings.GetAsync(stoppingToken);
                    if (!current.Enabled) continue;
                    await runtime.RunMaintenanceAsync(current, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "The energy saving of the chat models failed; it runs again in {Seconds} s", Interval.TotalSeconds);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
