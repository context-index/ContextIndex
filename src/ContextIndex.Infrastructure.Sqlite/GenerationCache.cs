// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>
/// Small thread-safe cache whose entries are valid for exactly one store generation (a counter that every relevant write
/// increments). A lookup with a different generation misses, so stale values are never returned. When full, entries of
/// other generations are dropped first, then everything (the cache only holds a few hot filters).
/// </summary>
internal sealed class GenerationCache<T>(int capacity) where T : class
{
    private readonly ConcurrentDictionary<string, Entry> entries = new(StringComparer.Ordinal);

    public int Count => entries.Count;

    public bool TryGet(string key, long generation, out T value)
    {
        if (entries.TryGetValue(key, out var entry) && entry.Generation == generation)
        {
            value = entry.Value;
            return true;
        }
        value = null!;
        return false;
    }

    public void Set(string key, long generation, T value)
    {
        if (entries.Count >= capacity && !entries.ContainsKey(key))
        {
            foreach (var (k, e) in entries)
            {
                if (e.Generation != generation) entries.TryRemove(k, out _);
            }
            if (entries.Count >= capacity) entries.Clear();
        }
        // Never replace a newer entry with an older one (a slow request may finish after a fresher one).
        entries.AddOrUpdate(key, new Entry(generation, value), (_, existing) => existing.Generation > generation ? existing : new Entry(generation, value));
    }

    public void Clear() => entries.Clear();

    private sealed record Entry(long Generation, T Value);
}
