// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Analyzers.Sql;

/// <summary>Forward cursor over a token list for the recursive-descent recognizers. Never throws past the end.</summary>
internal sealed class TokenCursor(IReadOnlyList<SqlToken> tokens)
{
    public IReadOnlyList<SqlToken> Tokens { get; } = tokens;

    public int Position { get; set; }

    public bool AtEnd => Position >= Tokens.Count;

    public SqlToken? Current => Peek(0);

    public SqlToken? Peek(int offset)
    {
        var index = Position + offset;
        return index >= 0 && index < Tokens.Count ? Tokens[index] : null;
    }

    public SqlToken? Next()
    {
        var token = Current;
        if (!AtEnd) Position++;
        return token;
    }

    public bool IsKeyword(string keyword, int offset = 0) => Peek(offset) is { } t && t.Is(keyword);

    public bool IsPunct(string text, int offset = 0) => Peek(offset) is { } t && t.IsPunct(text);

    public bool IsIdentifier(int offset = 0) => Peek(offset) is { IsIdentifier: true };

    public bool Accept(string keyword)
    {
        if (!IsKeyword(keyword)) return false;
        Position++;
        return true;
    }

    public bool AcceptAny(params string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            if (Accept(keyword)) return true;
        }
        return false;
    }

    /// <summary>Accepts a keyword sequence such as <c>IF NOT EXISTS</c>; consumes nothing when it does not match completely.</summary>
    public bool AcceptSequence(params string[] keywords)
    {
        for (var i = 0; i < keywords.Length; i++)
        {
            if (!IsKeyword(keywords[i], i)) return false;
        }
        Position += keywords.Length;
        return true;
    }

    public bool AcceptPunct(string text)
    {
        if (!IsPunct(text)) return false;
        Position++;
        return true;
    }

    /// <summary>Parses <c>identifier ('.' identifier)*</c>; returns null (consuming nothing) when no identifier follows.</summary>
    public SqlObjectName? ParseName()
    {
        if (!IsIdentifier()) return null;
        var parts = new List<string> { Next()!.Value.Value };
        while (IsPunct(".") && IsIdentifier(1))
        {
            Position++;
            parts.Add(Next()!.Value.Value);
        }
        return SqlObjectName.Create(parts);
    }

    /// <summary>Reads an identifier value or returns null.</summary>
    public string? ParseIdentifier() => IsIdentifier() ? Next()!.Value.Value : null;

    /// <summary>
    /// When positioned on <c>(</c>, consumes through the matching <c>)</c> and returns the inner tokens; otherwise returns an
    /// empty list and consumes nothing.
    /// </summary>
    public List<SqlToken> ReadGroup()
    {
        var inner = new List<SqlToken>();
        if (!IsPunct("(")) return inner;
        Position++;
        var depth = 1;
        while (!AtEnd)
        {
            var token = Next()!.Value;
            if (token.IsPunct("(")) depth++;
            else if (token.IsPunct(")"))
            {
                depth--;
                if (depth == 0) return inner;
            }
            inner.Add(token);
        }
        return inner;
    }

    /// <summary>Like <see cref="ReadGroup"/> but includes the enclosing parentheses.</summary>
    public List<SqlToken> ReadGroupWithParentheses()
    {
        if (!IsPunct("(")) return [];
        var open = Current!.Value;
        var start = Position;
        var inner = ReadGroup();
        var result = new List<SqlToken>(inner.Count + 2) { open };
        result.AddRange(inner);
        var last = Tokens[Math.Min(Position, Tokens.Count) - 1];
        if (Position > start && last.IsPunct(")")) result.Add(last);
        return result;
    }

    public void SkipGroup() => ReadGroup();

    /// <summary>All tokens from the current position to the end.</summary>
    public List<SqlToken> Rest()
    {
        var rest = new List<SqlToken>();
        while (!AtEnd) rest.Add(Next()!.Value);
        return rest;
    }

    /// <summary>Splits tokens on a punctuation separator at parenthesis depth 0.</summary>
    public static List<List<SqlToken>> SplitTopLevel(IReadOnlyList<SqlToken> tokens, string separator = ",")
    {
        var parts = new List<List<SqlToken>>();
        var current = new List<SqlToken>();
        var depth = 0;
        foreach (var token in tokens)
        {
            if (token.IsPunct("(")) depth++;
            else if (token.IsPunct(")")) depth = Math.Max(0, depth - 1);
            else if (depth == 0 && token.IsPunct(separator))
            {
                parts.Add(current);
                current = [];
                continue;
            }
            current.Add(token);
        }
        if (current.Count > 0) parts.Add(current);
        return parts.Where(p => p.Count > 0).ToList();
    }
}
