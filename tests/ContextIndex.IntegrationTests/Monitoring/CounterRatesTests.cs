// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.IntegrationTests.Monitoring;

public sealed class CounterRatesTests
{
    [Fact]
    public void Increasing_counters_give_per_second_rates()
    {
        Assert.Equal(500UL, CounterRates.Delta(1000, 1500));
        Assert.Equal(250, CounterRates.PerSecond(1000, 1500, 2.0));
        Assert.Equal(0, CounterRates.PerSecond(1000, 1000, 1.0));
    }

    [Fact]
    public void A_32_bit_counter_that_wraps_counts_across_the_wrap()
    {
        // 100 bytes before 2^32, 400 after the wrap.
        var previous = uint.MaxValue - 99UL;
        Assert.Equal(500UL, CounterRates.Delta(previous, 400));
        Assert.Equal(500, CounterRates.PerSecond(previous, 400, 1.0));
    }

    [Fact]
    public void A_reset_counter_gives_no_rate_instead_of_a_spike()
    {
        // 64-bit counter going backwards (statistics cleared, device re-created).
        Assert.Null(CounterRates.Delta(10_000_000_000, 5));
        // A small 32-bit value that drops is a reset, not a wrap (it was far from 2^32).
        Assert.Null(CounterRates.Delta(3_000_000, 10));
        Assert.Null(CounterRates.PerSecond(3_000_000, 10, 1.0));
    }

    [Fact]
    public void No_previous_reading_or_a_too_short_interval_gives_no_rate()
    {
        Assert.Null(CounterRates.PerSecond(null, 100, 1.0));
        Assert.Null(CounterRates.PerSecond(0, 100, 0.01));
    }

    [Fact]
    public void Tracker_handles_new_reset_and_disappearing_devices()
    {
        var tracker = new RateTracker<string>(StringComparer.Ordinal);
        var t0 = Stopwatch.GetTimestamp();
        Assert.All(tracker.Update("eth0", [100, 10], t0), r => Assert.Null(r));
        Assert.Equal([50.0, 5.0], tracker.Update("eth0", [200, 20], t0 + 2 * Stopwatch.Frequency).Select(r => r!.Value));
        // A new device starts without rates; the known one keeps its own timestamps.
        Assert.All(tracker.Update("wlan0", [5, 5], t0 + 2 * Stopwatch.Frequency), r => Assert.Null(r));
        Assert.Equal(2, tracker.Count);
        // eth0 is gone: forgotten; when it comes back it starts again (no rate across the gap).
        tracker.Retain(new HashSet<string>(StringComparer.Ordinal) { "wlan0" });
        Assert.Equal(1, tracker.Count);
        Assert.All(tracker.Update("eth0", [900, 90], t0 + 4 * Stopwatch.Frequency), r => Assert.Null(r));
        // A different number of counters (changed source) restarts too.
        Assert.All(tracker.Update("eth0", [1000], t0 + 5 * Stopwatch.Frequency), r => Assert.Null(r));
    }
}

public sealed class WindowsGpuTests
{
    [Fact]
    public void Engine_instances_aggregate_like_task_manager()
    {
        const string nvidia = "luid_0x00000000_0x00017216_phys_0";
        const string amd = "luid_0x00000000_0x0002838C_phys_0";
        (string, double)[] engines =
        [
            // Two processes on the 3D engine: summed per engine (Task Manager adds processes).
            ($"pid_100_{nvidia}_eng_0_engtype_3D", 30),
            ($"pid_200_{nvidia}_eng_0_engtype_3D", 25),
            // Two copy engines of one adapter: the busiest one is reported, not the sum.
            ($"pid_100_{nvidia}_eng_2_engtype_Copy", 10),
            ($"pid_200_{nvidia}_eng_3_engtype_Copy", 15),
            ($"pid_300_{nvidia}_eng_4_engtype_Compute_0", 70),
            ($"pid_300_{nvidia}_eng_5_engtype_VideoDecode", 5),
            ($"pid_300_{nvidia}_eng_6_engtype_VideoEncode", 2),
            ($"pid_300_{nvidia}_eng_10_engtype_VR", 1),
            ($"pid_100_{amd}_eng_0_engtype_3D", 60),
            ($"pid_101_{amd}_eng_0_engtype_3D", 60),
            ("not an engine", 99),
        ];
        (string, double)[] dedicated = [(nvidia, 2_000_000_000), (amd, 200_000)];
        (string, double)[] shared = [(nvidia, 100_000_000), (amd, 500_000_000)];
        var cache = new Dictionary<string, WindowsGpu.EngineKey?>(StringComparer.Ordinal);
        var adapters = WindowsGpu.Aggregate(engines, dedicated, shared, cache);

        Assert.Equal(2, adapters.Count);
        var first = adapters.Single(a => a.Luid == "0x00000000_0x00017216");
        Assert.Equal(70, first.Utilization);
        Assert.Equal(["3d", "compute", "copy", "video-decode", "video-encode", "other"], first.Engines.Select(e => e.Type));
        Assert.Equal([55.0, 70, 15, 5, 2, 1], first.Engines.Select(e => e.Percent));
        Assert.Equal(2_000_000_000L, first.Dedicated);
        Assert.Equal(100_000_000L, first.Shared);
        // The LUID is normalized to lower case; more than 100 % (rounding of per-process values) is capped.
        var second = adapters.Single(a => a.Luid == "0x00000000_0x0002838c");
        Assert.Equal(100, second.Utilization);
        Assert.Equal(500_000_000L, second.Shared);
        // Parsed names are cached (they repeat every second).
        Assert.Equal(engines.Length, cache.Count);
        Assert.Null(cache["not an engine"]);
    }

    [Theory]
    [InlineData("3D", "3d")]
    [InlineData("Graphics_1", "3d")]
    [InlineData("Compute_1", "compute")]
    [InlineData("Cuda", "compute")]
    [InlineData("Copy", "copy")]
    [InlineData("VideoDecode", "video-decode")]
    [InlineData("VideoEncode", "video-encode")]
    [InlineData("Security", "other")]
    public void Engine_types_get_stable_codes(string raw, string expected) => Assert.Equal(expected, WindowsGpu.EngineType(raw));

    [Fact]
    public void Registry_luids_use_the_counter_instance_format() =>
        Assert.Equal("0x00000000_0x00017216", WindowsGpu.Luid(0x17216));
}
