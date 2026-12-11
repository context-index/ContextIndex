// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace ContextIndex.Core.Resources;

/// <summary>
/// The GPU limit's duty-cycle controller: keeps the share of time ContextIndex's own work keeps each device busy at or below the limit of
/// the waiting workload, on any vendor and operating system, by pausing before the next batch (embedding) or token (chat).
/// </summary>
/// <remarks>
/// <para>
/// Every GPU call of ContextIndex is recorded while it runs (<see cref="Busy"/>); the time at least one call runs on a device is the busy
/// time ContextIndex is responsible for (a synchronous inference call returns only after the device finished its work, so this is an upper
/// bound of the device time it used). Before background work starts its next call it waits (<see cref="Wait"/>, <see cref="WaitAsync"/>)
/// until, for every period from the start of a recent call (the last ten seconds) until now, the busy time is at most limit × period: after
/// a call of length b at 80 % the device rests b / 4. This alone keeps ContextIndex's share at or below the limit, whatever the call length.
/// Calls that start together (within <see cref="JoinWindow"/>: the batches of several model sessions released by the same pause) run
/// together, so the sessions still overlap on the device.
/// </para>
/// <para>
/// Where the operating system reports utilization (<see cref="Observe"/>, from the resource monitor once per second), the controller
/// corrects itself: when the device as a whole — ContextIndex's own share where it is reported (Windows), else the device total, which is
/// never lower than ContextIndex's share — stays below the limit while ContextIndex uses its whole allowance (calls that do not fill the
/// device), a little more work is let through (slowly, at most a tenth above the timing); when ContextIndex's own measured share is above the
/// limit, at once less. Other applications' GPU use is never capped: it is not ContextIndex's to control.
/// </para>
/// <para>Search queries and chat model loads are recorded but never wait. 100 % means no limit (no waits at all).</para>
/// </remarks>
public sealed class GpuBudget
{
    /// <summary>The process-wide controller (the embedding provider and the chat runtime use it).</summary>
    public static GpuBudget Shared { get; } = new();

    private static readonly Counter<double> ThrottledSeconds = Diagnostics.ContextIndexTelemetry.Meter.CreateCounter<double>(
        "contextindex.resources.gpu.throttled", "s", "Time GPU work waited because of its GPU limit.");

    /// <summary>Calls starting this soon after a running call began join it (one burst of the device's sessions).</summary>
    internal static readonly TimeSpan JoinWindow = TimeSpan.FromMilliseconds(20);
    /// <summary>How far back the limit is checked.</summary>
    private static readonly TimeSpan Horizon = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MaxStep = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan PollStep = TimeSpan.FromMilliseconds(10);
    /// <summary>Bounds of the measurement correction of the duty cycle (1 = the timing alone).</summary>
    internal const double MinCorrection = 0.3, MaxCorrection = 1.0;
    private static readonly TimeSpan MinStep = TimeSpan.FromMilliseconds(2);
    private static readonly TimeSpan History = TimeSpan.FromSeconds(70);

    private readonly TimeProvider time;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;
    private readonly ConcurrentDictionary<string, Device> devices = new(StringComparer.OrdinalIgnoreCase);

    public GpuBudget(TimeProvider? time = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        this.time = time ?? TimeProvider.System;
        this.delay = delay ?? ((d, ct) => Task.Delay(d, ct));
        simulated = delay is not null;
    }

    private readonly bool simulated;

    /// <summary>Marks <paramref name="device"/> busy with ContextIndex's work until the returned scope is disposed.</summary>
    public BusyScope Busy(GpuDeviceRef device, ResourceFeature feature)
    {
        var state = DeviceFor(device);
        var start = time.GetTimestamp();
        lock (state.Gate)
        {
            if (state.InFlight++ == 0) state.BusySince = start;
            state.LastFeature = feature;
        }
        return new BusyScope(this, state, start);
    }

