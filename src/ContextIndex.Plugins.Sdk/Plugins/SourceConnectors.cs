using ContextIndex.Core.Projects;

namespace ContextIndex.Core.Plugins;

/// <summary>Version-control information about a source as it was read.</summary>
public sealed record SourceRevision(
    bool IsGitRepository,
    string? RepositoryRoot,
    string? CommonGitDirectory,
    bool IsWorktree,
    string? Branch,
    string? Commit,
    string? Ref,
    bool HasUncommittedChanges)
{
    /// <summary>
    /// <see cref="Branch"/> of a working tree on a detached HEAD (no branch checked out). It is stored with the indexed documents and
    /// used as a branch filter value, so it is not translated; user interfaces show a localized label for it.
    /// </summary>
    public const string DetachedBranch = "(detached)";
}

/// <summary>One enumerated file. <see cref="ChangeToken"/> lets the engine skip unchanged files cheaply.</summary>
public sealed record SourceEntry(
    string RelativePath,
    long SizeBytes,
    DateTimeOffset? ModifiedAt,
    /// <summary>Cheap change identity (e.g. Git blob id). Null when the content must be hashed.</summary>
    string? ChangeToken,
    /// <summary>True when the file differs from the committed revision (working tree only).</summary>
    bool Uncommitted);

public sealed record SourceSnapshot(SourceRevision Revision, IReadOnlyList<SourceEntry> Entries, IReadOnlyList<string> Warnings)
{
    /// <summary>Problems that do not make the scan incomplete (e.g. invalid .gitignore patterns that were skipped).</summary>
    public IReadOnlyList<string> Notices { get; init; } = [];
}

/// <summary>
/// Reads files of a source folder. Connectors are strictly read-only with respect to the original source.
/// </summary>
public interface ISourceConnector
{
    string Id { get; }
    string DisplayName { get; }
    /// <summary>Higher wins when several connectors can handle a folder.</summary>
    int Priority { get; }
    bool CanHandle(SourceFolder folder);
    Task<SourceSnapshot> ScanAsync(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken);
    Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken);
}

public sealed class SourceScanOptions
{
    public required Func<string, bool> IsIncluded { get; init; }
    /// <summary>Directories (relative, '/'-separated) that can be skipped entirely during enumeration.</summary>
    public Func<string, bool> IsDirectoryExcluded { get; init; } = _ => false;
    public long MaxFileSizeBytes { get; init; } = 2 * 1024 * 1024;
    /// <summary>Directory where connectors may keep private state (e.g. Git mirrors).</summary>
    public required string WorkDirectory { get; init; }
}
