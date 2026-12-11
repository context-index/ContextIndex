// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Mermaid;

/// <summary>Character cursor over one Mermaid statement, used by the hand-written diagram parsers.</summary>
internal sealed class MermaidScanner(string text)
{
    public string Text { get; } = text;

    public int Position { get; set; }

    public bool AtEnd => Position >= Text.Length;

    /// <summary>The unread remainder of the statement.</summary>
    public string Rest => Position >= Text.Length ? "" : Text[Position..];

    public char Peek(int offset = 0)
    {
        var index = Position + offset;
        return index >= 0 && index < Text.Length ? Text[index] : '\0';
    }

    public void Advance(int count = 1) => Position = Math.Min(Text.Length, Position + count);

    public void SkipWhitespace()
    {
        while (Position < Text.Length && char.IsWhiteSpace(Text[Position])) Position++;
    }

    public bool StartsWith(string value) =>
        Position <= Text.Length && Text.AsSpan(Position).StartsWith(value, StringComparison.Ordinal);

    public bool StartsWithIgnoreCase(string value) =>
        Position <= Text.Length && Text.AsSpan(Position).StartsWith(value, StringComparison.OrdinalIgnoreCase);

    public bool TryConsume(string value)
    {
        if (!StartsWith(value)) return false;
        Position += value.Length;
        return true;
    }

    public string ReadWhile(Func<char, bool> predicate)
    {
        var start = Position;
        while (Position < Text.Length && predicate(Text[Position])) Position++;
        return Text[start..Position];
    }

    /// <summary>Number of consecutive <paramref name="c"/> characters at the cursor.</summary>
    public int CountRun(char c)
    {
        var n = 0;
        while (Peek(n) == c) n++;
        return n;
    }

    /// <summary>
    /// Reads a double-quoted string starting at the current <c>"</c> (Mermaid strings have no escapes).
    /// Returns null and leaves the cursor unchanged when the string is unterminated.
    /// </summary>
    public string? ReadQuoted()
    {
        if (Peek() != '"') return null;
        var end = Text.IndexOf('"', Position + 1);
        if (end < 0) return null;
        var value = Text[(Position + 1)..end];
        Position = end + 1;
        return value;
    }

    /// <summary>Reads up to the next <paramref name="terminator"/> (exclusive) and consumes it; null when absent.</summary>
    public string? ReadUntil(char terminator)
    {
        var end = Text.IndexOf(terminator, Position);
        if (end < 0) return null;
        var value = Text[Position..end];
        Position = end + 1;
        return value;
    }
}
