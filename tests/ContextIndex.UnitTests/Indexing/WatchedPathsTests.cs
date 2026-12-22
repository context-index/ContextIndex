// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.FileSelection;

namespace ContextIndex.UnitTests.Indexing;

/// <summary>Which notifications of a watched folder are looked at: ignored paths are not, folders that appear or disappear are.</summary>
public sealed class WatchedPathsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("ci-watched-").FullName;
    private readonly FileFilter filter = FileFilter.Create(
        new SourceFolder { Name = "source", Path = "x", Kind = SourceKind.Mixed, GitMode = GitMode.Auto }, new SystemSettings());

    public WatchedPathsTests()
    {
        foreach (var folder in new[] { "docs", "Company.Module", "obj", "bin/Debug", "node_modules/pkg", "nested/.git/refs" })
            Directory.CreateDirectory(Path.Combine(root, folder));
        foreach (var file in new[] { "docs/a.md", "LICENSE", "obj/a.md", "nested/.git/index", "nested/.git/notes.md" })
            File.WriteAllText(Path.Combine(root, file), "x");
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Theory]
    // Indexed files, whatever happened to them.
    [InlineData("docs/a.md", WatcherChangeTypes.Changed, true)]
    [InlineData("docs/new.md", WatcherChangeTypes.Created, true)]
    [InlineData("docs/gone.md", WatcherChangeTypes.Deleted, true)]
    // Folders: only when they appeared or disappeared (their files are not reported then).
    [InlineData("docs", WatcherChangeTypes.Changed, false)]
    [InlineData("docs", WatcherChangeTypes.Created, true)]
    [InlineData("Company.Module", WatcherChangeTypes.Created, true)]
    [InlineData("moved-away", WatcherChangeTypes.Deleted, true)]
    [InlineData(".", WatcherChangeTypes.Changed, false)]
    // Excluded folders and what is in them.
    [InlineData("obj", WatcherChangeTypes.Changed, false)]
    [InlineData("obj", WatcherChangeTypes.Created, false)]
    [InlineData("obj", WatcherChangeTypes.Deleted, false)]
    [InlineData("obj/a.md", WatcherChangeTypes.Changed, false)]
    [InlineData("bin/Debug", WatcherChangeTypes.Changed, false)]
    [InlineData("bin/Release", WatcherChangeTypes.Deleted, false)]
    [InlineData("node_modules/pkg", WatcherChangeTypes.Created, false)]
    // Git's own files, also of a repository inside the folder.
    [InlineData(".git", WatcherChangeTypes.Changed, false)]
    [InlineData(".git/index", WatcherChangeTypes.Deleted, false)]
    [InlineData("nested/.git/index", WatcherChangeTypes.Created, false)]
    [InlineData("nested/.git/refs", WatcherChangeTypes.Created, false)]
    [InlineData("nested/.git/notes.md", WatcherChangeTypes.Changed, false)]
    // Files that are not indexed.
    [InlineData("LICENSE", WatcherChangeTypes.Changed, false)]
    [InlineData("LICENSE", WatcherChangeTypes.Created, false)]
    [InlineData("docs/~a.tmp", WatcherChangeTypes.Created, false)]
    [InlineData("docs/~a.tmp", WatcherChangeTypes.Deleted, false)]
    public void Only_paths_that_can_change_the_index_are_looked_at(string relative, WatcherChangeTypes change, bool expected) =>
        Assert.Equal(expected, WatchedPaths.MayChangeIndex(root, Path.Combine(root, relative), change, filter));

    [Theory]
    [InlineData(GitMode.Auto, true, true)]
    [InlineData(GitMode.WorkingTree, true, true)]
    [InlineData(GitMode.None, true, true)]
    [InlineData(GitMode.ClientSync, true, false)]
    [InlineData(GitMode.Auto, false, false)]
    [InlineData(GitMode.None, false, false)]
    public void Folders_on_disk_are_watched_while_they_are_enabled(GitMode mode, bool enabled, bool expected) =>
        Assert.Equal(expected, WatchedPaths.Watches(new SourceFolder { Name = "source", Path = root, GitMode = mode, Enabled = enabled }));
}