    /// <summary>Blocks until the workload may start its next call on <paramref name="device"/> under <paramref name="limitPercent"/>.</summary>
    public void Wait(GpuDeviceRef device, int limitPercent, ResourceFeature feature, CancellationToken cancellationToken)
    {
        if (limitPercent >= ResourceLimits.MaxPercent) return;
        var state = DeviceFor(device);
        var started = time.GetTimestamp();
        var slept = false;
        try
        {
            while (Next(state, limitPercent) is { } step)
            {
                slept = true;
                cancellationToken.ThrowIfCancellationRequested();
                // A worker thread that would otherwise run the next batch: a plain sleep (at most 100 ms, then checked again).
                if (simulated) delay(step, cancellationToken).GetAwaiter().GetResult();
                else Thread.Sleep(step);
            }
            cancellationToken.ThrowIfCancellationRequested();
        }
        finally
        {
            if (slept) Account(state, feature, started);
        }
    }

    /// <summary>Waits (asynchronously) until the workload may start its next call on <paramref name="device"/> under <paramref name="limitPercent"/>.</summary>
    public async ValueTask WaitAsync(GpuDeviceRef device, int limitPercent, ResourceFeature feature, CancellationToken cancellationToken)
    {
        if (limitPercent >= ResourceLimits.MaxPercent) return;
        var state = DeviceFor(device);
        var started = time.GetTimestamp();
        var slept = false;
        try
        {
            while (Next(state, limitPercent) is { } step)
            {
                slept = true;
                await delay(step, cancellationToken);
            }
        }
        finally
        {
            if (slept) Account(state, feature, started);
        }
    }

    /// <summary>
    /// The utilization the resource monitor measured (once per second): corrects each device's duty cycle (see the remarks). Devices are
    /// matched by any of their keys.
    /// </summary>
    public void Observe(IReadOnlyList<GpuObservation> observations)
    {
        var now = time.GetTimestamp();
        foreach (var observation in observations)
        {
            foreach (var state in devices.Values)
            {
                if (!observation.Keys.Any(k => state.Keys.Contains(k, StringComparer.OrdinalIgnoreCase))) continue;
                lock (state.Gate)
                {
                    state.DeviceUtilization = observation.UtilizationPercent;
                    state.ProcessUtilization = observation.ProcessUtilizationPercent;
                    state.ObservedAt = now;
                    if (observation.Name is { Length: > 0 } name) state.Name ??= name;
                    Correct(state, now, observation);
                }
            }
        }
    }

    /// <summary>The state of every device ContextIndex used since start (status page, API, CLI).</summary>
    public IReadOnlyList<GpuBudgetDeviceStatus> Status()
    {
        var now = time.GetTimestamp();
        var list = new List<GpuBudgetDeviceStatus>();
        foreach (var state in devices.Values)
        {
            lock (state.Gate)
            {
                Prune(state, now);
                var minute = state.Throttles.Where(t => time.GetElapsedTime(t.At, now) <= TimeSpan.FromMinutes(1)).Sum(t => t.Waited.TotalSeconds);
                list.Add(new GpuBudgetDeviceStatus(state.Key, state.Name, state.Keys.ToList(), state.LastLimit,
                    Math.Round(Target(state, state.LastLimit) * 100, 1), Math.Round(100 * BusyIn(state, now, TimeSpan.FromSeconds(10)) / TimeSpan.FromSeconds(10).TotalSeconds, 1),
                    state.DeviceUtilization, state.ProcessUtilization, Math.Round(minute, 1), Math.Round(state.ThrottledTotal.TotalSeconds, 1), state.Waits,
                    Math.Round(state.Correction, 2), state.InFlight > 0 || time.GetElapsedTime(state.LastEnd, now) < TimeSpan.FromSeconds(5),
                    state.ThrottledByFeature.ToDictionary(p => p.Key, p => Math.Round(p.Value.TotalSeconds, 1))));
            }
        }
        return list.OrderBy(s => s.Key, StringComparer.Ordinal).ToList();
    }

