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
public sealed class GitWorkingTreeConnector(GitClient git, GitRepositoryProbe probe) : ISourceConnector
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
        var warnings = new List<string>();

        // Tracked files with their index blob ids.
        var staged = await git.RunAsync(folder.Path, ["ls-files", "-z", "-s", "--cached", "--", "."], Timeout, cancellationToken);
        if (!staged.Success) throw new IOException("git ls-files failed: " + staged.Error);
        var tracked = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var record in GitClient.SplitNul(staged.Output))
        {
            // "<mode> <object> <stage>\t<path>"
            var tab = record.IndexOf('\t');
            if (tab < 0) continue;
            var meta = record[..tab].Split(' ');
            if (meta.Length < 3 || meta[0] is "120000" or "160000") continue; // symlinks and submodules
            tracked[record[(tab + 1)..]] = meta[1];
        }
        var untrackedArgs = new List<string> { "ls-files", "-z", "--others" };
        if (folder.RespectGitIgnore) untrackedArgs.Add("--exclude-standard");
        untrackedArgs.AddRange(["--", "."]);
        var untracked = await git.RunAsync(folder.Path, untrackedArgs, Timeout, cancellationToken);
        if (!untracked.Success) warnings.Add("Listing untracked files failed: " + untracked.Error.Trim());

        // Modified/added files relative to HEAD (paths are relative to the repository root).
        var dirty = new HashSet<string>(StringComparer.Ordinal);
        var status = await git.RunAsync(folder.Path, ["status", "--porcelain=v1", "-z", "--untracked-files=all", "--no-renames", "--", "."], Timeout, cancellationToken);
        if (status.Success && revision.RepositoryRoot is not null)
        {
            foreach (var record in GitClient.SplitNul(status.Output))
            {
                if (record.Length < 4) continue;
                var repoRelative = record[3..];
                var full = Path.GetFullPath(Path.Combine(revision.RepositoryRoot, repoRelative));
                dirty.Add(Path.GetRelativePath(folder.Path, full).Replace('\\', '/'));
            }
        }
        else if (!status.Success) warnings.Add("git status failed; uncommitted-change detection is unavailable: " + status.Error.Trim());

        var entries = new List<SourceEntry>();
        var candidates = tracked.Keys.Concat(untracked.Success ? GitClient.SplitNul(untracked.Output) : []).Distinct(StringComparer.Ordinal);
        foreach (var relative in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (relative.StartsWith("../", StringComparison.Ordinal) || !options.IsIncluded(relative)) continue;
            var directory = Path.GetDirectoryName(relative)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(directory) && options.IsDirectoryExcluded(directory)) continue;
            string full;
            try { full = FileSystemConnector.SafeCombine(folder.Path, relative); }
            catch (UnauthorizedAccessException) { continue; }
            var info = new FileInfo(full);
            if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue; // deleted in working tree or symlink
            if (info.Length > options.MaxFileSizeBytes) continue;
            var modified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
            // Token covers both the committed blob and the working-tree file state.
            var token = tracked.TryGetValue(relative, out var blob) ? $"wt:{blob}:{info.Length}:{modified.UtcTicks}" : null;
            entries.Add(new SourceEntry(relative, info.Length, modified, token, dirty.Contains(relative) || blob is null));
        }
        var hasChanges = entries.Any(e => e.Uncommitted);
        return new SourceSnapshot(revision with { HasUncommittedChanges = hasChanges }, entries, warnings);
    }

    public async Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken)
    {
        var path = FileSystemConnector.SafeCombine(folder.Path, entry.RelativePath);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
        var buffer = new byte[stream.Length];
        await stream.ReadExactlyAsync(buffer, cancellationToken);
        return buffer;
    }
}
