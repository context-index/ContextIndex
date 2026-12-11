// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;

namespace ContextIndex.Analyzers.Sql;

/// <summary>Formatting helpers that render token sequences (data types, default expressions) compactly.</summary>
internal static class SqlText
{
    private static readonly HashSet<string> NoSpaceBefore = new(StringComparer.Ordinal) { ")", ",", ".", "::", "[", "]", "(" };
    private static readonly HashSet<string> NoSpaceAfter = new(StringComparer.Ordinal) { "(", ".", "::", "[" };
    private static readonly HashSet<string> ValueEnders = new(StringComparer.Ordinal) { ")", "]" };

    /// <summary>
    /// Joins token texts: words are separated by single spaces, punctuation is attached
    /// (<c>numeric(10,2)</c>, <c>'x'::text</c>, <c>getdate()</c>, <c>-1</c>).
    /// </summary>
    public static string Join(IEnumerable<string> tokens)
    {
        var sb = new StringBuilder();
        string? prev = null;
        string? prevPrev = null;
        foreach (var token in tokens)
        {
            if (token.Length == 0) continue;
            if (prev is not null && NeedsSpace(prevPrev, prev, token)) sb.Append(' ');
            sb.Append(token);
            prevPrev = prev;
            prev = token;
        }
        return sb.ToString();
    }

    private static bool NeedsSpace(string? prevPrev, string prev, string current)
    {
        if (prev == ",") return false;
        if (NoSpaceAfter.Contains(prev)) return false;
        if (current == "(") return !IsWordLike(prev) && !ValueEnders.Contains(prev);
        if (NoSpaceBefore.Contains(current)) return false;
        // Unary sign: "-1", "(+2", "= -3".
        if (prev is "-" or "+" && (prevPrev is null || !IsWordLike(prevPrev) && !ValueEnders.Contains(prevPrev))) return false;
        return true;
    }

    private static bool IsWordLike(string token)
    {
        var c = token[0];
        return char.IsLetterOrDigit(c) || c is '_' or '"' or '`' or '[' or '\'' or '@' or '#' or '$';
    }

    /// <summary>Removes redundant parentheses enclosing the whole expression: <c>((0))</c> → <c>0</c>.</summary>
    public static string StripEnclosingParentheses(string expression)
    {
        var text = expression.Trim();
        while (text.Length >= 2 && text[0] == '(' && text[^1] == ')' && ClosesAtEnd(text))
            text = text[1..^1].Trim();
        return text;
    }

    private static bool ClosesAtEnd(string text)
    {
        var depth = 0;
        char? quote = null;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote is not null)
            {
                if (c == quote) quote = null;
                continue;
            }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0 && i < text.Length - 1) return false;
            }
        }
        return depth == 0;
    }

    /// <summary>Normalizes a referential action to lowercase words: <c>cascade</c>, <c>set null</c>, <c>no action</c>.</summary>
    public static string NormalizeAction(string action) =>
        string.Join(' ', action.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>Joins column names for the <c>columns</c>/<c>referencedColumns</c> properties.</summary>
    public static string ColumnList(IEnumerable<string> columns) => string.Join(", ", columns);
}