    /// <summary>The features that waited for their GPU limit since the last call (usage counts; at most once per feature per call).</summary>
    public IReadOnlyCollection<ResourceFeature> TakeThrottledFeatures()
    {
        var features = new HashSet<ResourceFeature>();
        foreach (var state in devices.Values)
            lock (state.Gate)
            {
                features.UnionWith(state.NewlyThrottled);
                state.NewlyThrottled.Clear();
            }
        return features;
    }

    /// <summary>Forgets every device (tests).</summary>
    internal void Reset() => devices.Clear();

    private Device DeviceFor(GpuDeviceRef device)
    {
        var key = device.Key;
        if (devices.TryGetValue(key, out var existing)) return existing;
        var created = devices.GetOrAdd(key, k => new Device(k, device.Name, time.GetTimestamp()));
        lock (created.Gate)
            foreach (var alias in device.AllAliases())
                if (!created.Keys.Contains(alias, StringComparer.OrdinalIgnoreCase)) created.Keys.Add(alias);
        return created;
    }

    /// <summary>How long to pause before the next check, or null when the call may start now.</summary>
    private TimeSpan? Next(Device state, int limitPercent)
    {
        var now = time.GetTimestamp();
        lock (state.Gate)
        {
            state.LastLimit = limitPercent;
            var target = Target(state, limitPercent);
            if (target >= 0.999) return null;
            Prune(state, now);
            var (violation, rest) = Check(state, now, target, time.TimestampFrequency);
            if (violation <= 1e-4) return null;
            // A running call (that this one may not join) ends at an unknown time: check again soon. Otherwise the exact rest needed.
            var step = state.InFlight > 0 ? PollStep.TotalSeconds : rest;
            return TimeSpan.FromSeconds(Math.Clamp(step, MinStep.TotalSeconds, MaxStep.TotalSeconds));
        }
    }

    /// <summary>
    /// The largest excess (busy − target × period) over the periods from the start of each call within <see cref="Horizon"/> until now, and the
    /// rest that removes it when no call runs. The start of a running call younger than <see cref="JoinWindow"/> is not a period start, so
    /// calls released together join it.
    /// </summary>
    internal static (double Violation, double Pause) Check(Device state, long now, double target, long frequency)
    {
        double busy = 0, violation = double.MinValue, rest = 0;
        void Period(double age)
        {
            violation = Math.Max(violation, busy - target * age);
            rest = Math.Max(rest, busy / target - age);
        }
        if (state.InFlight > 0)
        {
            var age = (now - state.BusySince) / (double)frequency;
            busy = age;
            if (age > JoinWindow.TotalSeconds) Period(age);
        }
        foreach (var (start, end) in state.Spans.Reverse())
        {
            var age = (now - start) / (double)frequency;
            if (age > Horizon.TotalSeconds) break;
            busy += (end - start) / (double)frequency;
            Period(age);
        }
        return (violation == double.MinValue ? 0 : violation, rest);
    }

    /// <summary>
    /// Counts a wait from <paramref name="started"/> until now as wall-clock time: the waits of several workers of the same pause overlap and
    /// count once (per device, and per feature).
    /// </summary>
    private void Account(Device state, ResourceFeature feature, long started)
    {
        var now = time.GetTimestamp();
        if (now <= started) return;
        TimeSpan waited, byFeature;
        lock (state.Gate)
        {
            state.Waits++;
            waited = time.GetElapsedTime(Math.Max(started, state.LastWaitEnd), now);
            if (waited < TimeSpan.Zero) waited = TimeSpan.Zero;
            state.LastWaitEnd = Math.Max(state.LastWaitEnd, now);
            byFeature = time.GetElapsedTime(Math.Max(started, state.LastWaitEndByFeature.GetValueOrDefault(feature)), now);
            if (byFeature < TimeSpan.Zero) byFeature = TimeSpan.Zero;
            state.LastWaitEndByFeature[feature] = Math.Max(state.LastWaitEndByFeature.GetValueOrDefault(feature), now);
            state.ThrottledTotal += waited;
            state.ThrottledByFeature[feature] = state.ThrottledByFeature.GetValueOrDefault(feature) + byFeature;
            if (waited > TimeSpan.Zero) state.Throttles.Enqueue((now, waited));
            state.NewlyThrottled.Add(feature);
        }
        if (byFeature > TimeSpan.Zero) ThrottledSeconds.Add(byFeature.TotalSeconds, new KeyValuePair<string, object?>("feature", feature.ToString().ToLowerInvariant()));
    }

