// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Code;

/// <summary>Lexical conventions of a language: comments, string literals and their special forms.</summary>
internal sealed class SyntaxSpec
{
    public string[] LineComments { get; init; } = [];
    /// <summary>'#' starts a comment only at the start of a line or after whitespace (shell: <c>$#</c>, <c>${#x}</c>).</summary>
    public bool HashCommentNeedsSpace { get; init; }
    /// <summary>'#[' is an attribute, not a comment (PHP 8).</summary>
    public bool HashBracketIsAttribute { get; init; }
    public (string Open, string Close)[] BlockComments { get; init; } = [];
    /// <summary>Block comments that only open and close at the start of a line (Ruby <c>=begin</c>/<c>=end</c>).</summary>
    public bool BlockCommentsAtLineStart { get; init; }
    public bool NestedBlockComments { get; init; }
    /// <summary>Multi-line string forms without escapes (<c>"""</c>, Lua <c>[[ ]]</c>, PowerShell here-strings, raw strings).</summary>
    public (string Open, string Close)[] StringBlocks { get; init; } = [];
    /// <summary>Single-line string quotes (end at the closing quote or the end of the line).</summary>
    public char[] Quotes { get; init; } = ['"', '\''];
    /// <summary>Quotes whose strings may span lines (JavaScript template literals, Go raw strings).</summary>
    public char[] MultilineQuotes { get; init; } = [];
    /// <summary>Quotes without escape sequences (shell and PowerShell single quotes).</summary>
    public char[] RawQuotes { get; init; } = [];
    /// <summary>'\'' starts a character literal only when it closes within a few characters (Rust lifetimes, C chars).</summary>
    public bool CharLiterals { get; init; }
    /// <summary>JavaScript regular expression literals.</summary>
    public bool RegexLiterals { get; init; }
    /// <summary>Heredocs (<c>&lt;&lt;EOF</c>, <c>&lt;&lt;~EOS</c>, <c>&lt;&lt;&lt;EOT</c>).</summary>
    public bool Heredocs { get; init; }
    public char Escape { get; init; } = '\\';
}

/// <summary>
/// Result of scanning a source file: the original lines plus two masked versions of the same length in which comments
/// (<see cref="NoComments"/>) or comments and string contents (<see cref="Code"/>) are replaced with spaces. Declaration
/// patterns run on <see cref="Code"/> so that they never match inside strings or comments; import patterns run on
/// <see cref="NoComments"/> because module names are string literals in many languages.
/// </summary>
internal sealed class ScannedSource
{
    public required string[] Lines { get; init; }
    public required string[] Code { get; init; }
    public required string[] NoComments { get; init; }
    /// <summary>Per line (0-based): the line starts inside a multi-line string or comment.</summary>
    public required bool[] StartsInLiteral { get; init; }

    public int LineCount => Lines.Length;

    /// <summary>True when the 1-based line has no code (blank, comment-only or inside a literal).</summary>
    public bool IsCodeBlank(int line) => string.IsNullOrWhiteSpace(Code[line - 1]);

    /// <summary>True when the 1-based line is blank in the original text.</summary>
    public bool IsBlank(int line) => string.IsNullOrWhiteSpace(Lines[line - 1]);
}

