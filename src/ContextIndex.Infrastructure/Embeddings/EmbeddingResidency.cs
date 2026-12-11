// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Why a local embedding model was unloaded (the live status, the Hardware tab and the audit log say it).</summary>
public static class EmbeddingUnloadKinds
{
    /// <summary>An administrator unloaded it (Administration › Embedding models, or the API).</summary>
    public const string Manual = "manual";
    /// <summary>It was not used for the idle time (<c>ContextIndex:Embeddings:IdleUnloadMinutes</c> or the Hardware tab's value).</summary>
    public const string Idle = "idle";
    /// <summary>It was idle on a GPU a chat model needed: unloaded so that the chat model gets the GPU's memory.</summary>
    public const string GpuForChat = "gpu-for-chat";
    /// <summary>
    /// The driver of the GPU it ran on changed while it was loaded: unloaded so that its next use loads it with the new driver, which embeds
    /// the probe texts again and compares them with the vectors its space holds.
    /// </summary>
    public const string DriverChanged = "driver-changed";

    public static readonly IReadOnlyList<string> All = [Manual, Idle, GpuForChat, DriverChanged];
}

/// <summary>The last unload of a profile's model: why, when, by whom, where it ran, and for which chat model it made room.</summary>
public sealed record EmbeddingUnloadInfo
{
    /// <summary><see cref="EmbeddingUnloadKinds"/>.</summary>
    public required string Kind { get; init; }
    public required DateTimeOffset At { get; init; }
    /// <summary>The administrator of a manual unload; "system" for the automatic ones.</summary>
    public string Actor { get; init; } = "system";
    /// <summary>The idle time of an idle unload.</summary>
    public int? IdleMinutes { get; init; }
    /// <summary>The chat model that needed the GPU (<c>provider:name</c>), for <see cref="EmbeddingUnloadKinds.GpuForChat"/>.</summary>
    public string? ForModel { get; init; }
    /// <summary>The GPU it ran on, for <see cref="EmbeddingUnloadKinds.GpuForChat"/>.</summary>
    public string? DeviceName { get; init; }
    /// <summary>Where it ran before ("CPU (12 threads)", "DirectML (GPU 0: …)"; English, as in the log).</summary>
    public string? Was { get; init; }

    /// <summary>The reason as the audit log and the application log say it (English).</summary>
    public string Describe() => Kind switch
    {
        EmbeddingUnloadKinds.Idle => $"idle ({IdleMinutes} min without use)",
        EmbeddingUnloadKinds.GpuForChat => $"GPU memory for the chat model {ForModel}" + (DeviceName is { Length: > 0 } device ? $" on {device}" : ""),
        EmbeddingUnloadKinds.DriverChanged => "the driver of " + (DeviceName is { Length: > 0 } gpu ? gpu : "its GPU") + " changed",
        _ => "unloaded by " + Actor,
    };
}

/// <summary>A local model's state in memory at one moment (taken under the provider's lock).</summary>
/// <param name="Loaded">Its sessions are in memory.</param>
/// <param name="InUse">An embedding call runs on its sessions now.</param>
/// <param name="LastUsedAt">When the last call began or ended (null before the first).</param>
/// <param name="LoadedAt">When the current sessions were loaded.</param>
/// <param name="Plan">The placement the current sessions were loaded for (null when not loaded).</param>
/// <param name="Execution">Where it runs.</param>
/// <param name="LastUnload">Its last unload (null when it never was unloaded in this process).</param>
public sealed record EmbeddingResidency(bool Loaded, bool InUse, DateTimeOffset? LastUsedAt, DateTimeOffset? LoadedAt, EmbeddingDevicePlan? Plan,
    EmbeddingExecution Execution, EmbeddingUnloadInfo? LastUnload)
{
    public static EmbeddingResidency None { get; } = new(false, false, null, null, null, new EmbeddingExecution(), null);

    /// <summary>The model is being loaded since then (null: no load runs).</summary>
    public DateTimeOffset? LoadingSince { get; init; }

    /// <summary>A cancelled load has not returned from creating its session yet: its memory is released when it does.</summary>
    public bool Cancelling { get; init; }

    /// <summary>The stable id of the GPU it runs on (the same ids as the chat models' devices), else null (the CPU, or not loaded).</summary>
    public string? GpuStableId => Loaded && Execution.OnGpu ? Plan?.Gpu?.StableId : null;

    /// <summary>When the idle unload will unload it (loaded, not in use, idle unload on), else null.</summary>
    public DateTimeOffset? UnloadsAt(int idleMinutes) =>
        Loaded && !InUse && idleMinutes > 0 && LastUsedAt is { } used ? used + TimeSpan.FromMinutes(idleMinutes) : null;
}

