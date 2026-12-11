// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The time the host spends reading for one plugin call (the live projects and links the plugin asks for): it does not count against the
/// plugin's time limit. A cold database (the first request of a host, a project store opened for the first time) or a busy computer made the
/// host's own reads use up a plugin's limit, and the plugin's contributions disappeared as "too slow".
/// </summary>
internal sealed class HostReadClock
{
    /// <summary>At most this much host time extends a limit (a plugin that reads again and again still has an end).</summary>
    internal static readonly TimeSpan MaxCredit = TimeSpan.FromSeconds(30);

    private readonly Lock gate = new();
    private TimeSpan done;
    private int reading;
    private long since;

    /// <summary>Host reading time so far, including reads in progress (overlapping reads count once).</summary>
    public TimeSpan Elapsed
    {
        get
        {
            lock (gate) return done + (reading > 0 ? Stopwatch.GetElapsedTime(since) : TimeSpan.Zero);
        }
    }

    public IDisposable Measure()
    {
        lock (gate)
            if (reading++ == 0) since = Stopwatch.GetTimestamp();
        return new Reading(this);
    }

    /// <summary>Waits for a plugin call up to <paramref name="limit"/> plus the host's reading time (at most <see cref="MaxCredit"/>).</summary>
    public async Task<T> WaitAsync<T>(Task<T> call, TimeSpan limit, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        TimeSpan Left() => limit + (Elapsed < MaxCredit ? Elapsed : MaxCredit) - Stopwatch.GetElapsedTime(started);
        while (true)
        {
            var left = Left();
            if (left <= TimeSpan.Zero) throw new TimeoutException();
            try
            {
                return await call.WaitAsync(left, cancellationToken);
            }
            catch (TimeoutException) when (Left() > TimeSpan.Zero)
            {
                // The host read meanwhile: the plugin has that much longer.
            }
        }
    }

    private void Stop()
    {
        lock (gate)
            if (--reading == 0) done += Stopwatch.GetElapsedTime(since);
    }

    private sealed class Reading(HostReadClock clock) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) clock.Stop();
        }
    }
}