    private void End(Device state, long start)
    {
        var now = time.GetTimestamp();
        lock (state.Gate)
        {
            if (--state.InFlight == 0)
            {
                state.Spans.Enqueue((state.BusySince, now));
                state.LastEnd = now;
            }
            if (state.InFlight < 0) state.InFlight = 0;
        }
    }

    /// <summary>The allowed busy fraction: the limit, corrected by the measurements, at most 1.</summary>
    private static double Target(Device state, int limitPercent) =>
        limitPercent >= ResourceLimits.MaxPercent ? 1 : Math.Min(1, limitPercent / 100.0 * state.Correction);

    /// <summary>Seconds at least one call ran on the device within the last <paramref name="window"/>.</summary>
    private double BusyIn(Device state, long now, TimeSpan window)
    {
        var from = now - (long)(window.TotalSeconds * time.TimestampFrequency);
        double busy = 0;
        foreach (var (start, end) in state.Spans)
        {
            if (end <= from) continue;
            busy += (end - Math.Max(start, from)) / (double)time.TimestampFrequency;
        }
        if (state.InFlight > 0) busy += (now - Math.Max(state.BusySince, from)) / (double)time.TimestampFrequency;
        return busy;
    }

    private void Prune(Device state, long now)
    {
        while (state.Spans.TryPeek(out var span) && time.GetElapsedTime(span.End, now) > History) state.Spans.Dequeue();
        while (state.Throttles.TryPeek(out var throttle) && time.GetElapsedTime(throttle.At, now) > History) state.Throttles.Dequeue();
    }

    private void Correct(Device state, long now, GpuObservation observation)
    {
        var limit = state.LastLimit;
        if (limit >= ResourceLimits.MaxPercent || time.GetElapsedTime(state.LastWorkCheck(now), now) > TimeSpan.FromSeconds(2)) return;
        var target = Target(state, limit);
        var share = BusyIn(state, now, TimeSpan.FromSeconds(1.5)) / 1.5;
        var own = observation.ProcessUtilizationPercent;
        var upper = own ?? observation.UtilizationPercent;
        if (upper is not { } measured) return;
        if (own is { } o && o > limit + 2)
        {
            // ContextIndex's own measured share is above the limit: at once back to at most the timing alone, and below it by the excess.
            state.Correction = Math.Max(MinCorrection, Math.Min(1, state.Correction) * limit / o);
        }
        else if (own is null && measured > limit + 2 && state.Correction > 1)
        {
            // Only the device total is known and it is above the limit: back to the timing alone (which never exceeds the limit).
            state.Correction = 1;
        }
        else if (measured < limit - 5 && share >= target - 0.05)
        {
            // Throttle-bound, and the device is clearly less busy than the limit: the calls do not fill it. Let a little more through, slowly
            // (3 % per second) and never more than a tenth above the timing: work whose calls suddenly fill the device would otherwise
            // overshoot until the next measurement.
            // Below the timing (after an overshoot) it returns faster: 10 % per second up to the timing alone.
            state.Correction = state.Correction < 1
                ? Math.Min(1, state.Correction * 1.1)
                : Math.Min(Math.Min(MaxCorrection, 100.0 / limit), state.Correction * 1.03);
        }
    }