/// <summary>
/// How local embedding models and chat models share a GPU (pure; unit-tested). Chat models have priority on a GPU: they are large, slow to
/// load and much slower on the CPU, while an embedding model loads in seconds and runs well on the CPU. So an idle embedding model makes room
/// when a chat model needs the GPU (<see cref="IGpuMemoryNeighbor"/>), and an embedding model never pushes a chat model off the GPU: when the
/// loaded chat models leave too little room on its GPU, it loads on the CPU (<see cref="EmbeddingHardwareReasons.GpuChatMemory"/>).
/// Both directions are decided from the same estimates, so they cannot undo each other.
/// </summary>
public static class EmbeddingGpuArbitration
{
    /// <summary>
    /// The placement the model loads with: <paramref name="plan"/>, or the CPU when the chat models on its GPU reserve so much of the GPU's
    /// memory that the model's estimated need no longer fits next to them (with the chat runtime's reserve kept free: 10 %, at least 512 MB).
    /// Unknown sizes (0) never move a model.
    /// </summary>
    /// <param name="plan">The planned placement.</param>
    /// <param name="chatReservedBytes">Video memory the loaded chat models reserve on the plan's GPU.</param>
    /// <param name="chatModels">Those chat models (for the detail).</param>
    public static EmbeddingDevicePlan Admit(EmbeddingDevicePlan plan, long chatReservedBytes, IReadOnlyList<string> chatModels)
    {
        if (plan.Gpu is not { } gpu || chatReservedBytes <= 0 || plan.GpuMemoryBytes <= 0 || gpu.UsableMemoryBytes <= 0) return plan;
        var reserve = Math.Max(GpuPlanner.ReserveBytes, (long)(gpu.UsableMemoryBytes * GpuPlanner.ReserveShare));
        var room = gpu.UsableMemoryBytes - chatReservedBytes - reserve;
        if (plan.GpuMemoryBytes <= room) return plan;
        var detail = $"{gpu.Name}: the chat models {string.Join(", ", chatModels)} use about {Gb(chatReservedBytes)} of {Gb(gpu.UsableMemoryBytes)}; " +
                     $"the embedding model needs about {Gb(plan.GpuMemoryBytes)}";
        return plan with { Gpu = null, Reason = EmbeddingHardwareReasons.GpuChatMemory, Detail = detail };
    }

    private static string Gb(long bytes) => (bytes / 1024.0 / 1024 / 1024).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
}

/// <summary>What an unload asks for.</summary>
/// <param name="Reason">Why (its <see cref="EmbeddingUnloadInfo.Was"/> is filled in by the model).</param>
/// <param name="NotUsedSince">Only when the model was not used after this moment (the idle unload).</param>
/// <param name="OnGpu">Only when the model runs on this GPU (its stable id).</param>
/// <param name="OnlyIdle">Only when no call runs on it (the automatic unloads); false: running calls finish on the old sessions (an administrator's unload).</param>
public sealed record EmbeddingUnloadRequest(EmbeddingUnloadInfo Reason, DateTimeOffset? NotUsedSince = null, string? OnGpu = null, bool OnlyIdle = true);

/// <summary>A local embedding model held in this process's memory (the built-in ONNX provider): its state and its unload.</summary>
public interface IResidentEmbeddingModel
{
    /// <summary>The model id of its profile.</summary>
    string Model { get; }

    EmbeddingResidency Residency { get; }

    /// <summary>Unloads it when <paramref name="request"/> allows that (decided atomically with the start of calls); null when nothing was unloaded.</summary>
    EmbeddingUnloadInfo? TryUnload(EmbeddingUnloadRequest request);

    /// <summary>
    /// Cancels its load in progress (an administrator, <paramref name="actor"/>): the calls waiting for it stop waiting at once, and what the
    /// load created is disposed when it returns. Null when it is not loading.
    /// </summary>
    EmbeddingLoadCancel? CancelLoad(string actor) => null;
}

/// <summary>A cancelled load of a local embedding model.</summary>
/// <param name="StartedAt">When the load started.</param>
/// <param name="Elapsed">How long it had run when it was cancelled.</param>
/// <param name="Released">Completes when the load has returned and its sessions are disposed (its memory released).</param>
public sealed record EmbeddingLoadCancel(DateTimeOffset StartedAt, TimeSpan Elapsed, Task Released);
