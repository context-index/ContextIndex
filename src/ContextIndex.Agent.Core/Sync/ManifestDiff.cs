// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Agent.Sync;

/// <summary>
/// The changes between the manifest the server has (path → hash) and the one the agent wants: upserts for new and changed files, deletes for
/// files that are gone, and a rename for a deleted path whose content reappears under a new path (no data moves).
/// </summary>
public static class ManifestDiff
{
    public static IReadOnlyList<ClientChangeEntry> Compute(IReadOnlyDictionary<string, string> server, IReadOnlyDictionary<string, ClientManifestEntry> wanted)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(wanted);
        var upserts = wanted.Values.Where(e => !server.TryGetValue(e.Path, out var hash) || hash != e.Hash)
            .OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
        var deletes = server.Keys.Where(p => !wanted.ContainsKey(p)).OrderBy(p => p, StringComparer.Ordinal).ToList();
        var deletedByHash = new Dictionary<string, Queue<string>>(StringComparer.Ordinal);
        foreach (var path in deletes)
        {
            var hash = server[path];
            if (!deletedByHash.TryGetValue(hash, out var queue)) deletedByHash[hash] = queue = new Queue<string>();
            queue.Enqueue(path);
        }
        var changes = new List<ClientChangeEntry>();
        var renamedFrom = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in upserts)
        {
            if (!server.ContainsKey(entry.Path) && deletedByHash.TryGetValue(entry.Hash, out var sources) && sources.Count > 0)
            {
                var from = sources.Dequeue();
                renamedFrom.Add(from);
                changes.Add(new ClientChangeEntry(ClientChangeOperation.Rename, entry.Path) { From = from, Hash = entry.Hash, Size = entry.Size, Modified = entry.Modified });
                continue;
            }
            changes.Add(new ClientChangeEntry(ClientChangeOperation.Upsert, entry.Path) { Hash = entry.Hash, Size = entry.Size, Modified = entry.Modified });
        }
        changes.AddRange(deletes.Where(p => !renamedFrom.Contains(p)).Select(p => new ClientChangeEntry(ClientChangeOperation.Delete, p)));
        return changes;
    }

    /// <summary>The server's manifest after the changes were applied, without the paths the server rejected.</summary>
    public static Dictionary<string, string> Apply(IReadOnlyDictionary<string, string> server, IEnumerable<ClientChangeEntry> changes, ISet<string> rejected)
    {
        var result = new Dictionary<string, string>(server, StringComparer.Ordinal);
        foreach (var change in changes)
        {
            if (rejected.Contains(change.Path)) continue;
            switch (change.Operation)
            {
                case ClientChangeOperation.Upsert:
                    result[change.Path] = change.Hash!;
                    break;
                case ClientChangeOperation.Delete:
                    result.Remove(change.Path);
                    break;
                case ClientChangeOperation.Rename:
                    result.Remove(change.From!);
                    result[change.Path] = change.Hash!;
                    break;
            }
        }
        return result;
    }
}
