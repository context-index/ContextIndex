// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.ExceptionServices;
using ContextIndex.Core.Resources;
using EngineEmbeddings = ContextIndex.Engine.Embeddings;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Compares the CPU with a GPU through <see cref="EngineEmbeddings.EmbeddingCalibrator"/>, with the rules the product always had
/// (<see cref="EmbeddingCalibration.Measure"/>, which <c>ContextIndex:Embeddings:EngineCalibration</c> = <c>false</c> brings back).
/// </summary>
/// <remarks>
/// The engine's defaults differ in four points, which are settled here:
/// <list type="bullet">
/// <item>It repeats the texts for at least 500 ms per round; the product computes them once.</item>
/// <item>Its time limit includes the warm-up; the product's begins after it, so that a slow device still gets a result.</item>
/// <item>At the time limit it judges the complete rounds; the product has no result then.</item>
/// <item>It leaves out a device that fails and names only the type of the error; the product stops at once and reports the error itself.</item>
/// </list>
/// </remarks>
internal static class EngineCalibration
{
    internal const string CpuId = "cpu";
    internal const string GpuId = "gpu";

    /// <summary>The calls before the time counts: both devices compute all texts twice (<see cref="EngineEmbeddings.EmbeddingCalibrator.CompareAsync"/>).</summary>
    private const int WarmUpCalls = 2 * 2;

    /// <summary>The engine's own limit: only a bound far above <c>budget</c>, which is measured here.</summary>
    private static readonly TimeSpan EngineLimit = TimeSpan.FromDays(1);

    /// <summary>The engine takes at most this many texts per call; the product compares with at most 64.</summary>
    private const int MaxTexts = 1_000;

    /// <summary>
    /// Blocks the calling thread, which must be a dedicated one. The arguments and the result are those of <see cref="EmbeddingCalibration.Measure"/>;
    /// <paramref name="clock"/> measures the rounds and <paramref name="budget"/>, and is replaced in tests.
    /// </summary>
    internal static EmbeddingCalibration Measure(string device, IReadOnlyList<string> texts, Action<CancellationToken> cpu, Action<CancellationToken> gpu,
        TimeSpan budget, CancellationToken stop, TimeProvider? clock = null)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(texts.Count, MaxTexts);
        stop.ThrowIfCancellationRequested();
        clock ??= TimeProvider.System;
        using var run = new Run(budget, clock, stop);
        // The GPU first: the engine reverses the order in every second round, as the product does.
        var devices = new[] { new Device(GpuId, EngineEmbeddings.EmbeddingDeviceKind.Gpu, gpu, run), new Device(CpuId, EngineEmbeddings.EmbeddingDeviceKind.Cpu, cpu, run) };
        var options = new EngineEmbeddings.EmbeddingCalibrationOptions
        {
            Rounds = 3, MinLead = 0.05, MinRoundTime = TimeSpan.Zero, TimeLimit = EngineLimit, BatchTexts = Math.Max(1, texts.Count),
            TimeProvider = clock,
        };
        EngineEmbeddings.EmbeddingCalibration compared;
        try
        {
            compared = EngineEmbeddings.EmbeddingCalibrator.CompareAsync(devices, texts, options, run.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (run.Token.IsCancellationRequested)
        {
            stop.ThrowIfCancellationRequested();
            if (run.Failure is { } failure) failure.Throw();
            // The time was over.
            return new(device, null, null, false);
        }
        return new(device, Speed(CpuId), Speed(GpuId), compared.Fastest is not null);

        double? Speed(string id) => compared.Devices.FirstOrDefault(d => d.DeviceId == id)?.TextsPerSecond;
    }

    /// <summary>The state of one comparison. The engine calls the devices one after the other, never at the same time.</summary>
    private sealed class Run : IDisposable
    {
        private readonly TimeSpan budget;
        private readonly CancellationToken stop;
        private readonly CancellationTokenSource limit;
        private readonly CancellationTokenSource ended;
        private int calls;

        public Run(TimeSpan budget, TimeProvider clock, CancellationToken stop)
        {
            this.budget = budget;
            this.stop = stop;
            this.limit = new CancellationTokenSource(Timeout.InfiniteTimeSpan, clock);
            this.ended = CancellationTokenSource.CreateLinkedTokenSource(stop, this.limit.Token);
        }

        public CancellationToken Token => this.ended.Token;

        /// <summary>The error of the device that ended the comparison; null when it was the time.</summary>
        public ExceptionDispatchInfo? Failure { get; private set; }

        /// <summary>The token of the next call: during the warm-up only the caller's, afterwards also the time limit.</summary>
        public CancellationToken NextCall()
        {
            this.calls++;
            if (this.calls <= WarmUpCalls) return this.stop;
            if (this.calls == WarmUpCalls + 1) this.limit.CancelAfter(this.budget);
            return this.ended.Token;
        }

        /// <summary>Ends the comparison. After the time limit or a stop, an error is only the consequence of it.</summary>
        public void Fail(Exception exception)
        {
            if (this.ended.IsCancellationRequested) return;
            this.Failure = ExceptionDispatchInfo.Capture(exception);
            this.ended.Cancel();
        }

        public void Dispose()
        {
            this.ended.Dispose();
            this.limit.Dispose();
        }
    }

    private sealed class Device(string id, EngineEmbeddings.EmbeddingDeviceKind kind, Action<CancellationToken> batch, Run run) : EngineEmbeddings.IEmbeddingExecutor
    {
        // The engine reads only whether a text has an error; the vectors of a measurement are not used.
        private static readonly EngineEmbeddings.EmbeddingResult Computed = EngineEmbeddings.EmbeddingResult.Success(new float[1]);

        public string DeviceId => id;

        public EngineEmbeddings.EmbeddingDeviceInfo Info { get; } = new(kind);

        /// <summary>One call with all texts: how a device divides them is the provider's part, as in an indexing run.</summary>
        public int MaxConcurrentBatches => 1;

        public ValueTask<IReadOnlyList<EngineEmbeddings.EmbeddingResult>> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
        {
            // A thread of the engine: it gets the priority of the product's calibration thread.
            using var priority = BackgroundPriority.Enter();
            try
            {
                batch(run.NextCall());
            }
            catch (Exception exception)
            {
                run.Fail(exception);
                throw;
            }
            return ValueTask.FromResult<IReadOnlyList<EngineEmbeddings.EmbeddingResult>>(Enumerable.Repeat(Computed, texts.Count).ToArray());
        }
    }
}
