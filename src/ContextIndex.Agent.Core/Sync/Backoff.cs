// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Agent.Sync;

/// <summary>
/// Exponential backoff with jitter: the delay doubles from <paramref name="initial"/> up to <paramref name="maximum"/>, and each wait is a
/// random value between half and all of it, so many agents behind one outage do not come back at the same second. A server's Retry-After
/// is honoured (up to the maximum).
/// </summary>
public sealed class Backoff(TimeSpan initial, TimeSpan maximum, Random? random = null)
{
    private readonly Random random = random ?? Random.Shared;
    private int failures;

    public int Failures => failures;

    /// <summary>The wait before the next attempt.</summary>
    public TimeSpan Next(TimeSpan? retryAfter = null)
    {
        var exponent = Math.Min(failures, 20);
        failures++;
        if (retryAfter is { } wanted && wanted > TimeSpan.Zero) return wanted < maximum ? wanted : maximum;
        var ceiling = Math.Min(initial.TotalMilliseconds * Math.Pow(2, exponent), maximum.TotalMilliseconds);
        return TimeSpan.FromMilliseconds(ceiling / 2 + random.NextDouble() * ceiling / 2);
    }

    public void Reset() => failures = 0;
}