/// <summary>Single-pass, allocation-light lexer that masks comments and string literals. Never throws for any input.</summary>
internal static class CodeScanner
{
    public static ScannedSource Scan(string content, SyntaxSpec spec)
    {
        var text = content.Replace("\r\n", "\n", StringComparison.Ordinal);
        var code = text.ToCharArray();
        var noComments = text.ToCharArray();
        var lineCount = 1;
        foreach (var c in text) if (c == '\n') lineCount++;
        var startsInLiteral = new bool[lineCount];
        var lineIndex = 0;
        var lineStart = 0;
        var pendingHeredocs = new List<(string Terminator, bool Indented)>();
        var i = 0;
        var n = text.Length;

        while (i < n)
        {
            var c = text[i];
            if (c == '\n')
            {
                NewLine(ref i);
                if (pendingHeredocs.Count > 0) SkipHeredocs();
                continue;
            }

            if (spec.Heredocs && c == '<' && TryHeredoc(i, out var terminator, out var indented, out var length))
            {
                pendingHeredocs.Add((terminator, indented));
                i += length;
                continue;
            }

            if (TryBlockComment(i, out var close))
            {
                SkipUntil(i + close.Open.Length, close.Close, mask: MaskBoth, nested: spec.NestedBlockComments ? close.Open : null,
                    atLineStart: spec.BlockCommentsAtLineStart, from: i);
                continue;
            }

            if (IsLineCommentAt(i))
            {
                var end = text.IndexOf('\n', i);
                if (end < 0) end = n;
                Mask(i, end, both: true);
                i = end;
                continue;
            }

            if (TryStringBlock(i, out var block))
            {
                var contentStart = i + block.Open.Length;
                SkipUntil(contentStart, block.Close, mask: MaskCode, nested: null, atLineStart: false, from: contentStart);
                continue;
            }

            if (Array.IndexOf(spec.MultilineQuotes, c) >= 0)
            {
                i = SkipQuoted(i, c, multiline: true);
                continue;
            }

            if (Array.IndexOf(spec.Quotes, c) >= 0)
            {
                if (c == '\'' && spec.CharLiterals)
                {
                    var charEnd = CharLiteralEnd(i);
                    if (charEnd < 0) { i++; continue; } // a Rust lifetime or a stray quote
                    Mask(i + 1, charEnd, both: false);
                    i = charEnd + 1;
                    continue;
                }
                i = SkipQuoted(i, c, multiline: false);
                continue;
            }

            if (spec.RegexLiterals && c == '/' && RegexLiteralEnd(i) is var regexEnd and > 0)
            {
                Mask(i + 1, regexEnd, both: false);
                i = regexEnd + 1;
                continue;
            }
            i++;
        }

        var lines = text.Split('\n');
        return new ScannedSource
        {
            Lines = lines,
            Code = new string(code).Split('\n'),
            NoComments = new string(noComments).Split('\n'),
            StartsInLiteral = startsInLiteral,
        };

        void NewLine(ref int position)
        {
            position++;
            lineIndex++;
            lineStart = position;
        }

        void MarkLiteralLine()
        {
            if (lineIndex < startsInLiteral.Length) startsInLiteral[lineIndex] = true;
        }

        void Mask(int from, int to, bool both)
        {
            for (var k = from; k < to && k < n; k++)
            {
                if (text[k] is '\n') continue;
                code[k] = ' ';
                if (both) noComments[k] = ' ';
            }
        }

        // Masks from `start` until `terminator` (inclusive of its characters for comments, exclusive of nothing else).
        void SkipUntil(int start, string terminator, bool mask, string? nested, bool atLineStart, int from)
        {
            var depth = 1;
            var k = start;
            while (k < n)
            {
                if (text[k] == '\n')
                {
                    k++;
                    lineIndex++;
                    lineStart = k;
                    MarkLiteralLine();
                    continue;
                }
                if (nested is not null && string.CompareOrdinal(text, k, nested, 0, nested.Length) == 0)
                {
                    depth++;
                    k += nested.Length;
                    continue;
                }
                if (string.CompareOrdinal(text, k, terminator, 0, terminator.Length) == 0 && (!atLineStart || OnlySpaceBefore(k)))
                {
                    depth--;
                    k += terminator.Length;
                    if (depth == 0) break;
                    continue;
                }
                k++;
            }
            if (mask == MaskBoth) Mask(from, k, both: true);
            else Mask(from, Math.Max(from, k - terminator.Length), both: false);
            i = Math.Min(k, n);
        }

        bool OnlySpaceBefore(int position)
        {
            for (var k = position - 1; k >= 0 && text[k] != '\n'; k--)
            {
                if (text[k] is not (' ' or '\t')) return false;
            }
            return true;
        }

        int SkipQuoted(int start, char quote, bool multiline)
        {
            var k = start + 1;
            var escapes = Array.IndexOf(spec.RawQuotes, quote) < 0;
            while (k < n)
            {
                var ch = text[k];
                if (escapes && ch == spec.Escape && k + 1 < n && text[k + 1] != '\n') { k += 2; continue; }
                if (ch == quote) break;
                if (ch == '\n')
                {
                    if (!multiline) break; // unterminated: recover at the end of the line
                    lineIndex++;
                    lineStart = k + 1;
                    MarkLiteralLine();
                }
                k++;
            }
            Mask(start + 1, Math.Min(k, n), both: false);
            return k < n && text[k] == quote ? k + 1 : k;
        }

        int CharLiteralEnd(int start)
        {
            // 'x', '\n', '\u{1F600}', '\'' — but not 'a in <'a> (Rust lifetime).
            if (start + 2 < n && text[start + 1] != '\\' && text[start + 1] != '\n' && text[start + 2] == '\'') return start + 2;
            if (start + 2 < n && char.IsSurrogate(text[start + 1]) && start + 3 < n && text[start + 3] == '\'') return start + 3;
            if (start + 1 < n && text[start + 1] == '\\')
            {
                for (var k = start + 3; k < n && k <= start + 12 && text[k] != '\n'; k++)
                {
                    if (text[k] == '\'') return k;
                }
            }
            return -1;
        }

        int RegexLiteralEnd(int start)
        {
            if (start + 1 >= n || text[start + 1] is '/' or '*' or '\n' or ' ') return -1;
            // A regex can follow an operator, an opening bracket, a keyword or the start of a line; otherwise '/' divides.
            var k = start - 1;
            while (k >= 0 && text[k] is ' ' or '\t') k--;
            if (k >= 0 && text[k] != '\n')
            {
                var p = text[k];
                if (char.IsLetterOrDigit(p) || p is '_' or '$' or ')' or ']' or '}' or '"' or '\'' or '`')
                {
                    if (!char.IsLetter(p)) return -1;
                    var wordEnd = k + 1;
                    while (k >= 0 && (char.IsLetterOrDigit(text[k]) || text[k] == '_')) k--;
                    var word = text[(k + 1)..wordEnd];
                    if (word is not ("return" or "typeof" or "case" or "in" or "of" or "delete" or "void" or "throw" or "new" or "yield" or "await")) return -1;
                }
            }
            var inClass = false;
            for (var j = start + 1; j < n; j++)
            {
                var ch = text[j];
                if (ch == '\n') return -1;
                if (ch == '\\') { j++; continue; }
                if (ch == '[') inClass = true;
                else if (ch == ']') inClass = false;
                else if (ch == '/' && !inClass) return j;
            }
            return -1;
        }

        bool IsLineCommentAt(int position)
        {
            foreach (var token in spec.LineComments)
            {
                if (string.CompareOrdinal(text, position, token, 0, token.Length) != 0) continue;
                if (token == "#")
                {
                    if (spec.HashBracketIsAttribute && position + 1 < n && text[position + 1] == '[') return false;
                    if (spec.HashCommentNeedsSpace && position > lineStart && text[position - 1] is not (' ' or '\t' or ';' or '|' or '&' or '(')) return false;
                    if (position == 0 && position + 1 < n && text[position + 1] == '!') return true; // shebang
                }
                return true;
            }
            return false;
        }

        bool TryBlockComment(int position, out (string Open, string Close) found)
        {
            foreach (var pair in spec.BlockComments)
            {
                if (string.CompareOrdinal(text, position, pair.Open, 0, pair.Open.Length) != 0) continue;
                if (spec.BlockCommentsAtLineStart && position != lineStart) continue;
                found = pair;
                return true;
            }
            found = default;
            return false;
        }

        bool TryStringBlock(int position, out (string Open, string Close) found)
        {
            foreach (var pair in spec.StringBlocks)
            {
                if (string.CompareOrdinal(text, position, pair.Open, 0, pair.Open.Length) != 0) continue;
                found = pair;
                return true;
            }
            found = default;
            return false;
        }

        bool TryHeredoc(int position, out string terminatorWord, out bool indentedTerminator, out int consumed)
        {
            terminatorWord = "";
            indentedTerminator = false;
            consumed = 0;
            var k = position;
            if (k + 2 >= n || text[k + 1] != '<') return false;
            k += 2;
            if (k < n && text[k] == '<') k++; // PHP <<<
            if (k < n && text[k] is '-' or '~') { indentedTerminator = true; k++; }
            while (k < n && text[k] == ' ') k++;
            var quoted = k < n && text[k] is '"' or '\'';
            if (quoted) k++;
            var start = k;
            while (k < n && (char.IsLetterOrDigit(text[k]) || text[k] == '_')) k++;
            if (k == start || !char.IsUpper(text[start]) && !quoted) return false; // `a << b` and `1 << 2` are shifts
            terminatorWord = text[start..k];
            if (quoted && k < n && text[k] is '"' or '\'') k++;
            consumed = k - position;
            // `list << CONSTANT` is an append, not a heredoc: accept only when a later line is the terminator.
            return HasTerminatorLine(k, terminatorWord);
        }

        bool HasTerminatorLine(int from, string word)
        {
            var k = text.IndexOf('\n', from);
            for (var lines = 0; k >= 0 && k < n && lines < 2000; lines++)
            {
                var end = text.IndexOf('\n', k + 1);
                if (end < 0) end = n;
                if (text.AsSpan(k + 1, end - k - 1).Trim().TrimEnd(";),").SequenceEqual(word)) return true;
                k = end == n ? -1 : end;
            }
            return false;
        }

        void SkipHeredocs()
        {
            // `i` is at the start of the line after the heredoc operator(s).
            foreach (var (terminator, _) in pendingHeredocs)
            {
                while (i < n)
                {
                    var end = text.IndexOf('\n', i);
                    if (end < 0) end = n;
                    var line = text[i..end].Trim().TrimEnd(';', ')', ',');
                    MarkLiteralLine();
                    if (line == terminator)
                    {
                        i = end;
                        break;
                    }
                    Mask(i, end, both: false);
                    i = end;
                    if (i < n) NewLine(ref i);
                }
            }
            pendingHeredocs.Clear();
        }
    }

    private const bool MaskBoth = true;
    private const bool MaskCode = false;
}
