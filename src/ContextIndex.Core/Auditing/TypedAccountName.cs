// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Auditing;

/// <summary>
/// The name or e-mail address somebody typed without being signed in (password reset and sign-in link requests), as the actor of the audit
/// entry and its copy in the server's log. Nothing proves that it belongs to the person who typed it.
/// </summary>
public static class TypedAccountName
{
    /// <summary>The characters a user name can have (the default of ASP.NET Core Identity).</summary>
    private const string NameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";

    private const int MaxLength = 100;

    /// <summary>
    /// A user name as typed; an e-mail address only as its first character and its domain (<c>j***@example.com</c>). Both are rebuilt from the
    /// characters of user names (any other becomes <c>?</c>), each part at most 100 characters; <c>?</c> for an empty value.
    /// </summary>
    public static string ForAudit(string? typed)
    {
        var name = (typed ?? "").Trim();
        if (name.Length == 0) return "?";
        var at = name.LastIndexOf('@');
        return at < 0 ? Rebuild(name) : Rebuild(name[..Math.Min(1, at)]) + "***@" + Rebuild(name[(at + 1)..]);
    }

    private static string Rebuild(string text)
    {
        var rebuilt = new char[Math.Min(text.Length, MaxLength)];
        for (var i = 0; i < rebuilt.Length; i++)
        {
            var index = NameCharacters.IndexOf(text[i], StringComparison.Ordinal);
            rebuilt[i] = index < 0 ? '?' : NameCharacters[index];
        }
        return new string(rebuilt);
    }
}