    /// <summary>One device's measurement (resource monitor).</summary>
    /// <param name="Keys">Every identity of the device (<c>luid:</c>, <c>pci:</c>, <c>uuid:</c>, <c>name:</c> and its monitor id).</param>
    public sealed record GpuObservation(IReadOnlyList<string> Keys, string? Name, double? UtilizationPercent, double? ProcessUtilizationPercent);

    /// <summary>A recorded GPU call; dispose it when the call returned.</summary>
    public readonly struct BusyScope : IDisposable
    {
        private readonly GpuBudget? owner;
        private readonly Device? state;
        private readonly long start;

        internal BusyScope(GpuBudget owner, Device state, long start)
        {
            this.owner = owner;
            this.state = state;
            this.start = start;
        }

        public void Dispose()
        {
            if (owner is not null && state is not null) owner.End(state, start);
        }
    }

    internal sealed class Device(string key, string? name, long created)
    {
        public readonly Lock Gate = new();
        public string Key { get; } = key;
        public string? Name { get; set; } = name;
        public List<string> Keys { get; } = [key];
        public int InFlight;
        public long BusySince;
        public long LastEnd = created;
        public double Correction = 1;
        public int LastLimit = ResourceLimits.MaxPercent;
        public readonly Queue<(long Start, long End)> Spans = new();
        public readonly Queue<(long At, TimeSpan Waited)> Throttles = new();
        public readonly Dictionary<ResourceFeature, TimeSpan> ThrottledByFeature = [];
        public readonly HashSet<ResourceFeature> NewlyThrottled = [];
        public TimeSpan ThrottledTotal;
        public long LastWaitEnd;
        public readonly Dictionary<ResourceFeature, long> LastWaitEndByFeature = [];
        public long Waits;
        public ResourceFeature LastFeature;
        public double? DeviceUtilization;
        public double? ProcessUtilization;
        public long ObservedAt;

        /// <summary>When the device last did ContextIndex work (now while a call runs).</summary>
        public long LastWorkCheck(long now) => InFlight > 0 ? now : LastEnd;
    }
}

/// <summary>A device's GPU-limit state (API <c>GET /api/v1/admin/monitoring/resources/limits</c>, CLI <c>monitoring limits</c>).</summary>
/// <param name="Key">The device key ContextIndex's workloads use (<c>luid:…</c>, <c>pci:…</c>, <c>uuid:…</c> or <c>name:…</c>).</param>
/// <param name="Name">The device name, when known.</param>
/// <param name="Keys">Every identity of the device.</param>
/// <param name="LimitPercent">The limit of the last workload that waited on it (100: none).</param>
/// <param name="TargetBusyPercent">The busy share the controller allows now (the limit, corrected by the measurements).</param>
/// <param name="ContextIndexBusyPercent">The share of the last 10 seconds ContextIndex's calls ran on the device.</param>
/// <param name="UtilizationPercent">The device's measured utilization (all processes), when reported.</param>
/// <param name="ProcessUtilizationPercent">ContextIndex's own measured utilization of the device (Windows), when reported.</param>
/// <param name="ThrottledSecondsLastMinute">Time work waited for the limit in the last minute.</param>
/// <param name="ThrottledSecondsTotal">Time work waited for the limit since start.</param>
/// <param name="Waits">Calls that waited since start.</param>
/// <param name="Correction">The measurement correction of the duty cycle (1: timing alone).</param>
/// <param name="Active">ContextIndex used the device in the last 5 seconds.</param>
/// <param name="ThrottledSecondsByFeature">Waited seconds per feature since start.</param>
public sealed record GpuBudgetDeviceStatus(string Key, string? Name, IReadOnlyList<string> Keys, int LimitPercent, double TargetBusyPercent,
    double ContextIndexBusyPercent, double? UtilizationPercent, double? ProcessUtilizationPercent, double ThrottledSecondsLastMinute,
    double ThrottledSecondsTotal, long Waits, double Correction, bool Active, IReadOnlyDictionary<ResourceFeature, double> ThrottledSecondsByFeature);
