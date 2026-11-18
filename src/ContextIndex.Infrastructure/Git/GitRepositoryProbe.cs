using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Git;

/// <summary>Reads repository identity, branch, commit and worktree information (read-only).</summary>
public sealed class GitRepositoryProbe(GitClient git)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async Task<SourceRevision> ProbeWorkingTreeAsync(string folder, CancellationToken cancellationToken)
    {
        if (!git.IsAvailable || !Directory.Exists(folder)) return NotRepository;
        var top = await git.RunAsync(folder, ["rev-parse", "--show-toplevel"], Timeout, cancellationToken);
        if (!top.Success) return NotRepository;
        var gitDir = await git.RunAsync(folder, ["rev-parse", "--absolute-git-dir"], Timeout, cancellationToken);
        var commonDir = await git.RunAsync(folder, ["rev-parse", "--path-format=absolute", "--git-common-dir"], Timeout, cancellationToken);
        var branch = await git.RunAsync(folder, ["symbolic-ref", "--short", "-q", "HEAD"], Timeout, cancellationToken);
        var head = await git.RunAsync(folder, ["rev-parse", "-q", "--verify", "HEAD"], Timeout, cancellationToken);
        var gitDirPath = Normalize(gitDir.Text);
        var commonPath = Normalize(commonDir.Text);
        return new SourceRevision(
            IsGitRepository: true,
            RepositoryRoot: Normalize(top.Text),
            CommonGitDirectory: commonPath,
            IsWorktree: commonDir.Success && gitDir.Success && !string.Equals(gitDirPath, commonPath, StringComparison.OrdinalIgnoreCase),
            Branch: branch.Success ? branch.Text.Trim() : "(detached)",
            Commit: head.Success ? head.Text.Trim() : null,
            Ref: null,
            HasUncommittedChanges: false);
    }

    public static readonly SourceRevision NotRepository = new(false, null, null, false, null, null, null, false);

    private static string? Normalize(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : Path.GetFullPath(trimmed).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
