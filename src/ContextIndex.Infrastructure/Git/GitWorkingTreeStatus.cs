// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Infrastructure.Git;

/// <summary>
/// Detects uncommitted changes of a working tree WITHOUT <c>git status</c>/<c>diff</c>, which may run repository-configured
/// clean/smudge/process filters (and thus repository-provided commands). Only plumbing that never reads file content
/// through filters is used (<c>ls-files -s</c>, <c>ls-tree</c>, <c>ls-files --others</c>); working-tree content is hashed
/// in-process as a Git blob and compared with the index blob id (with a CRLF→LF retry for autocrlf/eol checkouts).
/// A file is uncommitted when it is untracked, staged (index ≠ HEAD) or modified (working tree ≠ index).
/// Files whose checkout is transformed by a filter (e.g. Git LFS) are reported as uncommitted.
/// </summary>
public sealed class GitWorkingTreeStatus(GitClient git)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, (long Size, long Ticks, string Hash, string LfHash)> hashes = new(StringComparer.Ordinal);

    public sealed record Snapshot(IReadOnlyDictionary<string, string> IndexBlobs, IReadOnlyDictionary<string, string> HeadBlobs,
        IReadOnlyList<string> Untracked, IReadOnlyList<string> Warnings);

    /// <summary>Tracked files (index blob ids), HEAD blob ids and untracked files below <paramref name="folder"/> (paths relative to it).</summary>
    public async Task<Snapshot> ReadAsync(string folder, bool respectGitIgnore, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();
        // The three listings are independent: run them concurrently.
        var untrackedArgs = new List<string> { "ls-files", "-z", "--others" };
        if (respectGitIgnore) untrackedArgs.Add("--exclude-standard");
        untrackedArgs.AddRange(["--", "."]);
        var stagedTask = git.RunAsync(folder, ["ls-files", "-z", "-s", "--cached", "--", "."], Timeout, cancellationToken);
        var treeTask = git.RunAsync(folder, ["ls-tree", "-r", "-z", "HEAD", "--", "."], Timeout, cancellationToken);
        var untrackedTask = git.RunAsync(folder, untrackedArgs, Timeout, cancellationToken);
        await Task.WhenAll(stagedTask, treeTask, untrackedTask);
        var staged = await stagedTask;
        if (!staged.Success) throw new IOException("git ls-files failed: " + staged.Error);
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var record in GitClient.SplitNul(staged.Output))
        {
            // "<mode> <object> <stage>\t<path>"
            var tab = record.IndexOf('\t');
            if (tab < 0) continue;
            var meta = record[..tab].Split(' ');
            if (meta.Length < 3 || meta[0] is "120000" or "160000") continue; // symlinks and submodules
            index[record[(tab + 1)..]] = meta[1];
        }

        var head = new Dictionary<string, string>(StringComparer.Ordinal);
        var tree = await treeTask;
        if (tree.Success)
        {
            foreach (var record in GitClient.SplitNul(tree.Output))
            {
                // "<mode> SP <type> SP <object>\t<path>"
                var tab = record.IndexOf('\t');
                if (tab < 0) continue;
                var meta = record[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (meta.Length < 3 || meta[1] != "blob") continue;
                head[record[(tab + 1)..]] = meta[2];
            }
        }

        var untracked = await untrackedTask;
        if (!untracked.Success) warnings.Add("Listing untracked files failed: " + untracked.Error.Trim());
        return new Snapshot(index, head, untracked.Success ? GitClient.SplitNul(untracked.Output).ToList() : [], warnings);
    }

    /// <summary>True when the tracked file differs from HEAD (staged) or the working tree differs from the index.</summary>
    public bool IsModified(Snapshot snapshot, string relativePath, FileInfo file)
    {
        if (!snapshot.IndexBlobs.TryGetValue(relativePath, out var indexBlob)) return true;
        if (!snapshot.HeadBlobs.TryGetValue(relativePath, out var headBlob) || !string.Equals(headBlob, indexBlob, StringComparison.OrdinalIgnoreCase)) return true;
        var (hash, lfHash) = WorkingTreeHashes(file, indexBlob.Length);
        return !string.Equals(hash, indexBlob, StringComparison.OrdinalIgnoreCase) && !string.Equals(lfHash, indexBlob, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Number of uncommitted files below <paramref name="folder"/> (for display).</summary>
    public async Task<int> CountUncommittedAsync(string folder, CancellationToken cancellationToken)
    {
        var snapshot = await ReadAsync(folder, respectGitIgnore: true, cancellationToken);
        var count = snapshot.Untracked.Count;
        foreach (var path in snapshot.IndexBlobs.Keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = new FileInfo(Path.Combine(folder, path));
            if (!file.Exists || IsModified(snapshot, path, file)) count++;
        }
        return count;
    }

    private (string Hash, string LfHash) WorkingTreeHashes(FileInfo file, int idLength)
    {
        var ticks = file.LastWriteTimeUtc.Ticks;
        var key = idLength + "|" + file.FullName;
        if (hashes.TryGetValue(key, out var cached) && cached.Size == file.Length && cached.Ticks == ticks) return (cached.Hash, cached.LfHash);
        byte[] content;
        try { content = File.ReadAllBytes(file.FullName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ("", ""); }
        var hash = BlobId(content, idLength);
        var lf = content.AsSpan().IndexOf("\r\n"u8) >= 0 ? BlobId(RemoveCarriageReturns(content), idLength) : hash;
        hashes[key] = (file.Length, ticks, hash, lf);
        if (hashes.Count > 500_000) hashes.Clear();
        return (hash, lf);
    }

    /// <summary>Git blob object id of <paramref name="content"/> (SHA-1 for 40-character ids, SHA-256 for 64).</summary>
    public static string BlobId(ReadOnlySpan<byte> content, int idLength = 40)
    {
        var header = Encoding.ASCII.GetBytes($"blob {content.Length}\0");
        using var hash = IncrementalHash.CreateHash(idLength == 64 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA1);
        hash.AppendData(header);
        hash.AppendData(content);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static byte[] RemoveCarriageReturns(byte[] content)
    {
        var result = new byte[content.Length];
        var length = 0;
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] == (byte)'\r' && i + 1 < content.Length && content[i + 1] == (byte)'\n') continue;
            result[length++] = content[i];
        }
        return result[..length];
    }
}
