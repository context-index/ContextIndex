// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The classes of a successful model load for the usage statistics (pure, no GPU): where it ended up, what the administrator chose, the
/// memory the whole model needs, whether the GPUs together would have held a model that did not fit one, and the counter classes of them.
/// </summary>
public sealed class ModelLoadSignalTests
{
    private const long Gb = 1L << 30;

    private static GpuDevice Gpu(int index, long memory, long? free = null, GpuDeviceKind kind = GpuDeviceKind.Discrete, bool supported = true) => new()
    {
        Index = index, Name = "GPU " + index, Kind = kind, VendorId = 0x10DE, MemoryBytes = memory, FreeMemoryBytes = free ?? memory, Supported = supported,
        Uuid = new string((char)('a' + index), 32),
    };

    private static DeviceBudget Budget(GpuDevice device, long reserved = 0, bool usable = true) =>
        new(device, reserved, Math.Max(0, GpuPlanner.Free(device) - reserved), usable);

    private static ModelPlacement OnGpu(int layers, int total) => new()
    {
        Backend = GpuBackends.Vulkan, DeviceName = "GPU 0", LayersOffloaded = layers, TotalLayers = total,
    };

    private static ModelPlacement OnCpu(string? reason) => new() { Backend = GpuBackends.Cpu, TotalLayers = 37, Reason = reason };

    /// <summary>36 layers, 14 GB of weights and 2 GB of cache per parallel chat: about 16 GB for the whole model with one chat.</summary>
    private static readonly ModelShape Shape = new(36, 14 * Gb, 2 * Gb);

    [Fact]
    public void Outcomes_tell_a_whole_gpu_load_from_a_partial_offload_a_cpu_fallback_for_lack_of_memory_and_the_plugin_placements()
    {
        Assert.Equal(ModelLoadOutcomes.GpuFull, ModelLoadSignals.Outcome([OnGpu(37, 37)], 0));
        // Layer counts unknown: on the GPU only as a whole.
        Assert.Equal(ModelLoadOutcomes.GpuFull, ModelLoadSignals.Outcome([OnGpu(int.MaxValue, 0)], 0));
        Assert.Equal(ModelLoadOutcomes.GpuPartial, ModelLoadSignals.Outcome([OnGpu(20, 37)], 0));
        // The administrator's layer limit is not a memory problem.
        Assert.Equal(ModelLoadOutcomes.GpuPartialLimited, ModelLoadSignals.Outcome([OnGpu(20, 37)], 20));
        Assert.Equal(ModelLoadOutcomes.CpuNoFit, ModelLoadSignals.Outcome([OnCpu(GpuFallbackReasons.NoMemory)], 0));
        Assert.Equal(ModelLoadOutcomes.CpuNoFit, ModelLoadSignals.Outcome([OnCpu(GpuFallbackReasons.FewLayers)], 0));
        Assert.Equal(ModelLoadOutcomes.CpuNoFit, ModelLoadSignals.Outcome([OnCpu(GpuFallbackReasons.NoSystemMemory)], 0));
        foreach (var reason in new string?[] { GpuFallbackReasons.PinnedCpu, GpuFallbackReasons.Off, GpuFallbackReasons.NoDevice, GpuFallbackReasons.SelfTestFailed, null })
            Assert.Equal(ModelLoadOutcomes.Cpu, ModelLoadSignals.Outcome([OnCpu(reason)], 0));
        var split = OnGpu(37, 37) with { Split = [new PlacementShare("uuid:a", "A", 0.5, Gb), new PlacementShare("uuid:b", "B", 0.5, Gb)] };
        Assert.Equal(ModelLoadOutcomes.GpuSplit, ModelLoadSignals.Outcome([split], 0));
        Assert.Equal(ModelLoadOutcomes.MultiInstance, ModelLoadSignals.Outcome([OnGpu(37, 37), OnCpu(null) with { InstanceId = "1" }], 0));
    }

    [Fact]
    public void The_choice_is_the_configured_one_a_plugin_strategy_first_then_the_device_pin()
    {
        Assert.Equal(ModelPlacementChoices.Automatic, ModelPlacementChoices.Of(ModelRuntimeOverride.None));
        Assert.Equal(ModelPlacementChoices.PinnedCpu, ModelPlacementChoices.Of(new ModelRuntimeOverride { Device = ModelDevicePins.Cpu }));
        Assert.Equal(ModelPlacementChoices.PinnedGpu, ModelPlacementChoices.Of(new ModelRuntimeOverride { Device = "gpu:uuid:0123" }));
        Assert.Equal(ModelPlacementChoices.Plugin, ModelPlacementChoices.Of(new ModelRuntimeOverride { Device = "gpu:uuid:0123", PlacementStrategy = "acme.split" }));
        Assert.Equal(ModelPlacementChoices.Automatic, ModelPlacementChoices.Of(new ModelRuntimeOverride { PlacementStrategy = AutomaticPlacementStrategy.StrategyId }));
    }

