// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics.CodeAnalysis;

namespace ContextIndex.Core.Diagnostics;

/// <summary>Text from outside (a route value, a setting, a file or plugin name, a server's message) as it may be written to a log.</summary>
public static class LogText
{
    /// <summary><paramref name="value"/> on one line: every line break becomes a space, so a crafted value cannot add a forged log line.</summary>
    [return: NotNullIfNotNull(nameof(value))]
    public static string? OneLine(string? value) =>
        value?.Replace('\r', ' ').Replace('\n', ' ').Replace('\u0085', ' ').Replace('\u2028', ' ').Replace('\u2029', ' ');

    /// <summary>
    /// <paramref name="value"/> copied character by character from the table of printable characters: control characters, line breaks and
    /// characters that change the reading direction become spaces, every other character (any language) stays. For the copy of audit entries
    /// in the server's log, whose actor and target can be any text.
    /// </summary>
    [return: NotNullIfNotNull(nameof(value))]
    public static string? Printable(string? value)
    {
        if (value is null) return null;
        var text = new char[value.Length];
        for (var i = 0; i < text.Length; i++) text[i] = PrintableCharacters[value[i]];
        return new string(text);
    }

    private static readonly char[] PrintableCharacters = CreatePrintableCharacters();

    private static char[] CreatePrintableCharacters()
    {
        var table = new char[char.MaxValue + 1];
        for (var code = 0; code < table.Length; code++)
        {
            var character = (char)code;
            table[code] = char.IsControl(character) || character is '\u2028' or '\u2029' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') ? ' ' : character;
        }
        return table;
    }
}
