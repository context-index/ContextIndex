// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>
/// What a successful load of a model amounts to, as classes: where it ended up (<see cref="ModelLoadOutcomes"/>), what the administrator chose
/// (<see cref="ModelPlacementChoices"/>), the memory the whole model needs and, when it did not fit one GPU on a machine with several, whether
/// the GPUs together would have held it (<see cref="GpuFitClasses"/>). Stored with the load's event; the anonymous usage statistics reduce it
/// to classes (never a device name or id, never a model name).
/// </summary>
public sealed record ModelLoadSignal
{
    /// <summary><see cref="ModelLoadOutcomes"/>.</summary>
    public required string Outcome { get; init; }
    /// <summary><see cref="ModelPlacementChoices"/>.</summary>
    public required string Choice { get; init; }
    /// <summary>
    /// Memory of the whole model on GPUs as the placement estimates it: all layers with the key/value caches of its parallel chats and the output
    /// layer (<see cref="ModelShape.AllBytes"/>, without the compute buffers); null when the shape is unknown.
    /// </summary>
    public long? NeededBytes { get; init; }
    /// <summary>
    /// <see cref="GpuFitClasses"/> for a load that did not fit the chosen GPU (<see cref="ModelLoadOutcomes.GpuPartial"/>,
    /// <see cref="ModelLoadOutcomes.CpuNoFit"/>) on a machine with at least two usable GPUs; null otherwise.
    /// </summary>
    public string? GpuFit { get; init; }
    /// <summary>GPUs the placement could use at the time of the load (probed, supported and not blocked).</summary>
    public int UsableGpus { get; init; }
}

/// <summary>Where a loaded model ended up (<see cref="ModelLoadSignal.Outcome"/>).</summary>
public static class ModelLoadOutcomes
{
    /// <summary>All layers on one GPU.</summary>
    public const string GpuFull = "gpu-full";
    /// <summary>Some layers on one GPU, the rest on the CPU: the model did not fit the GPU's free memory.</summary>
    public const string GpuPartial = "gpu-partial";
    /// <summary>Some layers on one GPU because the administrator limited the GPU layers (not because of the memory).</summary>
    public const string GpuPartialLimited = "gpu-partial-limited";
    /// <summary>On the CPU because the model did not fit a GPU (too few layers fit, no video memory or, for an integrated GPU, no system memory).</summary>
    public const string CpuNoFit = "cpu-no-fit";
    /// <summary>On the CPU for another reason: pinned to the CPU, GPU acceleration off, no usable GPU, a failed GPU.</summary>
    public const string Cpu = "cpu";
    /// <summary>One instance with its layers split across GPUs (placement plugin).</summary>
    public const string GpuSplit = "gpu-split";
    /// <summary>Several instances (replicas of a placement plugin).</summary>
    public const string MultiInstance = "multi-instance";

    public static IReadOnlyList<string> All { get; } = [GpuFull, GpuPartial, GpuPartialLimited, CpuNoFit, Cpu, GpuSplit, MultiInstance];
}

/// <summary>The placement an administrator chose for a model (<see cref="ModelRuntimeOverride.Device"/>, <see cref="ModelRuntimeOverride.PlacementStrategy"/>).</summary>
public static class ModelPlacementChoices
{
    /// <summary>The built-in automatic placement (no device pinned).</summary>
    public const string Automatic = "automatic";
    /// <summary>Pinned to one GPU.</summary>
    public const string PinnedGpu = "pinned-gpu";
    /// <summary>Pinned to the CPU (CPU only).</summary>
    public const string PinnedCpu = "pinned-cpu";
    /// <summary>A placement plugin's strategy.</summary>
    public const string Plugin = "plugin";

    public static IReadOnlyList<string> All { get; } = [Automatic, PinnedGpu, PinnedCpu, Plugin];

    /// <summary>The configured choice of a model: a plugin strategy first, else its device pin, else automatic.</summary>
    public static string Of(ModelRuntimeOverride own) =>
        own.PlacementStrategy is { Length: > 0 } strategy && strategy != AutomaticPlacementStrategy.StrategyId ? Plugin
        : own.Device == ModelDevicePins.Cpu ? PinnedCpu
        : ModelDevicePins.DeviceIdOf(own.Device) is not null ? PinnedGpu
        : Automatic;
}

