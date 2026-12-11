// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>A model of another part of the process that holds memory on a GPU (a local embedding model), as the chat runtime sees it.</summary>
/// <param name="Id">The neighbor's own id of it (an embedding profile id).</param>
/// <param name="Name">Its name for events and logs (the embedding model).</param>
/// <param name="DeviceId">The GPU's stable id (<see cref="GpuDevice.StableId"/>; the same ids as the chat models' devices).</param>
/// <param name="Bytes">Estimated video memory it holds there.</param>
/// <param name="Idle">No call runs on it now (it may be released).</param>
/// <param name="LoadedAt">When it was loaded (a device budget measured before that does not include it yet).</param>
public sealed record GpuNeighborModel(string Id, string Name, string DeviceId, long Bytes, bool Idle, DateTimeOffset? LoadedAt);

/// <summary>A model a neighbor released for a chat model.</summary>
/// <param name="Was">Where it ran (English, as in the log).</param>
public sealed record GpuNeighborRelease(string Id, string Name, string DeviceId, long Bytes, string? Was);

/// <summary>
/// Another user of the GPUs in this process (the local embedding models): the chat runtime asks it to release its idle models on a GPU before
/// a chat model that needs that GPU's memory loads. Implementations never release a model that is in use (decided under their own lock), audit
/// every release, and must not call back into the chat runtime.
/// </summary>
public interface IGpuMemoryNeighbor
{
    /// <summary>The neighbor's models that are on a GPU now (a snapshot; cheap, never blocks long).</summary>
    IReadOnlyList<GpuNeighborModel> Resident();

    /// <summary>Releases the neighbor's idle models on <paramref name="deviceId"/> for <paramref name="forModel"/> (audited); returns what was released.</summary>
    Task<IReadOnlyList<GpuNeighborRelease>> ReleaseIdleAsync(string deviceId, string forModel, CancellationToken cancellationToken);
}

/// <summary>When the chat runtime releases a neighbor's idle models on a GPU (pure; unit-tested).</summary>
public static class GpuNeighborArbitration
{
    /// <summary>
    /// True when a chat model that needs <paramref name="neededBytes"/> on the budget's GPU does not fit into its free memory (plus the
    /// model's own old instances there, <paramref name="ownBytes"/>) and an idle neighbor model is on that GPU. Neighbor models loaded after
    /// the budget was measured are not in its free memory yet: they are subtracted. The release is decided whether or not it frees enough for
    /// the whole model: every freed byte lets more of the model's layers run on the GPU.
    /// </summary>
    public static bool ShouldRelease(long neededBytes, DeviceBudget budget, long ownBytes, IReadOnlyList<GpuNeighborModel> neighbors)
    {
        var id = budget.Device.StableId;
        var onDevice = neighbors.Where(n => n.DeviceId == id).ToList();
        if (neededBytes <= 0 || !onDevice.Any(n => n.Idle)) return false;
        var unseen = budget.MeasuredAt is { } measured ? onDevice.Where(n => n.LoadedAt is { } at && at > measured).Sum(n => n.Bytes) : 0;
        var free = budget.FreeBytes - unseen + ownBytes;
        return free <= 0 || neededBytes > Usable(budget.Device, free);
    }

    /// <summary><see cref="GpuPlanner.Usable"/> for a known free amount (also a small one).</summary>
    private static long Usable(GpuDevice device, long free) =>
        Math.Max(0, free - Math.Max(GpuPlanner.ReserveBytes, (long)(free * GpuPlanner.ReserveShare)) - GpuPlanner.ComputeBytes);

    /// <summary>
    /// The GPU an automatic placement will use (the choice of <see cref="GpuPlanner.Choose"/> among the usable devices, with their free memory
    /// from the budgets); null when no GPU can be used.
    /// </summary>
    public static GpuDevice? AutomaticDevice(IReadOnlyList<DeviceBudget> budgets, string? preferred) =>
        GpuPlanner.Choose(budgets.Where(b => b.Usable).Select(b => b.Device with { FreeMemoryBytes = b.FreeBytes }).ToList(), preferred, out _);
}
