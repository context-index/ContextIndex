// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// The audit entry of an automatic unload of a local embedding model: <c>embedding-profile.model-unloaded</c> like an administrator's unload,
/// with the actor "system" (channel system) and the reason (idle, or the GPU memory a chat model needed) in the details, old → new.
/// </summary>
internal static class EmbeddingUnloadAudit
{
    public const string Action = "embedding-profile.model-unloaded";

    public static string Details(string model, EmbeddingUnloadInfo info) => $"{model}: loaded, {info.Was ?? "?"} → not loaded; reason: {info.Describe()}";

    public static async Task WriteAsync(IServiceScopeFactory scopes, ILogger logger, string profileId, string model, EmbeddingUnloadInfo info)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is not { } audit) return;
            var details = Details(model, info);
            await audit.WriteAsync(new AuditEvent
            {
                Timestamp = info.At, Actor = "system", Channel = AuditChannels.System, Action = Action, Target = profileId,
                Details = details.Length > 1000 ? details[..1000] : details,
            }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The unload of the embedding model {Model} ({Profile}) could not be audited", model, profileId);
        }
    }
}

/// <summary>
/// Unloads local embedding models that were not used for the idle time (<see cref="EmbeddingHardwareSettings.IdleMinutes"/>: the Hardware
/// tab's value, else <c>ContextIndex:Embeddings:IdleUnloadMinutes</c>, default 15; 0 never). A model a call runs on, or one used since the
/// cutoff, is never unloaded (decided under the model's own lock, atomically with the start of calls); the next call loads it again. Every
/// unload is audited (actor system, reason idle). <see cref="UnloadIdleAsync"/> is one pass (the hosted service runs it periodically; tests
/// call it with a fake clock).
/// </summary>
public sealed class EmbeddingIdleUnloader(EmbeddingService embeddings, EmbeddingHardwareStore store, ContextIndexOptions options, IServiceScopeFactory scopes,
    ILogger<EmbeddingIdleUnloader> logger, TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>How often the hosted service checks.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    /// <summary>The idle time that applies now (0: never).</summary>
    public async Task<int> MinutesAsync(CancellationToken cancellationToken = default) => (await store.GetAsync(cancellationToken)).IdleMinutes(options.Embeddings);

    /// <summary>One pass: unloads every loaded local model that was not used for the idle time; returns the unloads (each audited).</summary>
    public async Task<IReadOnlyList<(string ProfileId, EmbeddingUnloadInfo Unload)>> UnloadIdleAsync(CancellationToken cancellationToken = default)
    {
        var minutes = await MinutesAsync(cancellationToken);
        if (minutes <= 0) return [];
        var now = clock.GetUtcNow();
        var cutoff = now - TimeSpan.FromMinutes(minutes);
        var done = new List<(string, EmbeddingUnloadInfo)>();
        foreach (var (profileId, model) in embeddings.ResidentModels())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var residency = model.Residency;
            if (!residency.Loaded || residency.InUse || residency.LastUsedAt is not { } used || used > cutoff) continue;
            var unload = model.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.Idle, At = now, IdleMinutes = minutes },
                NotUsedSince: cutoff));
            if (unload is null) continue;
            done.Add((profileId, unload));
            await EmbeddingUnloadAudit.WriteAsync(scopes, logger, profileId, model.Model, unload);
        }
        return done;
    }
}

/// <summary>Runs <see cref="EmbeddingIdleUnloader"/> every <see cref="EmbeddingIdleUnloader.CheckInterval"/> (web host and stdio MCP server).</summary>
public sealed class EmbeddingIdleUnloadService(EmbeddingIdleUnloader unloader, ILogger<EmbeddingIdleUnloadService> logger, TimeProvider? time = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(EmbeddingIdleUnloader.CheckInterval, time ?? TimeProvider.System);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try { await unloader.UnloadIdleAsync(stoppingToken); }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "The idle unload of the embedding models failed; it is tried again in {Interval}", EmbeddingIdleUnloader.CheckInterval);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}

/// <summary>
/// The local embedding models as the chat runtime's GPU neighbor (<see cref="IGpuMemoryNeighbor"/>): which of them run on which GPU, and the
/// release of the idle ones on a GPU a chat model needs (never one a call runs on; each release audited, actor system). Off with
/// <c>ContextIndex:Embeddings:ShareGpuWithChat = false</c>. Resolves the embedding service only when asked (no construction cycle with the chat
/// runtime).
/// </summary>
public sealed class EmbeddingGpuNeighbor(IServiceProvider services, ContextIndexOptions options, IServiceScopeFactory scopes, ILogger<EmbeddingGpuNeighbor> logger,
    TimeProvider? time = null) : IGpuMemoryNeighbor
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public IReadOnlyList<GpuNeighborModel> Resident()
    {
        if (!options.Embeddings.ShareGpuWithChat || services.GetService<EmbeddingService>() is not { } embeddings) return [];
        var result = new List<GpuNeighborModel>();
        foreach (var (profileId, model) in embeddings.ResidentModels())
        {
            var residency = model.Residency;
            if (residency.GpuStableId is { } device)
                result.Add(new GpuNeighborModel(profileId, model.Model, device, residency.Plan?.GpuMemoryBytes ?? 0, !residency.InUse, residency.LoadedAt));
        }
        return result;
    }

    public async Task<IReadOnlyList<GpuNeighborRelease>> ReleaseIdleAsync(string deviceId, string forModel, CancellationToken cancellationToken)
    {
        if (!options.Embeddings.ShareGpuWithChat || services.GetService<EmbeddingService>() is not { } embeddings) return [];
        var released = new List<GpuNeighborRelease>();
        foreach (var (profileId, model) in embeddings.ResidentModels())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var residency = model.Residency;
            if (residency.GpuStableId != deviceId) continue;
            var unload = model.TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo
            {
                Kind = EmbeddingUnloadKinds.GpuForChat, At = clock.GetUtcNow(), ForModel = forModel, DeviceName = residency.Plan?.Gpu?.Name,
            }, OnGpu: deviceId));
            if (unload is null) continue;
            released.Add(new GpuNeighborRelease(profileId, model.Model, deviceId, residency.Plan?.GpuMemoryBytes ?? 0, unload.Was));
            await EmbeddingUnloadAudit.WriteAsync(scopes, logger, profileId, model.Model, unload);
        }
        return released;
    }
}
