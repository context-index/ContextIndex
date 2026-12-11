// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Git;

namespace ContextIndex.Infrastructure.Connectors;

/// <summary>
/// Indexes a Git working tree (including linked worktrees) using Git's own file list, so .gitignore, info/exclude
/// and global excludes are honored exactly. Files that differ from the committed revision are flagged as
/// uncommitted local changes. Repositories are only read.
/// </summary>
public sealed class GitWorkingTreeConnector(GitClient git, GitRepositoryProbe probe, GitWorkingTreeStatus status, IndexedRepositoryStore? repositories = null) : ISourceConnector
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, (bool IsRepo, DateTimeOffset At)> repositoryCache = new(StringComparer.OrdinalIgnoreCase);

    public string Id => "git-worktree";
    public string DisplayName => "Git working tree";
    public int Priority => 100;

    public bool CanHandle(SourceFolder folder)
    {
        if (folder.GitMode is not (GitMode.Auto or GitMode.WorkingTree) || !git.IsAvailable || !Directory.Exists(folder.Path)) return false;
        var now = DateTimeOffset.UtcNow;
        if (repositoryCache.TryGetValue(folder.Path, out var cached) && now - cached.At < TimeSpan.FromMinutes(1)) return cached.IsRepo;
        var result = git.RunAsync(folder.Path, ["rev-parse", "--is-inside-work-tree"], TimeSpan.FromSeconds(10), CancellationToken.None)
            .GetAwaiter().GetResult();
        var isRepo = result.Success && result.Text.Trim() == "true";
        repositoryCache[folder.Path] = (isRepo, now);
        return isRepo;
    }

    public async Task<SourceSnapshot> ScanAsync(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken)
    {
        var revision = await probe.ProbeWorkingTreeAsync(folder.Path, cancellationToken);
        if (!revision.IsGitRepository) throw new IOException($"'{folder.Path}' is no longer a Git working tree.");
        if (repositories is not null) await repositories.RecordAsync(folder, revision.RepositoryRoot, cancellationToken);
        // Tracked files (index blob ids), HEAD blob ids and untracked files. No command here runs content filters:
        // uncommitted changes are detected by hashing the working tree in-process (see GitWorkingTreeStatus).
        var state = await status.ReadAsync(folder.Path, folder.RespectGitIgnore, cancellationToken);
        var warnings = state.Warnings.ToList();
        var tracked = state.IndexBlobs;

        // The path filters cache directory decisions and are not thread-safe; they are cheap and run first, sequentially.
        var candidates = new List<(string Relative, string Full)>();
        foreach (var relative in tracked.Keys.Concat(state.Untracked).Distinct(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (relative.StartsWith("../", StringComparison.Ordinal) || !options.IsIncluded(relative)) continue;
            var directory = Path.GetDirectoryName(relative)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(directory) && options.IsDirectoryExcluded(directory)) continue;
            try { candidates.Add((relative, FileSystemConnector.SafeCombine(folder.Path, relative))); }
            catch (UnauthorizedAccessException) { }
        }
        // Detecting uncommitted changes hashes every tracked file: parallel I/O and hashing, results in candidate order.
        var found = new SourceEntry?[candidates.Count];
        var tooLarge = new SkippedSourceEntry?[candidates.Count];
        ScanLimits.Remember(folder, options);
        // Within the indexing CPU budget (at most 8 threads: the work is mostly file-system I/O). Awaited: no thread-pool thread waits for the
        // workers (and they for the budget shared by every run).
        await ContextIndex.Core.Indexing.IndexingCpuBudget.ParallelForAsync(candidates.Count, i =>
        {
            var (relative, full) = candidates[i];
            var info = new FileInfo(full);
            if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return; // deleted in working tree or symlink
            if (info.Length > options.MaxFileSizeBytes)
            {
                tooLarge[i] = new SkippedSourceEntry(relative, info.Length, SkippedSourceEntry.TooLarge);
                return;
            }
            var modified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
            // Token covers both the committed blob and the working-tree file state.
            var token = tracked.TryGetValue(relative, out var blob) ? $"wt:{blob}:{info.Length}:{modified.UtcTicks}" : null;
            found[i] = new SourceEntry(relative, info.Length, modified, token, blob is null || status.IsModified(state, relative, info));
        }, cancellationToken, "ContextIndex working-tree scan", maxWorkers: 8);
        var entries = found.OfType<SourceEntry>().ToList();
        var hasChanges = entries.Any(e => e.Uncommitted);
        return new SourceSnapshot(revision with { HasUncommittedChanges = hasChanges }, entries, warnings) { Skipped = tooLarge.OfType<SkippedSourceEntry>().ToList() };
    }

    /// <summary>Re-checked at open time like the file-system connector (no link swapped in after the scan, size limit).</summary>
    public Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken) =>
        FileSystemConnector.ReadCheckedAsync(folder, entry.RelativePath, ScanLimits.For(folder), cancellationToken);

    public Task<Stream> OpenReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken) =>
        Task.FromResult(FileSystemConnector.OpenChecked(folder, entry.RelativePath, ScanLimits.For(folder)));
}
