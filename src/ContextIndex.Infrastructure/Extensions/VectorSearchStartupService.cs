// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// After the web host has started, prepares every project of a selected vector search backend once (<see cref="VectorSearchDispatcher.PrepareAtStartupAsync"/>):
/// a project the CLI indexed while the server was down is synchronized without waiting for its next indexing run. It waits a little after the
/// start (the plugins report their licences meanwhile; a licensed plugin that has not reported yet is asked to check its licence first), runs
/// in the background and never delays the start.
/// </summary>
public sealed class VectorSearchStartupService(VectorSearchDispatcher dispatcher, IHostApplicationLifetime lifetime, ILogger<VectorSearchStartupService> logger,
    PluginRuntime? plugins = null) : BackgroundService
{
    /// <summary>The wait after the start (tests shorten it).</summary>
    public TimeSpan Delay { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Completes when the startup preparation was started (tests); its result is the number of projects.</summary>
    public Task<int> Completion => completion.Task;

    private readonly TaskCompletionSource<int> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (!lifetime.ApplicationStarted.IsCancellationRequested)
            {
                var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
                    await started.Task.WaitAsync(stoppingToken);
            }
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, stoppingToken);
            await WarmLicencesAsync(stoppingToken);
            completion.TrySetResult(await dispatcher.PrepareAtStartupAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            completion.TrySetCanceled(stoppingToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Preparing the vector search backends after the start failed");
            completion.TrySetResult(0);
        }
    }

    /// <summary>Asks licensed plugins with vector search contributions that have not reported a licence yet to check it (at most 10 s each).</summary>
    private async Task WarmLicencesAsync(CancellationToken cancellationToken)
    {
        if (plugins is null) return;
        foreach (var id in plugins.ExtensionContributions.Where(c => c.Point == PluginExtensionPoints.VectorSearch).Select(c => c.PluginId).Distinct(StringComparer.Ordinal))
            if (plugins.HasLicenseCheck(id) && plugins.LicenseStatus(id) is null)
                await plugins.RunLicenseCheckAsync(id, cancellationToken);
    }
}
