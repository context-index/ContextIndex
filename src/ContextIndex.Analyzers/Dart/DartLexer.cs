// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;

namespace ContextIndex.Analyzers.Dart;

/// <summary>
/// Single-pass Dart lexer with exact line tracking. Handles all string forms (single/double, triple-quoted, raw),
/// <c>$name</c> and <c>${ expr }</c> interpolation with arbitrarily nested braces and strings, nesting block comments,
/// doc comments and the Dart operator set. Never throws; malformed input produces <see cref="DartSyntaxDiagnostic"/>s.
/// </summary>
public sealed class DartLexer
{
    private const int MaxInterpolationDepth = 48;

    private static readonly string[] FourCharOperators = ["...?"];
    private static readonly string[] ThreeCharOperators = ["...", "?..", "<<=", "~/=", "??=", "&&=", "||="];
    private static readonly string[] TwoCharOperators =
        ["==", "!=", "<=", "&&", "||", "++", "--", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "=>", "?.", "??", "..", "<<", "~/"];

    private readonly string text;
    private readonly List<DartComment> comments = [];
    private readonly List<DartSyntaxDiagnostic> diagnostics = [];
    private int pos;
    private int line = 1;
    private int lineStart;
    private int interpolationDepth;
    private string? pendingDoc;
    private int pendingDocLine;
    private int pendingDocEndLine;

    private DartLexer(string text) => this.text = text;

    private enum Mode { TopLevel, SingleLineInterpolation, MultiLineInterpolation }

    /// <summary>Tokenizes Dart source. Comments are returned separately; doc comments are also attached to the following token.</summary>
    public static DartLexResult Lex(string? text)
    {
        var lexer = new DartLexer(text ?? "");
        var tokens = new List<DartToken>(Math.Max(16, lexer.text.Length / 6));
        lexer.LexInto(tokens, Mode.TopLevel);
        return new DartLexResult(tokens, lexer.comments, lexer.diagnostics, lexer.line);
    }

    private char PeekChar(int offset)
    {
        var i = pos + offset;
        return i < text.Length ? text[i] : '\0';
    }

    private void NewLine()
    {
        line++;
        lineStart = pos;
    }

    /// <summary>Lexes tokens into <paramref name="sink"/>. In interpolation modes returns true when the closing brace was consumed.</summary>
    private bool LexInto(List<DartToken> sink, Mode mode)
    {
        var depth = 0;
        while (pos < text.Length)
        {
            var c = text[pos];
            if (c == '\n')
            {
                if (mode == Mode.SingleLineInterpolation && depth == 0) return false;
                pos++;
                NewLine();
                continue;
            }
            if (c is ' ' or '\t' or '\r' or '\f' or '\v' or '﻿' || (c > 127 && char.IsWhiteSpace(c)))
            {
                pos++;
                continue;
            }
            if (c == '/' && PeekChar(1) == '/') { LexLineComment(); continue; }
            if (c == '/' && PeekChar(1) == '*') { LexBlockComment(); continue; }
            if (c == '#' && pos == 0 && PeekChar(1) == '!')
            {
                while (pos < text.Length && text[pos] != '\n') pos++;
                continue;
            }
            if (c == 'r' && PeekChar(1) is '\'' or '"') { Add(sink, LexString()); continue; }
            if (IsIdentifierStart(c)) { Add(sink, LexIdentifier()); continue; }
            if (IsDigit(c) || (c == '.' && IsDigit(PeekChar(1)))) { Add(sink, LexNumber()); continue; }
            if (c is '\'' or '"') { Add(sink, LexString()); continue; }
            if (mode != Mode.TopLevel)
            {
                if (c is '{' or '(' or '[') depth++;
                else if (c is ')' or ']') depth = Math.Max(0, depth - 1);
                else if (c == '}')
                {
                    if (depth == 0)
                    {
                        pos++;
                        return true;
                    }
                    depth--;
                }
            }
            Add(sink, LexPunctuation());
        }
        return false;
    }

    private void Add(List<DartToken> sink, DartToken token)
    {
        if (pendingDoc is not null)
        {
            token.DocComment = pendingDoc;
            token.DocCommentLine = pendingDocLine;
            pendingDoc = null;
        }
        sink.Add(token);
    }

    private DartToken MakeToken(DartTokenKind kind, int start, int startLine, int startColumn) => new()
    {
        Kind = kind,
        Text = text.Substring(start, pos - start),
        Start = start,
        End = pos,
        Line = startLine,
        EndLine = line,
        Column = startColumn,
    };

    private void LexLineComment()
    {
        var start = pos;
        var end = text.IndexOf('\n', pos);
        if (end < 0) end = text.Length;
        pos = end;
        var body = text[start..end].TrimEnd('\r');
        if (body.StartsWith("///", StringComparison.Ordinal) && !body.StartsWith("////", StringComparison.Ordinal))
        {
            var content = body[3..];
            if (content.StartsWith(' ')) content = content[1..];
            if (pendingDoc is not null && pendingDocEndLine == line - 1)
            {
                pendingDoc += "\n" + content;
            }
            else
            {
                pendingDoc = content;
                pendingDocLine = line;
            }
            pendingDocEndLine = line;
            comments.Add(new DartComment(DartCommentKind.Doc, body, line, line));
        }
        else
        {
            comments.Add(new DartComment(DartCommentKind.Line, body, line, line));
        }
    }