    [Fact]
    public void The_needed_memory_is_the_whole_model_with_the_caches_of_its_parallel_chats()
    {
        Assert.Equal(Shape.AllBytes, ModelLoadSignals.Needed(Shape, 1));
        Assert.Equal((Shape with { KeyValueCacheBytes = 3 * Shape.KeyValueCacheBytes }).AllBytes, ModelLoadSignals.Needed(Shape, 3));
        Assert.Null(ModelLoadSignals.Needed(null, 1));
        Assert.Null(ModelLoadSignals.Needed(new ModelShape(0, 0, 0), 1));
    }

    [Fact]
    public void A_model_that_did_not_fit_one_gpu_is_checked_against_another_gpu_the_free_and_the_total_memory_of_all_gpus()
    {
        var partial = new[] { OnGpu(20, 37) };
        // Two 12 GB cards, both free: neither holds 16 GB alone, both together do.
        var signal = ModelLoadSignals.Classify(partial, ModelPlacementChoices.Automatic, 0, Shape, 1, [Budget(Gpu(0, 12 * Gb)), Budget(Gpu(1, 12 * Gb))]);
        Assert.Equal((ModelLoadOutcomes.GpuPartial, ModelPlacementChoices.Automatic, GpuFitClasses.Free, 2), (signal.Outcome, signal.Choice, signal.GpuFit, signal.UsableGpus));
        Assert.Equal(Shape.AllBytes, signal.NeededBytes);

        // Another model takes 8 GB of the second card: only the total memory would have held it.
        Assert.Equal(GpuFitClasses.Total,
            ModelLoadSignals.Classify(partial, ModelPlacementChoices.Automatic, 0, Shape, 1, [Budget(Gpu(0, 12 * Gb)), Budget(Gpu(1, 12 * Gb), reserved: 8 * Gb)]).GpuFit);
        // Pinned to the small card while the big one had room: one GPU alone would have done.
        Assert.Equal(GpuFitClasses.Single,
            ModelLoadSignals.Classify(partial, ModelPlacementChoices.PinnedGpu, 0, Shape, 1, [Budget(Gpu(0, 8 * Gb)), Budget(Gpu(1, 24 * Gb))]).GpuFit);
        // Two 6 GB cards: not even together; four parallel chats make it bigger still.
        Assert.Equal(GpuFitClasses.None,
            ModelLoadSignals.Classify(partial, ModelPlacementChoices.Automatic, 0, Shape, 4, [Budget(Gpu(0, 6 * Gb)), Budget(Gpu(1, 6 * Gb))]).GpuFit);
        // On the CPU because it did not fit: the same check.
        Assert.Equal(GpuFitClasses.Free,
            ModelLoadSignals.Classify([OnCpu(GpuFallbackReasons.FewLayers)], ModelPlacementChoices.Automatic, 0, Shape, 1, [Budget(Gpu(0, 12 * Gb)), Budget(Gpu(1, 12 * Gb))]).GpuFit);
    }

    [Fact]
    public void Without_two_usable_gpus_or_for_loads_that_fit_no_combined_fit_is_computed()
    {
        var two = new[] { Budget(Gpu(0, 12 * Gb)), Budget(Gpu(1, 12 * Gb)) };
        var single = ModelLoadSignals.Classify([OnGpu(20, 37)], ModelPlacementChoices.Automatic, 0, Shape, 1, [Budget(Gpu(0, 12 * Gb))]);
        Assert.Equal((ModelLoadOutcomes.GpuPartial, (string?)null, 1), (single.Outcome, single.GpuFit, single.UsableGpus));
        // Unusable or unsupported devices are not counted.
        var blocked = ModelLoadSignals.Classify([OnGpu(20, 37)], ModelPlacementChoices.Automatic, 0, Shape, 1,
            [Budget(Gpu(0, 12 * Gb)), Budget(Gpu(1, 12 * Gb), usable: false), Budget(Gpu(2, 12 * Gb, supported: false))]);
        Assert.Equal(((string?)null, 1), (blocked.GpuFit, blocked.UsableGpus));
        Assert.Null(ModelLoadSignals.Classify([OnGpu(37, 37)], ModelPlacementChoices.Automatic, 0, Shape, 1, two).GpuFit);
        Assert.Null(ModelLoadSignals.Classify([OnGpu(20, 37)], ModelPlacementChoices.Automatic, 20, Shape, 1, two).GpuFit);
        Assert.Null(ModelLoadSignals.Classify([OnCpu(GpuFallbackReasons.PinnedCpu)], ModelPlacementChoices.PinnedCpu, 0, Shape, 1, two).GpuFit);
        // Unknown shape: no size, no fit.
        var unknown = ModelLoadSignals.Classify([OnGpu(20, 37)], ModelPlacementChoices.Automatic, 0, null, 1, two);
        Assert.Equal(((long?)null, (string?)null), (unknown.NeededBytes, unknown.GpuFit));
    }

