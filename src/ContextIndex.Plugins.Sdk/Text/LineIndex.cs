// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Text;

/// <summary>Maps character offsets to 1-based line numbers.</summary>
public sealed class LineIndex
{
    private readonly int[] lineStarts;

    public LineIndex(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') starts.Add(i + 1);
        }
        lineStarts = [.. starts];
        Length = text.Length;
    }

    public int Length { get; }
    public int LineCount => lineStarts.Length;

    /// <summary>1-based line number of a 0-based character offset.</summary>
    public int LineOf(int offset)
    {
        if (offset <= 0) return 1;
        var idx = Array.BinarySearch(lineStarts, offset);
        return idx >= 0 ? idx + 1 : ~idx;
    }

    /// <summary>0-based offset of the start of a 1-based line.</summary>
    public int StartOf(int line) => lineStarts[Math.Clamp(line - 1, 0, lineStarts.Length - 1)];
}

public static class TextUtilities
{
    /// <summary>Splits text into lines without the line terminators (handles \r\n and \n).</summary>
    public static string[] SplitLines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    public static int CountLines(string text)
    {
        if (text.Length == 0) return 0;
        var count = 1;
        foreach (var c in text) if (c == '\n') count++;
        return count;
    }

    /// <summary>Splits PascalCase/camelCase/snake_case identifiers into lowercase words ("CustomerId" → "customer id").</summary>
    public static string SplitIdentifier(string identifier)
    {
        var sb = new System.Text.StringBuilder(identifier.Length + 8);
        for (var i = 0; i < identifier.Length; i++)
        {
            var c = identifier[i];
            if (c is '_' or '-' or '.') { sb.Append(' '); continue; }
            if (i > 0 && char.IsUpper(c) && (char.IsLower(identifier[i - 1]) || (i + 1 < identifier.Length && char.IsLower(identifier[i + 1]) && char.IsUpper(identifier[i - 1]))))
                sb.Append(' ');
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString().Trim();
    }
}
