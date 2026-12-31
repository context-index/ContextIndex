// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Indexing.FileSelection;

namespace ContextIndex.UnitTests.Indexing;

/// <summary>
/// When one source folder's path is nested inside another's, and the two have different kinds, the outer folder's scan must skip the
/// nested subtree: the inner (more specific) folder indexes those files instead, so no file is indexed under both.
/// </summary>
public sealed class FileFilterNestedExclusionTests
{
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\project" : "/project";

    private static SourceFolder Folder(string name, string relative, SourceKind kind, bool enabled = true) => new()
    {
        Id = Guid.NewGuid(), Name = name, Path = relative.Length == 0 ? Root : Path.Combine(Root, relative),
        Kind = kind, Enabled = enabled, GitMode = GitMode.Auto,
    };

    [Fact]
    public void Excludes_a_nested_folder_of_a_different_kind()
    {
        var code = Folder("code", "", SourceKind.Code);
        var docs = Folder("docs", "docs", SourceKind.Documentation);
        var exclude = FileFilter.NestedOtherKindExclusion(code, [code, docs]);
        Assert.True(exclude("docs"));
        Assert.False(exclude("src"));
    }

    [Fact]
    public void Does_not_exclude_a_nested_folder_of_the_same_kind()
    {
        var outer = Folder("outer", "", SourceKind.Code);
        var inner = Folder("inner", "vendor", SourceKind.Code);
        var exclude = FileFilter.NestedOtherKindExclusion(outer, [outer, inner]);
        Assert.False(exclude("vendor"));
    }

    [Fact]
    public void Does_not_exclude_a_disabled_nested_folder()
    {
        var code = Folder("code", "", SourceKind.Code);
        var docs = Folder("docs", "docs", SourceKind.Documentation, enabled: false);
        var exclude = FileFilter.NestedOtherKindExclusion(code, [code, docs]);
        Assert.False(exclude("docs"));
    }

    [Fact]
    public void The_inner_folder_excludes_nothing_of_its_own_scan()
    {
        var code = Folder("code", "", SourceKind.Code);
        var docs = Folder("docs", "docs", SourceKind.Documentation);
        var exclude = FileFilter.NestedOtherKindExclusion(docs, [code, docs]);
        Assert.False(exclude(""));
        Assert.False(exclude("guide.md"));
    }
}
