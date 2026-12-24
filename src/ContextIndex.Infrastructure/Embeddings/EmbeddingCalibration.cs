// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Automatic placement and its warm passage rates, in texts per second.</summary>
public sealed record EmbeddingCalibration(string Device, double? CpuTextsPerSecond, double? GpuTextsPerSecond, bool Complete)
{
    public bool SelectGpu => this.Complete && this.GpuTextsPerSecond > this.CpuTextsPerSecond;
    public bool Cached { get; init; }
    public string State { get; init; } = !Complete ? "inconclusive" : GpuTextsPerSecond > CpuTextsPerSecond ? "gpu-faster" : "cpu-faster";
    public double? GpuSpeedup => this.Complete && this.CpuTextsPerSecond > 0 ? this.GpuTextsPerSecond / this.CpuTextsPerSecond : null;

    internal bool NeedsSwitch(bool servingOnGpu) => this.Complete && this.SelectGpu != servingOnGpu;

    internal static EmbeddingCalibration Pending(string device) => new(device, null, null, false) { State = "calibrating" };

    /// <summary><paramref name="clock"/> measures the rounds and <paramref name="budget"/>, and is replaced in tests.</summary>
    internal static EmbeddingCalibration Measure(string device, int count, Action<CancellationToken> cpu, Action<CancellationToken> gpu,
        TimeSpan budget, CancellationToken stop, TimeProvider? clock = null)
    {
        clock ??= TimeProvider.System;
        // Compile and run the same shapes twice on each device before the measurement clock starts.
        for (var i = 0; i < 2; i++)
        {
            gpu(stop);
            cpu(stop);
        }
        using var limit = new CancellationTokenSource(budget, clock);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop, limit.Token);
        var cpuRates = new double[3];
        var gpuRates = new double[3];
        try
        {
            for (var sample = 0; sample < cpuRates.Length; sample++)
            {
                if (sample % 2 == 0) gpuRates[sample] = Rate(gpu);
                cpuRates[sample] = Rate(cpu);
                if (sample % 2 != 0) gpuRates[sample] = Rate(gpu);
            }
        }
        catch (Exception) when (deadline.IsCancellationRequested && !stop.IsCancellationRequested)
        {
            return new(device, null, null, false);
        }
        return FromRates(device, cpuRates, gpuRates);

        double Rate(Action<CancellationToken> batch)
        {
            deadline.Token.ThrowIfCancellationRequested();
            var started = clock.GetTimestamp();
            batch(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            return count / clock.GetElapsedTime(started).TotalSeconds;
        }
    }

    internal static EmbeddingCalibration FromRates(string device, double[] cpu, double[] gpu)
    {
        var cpuMedian = cpu.Order().ElementAt(cpu.Length / 2);
        var gpuMedian = gpu.Order().ElementAt(gpu.Length / 2);
        var ratios = gpu.Zip(cpu, (g, c) => g / c).Order().ToArray();
        var ratio = ratios[ratios.Length / 2];
        // Both the median paired ratio and the median throughputs must agree beyond the noise margin.
        var decisive = ratio > 1.05 && gpuMedian > cpuMedian * 1.05 || ratio < 1 / 1.05 && cpuMedian > gpuMedian * 1.05;
        // A narrow lead needs agreement from all pairs. One noisy pair is tolerable for a substantial lead.
        var agreement = ratios[0] > 1.05 || ratios[^1] < 1 / 1.05 || ratio > 1.2 || ratio < 1 / 1.2;
        return new(device, cpuMedian, gpuMedian, decisive && agreement);
    }
}
