// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Modules.ClientSync;

/// <summary>What the server accepts in one folder's manifest.</summary>
/// <param name="MaxFileBytes">The largest file (policy <c>MaxFileBytes</c>).</param>
/// <param name="MaxFiles">The most files of one folder (policy <c>MaxFilesPerSource</c>).</param>
/// <param name="IsExcluded">True for paths the server never indexes (secret files, the global and the policy's exclusions).</param>
public sealed record ClientManifestLimits(long MaxFileBytes, int MaxFiles, Func<string, bool> IsExcluded);

/// <summary>The manifest a session would commit, the rejected entries and the differences to the base generation.</summary>
public sealed record ClientManifestMerge(
    IReadOnlyList<ClientManifestEntry> Entries,
    IReadOnlyList<ClientRejectedEntry> Rejected,
    int Added,
    int Changed,
    int Deleted,
    int Renamed);

/// <summary>
/// Validates manifest entries and merges full manifests and delta changes with the base generation (plan section 3): paths follow
/// <see cref="ClientPath"/> (a path that is not NFC is refused, or reported as a <c>unicode-conflict</c> when its NFC spelling is also
/// present), hashes are lower-case SHA-256, sizes stay within the policy, excluded and secret files are refused, an exact repeat is a
/// <c>duplicate</c>, a path that differs from another only in case is a <c>case-conflict</c> (the first one is kept), and entries beyond the
/// folder's file limit are refused with <c>limit</c>. The result is sorted by path (ordinal). Pure: no IO.
/// </summary>
public static class ClientManifestRules
{
    /// <summary>A full manifest: the accepted entries replace the base; base entries that are not listed are deleted.</summary>
    public static ClientManifestMerge MergeFull(IReadOnlyCollection<ClientManifestEntry> baseEntries, IReadOnlyList<ClientManifestEntry> entries,
        ClientManifestLimits limits)
    {
        ArgumentNullException.ThrowIfNull(baseEntries);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(limits);
        var rejected = new List<ClientRejectedEntry>();
        var nfcSpellings = new HashSet<string>(entries.Select(e => e.Path).Where(p => p is not null && ClientPath.IsValid(p)), StringComparer.Ordinal);
        var accepted = new Dictionary<string, ClientManifestEntry>(StringComparer.Ordinal);
        var folded = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var path = entry.Path ?? "";
            if (Check(entry.Path, entry.Hash, entry.Size, limits, nfcSpellings) is { } reason)
            {
                rejected.Add(new ClientRejectedEntry(path, reason));
                continue;
            }
            if (accepted.ContainsKey(path))
            {
                rejected.Add(new ClientRejectedEntry(path, ClientRejectionReasons.Duplicate));
                continue;
            }
            var key = ClientPath.CaseFoldKey(path);
            if (folded.ContainsKey(key))
            {
                rejected.Add(new ClientRejectedEntry(path, ClientRejectionReasons.CaseConflict));
                continue;
            }
            if (accepted.Count >= limits.MaxFiles)
            {
                rejected.Add(new ClientRejectedEntry(path, ClientRejectionReasons.Limit));
                continue;
            }
            folded[key] = path;
            accepted[path] = entry;
        }
        return Finish(baseEntries, accepted, rejected);
    }

    /// <summary>
    /// Delta changes applied in order to the base: <c>upsert</c> adds or replaces a file, <c>delete</c> removes one (an unknown path is
    /// ignored), <c>rename</c> moves <c>from</c> to <c>p</c> (keeping the hash, size and time unless the line gives new ones; an unknown
    /// <c>from</c> is refused with <c>invalid-path</c>).
    /// </summary>
    public static ClientManifestMerge MergeChanges(IReadOnlyCollection<ClientManifestEntry> baseEntries, IReadOnlyList<ClientChangeEntry> changes,
        ClientManifestLimits limits)
    {
        ArgumentNullException.ThrowIfNull(baseEntries);
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(limits);
        var rejected = new List<ClientRejectedEntry>();
        var current = baseEntries.ToDictionary(e => e.Path, StringComparer.Ordinal);
        var folded = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in current.Keys) folded.TryAdd(ClientPath.CaseFoldKey(path), path);
        var nfcSpellings = new HashSet<string>(current.Keys, StringComparer.Ordinal);
        foreach (var change in changes)
            if (change.Path is not null && ClientPath.IsValid(change.Path))
                nfcSpellings.Add(change.Path);

        foreach (var change in changes)
        {
            switch (change.Operation)
            {
                case ClientChangeOperation.Delete:
                    if (change.Path is not null && current.Remove(change.Path)) folded.Remove(ClientPath.CaseFoldKey(change.Path));
                    break;
                case ClientChangeOperation.Upsert:
                {
                    if (Check(change.Path, change.Hash, change.Size ?? -1, limits, nfcSpellings) is { } reason)
                    {
                        rejected.Add(new ClientRejectedEntry(change.Path ?? "", reason));
                        break;
                    }
                    if (Add(current, folded, new ClientManifestEntry(change.Path!, change.Hash!, change.Size!.Value, change.Modified ?? 0), limits) is { } conflict)
                        rejected.Add(new ClientRejectedEntry(change.Path!, conflict));
                    break;
                }
                case ClientChangeOperation.Rename:
                {
                    if (change.From is null || !current.TryGetValue(change.From, out var old))
                    {
                        rejected.Add(new ClientRejectedEntry(change.Path ?? "", ClientRejectionReasons.InvalidPath));
                        break;
                    }
                    var moved = new ClientManifestEntry(change.Path!, change.Hash ?? old.Hash, change.Size ?? old.Size, change.Modified ?? old.Modified);
                    if (Check(moved.Path, moved.Hash, moved.Size, limits, nfcSpellings) is { } reason)
                    {
                        rejected.Add(new ClientRejectedEntry(change.Path ?? "", reason));
                        break;
                    }
                    current.Remove(change.From);
                    folded.Remove(ClientPath.CaseFoldKey(change.From));
                    if (Add(current, folded, moved, limits) is { } conflict)
                    {
                        // Keep the old file where it was.
                        current[old.Path] = old;
                        folded[ClientPath.CaseFoldKey(old.Path)] = old.Path;
                        rejected.Add(new ClientRejectedEntry(change.Path!, conflict));
                    }
                    break;
                }
                default:
                    rejected.Add(new ClientRejectedEntry(change.Path ?? "", ClientRejectionReasons.InvalidPath));
                    break;
            }
        }
        return Finish(baseEntries, current, rejected);
    }

    /// <summary>The rejection reason of one entry, or null when it is acceptable on its own.</summary>
    public static string? Check(string? path, string? hash, long size, ClientManifestLimits limits, IReadOnlySet<string> nfcSpellings)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(nfcSpellings);
        var error = ClientPath.Validate(path);
        if (error == ClientPathError.InvalidUnicode && ClientPath.Normalize(path) is { } nfc && nfc != path && nfcSpellings.Contains(nfc))
            return ClientRejectionReasons.UnicodeConflict;
        if (error != ClientPathError.None) return ClientRejectionReasons.InvalidPath;
        if (!ClientAgentProtocol.IsContentHash(hash) || size < 0) return ClientRejectionReasons.InvalidHash;
        if (size > limits.MaxFileBytes) return ClientRejectionReasons.TooLarge;
        if (limits.IsExcluded(path!)) return ClientRejectionReasons.Excluded;
        return null;
    }

    private static string? Add(Dictionary<string, ClientManifestEntry> current, Dictionary<string, string> folded, ClientManifestEntry entry,
        ClientManifestLimits limits)
    {
        var key = ClientPath.CaseFoldKey(entry.Path);
        if (folded.TryGetValue(key, out var existing) && !string.Equals(existing, entry.Path, StringComparison.Ordinal))
            return ClientRejectionReasons.CaseConflict;
        if (!current.ContainsKey(entry.Path) && current.Count >= limits.MaxFiles) return ClientRejectionReasons.Limit;
        current[entry.Path] = entry;
        folded[key] = entry.Path;
        return null;
    }

    /// <summary>Sorts the result and counts the differences; a deleted path whose content reappears under a new path counts as a rename.</summary>
    private static ClientManifestMerge Finish(IReadOnlyCollection<ClientManifestEntry> baseEntries, Dictionary<string, ClientManifestEntry> result,
        List<ClientRejectedEntry> rejected)
    {
        var baseByPath = new Dictionary<string, ClientManifestEntry>(StringComparer.Ordinal);
        foreach (var entry in baseEntries) baseByPath[entry.Path] = entry;
        var changed = 0;
        var addedHashes = new List<string>();
        foreach (var (path, entry) in result)
        {
            if (!baseByPath.TryGetValue(path, out var before)) addedHashes.Add(entry.Hash);
            else if (!string.Equals(before.Hash, entry.Hash, StringComparison.Ordinal)) changed++;
        }
        var deletedHashes = baseByPath.Where(e => !result.ContainsKey(e.Key)).Select(e => e.Value.Hash).ToList();
        var pool = deletedHashes.GroupBy(h => h, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var renamed = 0;
        foreach (var hash in addedHashes)
        {
            if (!pool.TryGetValue(hash, out var count) || count == 0) continue;
            pool[hash] = count - 1;
            renamed++;
        }
        var entries = result.Values.OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
        return new ClientManifestMerge(entries, rejected, addedHashes.Count - renamed, changed, deletedHashes.Count - renamed, renamed);
    }
}
