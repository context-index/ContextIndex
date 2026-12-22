// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Git;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Infrastructure.Connectors;

/// <summary>
/// Indexes the committed content of a branch/tag/commit directly from Git objects (never touches the working tree),
/// either from a local repository (<see cref="GitMode.Ref"/>) or from a private bare mirror of a remote repository
/// that ContextIndex maintains in its own data directory (<see cref="GitMode.RemoteMirror"/>). This is the mode for
/// central, approved-branch knowledge: local uncommitted changes can never leak into it.
/// </summary>
public sealed class GitRefConnector(GitClient git, IndexedRepositoryStore? repositories = null) : ISourceConnector, IDisposable
{
    private static readonly TimeSpan ListTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MirrorTimeout = TimeSpan.FromMinutes(30);
    private readonly ConcurrentDictionary<string, GitBlobReader> readers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Guid, string> mirrorPaths = new();

    public string Id => "git-ref";
    public string DisplayName => "Git ref / remote mirror";
    public int Priority => 100;

    public bool CanHandle(SourceFolder folder) => git.IsAvailable && folder.GitMode is GitMode.Ref or GitMode.RemoteMirror;

    public async Task<SourceSnapshot> ScanAsync(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken)
    {
        var gitRef = folder.GitRef ?? throw new InvalidOperationException("A Git ref is required.");
        if (!ProjectValidation.IsSafeRef(gitRef)) throw new InvalidOperationException("Unsupported Git ref.");
        var warnings = new List<string>();
        var location = await LocationAsync(folder, options.WorkDirectory, warnings, cancellationToken);

        var commit = await RunAsync(location, ["rev-parse", "-q", "--verify", gitRef + "^{commit}"], cancellationToken);
        if (!commit.Success) throw new IOException($"Git ref '{gitRef}' was not found: {commit.Error.Trim()}");
        // In a bare mirror the whole tree is indexed; for a local repository only the folder's subtree.
        var list = await RunAsync(location, ["ls-tree", "-r", "-z", "-l", gitRef, "--", "."], cancellationToken);
        if (!list.Success) throw new IOException("git ls-tree failed: " + list.Error.Trim());
        var entries = new List<SourceEntry>();
        var skipped = new List<SkippedSourceEntry>();
        foreach (var record in GitClient.SplitNul(list.Output))
        {
            // "<mode> SP <type> SP <object> SP+ <size>\t<path>"
            var tab = record.IndexOf('\t');
            if (tab < 0) continue;
            var meta = record[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (meta.Length < 4 || meta[1] != "blob" || meta[0] == "120000") continue;
            var relative = record[(tab + 1)..];
            if (!options.IsIncluded(relative)) continue;
            var directory = Path.GetDirectoryName(relative)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(directory) && options.IsDirectoryExcluded(directory)) continue;
            if (!long.TryParse(meta[3], out var size)) continue;
            if (size > options.MaxFileSizeBytes)
            {
                skipped.Add(new SkippedSourceEntry(relative, size, SkippedSourceEntry.TooLarge));
                continue;
            }
            entries.Add(new SourceEntry(relative, size, null, "blob:" + meta[2], false));
        }
        if (repositories is not null) await repositories.RecordAsync(folder, null, cancellationToken);
        var revision = new SourceRevision(true, location.Path, location.Path, false, gitRef, commit.Text.Trim(), gitRef, false);
        return new SourceSnapshot(revision, entries, warnings) { Skipped = skipped };
    }