/// <summary>Would the GPUs of the machine together have held a model that did not fit one (<see cref="ModelLoadSignal.GpuFit"/>)?</summary>
public static class GpuFitClasses
{
    /// <summary>One of the GPUs alone had room (the model was placed on another one, e.g. pinned).</summary>
    public const string Single = "single";
    /// <summary>The free memory of all usable GPUs together would have held it.</summary>
    public const string Free = "free";
    /// <summary>Only the total memory of all usable GPUs together would have held it (other models or programs use the rest).</summary>
    public const string Total = "total";
    /// <summary>Not even all GPUs together.</summary>
    public const string None = "none";

    public static IReadOnlyList<string> All { get; } = [Single, Free, Total, None];
}

/// <summary>Classifies a successful load (pure: the placements, the settings, the shape and the device budgets come from the runtime).</summary>
public static class ModelLoadSignals
{
    /// <param name="placements">The loaded instances (one in the core).</param>
    /// <param name="choice">The <see cref="ModelPlacementChoices"/> the load was made for.</param>
    /// <param name="configuredGpuLayers">The administrator's GPU layer limit (<see cref="ChatSettings.GpuLayers"/>; 0: automatic).</param>
    /// <param name="shape">The model's shape with the cache of one parallel chat (null: unknown).</param>
    /// <param name="slots">Parallel chats the model was loaded with.</param>
    /// <param name="devices">The device budgets the placement was planned with.</param>
    public static ModelLoadSignal Classify(IReadOnlyList<ModelPlacement> placements, string choice, int configuredGpuLayers, ModelShape? shape, int slots,
        IReadOnlyList<DeviceBudget> devices)
    {
        var outcome = Outcome(placements, configuredGpuLayers);
        var needed = Needed(shape, slots);
        var usable = devices.Where(d => d.Usable && d.Device.Supported).ToList();
        string? fit = null;
        if (outcome is ModelLoadOutcomes.GpuPartial or ModelLoadOutcomes.CpuNoFit && usable.Count >= 2 && needed is { } bytes)
        {
            var free = usable.Select(d => Room(d.Device, d.FreeBytes)).ToList();
            fit = free.Max() >= bytes ? GpuFitClasses.Single
                : free.Sum() >= bytes ? GpuFitClasses.Free
                : usable.Sum(d => Room(d.Device, d.Device.MemoryBytes)) >= bytes ? GpuFitClasses.Total
                : GpuFitClasses.None;
        }
        return new ModelLoadSignal { Outcome = outcome, Choice = choice, NeededBytes = needed, GpuFit = fit, UsableGpus = usable.Count };
    }

    /// <summary>Where the instances run: one GPU fully or partly, a split, several instances, or the CPU (because the model did not fit, or not).</summary>
    public static string Outcome(IReadOnlyList<ModelPlacement> placements, int configuredGpuLayers)
    {
        if (placements.Count > 1) return ModelLoadOutcomes.MultiInstance;
        if (placements.Count == 0) return ModelLoadOutcomes.Cpu;
        var p = placements[0];
        if (p.UsesGpu)
        {
            if (p.Split.Count > 1) return ModelLoadOutcomes.GpuSplit;
            if (p.TotalLayers <= 0 || p.LayersOffloaded >= p.TotalLayers) return ModelLoadOutcomes.GpuFull;
            return configuredGpuLayers > 0 ? ModelLoadOutcomes.GpuPartialLimited : ModelLoadOutcomes.GpuPartial;
        }
        return p.Reason is GpuFallbackReasons.NoMemory or GpuFallbackReasons.FewLayers or GpuFallbackReasons.NoSystemMemory
            ? ModelLoadOutcomes.CpuNoFit
            : ModelLoadOutcomes.Cpu;
    }

    /// <summary>All layers with the caches of <paramref name="slots"/> parallel chats (null: unknown shape).</summary>
    public static long? Needed(ModelShape? shape, int slots)
    {
        if (shape is not { WeightBytes: > 0 }) return null;
        var withSlots = slots <= 1 ? shape : shape with { KeyValueCacheBytes = shape.KeyValueCacheBytes * slots };
        return withSlots.AllBytes;
    }

    /// <summary>What a device's layers and caches may use of <paramref name="bytes"/> (the planner's reserve and compute buffers subtracted).</summary>
    private static long Room(GpuDevice device, long bytes) => bytes <= 0 ? 0 : GpuPlanner.Usable(device, bytes);
}
