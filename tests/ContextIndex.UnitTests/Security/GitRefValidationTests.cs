// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Projects;

namespace ContextIndex.UnitTests.Security;

/// <summary>Git refs of folders: branches, tags and commits are accepted; the stash and other refs outside branch and tag history are not.</summary>
public sealed class GitRefValidationTests
{
    [Theory]
    [InlineData("main")]
    [InlineData("feature/login")]
    [InlineData("v1.2.3")]
    [InlineData("HEAD")]
    [InlineData("HEAD~1")]
    [InlineData("main^2")]
    [InlineData("origin/main")]
    [InlineData("refs/heads/main")]
    [InlineData("refs/tags/v1.0")]
    [InlineData("refs/remotes/origin/main")]
    [InlineData("0123456789abcdef0123456789abcdef01234567")]
    [InlineData("stashed-work")]
    public void Branches_tags_and_commits_are_accepted(string gitRef) => Assert.True(ProjectValidation.IsSafeRef(gitRef));

    [Theory]
    [InlineData("refs/stash")]
    [InlineData("stash")]
    [InlineData("stash~1")]
    [InlineData("STASH")]
    [InlineData("refs/notes/commits")]
    [InlineData("notes/commits")]
    [InlineData("refs/bisect/bad")]
    [InlineData("refs/original/refs/heads/main")]
    [InlineData("refs/replace/0123456789abcdef")]
    [InlineData("FETCH_HEAD")]
    [InlineData("MERGE_HEAD")]
    [InlineData("refs/heads/")]
    [InlineData("--output=x")]
    [InlineData("main..feature")]
    [InlineData("main@{1}")]
    public void Stash_special_and_option_like_refs_are_refused(string gitRef) => Assert.False(ProjectValidation.IsSafeRef(gitRef));
}