    [Fact]
    public void The_counter_classes_are_from_fixed_lists_and_pass_the_key_grammar()
    {
        Assert.Equal("unknown", UsageClasses.ModelMemory(null));
        Assert.Equal("0-1gb", UsageClasses.ModelMemory(1 * Gb));
        Assert.Equal("4-7gb", UsageClasses.ModelMemory((long)(3.6 * Gb)));
        Assert.Equal("16-23gb", UsageClasses.ModelMemory(Shape.AllBytes));
        Assert.Equal("24-47gb", UsageClasses.ModelMemory(40 * Gb));
        Assert.Equal("48-95gb", UsageClasses.ModelMemory(70 * Gb));
        Assert.Equal("96gb+", UsageClasses.ModelMemory(240 * Gb));
        Assert.Equal("other", UsageClasses.PlacementChoice("gpu:uuid:0123"));
        Assert.Equal("other", UsageClasses.LoadOutcome("GPU NVIDIA RTX 4090"));
        Assert.Null(UsageClasses.CombinedFit(GpuFitClasses.None));
        // Another GPU alone had room: no demand for a split.
        Assert.Null(UsageClasses.CombinedFit(GpuFitClasses.Single));
        Assert.Null(UsageClasses.CombinedFit("whatever"));
        Assert.Equal("unknown", UsageClasses.FitClass(null));
        Assert.Equal("unknown", UsageClasses.FitClass("whatever"));
        Assert.Equal([.. GpuFitClasses.All], GpuFitClasses.All.Select(UsageClasses.FitClass));
        Assert.Equal(["0", "1", "2", "3", "4+", "4+"], new int?[] { null, 1, 2, 3, 4, 9 }.Select(UsageClasses.GpuCount));
        foreach (var outcome in ModelLoadOutcomes.All)
        foreach (var choice in ModelPlacementChoices.All)
        foreach (var size in new long?[] { null, 1 * Gb, 100 * Gb })
        {
            var key = UsageMetrics.Key(UsageMetrics.ModelLoadPlacements, ("choice", UsageClasses.PlacementChoice(choice)), ("outcome", UsageClasses.LoadOutcome(outcome)),
                ("size", UsageClasses.ModelMemory(size)));
            Assert.True(UsageMetrics.IsValidKey(key), key);
            // Values pass unchanged (no character replaced by the key normalization).
            Assert.Contains("outcome=" + outcome + ",", key, StringComparison.Ordinal);
            Assert.Contains("choice=" + choice + ",", key, StringComparison.Ordinal);
        }
        foreach (var fit in new[] { GpuFitClasses.Free, GpuFitClasses.Total })
        {
            var key = UsageMetrics.Key(UsageMetrics.ModelLoadFitsCombinedGpus, ("gpus", UsageClasses.GpuCount(4)), ("memory", UsageClasses.CombinedFit(fit)),
                ("outcome", ModelLoadOutcomes.CpuNoFit), ("size", UsageClasses.ModelMemory(240 * Gb)));
            Assert.True(UsageMetrics.IsValidKey(key), key);
            Assert.Contains("gpus=4+,memory=" + fit, key, StringComparison.Ordinal);
        }
        foreach (var fit in GpuFitClasses.All.Append("unknown"))
            Assert.True(UsageMetrics.IsValidKey(UsageMetrics.Key(UsageMetrics.ModelLoadNoSingleGpuFit, ("fit", fit), ("gpus", "1"), ("outcome", ModelLoadOutcomes.GpuPartial),
                ("size", "8-15gb"))));
    }
}
