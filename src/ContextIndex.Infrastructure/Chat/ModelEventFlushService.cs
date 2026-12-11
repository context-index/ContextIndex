// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>
/// Stores the model runtime's events (<see cref="ModelEventLog"/>) in batches: shortly after the first waiting event, at most 500 per write, and
/// what is left on shutdown. Loads and answers never wait for it; a failing write is retried with the next batch (the events stay queued).
/// </summary>
public sealed class ModelEventFlushService(ModelEventLog log, IServiceScopeFactory scopes, ILogger<ModelEventFlushService> logger) : BackgroundService
{
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);
    public const int BatchSize = 500;
    private readonly List<ChatModelEventRecord> pending = new(64);
    private readonly SemaphoreSlim gate = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await log.Reader.WaitToReadAsync(stoppingToken)) break;
                await Task.Delay(Delay, stoppingToken);
                await FlushAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "Storing {Count} model events failed; they are written with the next batch", pending.Count);
                try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
        try { await FlushAsync(CancellationToken.None); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "The final write of the model events failed"); }
    }

    /// <summary>Writes every waiting event now (also used by tests and before the events page reads them).</summary>
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            while (true)
            {
                while (pending.Count < BatchSize && log.Reader.TryRead(out var record)) pending.Add(record);
                if (pending.Count == 0) return;
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<IChatDb>();
                db.ChatModelEvents.AddRange(pending);
                await db.SaveChangesAsync(cancellationToken);
                pending.Clear();
            }
        }
        finally
        {
            gate.Release();
        }
    }
}
