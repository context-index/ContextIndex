// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The texts that count as showing the Windows user name of the generating machine (<see cref="DocsShots"/> refuses a capture whose text
/// contains one of the forbidden texts, as a case-insensitive substring). The bare user name is an ordinary word on some machines
/// (<c>worker</c>: "Cloudflare Worker" in the usage statistics pages), so it only counts where it can identify the person or the
/// machine: next to a path separator (<c>\</c>, <c>/</c>), <c>@</c> or <c>~</c> on either side (<c>C:\Users\name\...</c>, <c>name@host</c>,
/// <c>~name</c>, <c>/home/name</c>, <c>name/</c>). A colon is not a boundary: "Worker: 3 jobs" is prose. The user profile path, the work
/// folder, the checkout path and the machine name stay forbidden as they are (the scenario lists them next to these).
/// </summary>
public static class UserNameGuard
{
    private static readonly string[] Boundaries = ["\\", "/", "@", "~"];

    /// <summary>The forbidden texts for <paramref name="userName"/>: the name with a boundary character before it or after it.</summary>
    public static IEnumerable<string> ForbiddenTexts(string? userName)
    {
        if (string.IsNullOrWhiteSpace(userName)) yield break;
        foreach (var boundary in Boundaries)
        {
            yield return boundary + userName;
            yield return userName + boundary;
        }
    }
}
