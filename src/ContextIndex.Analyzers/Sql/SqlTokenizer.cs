// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;

namespace ContextIndex.Analyzers.Sql;

internal enum SqlTokenKind
{
    /// <summary>Unquoted identifier or keyword (also T-SQL <c>#temp</c> names).</summary>
    Word,
    /// <summary><c>"x"</c>, <c>[x]</c> or <c>`x`</c>; <see cref="SqlToken.Value"/> holds the unquoted name.</summary>
    QuotedIdentifier,
    /// <summary><c>'text'</c>, <c>N'text'</c>, <c>E'te\'xt'</c>; <see cref="SqlToken.Value"/> holds the unescaped content.</summary>
    String,
    /// <summary><c>$$ body $$</c> or <c>$tag$ body $tag$</c>; <see cref="SqlToken.ContentStart"/> marks the body.</summary>
    DollarString,
    Number,
    /// <summary><c>@name</c>, <c>@@name</c>, <c>$1</c>, <c>:name</c>.</summary>
    Variable,
    Operator,
    /// <summary><c>( ) , ; . [ ]</c></summary>
    Punctuation,
    /// <summary>Statement/batch separator that is not a token of the statement: T-SQL <c>GO</c>, MySQL <c>DELIMITER</c> directives and custom delimiters.</summary>
    Separator,
}

/// <summary>A lexical SQL token with 1-based line provenance and offsets into the tokenized text.</summary>
internal readonly record struct SqlToken(SqlTokenKind Kind, string Text, string Value, int Line, int EndLine, int Start, int End,
    int ContentStart = -1, int ContentEnd = -1)
{
    public bool IsIdentifier => Kind is SqlTokenKind.Word or SqlTokenKind.QuotedIdentifier;

    public bool Is(string keyword) => Kind == SqlTokenKind.Word && Text.Equals(keyword, StringComparison.OrdinalIgnoreCase);

    public bool IsPunct(string text) => Kind == SqlTokenKind.Punctuation && Text == text;

    public bool IsOperator(string text) => Kind == SqlTokenKind.Operator && Text == text;

    public override string ToString() => Text;
}

/// <summary>
/// Dialect-tolerant SQL tokenizer: identifiers, quoted identifiers (<c>"x"</c>, <c>[x]</c>, <c>`x`</c>), strings
/// (<c>'it''s'</c>, <c>E'..'</c>, <c>N'..'</c>), dollar-quoted bodies, nested block comments, numbers, operators,
/// T-SQL <c>GO</c> lines and MySQL <c>DELIMITER</c> directives. Comments are skipped. Never throws on malformed input.
/// </summary>
internal static class SqlTokenizer
{
    private static readonly string[] MultiCharOperators =
        ["->>", "<=>", "<>", "!=", "<=", ">=", "||", "->", "=>", "::", ":=", "<<", ">>", "@>", "<@", "&&", "+=", "-=", "*=", "/="];

    public static List<SqlToken> Tokenize(string text) => Tokenize(text, 0, text.Length, 1);

    public static List<SqlToken> Tokenize(string text, int start, int end, int startLine)
    {
        var tokens = new List<SqlToken>();
        var pos = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, pos, text.Length);
        var line = startLine;
        var lineHasContent = false;
        var delimiter = ";";

