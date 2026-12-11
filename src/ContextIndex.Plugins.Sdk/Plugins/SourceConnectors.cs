// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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

    /// <summary>
    /// Included files the connector did not list because they are larger than <see cref="SourceScanOptions.MaxFileSizeBytes"/>. The engine
    /// records each as a diagnostic of the run (never silently), with an action to raise the folder's limit.
    /// </summary>
    public IReadOnlyList<SkippedSourceEntry> Skipped { get; init; } = [];
}

/// <summary>An included file that was not listed (<see cref="SourceSnapshot.Skipped"/>); <see cref="Reason"/> is <c>size</c>.</summary>
public sealed record SkippedSourceEntry(string RelativePath, long SizeBytes, string Reason)
{
    public const string TooLarge = "size";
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

    /// <summary>
    /// Opens a listed file for reading in pieces. The engine reads files larger than 16 MB this way, so memory stays bounded whatever their
    /// size; connectors that can stream (files, Git blobs) override it. Default: the bytes of <see cref="ReadAsync"/> in a memory stream.
    /// </summary>
    async Task<Stream> OpenReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken) =>
        new MemoryStream(await ReadAsync(folder, entry, cancellationToken), writable: false);
}

public sealed class SourceScanOptions
{
    public required Func<string, bool> IsIncluded { get; init; }
    /// <summary>Directories (relative, '/'-separated) that can be skipped entirely during enumeration.</summary>
    public Func<string, bool> IsDirectoryExcluded { get; init; } = _ => false;
    /// <summary>
    /// Files larger than this are not listed but reported in <see cref="SourceSnapshot.Skipped"/> (the folder's, else the project's, else
    /// the server's maximum file size; default 256 MB).
    /// </summary>
    public long MaxFileSizeBytes { get; init; } = 256L * 1024 * 1024;
    /// <summary>Directory where connectors may keep private state (e.g. Git mirrors).</summary>
    public required string WorkDirectory { get; init; }
}