    private void LexBlockComment()
    {
        var start = pos;
        var startLine = line;
        pos += 2;
        var depth = 1;
        while (pos < text.Length && depth > 0)
        {
            var c = text[pos];
            if (c == '/' && PeekChar(1) == '*') { depth++; pos += 2; }
            else if (c == '*' && PeekChar(1) == '/') { depth--; pos += 2; }
            else if (c == '\n') { pos++; NewLine(); }
            else pos++;
        }
        if (depth > 0) diagnostics.Add(new DartSyntaxDiagnostic("Unterminated block comment.", startLine));
        var body = text[start..pos];
        var isDoc = body.StartsWith("/**", StringComparison.Ordinal) && !body.StartsWith("/**/", StringComparison.Ordinal);
        comments.Add(new DartComment(isDoc ? DartCommentKind.Doc : DartCommentKind.Block, body, startLine, line));
        if (isDoc)
        {
            pendingDoc = CleanBlockDoc(body);
            pendingDocLine = startLine;
            pendingDocEndLine = line;
        }
    }

    private static string CleanBlockDoc(string body)
    {
        var inner = body.Length >= 5 && body.EndsWith("*/", StringComparison.Ordinal) ? body[3..^2] : body[Math.Min(3, body.Length)..];
        var lines = inner.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var sb = new StringBuilder();
        foreach (var raw in lines)
        {
            var l = raw.Trim();
            if (l.StartsWith('*')) l = l[1..].TrimStart();
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(l);
        }
        return sb.ToString().Trim();
    }

    private DartToken LexIdentifier()
    {
        var start = pos;
        var column = pos - lineStart;
        pos++;
        while (pos < text.Length && IsIdentifierPart(text[pos])) pos++;
        return MakeToken(DartTokenKind.Identifier, start, line, column);
    }

    private DartToken LexNumber()
    {
        var start = pos;
        var column = pos - lineStart;
        if (text[pos] == '0' && PeekChar(1) is 'x' or 'X' && IsHexDigit(PeekChar(2)))
        {
            pos += 2;
            while (pos < text.Length && (IsHexDigit(text[pos]) || text[pos] == '_')) pos++;
            return MakeToken(DartTokenKind.Number, start, line, column);
        }
        while (pos < text.Length && (IsDigit(text[pos]) || text[pos] == '_')) pos++;
        if (pos < text.Length && text[pos] == '.' && IsDigit(PeekChar(1)))
        {
            pos++;
            while (pos < text.Length && (IsDigit(text[pos]) || text[pos] == '_')) pos++;
        }
        if (pos < text.Length && text[pos] is 'e' or 'E'
            && (IsDigit(PeekChar(1)) || (PeekChar(1) is '+' or '-' && IsDigit(PeekChar(2)))))
        {
            pos += 2;
            while (pos < text.Length && (IsDigit(text[pos]) || text[pos] == '_')) pos++;
        }
        return MakeToken(DartTokenKind.Number, start, line, column);
    }

    private DartToken LexString()
    {
        var start = pos;
        var startLine = line;
        var column = pos - lineStart;
        var raw = false;
        if (text[pos] == 'r')
        {
            raw = true;
            pos++;
        }
        var quote = text[pos];
        var triple = PeekChar(1) == quote && PeekChar(2) == quote;
        pos += triple ? 3 : 1;
        var value = new StringBuilder();
        List<DartToken>? interpolations = null;
        var hasInterpolation = false;
        var terminated = false;
        while (pos < text.Length)
        {
            var c = text[pos];
            if (c == quote)
            {
                if (!triple)
                {
                    pos++;
                    terminated = true;
                    break;
                }
                if (PeekChar(1) == quote && PeekChar(2) == quote)
                {
                    pos += 3;
                    terminated = true;
                    break;
                }
                value.Append(c);
                pos++;
                continue;
            }
            if (c == '\n')
            {
                if (!triple) break;
                value.Append('\n');
                pos++;
                NewLine();
                continue;
            }
            if (c == '\r')
            {
                if (!triple && PeekChar(1) == '\n') break;
                pos++;
                continue;
            }
            if (c == '\\' && !raw)
            {
                LexEscape(value);
                continue;
            }
            if (c == '$' && !raw)
            {
                var next = PeekChar(1);
                if (next == '{')
                {
                    hasInterpolation = true;
                    var exprStart = pos;
                    var exprLine = line;
                    pos += 2;
                    interpolations ??= [];
                    if (interpolationDepth < MaxInterpolationDepth)
                    {
                        interpolationDepth++;
                        var closed = LexInto(interpolations, triple ? Mode.MultiLineInterpolation : Mode.SingleLineInterpolation);
                        interpolationDepth--;
                        if (!closed) diagnostics.Add(new DartSyntaxDiagnostic("Unterminated string interpolation.", exprLine));
                    }
                    else
                    {
                        SkipInterpolationRaw(triple);
                    }
                    value.Append(text, exprStart, pos - exprStart);
                    continue;
                }
                if (IsIdentifierStart(next) && next != '$')
                {
                    hasInterpolation = true;
                    var idStart = pos + 1;
                    var idColumn = idStart - lineStart;
                    pos = idStart + 1;
                    while (pos < text.Length && IsIdentifierPart(text[pos]) && text[pos] != '$') pos++;
                    interpolations ??= [];
                    interpolations.Add(new DartToken
                    {
                        Kind = DartTokenKind.Identifier,
                        Text = text.Substring(idStart, pos - idStart),
                        Start = idStart,
                        End = pos,
                        Line = line,
                        EndLine = line,
                        Column = idColumn,
                    });
                    value.Append(text, idStart - 1, pos - idStart + 1);
                    continue;
                }
            }
            value.Append(c);
            pos++;
        }
        if (!terminated) diagnostics.Add(new DartSyntaxDiagnostic("Unterminated string literal.", startLine));
        return new DartToken
        {
            Kind = DartTokenKind.String,
            Text = text.Substring(start, pos - start),
            Start = start,
            End = pos,
            Line = startLine,
            EndLine = line,
            Column = column,
            StringValue = value.ToString(),
            IsRawString = raw,
            IsMultilineString = triple,
            HasInterpolation = hasInterpolation,
            InterpolationTokens = interpolations,
        };
    }

