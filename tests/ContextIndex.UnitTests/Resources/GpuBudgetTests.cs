// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Resources;

namespace ContextIndex.UnitTests.Resources;

/// <summary>
/// The GPU limit's duty-cycle controller on a simulated clock: the share of time ContextIndex's calls keep a device busy stays at the limit,
/// whatever the call length; concurrent calls count once; the measurements only let more through when the device is less busy than the limit.
/// </summary>
[Collection(ResourceLimitsCollection.Name)]
public sealed class GpuBudgetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly GpuDeviceRef Gpu = new("0x00000000_0x0001b2c3", "0000:01:00.0", null, "Test GPU");

    /// <summary>A clock that only moves when the test (or a wait) advances it.</summary>
    private sealed class ManualTime : TimeProvider
    {
        public long Ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref Ticks);
        public void Advance(TimeSpan by) => Interlocked.Add(ref Ticks, by.Ticks);
    }

    private static (GpuBudget Budget, ManualTime Time) Create()
    {
        var time = new ManualTime { Ticks = TimeSpan.FromHours(1).Ticks };
        var budget = new GpuBudget(time, (delay, _) =>
        {
            time.Advance(delay);
            return Task.CompletedTask;
        });
        return (budget, time);
    }

    /// <summary>Runs back-to-back calls of <paramref name="run"/> for <paramref name="duration"/>; returns the busy share.</summary>
    private static double Simulate(GpuBudget budget, ManualTime time, int limit, TimeSpan run, TimeSpan duration, ResourceFeature feature = ResourceFeature.Embedding)
    {
        var start = time.GetTimestamp();
        var busy = TimeSpan.Zero;
        while (TimeSpan.FromTicks(time.GetTimestamp() - start) < duration)
        {
            budget.Wait(Gpu, limit, feature, Ct);
            using (budget.Busy(Gpu, feature)) time.Advance(run);
            busy += run;
        }
        return busy / TimeSpan.FromTicks(time.GetTimestamp() - start);
    }

    [Theory]
    [InlineData(80, 50)]
    [InlineData(80, 300)]
    [InlineData(50, 20)]
    [InlineData(50, 1500)]
    [InlineData(20, 100)]
    [InlineData(95, 80)]
    public void The_busy_share_of_back_to_back_calls_stays_at_the_limit(int limit, int runMilliseconds)
    {
        var (budget, time) = Create();
        var share = Simulate(budget, time, limit, TimeSpan.FromMilliseconds(runMilliseconds), TimeSpan.FromSeconds(120));
        Assert.InRange(share * 100, limit - 4, limit + 1.5);
        var status = Assert.Single(budget.Status());
        Assert.Equal(limit, status.LimitPercent);
        Assert.True(status.Waits > 0);
        Assert.True(status.ThrottledSecondsTotal > 0);
        Assert.Contains(ResourceFeature.Embedding, budget.TakeThrottledFeatures());
        Assert.Empty(budget.TakeThrottledFeatures());
    }

    [Fact]
    public void One_hundred_percent_never_waits()
    {
        var (budget, time) = Create();
        var share = Simulate(budget, time, 100, TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(30));
        Assert.Equal(1.0, share, 3);
        Assert.Equal(0, budget.Status().Single().Waits);
        Assert.Empty(budget.TakeThrottledFeatures());
    }

    [Fact]
    public void Overlapping_calls_count_once()
    {
        var (budget, time) = Create();
        var first = budget.Busy(Gpu, ResourceFeature.Embedding);
        time.Advance(TimeSpan.FromMilliseconds(100));
        var second = budget.Busy(Gpu, ResourceFeature.Embedding);
        time.Advance(TimeSpan.FromMilliseconds(400));
        first.Dispose();
        time.Advance(TimeSpan.FromMilliseconds(500));
        second.Dispose();
        // 1 s busy (not 1.4 s) in the last 10 s.
        Assert.Equal(10.0, budget.Status().Single().ContextIndexBusyPercent, 1);
    }

    [Fact]
    public void Devices_are_limited_separately()
    {
        var (budget, time) = Create();
        var other = new GpuDeviceRef("0x00000000_0x00009999", null, null, "Integrated GPU");
        using (budget.Busy(Gpu, ResourceFeature.Embedding)) time.Advance(TimeSpan.FromSeconds(2));
        var before = time.GetTimestamp();
        budget.Wait(other, 50, ResourceFeature.Embedding, Ct);
        Assert.Equal(before, time.GetTimestamp());
        budget.Wait(Gpu, 50, ResourceFeature.Embedding, Ct);
        Assert.True(time.GetTimestamp() > before);
    }

    [Fact]
    public void Search_queries_are_recorded_and_slow_down_only_the_background_work()
    {
        var (budget, time) = Create();
        // A query is recorded (no wait), and background work then waits for its share.
        using (budget.Busy(Gpu, ResourceFeature.Embedding)) time.Advance(TimeSpan.FromMilliseconds(500));
        var before = time.GetTimestamp();
        budget.Wait(Gpu, 50, ResourceFeature.Embedding, Ct);
        Assert.True(time.GetTimestamp() > before);
    }

    [Fact]
    public void Measurements_never_let_more_through_than_the_timing_and_an_overshoot_tightens_then_recovers()
    {
        var (budget, time) = Create();
        var observation = new GpuBudget.GpuObservation(["luid:0x00000000_0x0001b2c3"], "Test GPU", 40, null);
        for (var i = 0; i < 20; i++)
        {
            Simulate(budget, time, 80, TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(1));
            budget.Observe([observation]);
        }
        // The calls do not fill the device (40 % measured): still at most the timing alone, which never exceeds the limit.
        Assert.Equal(1.0, budget.Status().Single().Correction, 3);
        Assert.InRange(Simulate(budget, time, 80, TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(10)), 0.76, 0.805);

        // ContextIndex's own share is measured above the limit: at once below the timing ...
        budget.Observe([new GpuBudget.GpuObservation(["luid:0x00000000_0x0001b2c3"], "Test GPU", 97, 96)]);
        var tightened = budget.Status().Single().Correction;
        Assert.True(tightened < 0.85, $"correction {tightened}");
        Assert.True(Simulate(budget, time, 80, TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(10)) < 0.7);
        // ... and back to the timing within seconds once the device is below the limit again.
        for (var i = 0; i < 5; i++)
        {
            Simulate(budget, time, 80, TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(1));
            budget.Observe([observation]);
        }
        Assert.Equal(1.0, budget.Status().Single().Correction, 3);
    }

    [Fact]
    public void An_own_share_above_the_limit_tightens_and_a_busy_device_total_returns_to_the_timing()
    {
        var (budget, time) = Create();
        for (var i = 0; i < 10; i++)
        {
            Simulate(budget, time, 80, TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(1));
            // Matched by the PCI address: the monitor names the device differently than the workload.
            budget.Observe([new GpuBudget.GpuObservation(["pci:0000:01:00.0", "luid:0x00000000_0x00000001"], null, 99, 95)]);
        }
        Assert.True(budget.Status().Single().Correction < 0.95);

        // Only the device total is known (another program is busy): never below the timing alone, which never exceeds the limit.
        var (other, clock) = Create();
        for (var i = 0; i < 10; i++)
        {
            Simulate(other, clock, 80, TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(1));
            other.Observe([new GpuBudget.GpuObservation(["luid:0x00000000_0x0001b2c3"], null, 100, null)]);
        }
        Assert.Equal(1.0, other.Status().Single().Correction, 3);
    }

    [Fact]
    public async Task Waiting_asynchronously_honours_the_limit_and_cancellation()
    {
        var (budget, time) = Create();
        using (budget.Busy(Gpu, ResourceFeature.Chat)) time.Advance(TimeSpan.FromSeconds(1));
        var before = time.GetTimestamp();
        await budget.WaitAsync(Gpu, 50, ResourceFeature.Chat, Ct);
        Assert.True(time.GetTimestamp() > before);
        Assert.Contains(ResourceFeature.Chat, budget.TakeThrottledFeatures());

        var real = new GpuBudget();
        using (real.Busy(Gpu, ResourceFeature.Chat)) await Task.Delay(300, Ct);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await real.WaitAsync(Gpu, 10, ResourceFeature.Chat, cancelled.Token));
    }
}
