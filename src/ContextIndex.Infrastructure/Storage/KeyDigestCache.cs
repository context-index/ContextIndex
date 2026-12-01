// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Storage;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// Which entity keys, relation endpoints and entity names each project database contains, so key and name lookups of a
/// federated read (graph traversal, impact analysis, entity resolution, related entities of a search) skip databases that
/// cannot contain a match instead of querying every project database. A digest is dropped when this process writes to the
/// database and re-validated against the database's change counter after <see cref="RevalidateAfter"/> (writes of other
/// processes). Databases with very many keys and the shared tables are always queried.
/// </summary>
public sealed class KeyDigestCache(TimeProvider? time = null)
{
    public const int MaxKeysPerDatabase = 250_000;
    public const int MaxDigests = 256;
    public static readonly TimeSpan RevalidateAfter = TimeSpan.FromSeconds(30);

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<int, Entry> entries = new();
    private readonly ConcurrentDictionary<int, long> writes = new();

    private sealed class Entry(KnowledgeKeyDigest? digest, DateTimeOffset validated)
    {
        public KnowledgeKeyDigest? Digest { get; } = digest;
        public DateTimeOffset Validated { get; set; } = validated;
        public DateTimeOffset LastUsed { get; set; } = validated;
    }

    /// <summary>Forgets the digest of a slot (this process wrote to the database).</summary>
    public void Invalidate(int slot)
    {
        writes.AddOrUpdate(slot, 1, (_, v) => v + 1);
        entries.TryRemove(slot, out _);
    }

    /// <summary>
    /// False only when the database certainly contains none of <paramref name="keys"/> (or <paramref name="name"/>). Building or
    /// re-validating a digest reads the database once.
    /// </summary>
    public async Task<bool> MayContainAsync(int slot, IKnowledgeStore store, IReadOnlyCollection<string>? keys, string? name, CancellationToken cancellationToken)
    {
        var digest = await GetAsync(slot, store, cancellationToken);
        if (digest is null) return true;
        if (keys is { Count: > 0 } && !keys.Any(digest.Keys.Contains)) return false;
        if (!string.IsNullOrEmpty(name) && !digest.Names.Contains(name.ToLowerInvariant())) return false;
        return true;
    }

    /// <summary>True when a digest exists that proves the absence without opening the database.</summary>
    public bool CertainlyAbsent(int slot, IReadOnlyCollection<string>? keys, string? name)
    {
        if (!entries.TryGetValue(slot, out var entry) || entry.Digest is not { } digest) return false;
        if (clock.GetUtcNow() - entry.Validated > RevalidateAfter) return false;
        entry.LastUsed = clock.GetUtcNow();
        if (keys is { Count: > 0 } && !keys.Any(digest.Keys.Contains)) return true;
        return !string.IsNullOrEmpty(name) && !digest.Names.Contains(name.ToLowerInvariant());
    }

    private async Task<KnowledgeKeyDigest?> GetAsync(int slot, IKnowledgeStore store, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (entries.TryGetValue(slot, out var entry))
        {
            entry.LastUsed = now;
            if (now - entry.Validated <= RevalidateAfter) return entry.Digest;
            // Another process may have written: keep the digest when the change counter did not move.
            if (entry.Digest is { } existing && await store.GetGenerationAsync(cancellationToken) == existing.Generation)
            {
                entry.Validated = now;
                return existing;
            }
        }
        var version = writes.GetValueOrDefault(slot);
        var digest = await store.GetKeyDigestAsync(MaxKeysPerDatabase, cancellationToken);
        // A write of this process while the digest was read: use it for this call only, never cache it.
        if (writes.GetValueOrDefault(slot) != version) return null;
        entries[slot] = new Entry(digest, now);
        Trim();
        return digest;
    }

    private void Trim()
    {
        var excess = entries.Count - MaxDigests;
        if (excess <= 0) return;
        foreach (var slot in entries.OrderBy(e => e.Value.LastUsed).Take(excess).Select(e => e.Key).ToList()) entries.TryRemove(slot, out _);
    }
}
