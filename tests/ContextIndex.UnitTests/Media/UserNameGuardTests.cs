// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Showcase.Docs;

namespace ContextIndex.UnitTests.Media;

/// <summary>
/// The screenshot generator's user-name guard (<see cref="UserNameGuard"/>): the Windows user name counts as shown where it can identify
/// the person or the machine, not as an ordinary word ("Cloudflare Worker" on a machine whose user is called <c>worker</c>).
/// The check mirrors <c>DocsShots.AssertClean</c>: texts shorter than four characters are dropped, the rest is a case-insensitive substring.
/// </summary>
public sealed class UserNameGuardTests
{
    private static bool Refuses(string text, string userName, string? profile = null)
    {
        var forbidden = UserNameGuard.ForbiddenTexts(userName).Concat(profile is null ? [] : [profile])
            .Where(t => t.Length >= 4).Distinct(StringComparer.OrdinalIgnoreCase);
        return forbidden.Any(value => text.Contains(value, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(@"C:\Users\husam\x")]
    [InlineData(@"c:\users\HUSAM\Documents")]
    [InlineData("husam@PC")]
    [InlineData("mail to husam@example.org")]
    [InlineData("/home/husam/projects")]
    [InlineData("~husam/notes")]
    [InlineData(@"PC\husam")]
    public void The_real_account_name_is_refused_in_paths_and_addresses(string text) => Assert.True(Refuses(text, "husam"));

    [Theory]
    [InlineData(@"C:\Users\worker\AppData")]
    [InlineData("worker@BUILD-PC")]
    [InlineData("/home/worker/x")]
    [InlineData(@"worker\documents")]
    [InlineData("see /worker")]
    public void The_user_name_as_a_path_segment_is_refused(string text) => Assert.True(Refuses(text, "worker"));

    [Theory]
    [InlineData("Cloudflare Worker")]
    [InlineData("The Cloudflare Worker receives the report. Worker: 3 jobs")]
    [InlineData("workers and worker pools")]
    [InlineData("")]
    public void The_user_name_as_an_ordinary_word_is_accepted(string text) => Assert.False(Refuses(text, "worker"));

    [Fact]
    public void The_user_profile_path_stays_forbidden_as_a_substring()
    {
        Assert.True(Refuses(@"saved in C:\Users\worker\data", "worker", @"C:\Users\worker"));
        Assert.True(Refuses(@"c:\users\WORKER", "worker", @"C:\Users\worker"));
        Assert.False(Refuses("Cloudflare Worker", "worker", @"C:\Users\worker"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void No_user_name_forbids_nothing(string? userName) => Assert.Empty(UserNameGuard.ForbiddenTexts(userName));
}
