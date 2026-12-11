// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Monitoring.SystemResources;
using static ContextIndex.Modules.Monitoring.SystemResources.CpuTimeShares;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// Task Manager's CPU formulas (Windows 11 24H2+): busy share of processor time for the whole computer and per processor,
/// process CPU time ÷ elapsed processor time for a process. Fixtures are GetSystemTimes-style readings in 100 ns units.
/// </summary>
public sealed class CpuTimeSharesTests
{
    private const long Second = 10_000_000; // 100 ns units

    [Fact]
    public void Busy_share_is_one_minus_idle_over_elapsed_processor_time()
    {
        // 24 logical processors, 1 s: 24 s of processor time, 3.84 s idle → 84 % busy (Task Manager: "Utilization 84 %").
        var before = new ProcessorTimes(Idle: 100 * Second, Kernel: 150 * Second, User: 90 * Second);
        var after = new ProcessorTimes(Idle: before.Idle + 3_840 * Second / 1000, Kernel: before.Kernel + 9 * Second, User: before.User + 15 * Second);
        Assert.Equal(84.0, BusyPercent(before, after));
    }

    [Fact]
    public void Idle_and_saturated_machines_are_zero_and_one_hundred()
    {
        var start = new ProcessorTimes(0, 0, 0);
        Assert.Equal(0.0, BusyPercent(start, new ProcessorTimes(Idle: 8 * Second, Kernel: 8 * Second, User: 0)));
        Assert.Equal(100.0, BusyPercent(start, new ProcessorTimes(Idle: 0, Kernel: 2 * Second, User: 6 * Second)));
    }

    [Fact]
    public void Busy_share_is_rounded_to_a_tenth()
    {
        var start = new ProcessorTimes(0, 0, 0);
        // 1/3 busy.
        Assert.Equal(33.3, BusyPercent(start, new ProcessorTimes(Idle: 2 * Second, Kernel: 2 * Second, User: 1 * Second)));
    }

    [Fact]
    public void No_elapsed_time_or_counters_going_backwards_give_no_value()
    {
        var reading = new ProcessorTimes(Idle: 5 * Second, Kernel: 10 * Second, User: 4 * Second);
        Assert.Null(BusyPercent(reading, reading));
        Assert.Null(BusyPercent(reading, reading with { Kernel = 9 * Second, User = 6 * Second }));
        Assert.Null(BusyPercent(reading, reading with { Idle = 4 * Second, Kernel = 11 * Second }));
        Assert.Null(BusyPercent(reading, new ProcessorTimes(0, 0, 0)));
    }

    [Fact]
    public void Turbo_boost_does_not_push_the_value_above_the_time_share()
    {
        // The clock-scaled "% Processor Utility" of this interval would be 84 % × 3.48 GHz / 2.00 GHz = 146 % (capped: 100 %);
        // the time share stays 84 % — what Task Manager shows.
        var before = new ProcessorTimes(0, 0, 0);
        var after = new ProcessorTimes(Idle: 384 * Second / 100, Kernel: 9 * Second, User: 15 * Second);
        Assert.Equal(84.0, BusyPercent(before, after));
    }

    [Fact]
    public void Process_share_uses_the_same_denominator_as_the_whole_computer()
    {
        // 24 processors × 1 s; ContextIndex used 12 s of CPU time → 50 % of the machine (Task Manager's process formula).
        var before = new ProcessorTimes(0, 0, 0);
        var after = new ProcessorTimes(Idle: 384 * Second / 100, Kernel: 9 * Second, User: 15 * Second);
        Assert.Equal(50.0, ProcessPercent(TimeSpan.FromSeconds(12), before, after));
        Assert.Equal(0.0, ProcessPercent(TimeSpan.Zero, before, after));
        Assert.Null(ProcessPercent(TimeSpan.FromSeconds(1), before, before));
        Assert.Null(ProcessPercent(TimeSpan.FromSeconds(-1), before, after));
        // Never above 100 (clock and counter granularity).
        Assert.Equal(100.0, ProcessPercent(TimeSpan.FromSeconds(25), before, after));
    }

    [Fact]
    public void Split_adds_up_to_the_whole_computer_and_never_goes_negative()
    {
        Assert.Equal((50.0, 34.0, 16.0), Split(84, 50));
        Assert.Equal((0.0, 84.0, 16.0), Split(84, null));
        // Readings microseconds apart: rounding can put the process a tenth above the host.
        Assert.Equal((12.3, 0.0, 87.7), Split(12.3, 12.4));
        Assert.Equal((0.0, 0.0, 100.0), Split(0, 0));
        Assert.Equal((100.0, 0.0, 0.0), Split(100, 100));
        Assert.Null(Split(null, 10));
        foreach (var (host, process) in new[] { (84.0, 50.0), (3.5, 1.2), (99.9, 0.1), (100.0, 37.4) })
        {
            var (p, o, i) = Split(host, process)!.Value;
            Assert.Equal(100.0, Math.Round(p + o + i, 1));
            Assert.Equal(host, Math.Round(p + o, 1));
            Assert.True(p >= 0 && o >= 0 && i >= 0);
        }
    }
}