    /// <summary>Fallback for pathologically deep interpolation nesting: skips balanced braces without tokenizing.</summary>
    private void SkipInterpolationRaw(bool multiLine)
    {
        var depth = 0;
        while (pos < text.Length)
        {
            var c = text[pos];
            if (c == '\n')
            {
                if (!multiLine && depth == 0) return;
                pos++;
                NewLine();
                continue;
            }
            pos++;
            if (c == '{') depth++;
            else if (c == '}')
            {
                if (depth == 0) return;
                depth--;
            }
        }
    }

    private void LexEscape(StringBuilder value)
    {
        // pos is at the backslash.
        if (pos + 1 >= text.Length)
        {
            pos++;
            return;
        }
        var e = text[pos + 1];
        pos += 2;
        switch (e)
        {
            case 'n': value.Append('\n'); return;
            case 'r': value.Append('\r'); return;
            case 't': value.Append('\t'); return;
            case 'b': value.Append('\b'); return;
            case 'f': value.Append('\f'); return;
            case 'v': value.Append('\v'); return;
            case '\n':
                NewLine();
                value.Append('\n');
                return;
            case 'x':
                if (IsHexDigit(PeekChar(0)) && IsHexDigit(PeekChar(1)))
                {
                    value.Append((char)int.Parse(text.AsSpan(pos, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    pos += 2;
                }
                else value.Append('x');
                return;
            case 'u':
                if (PeekChar(0) == '{')
                {
                    var close = text.IndexOf('}', pos);
                    if (close > pos + 1 && close - pos <= 7
                        && int.TryParse(text.AsSpan(pos + 1, close - pos - 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cp)
                        && cp is >= 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF))
                    {
                        value.Append(char.ConvertFromUtf32(cp));
                        pos = close + 1;
                        return;
                    }
                }
                else if (pos + 4 <= text.Length
                    && int.TryParse(text.AsSpan(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                {
                    value.Append((char)code);
                    pos += 4;
                    return;
                }
                value.Append('u');
                return;
            default:
                value.Append(e);
                return;
        }
    }

    private DartToken LexPunctuation()
    {
        var start = pos;
        var column = pos - lineStart;
        var length = MatchOperator(FourCharOperators, 4) ?? MatchOperator(ThreeCharOperators, 3) ?? MatchOperator(TwoCharOperators, 2);
        if (length is { } len)
        {
            pos += len;
            return MakeToken(DartTokenKind.Punctuation, start, line, column);
        }
        var c = text[pos];
        if (char.IsHighSurrogate(c) && PeekChar(1) != '\0' && char.IsLowSurrogate(PeekChar(1)))
        {
            pos += 2;
            return MakeToken(DartTokenKind.Unknown, start, line, column);
        }
        pos++;
        return MakeToken(IsPunctuationChar(c) ? DartTokenKind.Punctuation : DartTokenKind.Unknown, start, line, column);
    }

    private int? MatchOperator(string[] candidates, int length)
    {
        if (pos + length > text.Length) return null;
        foreach (var candidate in candidates)
        {
            if (string.CompareOrdinal(text, pos, candidate, 0, length) == 0) return length;
        }
        return null;
    }

    private static bool IsPunctuationChar(char c) => c is '{' or '}' or '(' or ')' or '[' or ']' or ';' or ',' or '.' or ':'
        or '=' or '<' or '>' or '!' or '?' or '+' or '-' or '*' or '/' or '%' or '&' or '|' or '^' or '~' or '@' or '#';

    internal static bool IsIdentifierStart(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_' or '$';

    internal static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || IsDigit(c);

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    private static bool IsHexDigit(char c) => c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
}
