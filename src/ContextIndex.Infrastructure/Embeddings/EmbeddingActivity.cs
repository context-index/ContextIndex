// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>What an embedding profile is doing right now (the live model cards).</summary>
/// <param name="PassagesInFlight">Indexing calls (passages) running now.</param>
/// <param name="QueriesInFlight">Search queries being embedded now.</param>
/// <param name="QueriesLastMinute">Search queries embedded in the last minute (a query takes milliseconds, so it is counted rather than caught in flight).</param>
/// <param name="LastPassageAt">When the last indexing call ended or began.</param>
/// <param name="LastQueryAt">When the last query was embedded.</param>
public sealed record EmbeddingActivitySnapshot(int PassagesInFlight, int QueriesInFlight, int QueriesLastMinute, DateTimeOffset? LastPassageAt, DateTimeOffset? LastQueryAt)
{
    public static EmbeddingActivitySnapshot Idle { get; } = new(0, 0, 0, null, null);

    /// <summary>A query was embedded within <paramref name="window"/> of <paramref name="now"/> (or one runs now).</summary>
    public bool RecentQuery(DateTimeOffset now, TimeSpan window) => QueriesInFlight > 0 || (LastQueryAt is { } at && now - at <= window);
}

/// <summary>
/// In-flight embedding calls per profile (indexing passages and search queries) and the queries of the last minute: two counters and a
/// timestamp per call under a short lock, no timer. <see cref="Changed"/> fires when a profile starts working after being idle, so live views
/// that stopped their ticker while everything was idle wake up; it does not fire for every call.
/// </summary>
public sealed class EmbeddingActivity(TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, State> profiles = new(StringComparer.Ordinal);

    /// <summary>A profile went from idle to busy (raised on the caller's thread; handlers must be fast and must not throw).</summary>
    public event Action? Changed;

    /// <summary>Marks one call of <paramref name="profileId"/> as running until the returned scope is disposed.</summary>
    public IDisposable Begin(string profileId, EmbeddingPurpose purpose)
    {
        var state = profiles.GetOrAdd(profileId, _ => new State());
        var now = clock.GetUtcNow();
        bool woke;
        lock (state)
        {
            woke = state.Passages == 0 && state.Queries == 0 && (purpose == EmbeddingPurpose.Passage || state.LastQueryAt is not { } q || now - q > TimeSpan.FromSeconds(10));
            if (purpose == EmbeddingPurpose.Query)
            {
                state.Queries++;
                state.LastQueryAt = now;
                state.CountQuery(now.ToUnixTimeSeconds());
            }
            else
            {
                state.Passages++;
                state.LastPassageAt = now;
            }
        }
        if (woke)
        {
            try { Changed?.Invoke(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* a live view must not break embedding */ }
        }
        return new Scope(this, state, purpose);
    }

    /// <summary>The activity of <paramref name="profileId"/> (idle when it never embedded).</summary>
    public EmbeddingActivitySnapshot Of(string profileId)
    {
        if (!profiles.TryGetValue(profileId, out var state)) return EmbeddingActivitySnapshot.Idle;
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        lock (state) return new EmbeddingActivitySnapshot(state.Passages, state.Queries, state.QueriesSince(now - 59), state.LastPassageAt, state.LastQueryAt);
    }

    /// <summary>Any profile runs a call now.</summary>
    public bool AnyInFlight
    {
        get
        {
            foreach (var state in profiles.Values)
                lock (state)
                    if (state.Passages > 0 || state.Queries > 0) return true;
            return false;
        }
    }

    private void End(State state, EmbeddingPurpose purpose)
    {
        var now = clock.GetUtcNow();
        lock (state)
        {
            if (purpose == EmbeddingPurpose.Query) state.Queries = Math.Max(0, state.Queries - 1);
            else
            {
                state.Passages = Math.Max(0, state.Passages - 1);
                state.LastPassageAt = now;
            }
        }
    }

    private sealed class State
    {
        private readonly long[] seconds = new long[60];
        private readonly int[] counts = new int[60];
        public int Passages, Queries;
        public DateTimeOffset? LastPassageAt, LastQueryAt;

        public void CountQuery(long second)
        {
            var slot = (int)(second % 60);
            if (seconds[slot] != second)
            {
                seconds[slot] = second;
                counts[slot] = 0;
            }
            counts[slot]++;
        }

        public int QueriesSince(long from)
        {
            var total = 0;
            for (var i = 0; i < 60; i++)
                if (seconds[i] >= from) total += counts[i];
            return total;
        }
    }

    private sealed class Scope(EmbeddingActivity owner, State state, EmbeddingPurpose purpose) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) owner.End(state, purpose);
        }
    }
}