    public async Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken)
    {
        if (entry.ChangeToken is not { } token || !token.StartsWith("blob:", StringComparison.Ordinal))
            throw new InvalidOperationException("Git ref entries carry their blob id.");
        var location = folder.GitMode == GitMode.RemoteMirror && mirrorPaths.TryGetValue(folder.Id, out var mirror)
            ? new GitLocation(mirror, Bare: true)
            : new GitLocation(folder.Path, Bare: false);
        var reader = readers.GetOrAdd(location.Path, _ => new GitBlobReader(location.Bare ? ["--git-dir", location.Path] : ["-C", location.Path], location.Path));
        try
        {
            return await reader.ReadBlobAsync(token["blob:".Length..], cancellationToken);
        }
        catch (IOException)
        {
            // The batch process died (e.g. repository changed); restart once.
            if (readers.TryRemove(location.Path, out var broken)) broken.Dispose();
            var fresh = readers.GetOrAdd(location.Path, _ => new GitBlobReader(location.Bare ? ["--git-dir", location.Path] : ["-C", location.Path], location.Path));
            return await fresh.ReadBlobAsync(token["blob:".Length..], cancellationToken);
        }
    }

    /// <summary>Small blobs come from the shared batch reader; blobs above 16 MB are streamed from their own <c>git cat-file blob</c>.</summary>
    public async Task<Stream> OpenReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken)
    {
        if (entry.SizeBytes <= ContextIndex.Core.Indexing.FileSizeLimits.StreamingThresholdBytes)
            return new MemoryStream(await ReadAsync(folder, entry, cancellationToken), writable: false);
        if (entry.ChangeToken is not { } token || !token.StartsWith("blob:", StringComparison.Ordinal))
            throw new InvalidOperationException("Git ref entries carry their blob id.");
        var location = folder.GitMode == GitMode.RemoteMirror && mirrorPaths.TryGetValue(folder.Id, out var mirror)
            ? new GitLocation(mirror, Bare: true)
            : new GitLocation(folder.Path, Bare: false);
        return GitBlobStream.Open(location.Bare ? ["--git-dir", location.Path] : ["-C", location.Path], location.Path, token["blob:".Length..]);
    }

    private async Task<GitLocation> LocationAsync(SourceFolder folder, string workDirectory, List<string> warnings, CancellationToken cancellationToken)
    {
        if (folder.GitMode != GitMode.RemoteMirror) return new GitLocation(folder.Path, Bare: false);
        var url = folder.RemoteUrl ?? throw new InvalidOperationException("A remote URL is required.");
        if (!ProjectValidation.IsSupportedRemote(url)) throw new InvalidOperationException("Unsupported remote URL.");
        Directory.CreateDirectory(workDirectory);
        var path = MirrorPath(workDirectory, folder.Id, url);
        mirrorPaths[folder.Id] = path;
        if (!Directory.Exists(path))
        {
            var clone = await git.RunRemoteCloneAsync(["clone", "--mirror", "--quiet", "--no-local", "--", url, path], MirrorTimeout, cancellationToken);
            if (!clone.Success)
            {
                TryDelete(path);
                throw new IOException("Cloning the remote mirror failed: " + Redact(clone.Error));
            }
        }
        else
        {
            if (readers.TryRemove(path, out var stale)) stale.Dispose();
            var fetch = await git.RunRemoteBareAsync(path, ["fetch", "--prune", "--quiet", "origin"], MirrorTimeout, cancellationToken);
            if (!fetch.Success) warnings.Add("Fetching the remote mirror failed; indexing the last fetched state: " + Redact(fetch.Error));
        }
        return new GitLocation(path, Bare: true);
    }

    /// <summary>Where the bare mirror of a <see cref="GitMode.RemoteMirror"/> folder lives (below the server's Git mirror directory).</summary>
    public static string MirrorPath(string workDirectory, Guid folderId, string remoteUrl) =>
        Path.Combine(workDirectory, folderId.ToString("N") + "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(remoteUrl)))[..8] + ".git");

    private Task<GitResult> RunAsync(GitLocation location, IReadOnlyList<string> args, CancellationToken cancellationToken) =>
        location.Bare ? git.RunBareAsync(location.Path, args, ListTimeout, cancellationToken) : git.RunAsync(location.Path, args, ListTimeout, cancellationToken);

    /// <summary>Removes credentials that may appear in Git error output (https://user:token@host).</summary>
    internal static string Redact(string message) =>
        System.Text.RegularExpressions.Regex.Replace(message.Trim(), @"(?<=://)[^/@\s]+@", "***@");

    private static void TryDelete(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        foreach (var reader in readers.Values) reader.Dispose();
        readers.Clear();
    }

    private sealed record GitLocation(string Path, bool Bare);
}