        while (pos < end)
        {
            var c = text[pos];
            if (c == '\n') { line++; pos++; lineHasContent = false; continue; }
            if (char.IsWhiteSpace(c)) { pos++; continue; }

            if (!lineHasContent && TryDirective(text, pos, end, out var directiveEnd, out var newDelimiter))
            {
                tokens.Add(new SqlToken(SqlTokenKind.Separator, text[pos..directiveEnd].Trim(), "", line, line, pos, directiveEnd));
                if (newDelimiter is not null) delimiter = newDelimiter;
                pos = directiveEnd;
                lineHasContent = true;
                continue;
            }
            lineHasContent = true;

            if (delimiter != ";" && string.CompareOrdinal(text, pos, delimiter, 0, delimiter.Length) == 0 && pos + delimiter.Length <= end)
            {
                tokens.Add(new SqlToken(SqlTokenKind.Separator, delimiter, "", line, line, pos, pos + delimiter.Length));
                pos += delimiter.Length;
                continue;
            }

            var tokenStart = pos;
            var tokenLine = line;

            // Comments.
            if (c == '-' && Peek(text, pos + 1, end) == '-')
            {
                while (pos < end && text[pos] != '\n') pos++;
                continue;
            }
            if (c == '/' && Peek(text, pos + 1, end) == '*')
            {
                var depth = 0;
                while (pos < end)
                {
                    if (text[pos] == '/' && Peek(text, pos + 1, end) == '*') { depth++; pos += 2; continue; }
                    if (text[pos] == '*' && Peek(text, pos + 1, end) == '/') { depth--; pos += 2; if (depth == 0) break; continue; }
                    if (text[pos] == '\n') line++;
                    pos++;
                }
                continue;
            }

            if (c == '\'')
            {
                pos = ReadQuoted(text, pos, end, '\'', backslashEscapes: false, ref line, out var value);
                tokens.Add(new SqlToken(SqlTokenKind.String, text[tokenStart..pos], value, tokenLine, line, tokenStart, pos, tokenStart + 1, Math.Max(tokenStart + 1, pos - 1)));
                continue;
            }
            if (c == '"' || c == '`')
            {
                pos = ReadQuoted(text, pos, end, c, backslashEscapes: false, ref line, out var value);
                tokens.Add(new SqlToken(SqlTokenKind.QuotedIdentifier, text[tokenStart..pos], value, tokenLine, line, tokenStart, pos));
                continue;
            }
            if (c == '[')
            {
                if (IsArraySuffix(text, pos, end, tokens))
                {
                    tokens.Add(new SqlToken(SqlTokenKind.Punctuation, "[", "[", line, line, pos, pos + 1));
                    pos++;
                    continue;
                }
                pos = ReadQuoted(text, pos, end, ']', backslashEscapes: false, ref line, out var value);
                tokens.Add(new SqlToken(SqlTokenKind.QuotedIdentifier, text[tokenStart..pos], value, tokenLine, line, tokenStart, pos));
                continue;
            }
            if (c == '$')
            {
                if (TryDollarQuote(text, pos, end, out var tagLength, out var closeStart, out var closeEnd))
                {
                    var body = text[(pos + tagLength)..closeStart];
                    line += CountNewLines(text, pos, closeEnd);
                    tokens.Add(new SqlToken(SqlTokenKind.DollarString, text[pos..closeEnd], body, tokenLine, line, pos, closeEnd, pos + tagLength, closeStart));
                    pos = closeEnd;
                    continue;
                }
                if (pos + 1 < end && char.IsDigit(text[pos + 1]))
                {
                    pos++;
                    while (pos < end && char.IsDigit(text[pos])) pos++;
                    tokens.Add(new SqlToken(SqlTokenKind.Variable, text[tokenStart..pos], text[tokenStart..pos], line, line, tokenStart, pos));
                    continue;
                }
            }
            if (c == '@' && pos + 1 < end && (IsIdentifierChar(text[pos + 1]) || text[pos + 1] == '@'))
            {
                pos++;
                if (text[pos] == '@') pos++;
                while (pos < end && IsIdentifierChar(text[pos])) pos++;
                tokens.Add(new SqlToken(SqlTokenKind.Variable, text[tokenStart..pos], text[tokenStart..pos], line, line, tokenStart, pos));
                continue;
            }
            if (c == ':' && pos + 1 < end && IsIdentifierStart(text[pos + 1]) && (pos == start || text[pos - 1] != ':'))
            {
                pos++;
                while (pos < end && IsIdentifierChar(text[pos])) pos++;
                tokens.Add(new SqlToken(SqlTokenKind.Variable, text[tokenStart..pos], text[tokenStart..pos], line, line, tokenStart, pos));
                continue;
            }
            if (char.IsDigit(c) || (c == '.' && pos + 1 < end && char.IsDigit(text[pos + 1]) && !PreviousIsIdentifier(tokens, pos)))
            {
                pos = ReadNumber(text, pos, end);
                tokens.Add(new SqlToken(SqlTokenKind.Number, text[tokenStart..pos], text[tokenStart..pos], line, line, tokenStart, pos));
                continue;
            }
            if (IsIdentifierStart(c))
            {
                while (pos < end && IsIdentifierChar(text[pos])) pos++;
                var word = text[tokenStart..pos];
                // Prefixed string literals: N'..', E'..', X'..', B'..'.
                if (pos < end && text[pos] == '\'' && word.Length == 1 && "NnEeXxBb".Contains(word[0], StringComparison.Ordinal))
                {
                    pos = ReadQuoted(text, pos, end, '\'', backslashEscapes: word is "E" or "e", ref line, out var value);
                    tokens.Add(new SqlToken(SqlTokenKind.String, text[tokenStart..pos], value, tokenLine, line, tokenStart, pos, tokenStart + 2, Math.Max(tokenStart + 2, pos - 1)));
                    continue;
                }
                tokens.Add(new SqlToken(SqlTokenKind.Word, word, word, line, line, tokenStart, pos));
                continue;
            }
            if (c is '(' or ')' or ',' or ';' or '.' or ']')
            {
                pos++;
                tokens.Add(new SqlToken(SqlTokenKind.Punctuation, c.ToString(), c.ToString(), line, line, tokenStart, pos));
                continue;
            }

            var op = MultiCharOperators.FirstOrDefault(o => pos + o.Length <= end && string.CompareOrdinal(text, pos, o, 0, o.Length) == 0);
            var length = op?.Length ?? 1;
            pos += length;
            var opText = text[tokenStart..pos];
            tokens.Add(new SqlToken(SqlTokenKind.Operator, opText, opText, line, line, tokenStart, pos));
        }
        return tokens;
    }

    public static bool IsIdentifierStart(char c) => char.IsLetter(c) || c is '_' or '#';

    public static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '$' or '#';

    private static char Peek(string text, int index, int end) => index < end ? text[index] : '\0';

    private static bool PreviousIsIdentifier(List<SqlToken> tokens, int pos) =>
        tokens.Count > 0 && tokens[^1].End == pos && tokens[^1].Kind is SqlTokenKind.Word or SqlTokenKind.QuotedIdentifier;

    private static int ReadNumber(string text, int pos, int end)
    {
        if (text[pos] == '0' && pos + 1 < end && text[pos + 1] is 'x' or 'X')
        {
            pos += 2;
            while (pos < end && Uri.IsHexDigit(text[pos])) pos++;
            return pos;
        }
        while (pos < end && char.IsDigit(text[pos])) pos++;
        if (pos < end && text[pos] == '.' && !(pos + 1 < end && text[pos + 1] == '.'))
        {
            pos++;
            while (pos < end && char.IsDigit(text[pos])) pos++;
        }
        if (pos < end && text[pos] is 'e' or 'E')
        {
            var p = pos + 1;
            if (p < end && text[p] is '+' or '-') p++;
            if (p < end && char.IsDigit(text[p]))
            {
                pos = p;
                while (pos < end && char.IsDigit(text[pos])) pos++;
            }
        }
        return pos;
    }

    /// <summary>Reads a quoted run starting at <paramref name="pos"/> (the opening quote). Doubled closing quotes escape.</summary>
    private static int ReadQuoted(string text, int pos, int end, char close, bool backslashEscapes, ref int line, out string value)
    {
        var sb = new StringBuilder();
        pos++;
        while (pos < end)
        {
            var c = text[pos];
            if (backslashEscapes && c == '\\' && pos + 1 < end)
            {
                sb.Append(text[pos + 1]);
                if (text[pos + 1] == '\n') line++;
                pos += 2;
                continue;
            }
            if (c == close)
            {
                if (pos + 1 < end && text[pos + 1] == close) { sb.Append(close); pos += 2; continue; }
                value = sb.ToString();
                return pos + 1;
            }
            if (c == '\n') line++;
            sb.Append(c);
            pos++;
        }
        value = sb.ToString();
        return end;
    }

    private static bool IsArraySuffix(string text, int pos, int end, List<SqlToken> tokens)
    {
        if (tokens.Count == 0) return false;
        var prev = tokens[^1];
        if (prev.End != pos) return false;
        if (prev.Kind is not (SqlTokenKind.Word or SqlTokenKind.QuotedIdentifier) && !prev.IsPunct(")") && !prev.IsPunct("]")) return false;
        var p = pos + 1;
        while (p < end && char.IsDigit(text[p])) p++;
        return p < end && text[p] == ']';
    }

    private static bool TryDollarQuote(string text, int pos, int end, out int tagLength, out int closeStart, out int closeEnd)
    {
        tagLength = closeStart = closeEnd = 0;
        var p = pos + 1;
        if (p < end && text[p] != '$')
        {
            if (!(char.IsLetter(text[p]) || text[p] == '_')) return false;
            while (p < end && (char.IsLetterOrDigit(text[p]) || text[p] == '_')) p++;
            if (p >= end || text[p] != '$') return false;
        }
        if (p >= end) return false;
        tagLength = p - pos + 1;
        var tag = text.Substring(pos, tagLength);
        var close = text.IndexOf(tag, pos + tagLength, end - (pos + tagLength), StringComparison.Ordinal);
        if (close < 0) { closeStart = end; closeEnd = end; return true; }
        closeStart = close;
        closeEnd = close + tagLength;
        return true;
    }

    private static int CountNewLines(string text, int start, int end)
    {
        var count = 0;
        for (var i = start; i < end; i++) if (text[i] == '\n') count++;
        return count;
    }

    /// <summary>Recognizes line-initial <c>GO [n]</c> and <c>DELIMITER x</c> directives.</summary>
    private static bool TryDirective(string text, int pos, int end, out int directiveEnd, out string? newDelimiter)
    {
        directiveEnd = pos;
        newDelimiter = null;
        var lineEnd = text.IndexOf('\n', pos, end - pos);
        if (lineEnd < 0) lineEnd = end;
        var lineText = text[pos..lineEnd].TrimEnd('\r', ' ', '\t');

        if (lineText.StartsWith("GO", StringComparison.OrdinalIgnoreCase) && (lineText.Length == 2 || !IsIdentifierChar(lineText[2])))
        {
            var rest = lineText[2..].Trim();
            var comment = rest.IndexOf("--", StringComparison.Ordinal);
            if (comment >= 0) rest = rest[..comment].Trim();
            if (rest.Length == 0 || rest.All(char.IsDigit))
            {
                directiveEnd = lineEnd;
                return true;
            }
            return false;
        }

        if (lineText.StartsWith("DELIMITER", StringComparison.OrdinalIgnoreCase) && lineText.Length > 10 && lineText[9] is ' ' or '\t')
        {
            var value = lineText[10..].Trim();
            if (value.Length == 0 || value.Contains(' ', StringComparison.Ordinal)) return false;
            newDelimiter = value;
            directiveEnd = lineEnd;
            return true;
        }
        return false;
    }
}
